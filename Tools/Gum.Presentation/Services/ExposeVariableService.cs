using Gum.DataTypes.Variables;
using Gum.DataTypes;
using Gum.Logic;
using Gum.Managers;
using Gum.Plugins;
using Gum.ToolStates;
using System;
using System.Collections.Generic;
using System.Linq;
using Gum.Commands;
using Gum.Services.Dialogs;
using Gum.Undo;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using ToolsUtilities;

namespace Gum.Services;

public class ExposeVariableService : IExposeVariableService
{
    private readonly IUndoManager _undoManager;
    private readonly IGuiCommands _guiCommands;
    private readonly IFileCommands _fileCommands;
    private readonly ISelectedState _selectedState;
    private readonly INameVerifier _nameVerifier;
    private readonly IDialogService _dialogService;
    private readonly IVariableSaveLogic _variableSaveLogic;
    private readonly IPluginManager _pluginManager;
    private readonly IInstanceOverrideRemover _instanceOverrideRemover;
    private readonly IExposeVariableLogic _exposeVariableLogic;

    public ExposeVariableService(
        IUndoManager undoManager,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        ISelectedState selectedState,
        INameVerifier nameVerifier,
        IDialogService dialogService,
        IVariableSaveLogic variableSaveLogic,
        IPluginManager pluginManager,
        IInstanceOverrideRemover instanceOverrideRemover,
        IExposeVariableLogic exposeVariableLogic)
    {
        _exposeVariableLogic = exposeVariableLogic;
        _undoManager = undoManager;
        _guiCommands = guiCommands;
        _fileCommands = fileCommands;
        _selectedState = selectedState;
        _nameVerifier = nameVerifier;
        _dialogService = dialogService;
        _variableSaveLogic = variableSaveLogic;
        _pluginManager = pluginManager;
        _instanceOverrideRemover = instanceOverrideRemover;
    }

    public OptionallyAttemptedGeneralResponse<VariableSave> HandleExposeVariableClick(InstanceSave instanceSave, string rootVariableName)
    {
        // find the variable if it exists:
        var parentElement = instanceSave.ParentContainer;
        var variableSave = parentElement?.GetDefaultStateOrThrow().GetVariableSave(
            $"{instanceSave.Name}.{rootVariableName}");
        var elementSave = _selectedState.SelectedElement;

        var canExpose = GetIfCanExpose(instanceSave, elementSave, variableSave, rootVariableName);

        // GetIfCanExpose fails when there is no selected element.
        if(canExpose.Succeeded == false || elementSave == null)
        {
            // show message
            _dialogService.ShowMessage(canExpose.Message);
            return OptionallyAttemptedGeneralResponse<VariableSave>.SuccessfulWithoutAttempt;
        }

        string message = "Enter variable name:";
        string title = "Expose variable";
        // We want to use the name without the dots.
        // So something like TextInstance.Text would be
        // TextInstanceText
        var fullVariableName = instanceSave.Name + "." + rootVariableName;

        GetUserStringOptions options = new()
        {
            InitialValue = fullVariableName.Replace(".", "").Replace(" ", ""),
            Validator = v =>
                _nameVerifier.IsVariableNameValid(v ?? "", elementSave, variableSave, out string? whyNot)
                    ? null
                    : whyNot
        };

        if (_dialogService.GetUserString(message, title, options) is { } result)
        {
            return ApplyExposure(elementSave, instanceSave, rootVariableName, result);
        }

        // User cancelled the prompt: attempted, but nothing exposed.
        return new OptionallyAttemptedGeneralResponse<VariableSave> { DidAttempt = true, Succeeded = false };
    }

