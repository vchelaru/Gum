using Gum.ProjectServices.CodeGeneration;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Diagnostics;
using Gum.Managers;
using System;
using System.Collections.Generic;
using System.Linq;
using Gum.Services.Dialogs;
using ToolsUtilities;
using Gum.ToolStates;

namespace CodeOutputPlugin.Manager;

public class RenameService
{
    private readonly CodeGenerationFileLocationsService _codeGenerationFileLocationsService;
    private readonly CodeGenerationService _codeGenerationService;
    private readonly CodeGenerator _codeGenerator;
    private readonly CodeOutputElementSettingsManager _elementSettingsManager;
    private readonly IDialogService _dialogService;
    private readonly IFileCommands _fileCommands;
    private readonly CustomCodeGenerator _customCodeGenerator;
    private readonly CustomCodeHeaderRewriter _headerRewriter;

    public RenameService(CodeGenerationService codeGenerationService,
        CodeGenerator codeGenerator,
        CustomCodeGenerator customCodeGenerator,
        CodeGenerationNameVerifier nameVerifier,
        IDialogService dialogService,
        IProjectDirectoryProvider projectDirectoryProvider,
        IFileCommands fileCommands)
    {
        _codeGenerationFileLocationsService = new CodeGenerationFileLocationsService(codeGenerator, nameVerifier, projectDirectoryProvider);
        _elementSettingsManager = new CodeOutputElementSettingsManager(projectDirectoryProvider);
        _codeGenerationService = codeGenerationService;
        _codeGenerator = codeGenerator;
        _dialogService = dialogService;
        _fileCommands = fileCommands;
        _customCodeGenerator = customCodeGenerator;
        _headerRewriter = new CustomCodeHeaderRewriter(codeGenerator, customCodeGenerator);
    }

    /// <param name="moveCodeFiles">False while the project's code settings can't be read: the
    /// element's .codsj still moves, but its code files are left where they are.</param>
    public void HandleRename(ElementSave element, string oldName, CodeOutputProjectSettings codeOutputProjectSettings, VisualApi visualApi,
        bool moveCodeFiles = true)
    {
        try
        {
            // The .codsj sits next to the element's XML rather than in the code project, so it
            // follows the element even when no code output folder is configured.
            MoveElementSettingsFile(element, oldName);

            if (!moveCodeFiles || codeOutputProjectSettings.CodeProjectRoot == string.Empty)
            {
                return;
            }

            if (!CanMoveCodeFiles(element, "renamed",
                    settings => GetStepsAfterRename(element, oldName, settings, codeOutputProjectSettings, visualApi),
                    out CodeOutputElementSettings elementSettings))
            {
                return;
            }

            var oldGeneratedFileName = _codeGenerationFileLocationsService.GetGeneratedFileName(element, elementSettings, codeOutputProjectSettings, visualApi, oldName);
            var oldCustomFileName = _codeGenerationFileLocationsService.GetCustomCodeFileName(element, elementSettings, codeOutputProjectSettings, visualApi, oldName);
            var newCustomFileName = _codeGenerationFileLocationsService.GetCustomCodeFileName(element, elementSettings, codeOutputProjectSettings, visualApi);
            RegenerateAndMoveCode(element, elementSettings, codeOutputProjectSettings, oldGeneratedFileName, oldCustomFileName, newCustomFileName,
                oldName);
            UpdateBaseInDerivedCustomFiles(element,
                _customCodeGenerator.GetQualifiedClassName(element, oldName, elementSettings, codeOutputProjectSettings),
                codeOutputProjectSettings);
        }
        catch (FileOperationException e)
        {
            _dialogService.ShowMessage(e.Message, $"Error moving code for \"{element}\"");
        }
        catch (Exception e)
        {
            _dialogService.ShowMessage(e.ToString(), $"Error moving code for \"{element}\"");
        }
    }

