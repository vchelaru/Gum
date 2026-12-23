using Gum.Commands;
using Gum.DataTypes;
using Gum.ProjectServices.CodeGeneration;
using Gum.Services;
using Gum.Services.Dialogs;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ToolsUtilities;

namespace CodeOutputPlugin.Manager;

/// <summary>
/// The tool's side of generating one element: popups when the user asked for the generation, the Output tab otherwise,
/// and writes that are retried while another program holds the file.
/// </summary>
internal class ToolElementCodeFileHost : IElementCodeFileHost
{
    private readonly CodeGenerator _codeGenerator;
    private readonly IGuiCommands _guiCommands;
    private readonly IDialogService _dialogService;
    private readonly IRetryService _retryService;
    private readonly GeneratedFolderEditorConfig _editorConfig;
    private readonly bool _showPopups;

    public ToolElementCodeFileHost(CodeGenerator codeGenerator, IGuiCommands guiCommands, IDialogService dialogService,
        IRetryService retryService, GeneratedFolderEditorConfig editorConfig, bool showPopups)
    {
        _codeGenerator = codeGenerator;
        _guiCommands = guiCommands;
        _dialogService = dialogService;
        _retryService = retryService;
        _editorConfig = editorConfig;
        _showPopups = showPopups;
    }

    public IElementCodeFileHost MissingElementHost => _showPopups
        ? new ToolElementCodeFileHost(_codeGenerator, _guiCommands, _dialogService, _retryService, _editorConfig, showPopups: false)
        : this;

    // Silent without popups.
    public void ReportNoFileLocation(ElementSave element, bool hasFileName, bool hasCodeProjectRoot)
    {
        if (_showPopups)
        {
            _dialogService.ShowMessage(hasCodeProjectRoot
                ? "Generated file name must be set first"
                : "You must first specify a Code Project Root before generating code");
        }
    }

    // Same checks gumcli codegen runs (FormsCodegenBaseTypeErrorSource, CategoryNameCollisionErrorSource):
    // without the first the error sentence is written into the file as the class's base type.
    public bool CanGenerate(ElementSave element, CodeOutputProjectSettings projectSettings)
    {
        string? error = CodeGenerator.GetUnsupportedFormsBaseTypeError(element, projectSettings, _codeGenerator.AreBehaviorsDisabledByEngineProfile) ??
            _codeGenerator.GetCategoryNameCollisionError(element, projectSettings);
        if (error == null)
        {
            return true;
        }
        Report(error);
        return false;
    }

    public bool ShouldGenerateMissing(IReadOnlyList<ElementSave> missing)
    {
        string message = $"The following elements are missing code generation files:\n{string.Join("\n", missing.Select(item => item.Name))}";
        if (!_showPopups)
        {
            _guiCommands.PrintOutput(message);
            return true;
        }

        message += missing.Count == 1 ? "\n\nGenerate this file too?" : "\n\nGenerate these files too?";
        message += "\n\nYou should click \"Yes\" unless you intend to create the code for these components by hand, or if you are using " +
            "an existing UI framework and would like to \"bait-and-switch\" these components.";
        return _dialogService.ShowYesNoMessage(message, "Generate missing files?");
    }

    // Only a folder that cannot be created is reported here; a failed file write reaches the caller.
    public bool TryWriteGeneratedFile(FilePath file, string contents)
    {
        FilePath? directory = file.GetDirectoryContainingThis();
        if (directory != null && !Directory.Exists(directory.FullPath))
        {
            try
            {
                _retryService.TryMultipleTimes(() => Directory.CreateDirectory(directory.FullPath));
            }
            catch (Exception e)
            {
                _guiCommands.PrintOutput($"Error creating directory \"{directory}\":\n{e.Message}");
                return false;
            }
        }

        _retryService.TryMultipleTimes(() => File.WriteAllText(file.FullPath, contents));
        return true;
    }

    // The tool reports after the custom file and the folder's .editorconfig are written, in OnCompleted.
    public void OnGeneratedFileReady(FilePath file, bool wasUnchanged)
    {
    }

    // Not retried; a failure reaches the caller.
    public bool TryWriteCustomFile(FilePath file, string contents)
    {
        Directory.CreateDirectory(FileManager.GetDirectory(file.FullPath));
        File.WriteAllText(file.FullPath, GeneratedCodeText.ToCrLf(contents));
        return true;
    }

    public void OnCompleted(FilePath generatedFile, bool wasUnchanged, CodeOutputProjectSettings projectSettings)
    {
        _editorConfig.Sync(projectSettings);

        // A click always gets an answer; an automatic generation only mentions files it wrote.
        if (_showPopups || !wasUnchanged)
        {
            Report($"Generated code to \"{FileManager.RemovePath(generatedFile.FullPath)}\"");
        }
    }

    private void Report(string message)
    {
        if (_showPopups)
        {
            _dialogService.ShowMessage(message);
        }
        else
        {
            _guiCommands.PrintOutput(message);
        }
    }
}