    public OptionallyAttemptedGeneralResponse<VariableSave> ExposeVariable(InstanceSave instanceSave, string rootVariableName, string exposedName)
    {
        var parentElement = instanceSave.ParentContainer;
        var variableSave = parentElement?.GetDefaultStateOrThrow().GetVariableSave(
            $"{instanceSave.Name}.{rootVariableName}");
        var elementSave = _selectedState.SelectedElement;

        var canExpose = GetIfCanExpose(instanceSave, elementSave, variableSave, rootVariableName);

        // GetIfCanExpose fails when there is no selected element.
        if (canExpose.Succeeded == false || elementSave == null)
        {
            _dialogService.ShowMessage(canExpose.Message);
            return OptionallyAttemptedGeneralResponse<VariableSave>.SuccessfulWithoutAttempt;
        }

        return ApplyExposure(elementSave, instanceSave, rootVariableName, exposedName);
    }

    /// <summary>
    /// Performs the actual exposure once the final exposed name is known. Shared by the prompt-driven
    /// <see cref="HandleExposeVariableClick"/> and the name-supplied <see cref="ExposeVariable"/>.
    /// </summary>
    private OptionallyAttemptedGeneralResponse<VariableSave> ApplyExposure(ElementSave elementSave, InstanceSave instanceSave,
        string rootVariableName, string exposedName)
    {
        // if there is an inactive variable, we should get rid of it:
        var existingVariable = GetVariableFromThisOrBase(elementSave, exposedName);

        // there's a variable but we shouldn't consider it
        // unless it's "Active" - inactive variables may be
        // leftovers from a type change in a project saved by an earlier Gum

        using var undoLock = _undoManager.RequestLock();
        if (existingVariable != null)
        {
            var isActive = _variableSaveLogic.GetIfVariableIsActive(existingVariable, elementSave, null);
            if (isActive == false)
            {
                // gotta remove the variable:
                if (elementSave.GetDefaultStateOrThrow().Variables.Contains(existingVariable))
                {
                    // We may need to worry about inheritance...eventually
                    elementSave.GetDefaultStateOrThrow().Variables.Remove(existingVariable);
                }
            }
        }

        VariableSave variableSave = _exposeVariableLogic.Expose(elementSave, instanceSave, rootVariableName, exposedName);

        _pluginManager.VariableAdd(elementSave, exposedName);

        _fileCommands.TryAutoSaveCurrentElement();
        _guiCommands.RefreshVariables(force: true);

        return new OptionallyAttemptedGeneralResponse<VariableSave>
        {
            DidAttempt = true,
            Succeeded = true,
            Data = variableSave,
        };
    }

    /// <summary>
    /// Returns the variable from the element's currently-selected state if <paramref name="element"/>
    /// is the currently selected element and a state is selected, otherwise from its default state.
    /// Headless replacement for the tool-only <c>ElementSaveExtensionMethodsGumTool.GetVariableFromThisOrBase</c>,
    /// which resolves <see cref="ISelectedState"/> via <c>Locator</c> instead of taking it as a dependency.
    /// </summary>
    private VariableSave? GetVariableFromThisOrBase(ElementSave element, string variable)
    {
        var stateToPullFrom = (element == _selectedState.SelectedElement && _selectedState.SelectedStateSave != null)
            ? _selectedState.SelectedStateSave
            : element.GetDefaultStateOrThrow();

        return stateToPullFrom.GetVariableRecursive(variable);
    }