    // Moving code deletes and regenerates it, which needs the settings of the element and of every element its code
    // uses. Checked before any file is touched.
    private bool CanMoveCodeFiles(ElementSave element, string change, Func<CodeOutputElementSettings, string> getSteps,
        out CodeOutputElementSettings elementSettings)
    {
        elementSettings = new CodeOutputElementSettings();
        try
        {
            elementSettings = _elementSettingsManager.LoadOrCreateSettingsFor(element);
            foreach (ElementSave used in ObjectFinder.Self.GetElementsReferencedByThis(element).OfType<ElementSave>())
            {
                if (used is not StandardElementSave)
                {
                    _elementSettingsManager.LoadOrCreateSettingsFor(used);
                }
            }
            return true;
        }
        catch (UnreadableCodeSettingsException exception)
        {
            _dialogService.ShowMessage(
                $"\"{element.Name}\" was {change}, but its code files were left as they are. {exception.Message}\n\n" +
                $"Once the file is fixed, {getSteps(elementSettings)}",
                $"Error moving code for \"{element}\"");
            return false;
        }
    }

    // Migrate Code Files can't help after a rename: it finds the element by the old name in the file, which no element
    // has anymore. When the element's own settings are the unreadable ones, a path they set is unknown.
    private string GetStepsAfterRename(ElementSave element, string oldName, CodeOutputElementSettings elementSettings,
        CodeOutputProjectSettings projectSettings, VisualApi visualApi)
    {
        FilePath? oldFile = _codeGenerationFileLocationsService.GetCustomCodeFileName(element, elementSettings, projectSettings, visualApi, oldName);
        FilePath? newFile = _codeGenerationFileLocationsService.GetCustomCodeFileName(element, elementSettings, projectSettings, visualApi);
        const string last = "Then update its namespace and class name, and generate the code again.";
        return oldFile?.Exists() == true && newFile != null
            ? $"move this custom code file by hand:\n{oldFile.FullPath}\nto:\n{newFile.FullPath}\n{last}"
            : $"rename the element's custom code file by hand if it has one. {last}";
    }

    /// <summary>
    /// Moves the element's .codsj settings file from its old name/folder to the current one. Without
    /// this a renamed or relocated element silently reverts to default per-element code settings.
    /// </summary>
    private void MoveElementSettingsFile(ElementSave element, string oldName)
    {
        FilePath? oldSettingsFile = _elementSettingsManager.GetCodeSettingsFilePath(element, oldName);
        FilePath? newSettingsFile = _elementSettingsManager.GetCodeSettingsFilePath(element);

        ////////////////Early Out/////////////////
        if (oldSettingsFile == null || newSettingsFile == null ||
            oldSettingsFile.FullPath == newSettingsFile.FullPath ||
            !oldSettingsFile.Exists())
        {
            return;
        }

        // A file already at the destination belongs to some other element, so leave both alone
        // rather than overwriting settings that cannot be recovered.
        if (newSettingsFile.Exists() && !SidecarFileMover.IsSameFileWithDifferentCase(oldSettingsFile, newSettingsFile))
        {
            return;
        }
        //////////////End Early Out///////////////

        SidecarFileMover.Move(oldSettingsFile, newSettingsFile);
    }

