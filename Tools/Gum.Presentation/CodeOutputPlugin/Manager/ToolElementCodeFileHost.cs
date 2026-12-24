using Gum.Commands;
using Gum.DataTypes;
using Gum.ProjectServices.CodeGeneration;
using Gum.Services.Dialogs;
using System.Collections.Generic;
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
    private readonly ICodeFileWriter _fileWriter;
    private readonly GeneratedFolderEditorConfig _editorConfig;
    private readonly bool _showPopups;

    public ToolElementCodeFileHost(CodeGenerator codeGenerator, IGuiCommands guiCommands, IDialogService dialogService,
        ICodeFileWriter fileWriter, GeneratedFolderEditorConfig editorConfig, bool showPopups)
    {
        _codeGenerator = codeGenerator;
        _guiCommands = guiCommands;
        _dialogService = dialogService;
        _fileWriter = fileWriter;
        _editorConfig = editorConfig;
        _showPopups = showPopups;
    }

    public IElementCodeFileHost MissingElementHost => _showPopups
        ? new ToolElementCodeFileHost(_codeGenerator, _guiCommands, _dialogService, _fileWriter, _editorConfig, showPopups: false)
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

    public void ReportUnreadableSettings(ElementSave element, UnreadableCodeSettings unreadable) =>
        Report(ElementCodeFileGenerator.GetUnreadableSettingsMessage(element, unreadable));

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

    public bool TryWriteGeneratedFile(FilePath file, string contents) => TryWrite(file, contents);

    // The tool reports after the custom file and the folder's .editorconfig are written, in OnCompleted.
    public void OnGeneratedFileReady(FilePath file, bool wasUnchanged)
    {
    }

    public bool TryWriteCustomFile(FilePath file, string contents) => TryWrite(file, contents);

    public void OnCompleted(FilePath generatedFile, bool wasUnchanged, CodeOutputProjectSettings projectSettings)
    {
        _editorConfig.Sync(projectSettings);

        // A click always gets an answer; an automatic generation only mentions files it wrote.
        if (_showPopups || !wasUnchanged)
        {
            Report($"Generated code to \"{FileManager.RemovePath(generatedFile.FullPath)}\"");
        }
    }

    // The writer prints the reason to the Output tab; a click also gets an answer.
    private bool TryWrite(FilePath file, string contents)
    {
        if (_fileWriter.TryWrite(file.FullPath, contents))
        {
            return true;
        }
        if (_showPopups)
        {
            _dialogService.ShowMessage($"Could not write \"{file.FullPath}\". The Output tab says why.");
        }
        return false;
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