    private GeneralResponse GetIfCanExpose(InstanceSave instanceSave, ElementSave? selectedElement, VariableSave? variableSave, string rootVariableName)
    {
        if (instanceSave == null)
        {
            return GeneralResponse.UnsuccessfulWith("Cannot expose variables on components or screens, only on instances");
        }

        // A behavior's instances have no element to expose the variable on.
        if (instanceSave.ParentContainer is not { } parentContainer || selectedElement == null)
        {
            return GeneralResponse.UnsuccessfulWith("Variables can only be exposed on instances in a component or screen");
        }

        if (variableSave == null)
        {
            // This variable hasn't been assigned yet.  Let's make a new variable with a null value
            if (_exposeVariableLogic.GetUnauthoredVariableType(instanceSave, rootVariableName, parentContainer) == null)
            {
                return GeneralResponse.UnsuccessfulWith("This variable cannot be exposed.");
            }
        }


        // if the variable is used on a left-side, it should not be exposable:
        // Update Jan 29, 2025
        // Actually yes, expose it
        // but make it read-only.
        // https://github.com/vchelaru/Gum/issues/521
        //var selectedElement = _selectedState.SelectedElement;

        //var fullVariableName = instanceSave.Name + "." + rootVariableName;

        //var renames = _renameLogic.GetChangesForRenamedVariable(selectedElement, fullVariableName, rootVariableName);

        //var variableReferences = renames.VariableReferenceChanges
        //    .Where(item => item.Container == selectedElement && item.ChangedSide == SideOfEquals.Left)
        //    .ToArray();

        //if (variableReferences.Length > 0)
        //{
        //    var firstRename = variableReferences[0];
        //    string message = $"Cannot expose variable {fullVariableName} because it is assigned in a variable reference:\n\n" +
        //        $"{firstRename.VariableReferenceList.ValueAsIList[firstRename.LineIndex]}";

        //    return GeneralResponse.UnsuccessfulWith(message);
        //}

        return GeneralResponse.SuccessfulResponse;
    }

    public void HandleUnexposeVariableClick(VariableSave variableSave, ElementSave elementSave)
    {
        // The un-expose menu item only shows for an exposed variable.
        if (variableSave.ExposedAsName is not { } oldExposedName)
        {
            return;
        }

        if (_exposeVariableLogic.GetWhyCannotUnexpose(elementSave, variableSave, out List<VariableChange> valuesToClear) is { } whyNot)
        {
            _dialogService.ShowMessage(whyNot);
            return;
        }

        bool shouldClearValues = false;
        if (valuesToClear.Count > 0)
        {
            if (AskWhetherToClearValues(oldExposedName, valuesToClear) is not { } shouldClear)
            {
                return;
            }
            shouldClearValues = shouldClear;
        }

        using var undoLock = _undoManager.RequestLock();

        _exposeVariableLogic.Unexpose(elementSave, variableSave);

        if (shouldClearValues)
        {
            _instanceOverrideRemover.RemoveAndRecordForUndo(valuesToClear);
        }

        _pluginManager.VariableDelete(elementSave, oldExposedName);
        _fileCommands.TryAutoSaveCurrentElement();
        _guiCommands.RefreshVariables(force: true);
    }

    /// <summary>
    /// Asks whether to clear the values instances and inheriting elements set for the variable being
    /// un-exposed, and its exposures on other elements. Returns null when the user cancels.
    /// </summary>
    private bool? AskWhetherToClearValues(string exposedName, List<VariableChange> valuesToClear)
    {
        var valueLines = valuesToClear
            .Select(change =>
            {
                string containerName = (change.Container as ElementSave)?.Name ?? change.Container.ToString() ?? string.Empty;
                if (change.IsInheritingElementValue)
                {
                    return $"\u2022 {containerName} (derived)";
                }
                string line = $"\u2022 {change.Variable.SourceObject} in {containerName}";
                return string.IsNullOrEmpty(change.Variable.ExposedAsName)
                    ? line
                    : $"{line}, exposed as \"{change.Variable.ExposedAsName}\"";
            })
            .Distinct();

        string use = valuesToClear.Any(change => !change.IsRemovableValue) ? "set or exposed again" : "set";
        string message = $"{exposedName} is {use} on:\n\n{string.Join("\n", valueLines)}\n\n" +
            "Kept values stay in the files and return if the variable is exposed again.";

        // String keys: ShowChoices returns default(T) on cancel, which for a value type is a valid key.
        var options = new Dictionary<string, string>
        {
            ["clear"] = "Un-expose and clear values",
            ["keep"] = "Un-expose, keep values",
        };

        return _dialogService.ShowChoices(message, options, title: "Un-expose Variable", canCancel: true) switch
        {
            "clear" => true,
            "keep" => false,
            _ => null,
        };
    }
}