    private void RegenerateAndMoveCode(ElementSave element,
        CodeOutputElementSettings? elementSettings,
        CodeOutputProjectSettings codeOutputProjectSettings, FilePath? oldGeneratedFileName,
        FilePath? oldCustomFileName, FilePath? newCustomFileName, string? oldName = null, string? oldBaseClass = null)
    {
        // 1. Delete the old generated file. Generated code is derived data - step 5 recreates it
        // byte-identical at the new name - so deleting it outright is lossless.
        if (oldGeneratedFileName?.Exists() == true)
        {
            try
            {
                System.IO.File.Delete(oldGeneratedFileName.FullPath);
            }
            catch (Exception e) when (FileOperationFailure.IsAccessFailure(e))
            {
                throw new FileOperationException(
                    FileOperationFailure.BuildMessage(
                        $"Could not delete this generated code file:\n{oldGeneratedFileName.FullPath}", e),
                    e);
            }
        }

        // 2. Rename the existing custom code file
        if (oldCustomFileName?.Exists() == true && newCustomFileName != null)
        {
            bool shouldMove = true;

            // A rename that only changes casing points both names at the same physical file on a
            // case-insensitive filesystem, so there is nothing to overwrite - the move corrects the
            // casing instead.
            bool isOverwritingAnotherFile = newCustomFileName.Exists() &&
                !SidecarFileMover.IsSameFileWithDifferentCase(oldCustomFileName, newCustomFileName);

            if (isOverwritingAnotherFile)
            {
                var message = $"Would you like to rename the custom code file to:\n" +
                    $"{newCustomFileName.FullPath}\n" +
                    $"The file already there will be moved to the recycle bin.";
                shouldMove = _dialogService.ShowYesNoMessage(message, "Overwrite?");

                if (shouldMove)
                {
                    // Custom code is user-authored and unrecoverable through Gum's undo, so it goes
                    // to the recycle bin rather than being deleted outright.
                    RecycleFile(newCustomFileName);
                }
            }

            if (shouldMove)
            {
                SidecarFileMover.Move(oldCustomFileName, newCustomFileName);
            }
        }

        // 3. Update the namespace and class name inside the custom code file
        if (newCustomFileName != null)
        {
            UpdateCustomFileHeaders(newCustomFileName, element, elementSettings, codeOutputProjectSettings, oldName, oldBaseClass);
        }

        // 4. Regenerate everything referencing this
        var referencingElements = ObjectFinder.Self.GetElementsReferencingRecursively(element);

        foreach (var referencingElement in referencingElements)
        {
            if (_codeGenerationService.LoadSettingsToGenerate(referencingElement) is { } referencingSettings)
            {
                _codeGenerationService.GenerateCodeForElement(referencingElement, referencingSettings, codeOutputProjectSettings, showPopups: false);
            }
        }

        var thisElementOutputSettings = _elementSettingsManager.LoadOrCreateSettingsFor(element);

        // 5. Regenerate this, and the elements deriving from it, whose classes name this one as their base.
        // Those set to generate manually are included: they would not compile with the old name.
        _codeGenerationService.GenerateCodeForElementAndDerived(element, thisElementOutputSettings, codeOutputProjectSettings,
            showPopups: false, checkForMissing: true, onlyAutomatic: false);
    }

    // A file that can't be updated is reported and left alone, so the elements' code still regenerates.
    private void UpdateCustomFileHeaders(FilePath customFile, ElementSave element,
        CodeOutputElementSettings? elementSettings, CodeOutputProjectSettings codeOutputProjectSettings, string? oldName = null,
        string? oldBaseClass = null)
    {
        if (!customFile.Exists())
        {
            return;
        }

        RewriteResult result = RewriteCustomFile(customFile,
            contents => _headerRewriter.Rewrite(contents, element, elementSettings, codeOutputProjectSettings,
                oldClassNames: oldName == null ? null : new[] { _customCodeGenerator.GetClassName(element, oldName, codeOutputProjectSettings) },
                oldNamespace: oldName == null ? null : _codeGenerator.GetElementNamespace(oldName, element.GetType(), elementSettings, codeOutputProjectSettings),
                oldBaseClasses: oldBaseClass == null ? null : new[] { oldBaseClass }));
        ToolLog.Write("codegen.customHeader", detail: $"{element.Name}: " + result.Describe("the header already matches"));
        if (result.Failure != null)
        {
            string action = result.IsByHand ? "Edit it by hand"
                : "The file may be read-only, open in another program, or locked by source control. Make it writable, then edit it by hand";
            _dialogService.ShowMessage(
                $"Could not update the namespace and class name in this custom code file:\n{customFile.FullPath}\n\n" +
                $"{action} so it matches the generated code.{result.Edits}\n\nDetails: {result.Failure}",
                $"Error updating code for \"{element}\"");
        }
    }

