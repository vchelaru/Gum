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

            var elementSettings = _elementSettingsManager.LoadOrCreateSettingsFor(element);

            var oldGeneratedFileName = _codeGenerationFileLocationsService.GetGeneratedFileName(element, elementSettings, codeOutputProjectSettings, visualApi, oldName);
            var oldCustomFileName = _codeGenerationFileLocationsService.GetCustomCodeFileName(element, elementSettings, codeOutputProjectSettings, visualApi, oldName);
            var newCustomFileName = _codeGenerationFileLocationsService.GetCustomCodeFileName(element, elementSettings, codeOutputProjectSettings, visualApi);
            RegenerateAndMoveCode(element, elementSettings, codeOutputProjectSettings, oldGeneratedFileName, oldCustomFileName, newCustomFileName,
                _customCodeGenerator.GetClassName(element, oldName, codeOutputProjectSettings));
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
        FilePath? oldCustomFileName, FilePath? newCustomFileName, string? oldClassName = null)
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
            UpdateCustomFileHeaders(newCustomFileName, element, elementSettings, codeOutputProjectSettings, oldClassName);
        }

        // 4. Regenerate everything referencing this
        var referencingElements = ObjectFinder.Self.GetElementsReferencingRecursively(element);

        foreach (var referencingElement in referencingElements)
        {
            var elementOutputSettings = _elementSettingsManager.LoadOrCreateSettingsFor(referencingElement);
            _codeGenerationService.GenerateCodeForElement(referencingElement, elementOutputSettings, codeOutputProjectSettings, showPopups: false);
        }

        var thisElementOutputSettings = _elementSettingsManager.LoadOrCreateSettingsFor(element);

        // 5. Regenerate this, and the elements deriving from it, whose classes name this one as their base.
        // Those set to generate manually are included: they would not compile with the old name.
        _codeGenerationService.GenerateCodeForElementAndDerived(element, thisElementOutputSettings, codeOutputProjectSettings,
            showPopups: false, checkForMissing: true, onlyAutomatic: false);
    }

    // A file that can't be updated is reported and left alone, so the elements' code still regenerates.
    private void UpdateCustomFileHeaders(FilePath customFile, ElementSave element,
        CodeOutputElementSettings? elementSettings, CodeOutputProjectSettings codeOutputProjectSettings, string? oldClassName = null)
    {
        if (!customFile.Exists())
        {
            return;
        }

        RewriteResult result = RewriteCustomFile(customFile,
            contents => _headerRewriter.RewriteHeader(contents, element, elementSettings, codeOutputProjectSettings, oldClassName: oldClassName));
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
            CodeOutputElementSettings settings = _elementSettingsManager.LoadOrCreateSettingsFor(derived);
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
                contents => _headerRewriter.RewriteRenamedBase(contents, derived, oldBaseClass, codeOutputProjectSettings));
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
            : !HasClass ? "unchanged, its custom code has no class of its name"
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
            if (result.OldClassName == null)
            {
                return new RewriteResult("", HasClass: false);
            }

            edits = DescribeHeaderEdits(original.Contents, result);
            if (result.ByHand != null)
            {
                return new RewriteResult(edits, "The class is generic or has #if in its base list, which Gum does not edit.", IsByHand: true);
            }
            if (result.Contents != original.Contents)
            {
                System.IO.File.WriteAllBytes(customFile.FullPath, original.GetBytes(result.Contents));
            }
            return new RewriteResult(edits);
        }
        catch (Exception e) when (FileOperationFailure.IsAccessFailure(e))
        {
            return new RewriteResult(edits, e.Message);
        }
    }

    private static string DescribeHeaderEdits(string contents, HeaderRewrite rewrite)
    {
        string edits = "";
        string oldNamespace = NamespaceLine(contents, rewrite.OldClassName);
        string newNamespace = NamespaceLine(rewrite.Contents, rewrite.NewClassName);
        if (oldNamespace != newNamespace)
        {
            edits += oldNamespace.Length == 0 ? $"\nAdd \"{newNamespace}\"."
                : newNamespace.Length == 0 ? $"\nRemove \"{oldNamespace}\"."
                : $"\nChange \"{oldNamespace}\" to \"{newNamespace}\".";
        }

        string oldClass = ClassLine(contents, rewrite.OldClassName);
        string newClass = ClassLine(rewrite.Contents, rewrite.NewClassName);
        if (oldClass != newClass)
        {
            edits += $"\nChange \"{oldClass}\" to \"{newClass}\".";
        }
        edits += rewrite.ByHand;
        return edits.Length == 0 ? "" : "\n" + edits;
    }

    private static string NamespaceLine(string contents, string? className)
    {
        string? name = CustomCodeNamespace.GetDeclaredNamespace(contents, className);
        return string.IsNullOrEmpty(name) ? "" : "namespace " + name;
    }

    private static string ClassLine(string contents, string? className) =>
        className == null ? "" : CustomCodeClassHeader.Find(contents, className)?.Text ?? "";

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

        var elementSettings = _elementSettingsManager.LoadOrCreateSettingsFor(element);

        if (elementSettings.GenerationBehavior == GenerationBehavior.NeverGenerate)
        {
            return;
        }
        /////////////////////End Early Out////////////////////

        FilePath? oldGeneratedFileName = null;
        FilePath? oldCustomFileName = null;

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
        }

        element.BaseType = newValue;

        if (newCustomFileName != null)
        {
            try
            {
                if (newCustomFileName != oldCustomFileName)
                {
                    RegenerateAndMoveCode(element, elementSettings, codeOutputProjectSettings, oldGeneratedFileName, oldCustomFileName, newCustomFileName);
                }
                else
                {
                    UpdateCustomFileHeaders(newCustomFileName, element, elementSettings, codeOutputProjectSettings);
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
        _headerRewriter.Rewrite(contents, element, elementSettings, codeOutputProjectSettings);
}