    // Elements further down name their own base, which was not renamed.
    private void UpdateBaseInDerivedCustomFiles(ElementSave element, string oldBaseClass, CodeOutputProjectSettings codeOutputProjectSettings)
    {
        List<string> failures = new List<string>();
        foreach (ElementSave derived in ObjectFinder.Self.GetElementsInheritingFrom(element)
            .Where(item => item.BaseType == element.Name))
        {
            CodeOutputElementSettings? settings = _elementSettingsManager.TryLoadSettingsFor(derived, out UnreadableCodeSettings? unreadable);
            if (settings == null)
            {
                failures.Add($"The custom code of \"{derived.Name}\"\n\nDetails: {unreadable!.Message}");
                continue;
            }
            if (settings.GenerationBehavior == GenerationBehavior.NeverGenerate)
            {
                ToolLog.Write("codegen.renameBase", detail: $"{derived.Name}: skipped, never generated");
                continue;
            }

            FilePath? customFile = _codeGenerationFileLocationsService.GetCustomCodeFileName(
                derived, settings, codeOutputProjectSettings, _codeGenerator.GetVisualApiForElement(derived));
            if (customFile?.Exists() != true)
            {
                ToolLog.Write("codegen.renameBase", detail: $"{derived.Name}: skipped, no custom code file");
                continue;
            }

            RewriteResult result = RewriteCustomFile(customFile,
                contents => _headerRewriter.RewriteRenamedBase(contents, derived, settings, oldBaseClass, codeOutputProjectSettings));
            if (result.Failure != null)
            {
                failures.Add($"{customFile.FullPath}{result.Edits}\n\nDetails: {result.Failure}");
            }
            ToolLog.Write("codegen.renameBase", detail: $"{derived.Name}: " +
                result.Describe($"its class does not name {oldBaseClass} as the base"));
        }

        if (failures.Count > 0)
        {
            _dialogService.ShowMessage(
                $"Could not update the base class in the custom code of elements that inherit from \"{element.Name}\". " +
                "Edit these files by hand so they match the generated code. One that is read-only, open in another " +
                "program, or locked by source control has to be made writable first.\n\n" +
                string.Join("\n\n", failures),
                $"Error updating code for \"{element}\"");
        }
    }

    /// <param name="Edits">The header lines that changed, or that the user has to change after a failure; empty for none.</param>
    /// <param name="Failure">Why the file was not updated, or null.</param>
    /// <param name="IsByHand">The file can be written, but its header is one Gum does not edit.</param>
    private sealed record RewriteResult(string Edits, string? Failure = null, bool IsByHand = false, bool HasClass = true)
    {
        public string Describe(string whyUnchanged) =>
            Failure != null ? $"failed, {Failure}"
            : !HasClass ? "unchanged, its custom code has no partial class"
            : Edits.Length > 0 ? "updated"
            : $"unchanged, {whyUnchanged}";
    }

    // Writes the file only when its text changes, in the encoding it already has.
    private static RewriteResult RewriteCustomFile(FilePath customFile, Func<string, HeaderRewrite> rewrite)
    {
        string edits = "";
        try
        {
            SourceFileText original = SourceFileText.Read(customFile.FullPath);
            HeaderRewrite result = rewrite(original.Contents);
            edits = result.Edits;
            if (result.WhyByHand != null)
            {
                return new RewriteResult(edits, result.WhyByHand, IsByHand: true);
            }
            if (result.Contents != original.Contents)
            {
                System.IO.File.WriteAllBytes(customFile.FullPath, original.GetBytes(result.Contents));
            }
            return new RewriteResult(edits, HasClass: result.HasClass);
        }
        catch (Exception e) when (FileOperationFailure.IsAccessFailure(e))
        {
            return new RewriteResult(edits, e.Message);
        }
    }

    /// <summary>
    /// Sends a file to the recycle bin, translating file-access failures into a message the user
    /// can act on.
    /// </summary>
    private void RecycleFile(FilePath filePath)
    {
        try
        {
            _fileCommands.MoveToRecycleBin(filePath);
        }
        catch (Exception e) when (FileOperationFailure.IsAccessFailure(e))
        {
            throw new FileOperationException(
                FileOperationFailure.BuildMessage(
                    $"Could not move this file to the recycle bin:\n{filePath.FullPath}", e),
                e);
        }
    }

    public void HandleVariableSet(ElementSave? element, InstanceSave? instance, string variableName, object? oldValue, CodeOutputProjectSettings codeOutputProjectSettings)
    {
        /////////////////////////Early Out////////////////////
        if (variableName != "BaseType" || instance != null || element == null)
        {
            return;
        }

        if (string.IsNullOrEmpty(codeOutputProjectSettings.CodeProjectRoot) ||
            _elementSettingsManager.TryLoadSettingsFor(element, out _)?.GenerationBehavior == GenerationBehavior.NeverGenerate ||
            !CanMoveCodeFiles(element, "given another base type",
                _ => "generate the code again. If its custom code names the old base class, change that by hand.",
                out CodeOutputElementSettings elementSettings))
        {
            return;
        }
        /////////////////////End Early Out////////////////////

        FilePath? oldGeneratedFileName = null;
        FilePath? oldCustomFileName = null;
        string? oldBaseClass = null;

        var oldVisualApi = _codeGenerator.GetVisualApiForElement(element);

        var newValue = element.BaseType;
        var newCustomFileName = _codeGenerationFileLocationsService.GetCustomCodeFileName(element, elementSettings, codeOutputProjectSettings, oldVisualApi);

        if (oldValue != null)
        {
            // Temporarily set the element back to the old type to get the old values
            if (oldValue is StandardElementTypes standardElementTypes)
            {
                element.BaseType = standardElementTypes.ToString();
            }
            else
            {
                element.BaseType = (string)oldValue;
            }

            oldGeneratedFileName = _codeGenerationFileLocationsService.GetGeneratedFileName(element, elementSettings, codeOutputProjectSettings, oldVisualApi);
            oldCustomFileName = _codeGenerationFileLocationsService.GetCustomCodeFileName(element, elementSettings, codeOutputProjectSettings, oldVisualApi);
            oldBaseClass = _customCodeGenerator.GetBaseClass(element, codeOutputProjectSettings);
        }

        element.BaseType = newValue;

        if (newCustomFileName != null)
        {
            try
            {
                if (newCustomFileName != oldCustomFileName)
                {
                    RegenerateAndMoveCode(element, elementSettings, codeOutputProjectSettings, oldGeneratedFileName, oldCustomFileName, newCustomFileName, oldBaseClass: oldBaseClass);
                }
                else
                {
                    UpdateCustomFileHeaders(newCustomFileName, element, elementSettings, codeOutputProjectSettings, oldBaseClass: oldBaseClass);
                }
            }
            catch (FileOperationException e)
            {
                _dialogService.ShowMessage(e.Message, $"Error moving code for \"{element}\"");
            }
        }
    }

    /// <summary>
    /// Rewrites the namespace and partial class declarations in an element's custom code file so they
    /// match the element's current identity (name, containing folder, and base type). Called by the
    /// tool whenever an element is renamed, moved to another folder, or has its BaseType changed.
    /// </summary>
    /// <returns>The updated file contents.</returns>
    public string UpdateHeadersInCustomCode(string contents, ElementSave element,
        CodeOutputElementSettings? elementSettings, CodeOutputProjectSettings codeOutputProjectSettings) =>
        _headerRewriter.Rewrite(contents, element, elementSettings, codeOutputProjectSettings).Contents;
}
