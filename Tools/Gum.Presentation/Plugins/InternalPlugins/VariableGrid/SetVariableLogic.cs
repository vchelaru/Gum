using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Diagnostics;
using Gum.Managers;
using Gum.Plugins;
using Gum.ToolStates;
using Gum.Wireframe;
using Gum.Wireframe.Editors;
using System;
using System.Collections.Generic;
using System.Linq;
using Gum.Converters;
using Gum.RenderingLibrary;
using ToolsUtilities;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Gum.Logic;
using GumRuntime;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.Commands;
using Gum.Graphics;
using Gum.Services.Dialogs;
using Gum.ToolCommands;
using Gum.Undo;
using Gum.Services.Fonts;

namespace Gum.PropertyGridHelpers;

public enum VariableRefreshType
{
    FullGridRefresh,
    FullGridValueRefresh,
    ThisVariableRefresh
}

public class SetVariableLogic : ISetVariableLogic
{
    /// <summary>
    /// Variables with a FullGridRefresh cause the entire variable tab to be rebuilt
    /// sine changing them may add or remove other variables. Variables with a FullGridValueRefresh
    /// have a slight performane cost when set.
    /// </summary>
    Dictionary<string, VariableRefreshType> VariablesRequiringRefresh = new ()
    {
        {"Parent",                                                 VariableRefreshType.FullGridRefresh   },
        {"Name",                                                   VariableRefreshType.FullGridRefresh   },
        {"UseCustomFont",                                          VariableRefreshType.FullGridRefresh   },
        {"Font",                                                   VariableRefreshType.FullGridRefresh   },
        {"TextureAddress",                                         VariableRefreshType.FullGridRefresh   },
        {"BaseType",                                               VariableRefreshType.FullGridRefresh   },
        {"IsRenderTarget",                                         VariableRefreshType.FullGridRefresh   },
        // Clips Children shows or hides the Clip Mode row (ExclusionsLogic).
        {"ClipsChildren",                                          VariableRefreshType.FullGridRefresh   },
        // The shader's parameters are listed as rows, so choosing a different shader changes the rows.
        {"SourceShaderFile",                                       VariableRefreshType.FullGridRefresh   },
        // Current Chain Name offers the chains of the file in Source File, so its row turns into a
        // drop-down, or back into a text box, when Source File changes.
        {"SourceFile",                                             VariableRefreshType.FullGridValueRefresh },
        {"TextOverflowVerticalMode",                               VariableRefreshType.FullGridRefresh   },
        // These four gate which gradient / dropshadow / stroke channels are visible on
        // shape elements (Circle/Rectangle/ColoredCircle/RoundedRectangle/Arc/Line/etc.).
        // Toggling them changes the set of visible variables, so the grid needs a full
        // rebuild. The exclusion rules themselves live in ExclusionsPlugin.
        {"UseGradient",                                            VariableRefreshType.FullGridRefresh   },
        {"GradientType",                                           VariableRefreshType.FullGridRefresh   },
        {"HasDropshadow",                                          VariableRefreshType.FullGridRefresh   },
        {"IsFilled",                                               VariableRefreshType.FullGridRefresh   },
        // StrokeWidth = 0 hides the dash/gap and stroke-color channels. The refresh fires only
        // on a Full commit (drag release / Enter / focus loss), not per intermediate drag tick.
        {"StrokeWidth",                                            VariableRefreshType.FullGridRefresh   },
        // Refreshing on locked causes the grid to refresh. This is a way to update it when selecting Locked from right-click
        {"Locked",                                                  VariableRefreshType.FullGridRefresh   },
        // These are handled in the SubtextLogic
        //{"XUnits",                                                 VariableRefreshType.FullGridRefresh   },
        //{ "YUnits",                                                 VariableRefreshType.FullGridRefresh }

    };



    private readonly IVariableReferenceLogic _variableReferenceLogic;
    private readonly ParentRule _parentRule;
    private readonly IProjectRestrictions _projectRestrictions;
    private readonly IBaseTypeChangeLogic _baseTypeChange;
    private readonly IFontManager _fontManager;
    private readonly IFileCommands _fileCommands;
    private readonly ISelectedState _selectedState;
    private readonly INameVerifier _nameVerifier;
    private readonly IRenameLogic _renameLogic;
    private readonly IUndoManager _undoManager;
    private readonly IWireframeCommands _wireframeCommands;
    private readonly IGuiCommands _guiCommands;
    private readonly IVariableInCategoryPropagationLogic _variableInCategoryPropagationLogic;
    private readonly IDialogService _dialogService;
    private readonly IPluginManager _pluginManager;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly IProjectState _projectState;
    private readonly IProjectManager _projectManager;
    private readonly IOutputManager _outputManager;

    // When non-null, AskIfShouldCopy returns this value without showing a dialog.
    // Used by OnWireframeDrop to consolidate the per-file copy prompt into one dialog.
    private bool? _batchFileCopyDecision;

    // The answers given so far in an edit of several instances, by file; null outside one.
    private Dictionary<string, bool?>? _fileCopyAnswers;

    public SetVariableLogic(ISelectedState selectedState,
        INameVerifier nameVerifier,
        IRenameLogic renameLogic,
        IUndoManager undoManager,
        IWireframeCommands wireframeCommands,
        IVariableReferenceLogic variableReferenceLogic,
        IGuiCommands guiCommands,
        IFontManager fontManager,
        IFileCommands fileCommands,
        IBaseTypeChangeLogic baseTypeChange,
        IVariableInCategoryPropagationLogic variableInCategoryPropagationLogic,
        IDialogService dialogService,
        IPluginManager pluginManager,
        IWireframeObjectManager wireframeObjectManager,
        IProjectState projectState,
        IProjectManager projectManager,
        IOutputManager outputManager,
        IProjectRestrictions projectRestrictions)
    {
        _projectRestrictions = projectRestrictions;
        _selectedState = selectedState;
        _nameVerifier = nameVerifier;
        _renameLogic = renameLogic;
        _undoManager = undoManager;
        _wireframeCommands = wireframeCommands;
        _variableReferenceLogic = variableReferenceLogic;
        _parentRule = new ParentRule();
        _guiCommands = guiCommands;
        _fontManager = fontManager;
        _fileCommands = fileCommands;
        _baseTypeChange = baseTypeChange;
        _variableInCategoryPropagationLogic = variableInCategoryPropagationLogic;
        _dialogService = dialogService;
        _pluginManager = pluginManager;
        _wireframeObjectManager = wireframeObjectManager;
        _projectState = projectState;
        _projectManager = projectManager;
        _outputManager = outputManager;
    }

    public bool AttemptToPersistPositionsOnUnitChanges { get; set; } = true;

    /// <inheritdoc/>
    public bool IsMakingDefault { get; set; }



    // added instance property so we can change values even if a tree view is selected
    public GeneralResponse PropertyValueChanged(string unqualifiedMemberName, object? oldValue,
        InstanceSave? instance, StateSave? stateContainingVariable, bool refresh = true, bool recordUndo = true,
        bool trySave = true, bool isFullCommit = true)
    {
        IInstanceContainer? instanceContainer = null;

        if (stateContainingVariable != null)
        {
            instanceContainer = stateContainingVariable.ParentContainer;


            if (instance != null)
            {
                _selectedState.SelectedVariableSave = stateContainingVariable.GetVariableSave(instance.Name + "." + unqualifiedMemberName);
            }
            else
            {
                _selectedState.SelectedVariableSave = stateContainingVariable.GetVariableSave(unqualifiedMemberName);
            }
        }

        if (instance != null && instanceContainer == null)
        {
            // This can happen if the user hasn't selected a state
            //  (if the user opens the app and drag+drops immediately before selecting anything)
            // --or--
            // the user hasn't selected a behavior.
            // case we should look to the instance and get its container:
            instanceContainer =
                (IInstanceContainer?)ObjectFinder.Self.GetElementContainerOf(instance) ??
                ObjectFinder.Self.GetBehaviorContainerOf(instance);
        }
        if(stateContainingVariable == null && instanceContainer is ElementSave containerElement)
        {
            stateContainingVariable = containerElement.DefaultState;
        }

        var response = ReactToPropertyValueChanged(unqualifiedMemberName, oldValue, instanceContainer, instance, stateContainingVariable, refresh, recordUndo: recordUndo, trySave: trySave, isFullCommit: isFullCommit);
        return response;
    }

    /// <inheritdoc/>
    public void ReactToChangedVariables(ElementSave element, StateSave state, StateSave before, bool refresh)
    {
        using IDisposable referenceBatch = _variableReferenceLogic.BeginReferenceBatch();
        // An inherited line removes its stored result when that equals the inherited value.
        List<VariableSave> removed = before.Variables.Where(variable => state.GetVariableSave(variable.Name) == null).ToList();
        foreach (VariableSave variable in state.Variables.Concat(removed).ToList())
        {
            // The stored values: GetValue gives null for one that is stored but not set.
            object? oldValue = before.GetVariableSave(variable.Name)?.Value;
            if (StateValueComparer.DoValuesDiffer(oldValue, state.GetVariableSave(variable.Name)?.Value))
            {
                PropertyValueChanged(variable.GetRootName(), oldValue, element.GetInstance(variable.SourceObject), state, refresh,
                    recordUndo: false, trySave: true);
            }
        }
    }

    /// <summary>
    /// Reacts to a variable having been set.
    /// </summary>
    /// <param name="unqualifiedMember">The variable name without the prefix instance name.</param>
    /// <param name="oldValue"></param>
    /// <param name="parentElement"></param>
    /// <param name="instance"></param>
    /// <param name="currentState">The state where the variable was set - the current state save</param>
    /// <param name="refresh"></param>
    public GeneralResponse ReactToPropertyValueChanged(string unqualifiedMember, object? oldValue, IInstanceContainer? instanceContainer,
        InstanceSave? instance, StateSave? currentState, bool refresh, bool recordUndo = true, bool trySave = true, bool isFullCommit = true)
    {
        // A preview (SelectedState.CustomCurrentStateSave) is thrown away when it ends, so a write into it must
        // not be saved, recorded for undo or spread into a category as if it were a real state.
        if (currentState != null && currentState == _selectedState.CustomCurrentStateSave)
        {
            return GeneralResponse.UnsuccessfulWith("An animation preview is showing; its state is not edited.");
        }

        GeneralResponse response = GeneralResponse.SuccessfulResponse;
        using ToolLog.Scope commitLog = ToolLog.Begin("ReactToPropertyValueChanged", detail: unqualifiedMember);
        ObjectFinder.Self.EnableCache();
        // Dragging a numeric font-affecting variable (e.g. DropshadowOffsetX) fires this method on
        // every intermediate tick. Suppress the (otherwise unconditional) font/KernSmith regeneration
        // that the resulting wireframe property push would trigger, so a drag doesn't flood the font
        // cache; the final commit clears this and re-pushes the value, generating exactly once. See
        // GraphicalUiElement.SuppressFontRegeneration.
        GraphicalUiElement.SuppressFontRegeneration = !isFullCommit;
        // A typed row reading the alias of an unlisted token file adds that file to the .gumx before the row applies,
        // in the same undo step as the row (#8975), so the lock is held from here.
        UndoLock? tokenFileLock = null;
        try
        {
            // This code calls plugin methods and may generate code. We want to generate code
            // after the variable references are assigned. Moving this line of code down:
            //ReactToChangedMember(unqualifiedMember, oldValue, parentElement, instance, stateSave);
            // Update - ReactToChangedMember expands variable reference names like "Color" and it fills
            // in implied assignments such as "Reference.X" to "X = Reference.X"
            // It must be called first before applying references
            // Update December 23 2024
            // So does that mean that we want to call this code before we update variable references, but
            // we can still raise the plugin event after? If so, I'm going to move the plugin manager call
            // out of ReactToChangedMember and call it here.
            using (ToolLog.Begin("ReactToChangedMember", detail: unqualifiedMember))
            {
                response = ReactToChangedMember(unqualifiedMember, oldValue, instanceContainer, instance, currentState);
            }
            if (unqualifiedMember == "VariableReferences" && recordUndo && isFullCommit && currentState != null
                && _projectState.GumProjectSave is { } project)
            {
                List<string> rows = currentState.GetVariableListSave(instance == null ? unqualifiedMember : instance.Name + "." + unqualifiedMember)
                    ?.ValueAsIList?.OfType<string>().ToList() ?? new List<string>();
                List<string> oldRows = (oldValue as IEnumerable<object>)?.OfType<string>().ToList() ?? new List<string>();
                List<string> typedRows = rows.Except(oldRows).ToList();
                if (typedRows.Count > 0)
                {
                    tokenFileLock = _undoManager.RequestLock();
                    DesignTokenFileAdder.AddFilesReadBy(project, typedRows, _fileCommands, _undoManager);
                }
            }

            var parentElement = instanceContainer as ElementSave;
            BehaviorSave? behavior = instanceContainer as BehaviorSave;

            if(response.Succeeded)
            {
                // The undo is recorded when this lock is released, after the plugins have reacted:
                // a plugin's edit to the element (the inheritance plugin replacing the inherited
                // instances after a BaseType change) belongs to the same undo step. While it is
                // held, a refresh that reselects cannot move the undo baseline past the change.
                UndoLock? undoLock = null;
                try
                {
                    if (behavior != null)
                    {
                        if (recordUndo)
                        {
                            undoLock = _undoManager.RequestLock();
                        }
                        if (refresh && isFullCommit)
                        {
                            RefreshInResponseToVariableChange(unqualifiedMember, behavior, instance);
                        }
                    }
                    else if (parentElement != null && currentState != null)
                    {
                        string qualifiedName = unqualifiedMember;
                        if (instance != null)
                        {
                            qualifiedName = $"{instance.Name}.{unqualifiedMember}";
                        }

                        // Before the reaction, which can change the elements that inherit from this one.
                        if (recordUndo)
                        {
                            undoLock = _undoManager.RequestLock();
                        }

                        using (ToolLog.Begin("DoVariableReferenceReaction", detail: qualifiedName))
                        {
                            _variableReferenceLogic.DoVariableReferenceReaction(parentElement, instance, unqualifiedMember, currentState, qualifiedName, trySave,
                                isFullCommit, oldValue);
                        }

                        using (ToolLog.Begin("PropagateVariablesInCategory", detail: qualifiedName))
                        {
                            PropagateInCategory(qualifiedName, parentElement, currentState);
                        }

                        // Structural grid changes (rebuilding the tree view / category list, which adds
                        // or removes rows) must wait for a committed value: doing them on an intermediate
                        // scrub tick (e.g. dragging the StrokeWidth label) destroys the control being
                        // dragged, breaking mouse capture. The full commit on release performs the rebuild.
                        if (refresh && isFullCommit)
                        {
                            using (ToolLog.Begin("RefreshInResponseToVariableChange", detail: unqualifiedMember))
                            {
                                RefreshInResponseToVariableChange(unqualifiedMember, parentElement, instance);
                            }
                        }
                    }

                    // see comment by ReactToChangedMember about why we make this call here
                    // Also this should happen after we update the wireframe so that plugins like
                    // the texture window which depend on the wireframe will have the correct values
                    using (ToolLog.Begin("VariableSet", detail: unqualifiedMember))
                    {
                        _pluginManager.VariableSet(parentElement, instance, unqualifiedMember, oldValue, isFullCommit);
                    }
                }
                finally
                {
                    undoLock?.Dispose();
                }
            }

            // This used to only check if values have changed. However, this can cause problems
            // because an intermediary value may change the value, then it gets a full commit. On
            // the full commit it doesn't save, so we need to save if this is true.
            // Update July 22, 2025
            // Plugins may make modifications
            // to the element, so save *after*
            // calling _pluginManager.VariableSet
            // A canceled or rejected edit changed nothing, and the caller may still have to put its value back.
            if (trySave && response.Succeeded)
            {
                using (ToolLog.Begin("TryAutoSaveElement"))
                {
                    _fileCommands.TryAutoSaveElement(parentElement);
                }
                // A rename already saved the behavior, and a refused one changed nothing.
                if (behavior != null && unqualifiedMember != "Name")
                {
                    _fileCommands.TryAutoSaveBehavior(behavior);
                }
            }
        }
        finally
        {
            tokenFileLock?.Dispose();
            GraphicalUiElement.SuppressFontRegeneration = false;
            ObjectFinder.Self.DisableCache();
        }

        return response;
    }


    /// <summary>
    /// Adds a variable just written into <paramref name="state"/> to the other states of the selected category. A write
    /// to the default state (a new instance's Parent while a category state is selected) does not spread.
    /// </summary>
    private void PropagateInCategory(string qualifiedName, ElementSave element, StateSave state)
    {
        StateSaveCategory? selectedCategory = _selectedState.SelectedStateCategorySave;
        _variableInCategoryPropagationLogic.PropagateVariablesInCategory(qualifiedName, element,
            selectedCategory?.States.Contains(state) == true ? selectedCategory : null);
    }

    /// <inheritdoc/>
    public void RefreshInResponseToVariableChange(string unqualifiedMember, IInstanceContainer container, InstanceSave? instance)
    {
        string underlyingName = new VariableBehindName(unqualifiedMember, instance).RootName;
        var needsToRefreshEntireElement = VariablesRequiringRefresh.ContainsKey(underlyingName);

        if (needsToRefreshEntireElement)
        {
            var refreshType = VariablesRequiringRefresh[underlyingName];
            if(refreshType == VariableRefreshType.FullGridRefresh)
            {
                _guiCommands.RefreshElementTreeView(container);
            }

            if(refreshType == VariableRefreshType.FullGridValueRefresh || refreshType == VariableRefreshType.ThisVariableRefresh)
            {
                _guiCommands.RefreshVariableValues();
            }
            else
            {
                _guiCommands.RefreshVariables(force: true);
            }
        }
        else if (IsStateVariable(unqualifiedMember, container as ElementSave, instance))
        {
            // Assigning a categorized state can re-route which sibling variables are
            // reference-driven, change their IsDefault status, and update their subtext.
            // Those are computed at category-build time, so a value-only refresh isn't enough.
            _guiCommands.RefreshVariables(force: true);
        }
    }

    internal static bool IsStateVariable(string unqualifiedMember, ElementSave? parentElement, InstanceSave? instance)
    {
        if (parentElement == null)
        {
            return false;
        }

        var synthetic = new VariableSave
        {
            Name = instance != null ? $"{instance.Name}.{unqualifiedMember}" : unqualifiedMember
        };
        return synthetic.IsState(parentElement);
    }

    private GeneralResponse ReactToChangedMember(string rootVariableName, object? oldValue, IInstanceContainer? instanceContainer, InstanceSave? instance, StateSave? stateSave)
    {
        var response = ReactIfChangedMemberIsName(instanceContainer, instance, rootVariableName, oldValue);

        // Handled in a plugin
        //ReactIfChangedMemberIsBaseType(parentElement, changedMember, oldValue);

        // todo - should this use current state?
        var changedMemberWithPrefix = rootVariableName;
        if (instance != null)
        {
            changedMemberWithPrefix = instance.Name + "." + rootVariableName;
        }

        // The variable being set, not the selected one: an exposed variable set on the element
        // itself reaches here without updating the selection.
        VariableSave? changedVariable = stateSave?.GetVariableSave(changedMemberWithPrefix);

        var parentElement = instanceContainer as ElementSave;
        if (parentElement != null)
        {
            // What kind of variable it is comes from the one behind an exposed name.
            VariableBehindName behind = new VariableBehindName(rootVariableName, instance);
            string underlyingName = behind.RootName;

            var fontFileResponse = ReactIfChangedMemberIsFontFile(parentElement, instance, stateSave, rootVariableName, underlyingName, oldValue);
            if (!fontFileResponse.Succeeded)
            {
                response = fontFileResponse;
                return response;
            }

            ReactIfChangedMemberIsFont(stateSave, underlyingName);

            ReactIfChangedMemberIsUnitType(parentElement, instance, stateSave, rootVariableName, behind, oldValue);

            var sourceFileResponse = ReactIfChangedMemberIsSourceFile(parentElement, instance, stateSave, rootVariableName, behind, oldValue);
            if (!sourceFileResponse.Succeeded)
            {
                response = sourceFileResponse;
            }

            ReactIfChangedMemberIsTextureAddress(parentElement, instance, stateSave, rootVariableName, behind, oldValue);

            ReactIfNoneWasPicked(stateSave, instance, changedVariable, rootVariableName, underlyingName);

            ReactIfChangedMemberIsParent(parentElement, instance, stateSave, changedVariable, rootVariableName, behind, oldValue, response);

            if (stateSave != null)
            {
                _variableReferenceLogic.ReactIfChangedMemberIsVariableReference(instance, stateSave, rootVariableName, oldValue);
            }
        }
        ReactIfChangedBaseType(instanceContainer, instance, stateSave, rootVariableName, oldValue);

        return response;
    }

    private void ReactIfChangedBaseType(IInstanceContainer? instanceContainer, InstanceSave? instance, StateSave? stateSave, string rootVariableName, object? oldValue)
    {

        if (rootVariableName == "BaseType")
        {
            // The base picker is an editable box, so a typed name can name a type the project does not support.
            string? newBaseType = instance != null ? instance.BaseType : (instanceContainer as ElementSave)?.BaseType;
            if (!string.IsNullOrEmpty(newBaseType) &&
                ObjectFinder.Self.GetElementSave(newBaseType) is { } newBaseElement &&
                _projectRestrictions.IsInstanceTypeBlocked(newBaseElement))
            {
                _dialogService.ShowMessage($"The project does not support {newBaseType} objects.");
                string? previousBaseType = (string?)oldValue;
                if (instance != null)
                {
                    instance.BaseType = previousBaseType ?? string.Empty;
                }
                else if (instanceContainer is ElementSave blockedElement)
                {
                    blockedElement.BaseType = string.IsNullOrEmpty(previousBaseType) ? null : previousBaseType;
                }
                _guiCommands.RefreshVariables(force: true);
                return;
            }

            // The shared rules refuse a type the project lacks or an empty one; the editable box accepts both so a
            // broken project stays visible, so they run only for a type that exists.
            bool typeExists = !string.IsNullOrEmpty(newBaseType) && ObjectFinder.Self.GetElementSave(newBaseType) != null;

            if (instance != null)
            {
                var parentElement = instanceContainer as ElementSave;

                if (typeExists && parentElement != null
                    && _baseTypeChange.GetWhyCannotSetInstanceBaseType(parentElement, instance, newBaseType!) is { } whyNotInstance)
                {
                    _dialogService.ShowMessage(whyNotInstance);
                    instance.BaseType = (string?)oldValue ?? string.Empty;
                    _guiCommands.PrintOutput($"BaseType assignment on \"{instance.Name}\" is not allowed - reverting to previous value");
                    _guiCommands.RefreshVariables(force: true);
                }
            }
            else if (typeExists && instanceContainer is ElementSave element
                && _baseTypeChange.GetWhyCannotSetElementBaseType(element, newBaseType!) is { } whyNot)
            {
                // The base picker leaves out elements deriving from this one, but its box accepts typed names.
                _dialogService.ShowMessage(whyNot);
                element.BaseType = string.IsNullOrEmpty((string?)oldValue) ? null : (string?)oldValue;
                _guiCommands.PrintOutput($"BaseType assignment on \"{element.Name}\" is not allowed - reverting to previous value");
                _guiCommands.RefreshVariables(force: true);
            }
        }
    }

    /// <summary>
    /// Picking "&lt;NONE&gt;" clears the variable instead of storing that text. Clearing a Parent brings back the one the
    /// component, a base or the default state gives, so over one of those it stores an empty Parent, which has none.
    /// </summary>
    private void ReactIfNoneWasPicked(StateSave? stateSave, InstanceSave? instance, VariableSave? variable, string changedMember, string underlyingName)
    {
        if (underlyingName is "Parent" or "DefaultChildContainer" or "RenderTargetTextureSource" &&
            variable?.Value as string == "<NONE>")
        {
            bool storesEmpty = underlyingName == "Parent" &&
                (_parentRule.FindExposed(changedMember, instance) != null ||
                 stateSave?.GetValueRecursive(variable.Name, ignoreOwnValue: true) is string { Length: > 0 });
            variable.Value = storesEmpty ? "" : null;
        }
    }

    private GeneralResponse ReactIfChangedMemberIsName(IInstanceContainer? instanceContainer, InstanceSave? instance, string changedMember, object? oldValue)
    {
        var toReturn = OptionallyAttemptedGeneralResponse.SuccessfulWithoutAttempt;

        // Name edits always come from a selected element or behavior, so there is a container.
        if (changedMember == "Name" && instanceContainer != null)
        {
            var innerResponse = _renameLogic.HandleRename(instanceContainer, instance, (string)oldValue!, NameChangeAction.Rename);
            toReturn.SetFrom(innerResponse);

            // The rename itself announces an element's instance.
            if (innerResponse.Succeeded && instanceContainer is BehaviorSave behavior && instance is BehaviorInstanceSave behaviorInstance)
            {
                _pluginManager.InstanceRename(null, instance, (string)oldValue!);
                _pluginManager.BehaviorInstanceRename(behavior, behaviorInstance);
            }
        }
        return toReturn;
    }

    /// <summary>
    /// When a font property changes in the property grid, trigger propagation to generate
    /// missing font files for all elements that reference the changed element. This ensures
    /// font files exist on disk even if those elements are never viewed before the tool closes.
    ///
    /// The actual font creation for the directly-changed element is handled by the shared
    /// CustomSetPropertyOnRenderable.UpdateToFontValues path via IRuntimeFontService.
    /// </summary>
    private void ReactIfChangedMemberIsFont(StateSave? stateSave, string changedMember)
    {
        if (changedMember == "Font" || changedMember == "FontSize" || changedMember == "OutlineThickness" ||
            changedMember == "UseFontSmoothing" || changedMember == "IsItalic" || changedMember == "IsBold")
        {
            if (stateSave != null && _projectState.GumProjectSave is { } project)
            {
                _fontManager.GenerateMissingFontsForReferencingElements(
                    project, stateSave);
            }
        }
    }

    private GeneralResponse ReactIfChangedMemberIsFontFile(ElementSave parentElement, InstanceSave? instance, StateSave? stateSave, string changedMember, string underlyingName, object? oldValue)
    {
        ////////////Early Out /////////////////////////////
        if (underlyingName != "Font")
        {
            return GeneralResponse.SuccessfulResponse;
        }

        VariableSave? variable = stateSave?.GetVariableSave(GetQualifiedName(changedMember, instance));

        if (variable == null || string.IsNullOrWhiteSpace(variable.Value as string))
        {
            return GeneralResponse.SuccessfulResponse;
        }

        string? value = variable.Value as string;

        // Only handle .ttf file paths, not system font names like "Arial"
        if (!BmfcSave.IsFontFilePath(value))
        {
            return GeneralResponse.SuccessfulResponse;
        }
        ////////////End Early Out/////////////////////////

        if (!string.IsNullOrEmpty(value))
        {
            GeneralResponse copyResponse = OfferToCopyIntoProject(variable, value, oldValue, parentElement, instance, stateSave!);
            if (!copyResponse.Succeeded)
            {
                return copyResponse;
            }

            // Font is not an IsFile variable, so StateSave.SetValue does not store it the way a project
            // spells file references; a picked absolute path or a typed backslash path is fixed here.
            if (variable.Value is string pickedPath)
            {
                variable.Value = FileManager.ToStoredFilePath(pickedPath, _projectState.ProjectDirectory);
            }
        }

        return GeneralResponse.SuccessfulResponse;
    }

    private void ReactIfChangedMemberIsUnitType(ElementSave parentElement, InstanceSave? instance, StateSave? stateSave, string changedMember,
        VariableBehindName behind, object? oldValueAsObject)
    {
        bool wasAnythingSet = false;
        string? variableToSet = null;
        float valueToSet = 0;

        var wereUnitValuesChanged =
            behind.RootName is "XUnits" or "YUnits" or "WidthUnits" or "HeightUnits";

        var shouldAttemptValueChange = wereUnitValuesChanged && _projectState.GumProjectSave?.ConvertVariablesOnUnitTypeChange == true;

        if (shouldAttemptValueChange && stateSave != null)
        {
            // XUnits -> X, YUnits -> Y, WidthUnits -> Width, HeightUnits -> Height
            string unitVariable = behind.RootName.Substring(0, behind.RootName.Length - "Units".Length);
            // Null when the component exposes the units but not the value, which leaves nowhere to store it.
            variableToSet = behind.GetStorableName(unitVariable);
            bool isStored = variableToSet != null && stateSave.TryGetValue<float>(GetQualifiedName(variableToSet, instance), out _);

            // Make Default on an exposed unit rewrites a stored value, and adds none.
            if (variableToSet == null || (behind.IsExposed && IsMakingDefault && !isStored))
            {
                return;
            }

            GeneralUnitType oldValue;

            if (UnitConverter.TryConvertToGeneralUnit(oldValueAsObject, out oldValue))
            {
                using IDisposable unsnapped = _wireframeObjectManager.LayoutWithoutSnapping();
                using OffCanvasElements? offCanvas = BuildIfNotOnCanvas(parentElement, instance, stateSave, changedMember, oldValueAsObject);
                GraphicalUiElement? visual = behind.GetVisual(
                    (instance == null ? null : offCanvas?.GetRepresentation(instance)) ?? GetCanvasRepresentation(parentElement, instance));
                IRenderableIpso? currentIpso = visual;
                if (behind.IsExposed && currentIpso == null)
                {
                    // The parent to measure against is inside the component, so there is no size to fall back to.
                    return;
                }

                // ObjectFinder holds the same project as _projectState, checked non-null above.
                GumProjectSave project = ObjectFinder.Self.GumProjectSave!;
                float parentWidth = project.DefaultCanvasWidth;
                float parentHeight = project.DefaultCanvasHeight;

                float fileWidth = 0;
                float fileHeight = 0;

                float thisWidth = 0;
                float thisHeight = 0;

                if (currentIpso != null)
                {
                    currentIpso.GetFileWidthAndHeightOrDefault(out fileWidth, out fileHeight);
                    if (currentIpso.Parent != null)
                    {
                        parentWidth = currentIpso.Parent.Width;
                        parentHeight = currentIpso.Parent.Height;
                    }
                    thisWidth = currentIpso.Width;
                    thisHeight = currentIpso.Height;
                }


                float outX = 0;
                float outY = 0;

                object? unitTypeAsObject = stateSave.GetValueRecursive(GetQualifiedName(changedMember, instance));
                GeneralUnitType unitType = UnitConverter.ConvertToGeneralUnit(unitTypeAsObject);


                XOrY xOrY = behind.RootName is "XUnits" or "WidthUnits" ? XOrY.X : XOrY.Y;

                // The value the edited state shows: its own, else what it inherits. For an exposed name that is what the
                // visual has, because a state picked through another exposed variable can set it too.
                object? shownValue = behind.IsExposed && !isStored
                    ? GetRawValue(visual!, unitVariable)
                    : stateSave.GetValueRecursive(GetQualifiedName(variableToSet, instance));
                if (AttemptToPersistPositionsOnUnitChanges &&
                    CanConvertSize(oldValueAsObject, unitTypeAsObject, isStored) &&
                    shownValue is float valueOnObject)
                {

                    var defaultUnitType = GeneralUnitType.PixelsFromSmall;

                    if (xOrY == XOrY.X)
                    {
                        UnitConverter.Self.ConvertToPixelCoordinates(
                            valueOnObject, 0, oldValue, defaultUnitType, parentWidth, parentHeight, fileWidth, fileHeight, out outX, out outY);

                        UnitConverter.Self.ConvertToUnitTypeCoordinates(
                            outX, outY, unitType, defaultUnitType, thisWidth, thisHeight, parentWidth, parentHeight, fileWidth, fileHeight, out valueToSet, out outY);
                    }
                    else
                    {
                        UnitConverter.Self.ConvertToPixelCoordinates(
                            0, valueOnObject, defaultUnitType, oldValue, parentWidth, parentHeight, fileWidth, fileHeight, out outX, out outY);

                        UnitConverter.Self.ConvertToUnitTypeCoordinates(
                            outX, outY, defaultUnitType, unitType, thisWidth, thisHeight, parentWidth, parentHeight, fileWidth, fileHeight, out outX, out valueToSet);
                    }
                    wasAnythingSet = true;
                }
            }
        }

        // wasAnythingSet is only true once variableToSet and stateSave are both assigned.
        if (wasAnythingSet && variableToSet != null && stateSave != null &&
            AttemptToPersistPositionsOnUnitChanges && !float.IsPositiveInfinity(valueToSet))
        {
            SetAndPropagate(parentElement, instance, stateSave, variableToSet, valueToSet, "float");

            // Force update everything on the spot. We know we can just set this value instead of forcing a full refresh:
            GetCanvasRepresentation(parentElement, instance)?.SetProperty(variableToSet, valueToSet);
            _guiCommands.RefreshVariables(force: true);
        }
    }

    private static float GetRawValue(GraphicalUiElement visual, string variable) => variable switch
    {
        "X" => visual.X,
        "Y" => visual.Y,
        "Width" => visual.Width,
        "Height" => visual.Height,
        _ => throw new ArgumentOutOfRangeException(nameof(variable), variable, null)
    };

    /// <summary>
    /// Whether a size in <paramref name="oldUnit"/> can be converted to <paramref name="newUnit"/>. An inherited size is
    /// left alone when a unit has no fixed pixel size: writing the pixels in as padding or as a ratio moves the object
    /// further than keeping the inherited number.
    /// </summary>
    private static bool CanConvertSize(object? oldUnit, object? newUnit, bool isStored)
    {
        // UnitConverter cannot read a size in this unit.
        if (oldUnit is DimensionUnitType.MaintainFileAspectRatio)
        {
            return false;
        }
        return isStored ||
            (oldUnit is not (DimensionUnitType.RelativeToChildren or DimensionUnitType.Ratio or DimensionUnitType.PercentageOfOtherDimension) &&
            newUnit is not (DimensionUnitType.RelativeToChildren or DimensionUnitType.Ratio));
    }

    private GraphicalUiElement? GetCanvasRepresentation(ElementSave element, InstanceSave? instance) =>
        instance != null
            ? _wireframeObjectManager.GetRepresentation(instance)
            : _wireframeObjectManager.GetRepresentation(element);

    /// <summary>
    /// The canvas shows one element, so an instance of another one is laid out in a temporary copy of its
    /// element, with the changed variable at its old value as on the canvas. Null when the canvas shows the
    /// element, or when nothing can build it.
    /// </summary>
    private OffCanvasElements? BuildIfNotOnCanvas(ElementSave element, InstanceSave? instance, StateSave stateSave,
        string changedMember, object? oldValue)
    {
        if (instance == null || element == _selectedState.SelectedElement ||
            stateSave.GetVariableSave(GetQualifiedName(changedMember, instance)) is not { } variable)
        {
            return null;
        }

        object? newValue = variable.Value;
        variable.Value = oldValue;
        try
        {
            OffCanvasElements offCanvas = new OffCanvasElements(_pluginManager);
            offCanvas.GetRoot(element);
            return offCanvas;
        }
        finally
        {
            variable.Value = newValue;
        }
    }

    private GeneralResponse ReactIfChangedMemberIsSourceFile(ElementSave parentElement, InstanceSave? instance, StateSave? stateSave, string changedMember, VariableBehindName behind, object? oldValue)
    {
        ////////////Early Out /////////////////////////////

        VariableSave? variable = stateSave?.GetVariableSave(GetQualifiedName(changedMember, instance));

        string? sourceFileValue = variable?.Value as string;

        if (variable == null || stateSave == null || behind.RootName != "SourceFile" || string.IsNullOrWhiteSpace(sourceFileValue))
        {
            return GeneralResponse.SuccessfulResponse;
        }

        ////////////End Early Out/////////////////////////

        string? errorMessage = GetWhySourcefileIsInvalid(sourceFileValue, parentElement, instance, changedMember);

        if (!string.IsNullOrEmpty(errorMessage))
        {
            LogFileDecision($"rejected ({errorMessage}), previous value kept", sourceFileValue, parentElement, instance, stateSave);
            _dialogService.ShowMessage(errorMessage);
            RestoreOldValue(stateSave, variable, oldValue);
            return GeneralResponse.UnsuccessfulWith(errorMessage);
        }
        else
        {
            // A URL is never copied.
            if (!FileManager.IsUrl(sourceFileValue))
            {
                GeneralResponse copyResponse = OfferToCopyIntoProject(variable, sourceFileValue, oldValue, parentElement, instance, stateSave);
                if (!copyResponse.Succeeded)
                {
                    return copyResponse;
                }
            }

            string extension = FileManager.GetExtension(sourceFileValue);
            bool isAnimation = extension == "achx" || extension == "achj";
            // A component can expose the file without the Texture Address.
            if (isAnimation && behind.GetStorableName("TextureAddress") is { } textureAddressName)
            {
                SetAndPropagate(parentElement, instance, stateSave, textureAddressName, TextureAddress.Custom, "TextureAddress");
                _guiCommands.RefreshVariables(force: true);
            }

            // August 16, 2025
            // Why do we set this
            // value? It adds a variable
            // with a null type, and it's
            // not needed for .achx animations.
            // Were we previously trying to reset
            // this value if it was explicitly set?
            // I'm going to remove it but leave this
            // comment here to see if removing this causes
            // any problems.
            // For reference: https://github.com/vchelaru/Gum/issues/1289
            //stateSave.SetValue($"{instancePrefix}AnimationFrames", new List<string>());
        }

        return GeneralResponse.SuccessfulResponse;
    }

    /// <summary>
    /// Takes a refused value back out of <paramref name="state"/>. <paramref name="oldValue"/> can be a value the row
    /// inherited, which only the caller that wrote the new one can tell from a stored one (<see cref="StateBeforeEdit"/>).
    /// </summary>
    private static void RestoreOldValue(StateSave state, VariableSave variable, object? oldValue)
    {
        if (oldValue != null)
        {
            variable.Value = oldValue;
        }
        else if (!string.IsNullOrEmpty(variable.ExposedAsName))
        {
            // Removing the entry would un-expose the variable.
            variable.Value = null;
            variable.SetsValue = false;
        }
        else
        {
            state.Variables.Remove(variable);
        }
    }

    public string? GetWhySourcefileIsInvalid(string value, ElementSave parentElement, InstanceSave? instance, string changedMember)
    {

        ////////////////early out//////////////////////
        var isUrl = FileManager.IsUrl(value);
        if (isUrl)
        {
            // extension can be anything...
            return null;
        }
        //////////////end early out///////////////////

        string? whyInvalid = null;

        var extension = FileManager.GetExtension(value);
        bool isValidExtension = ImageFileExtensions.Contains(extension) ||
            extension == "achx" ||
            extension == "achj";

        if (!isValidExtension)
        {
            var fromPluginManager = _pluginManager.GetIfExtensionIsValid(extension, parentElement, instance, changedMember);
            if (fromPluginManager == true)
            {
                isValidExtension = true;
            }
        }

        if (!isValidExtension)
        {
            if (extension == "lottie")
            {
                whyInvalid = "The .lottie format is not supported. Please use a .json Lottie file instead.";
            }
            else
            {
                whyInvalid = "The extension " + extension + " is not supported";
            }
        }

        if (string.IsNullOrEmpty(whyInvalid))
        {
            var gumProject = _projectState.GumProjectSave;
            if (gumProject?.RestrictFileNamesForAndroid == true)
            {
                var strippedName =
                    FileManager.RemovePath(FileManager.RemoveExtension(value));
                _nameVerifier.IsNameValidAndroidFile(strippedName, out whyInvalid);
            }
        }

        return whyInvalid;
    }

    /// <inheritdoc/>
    public void SetBatchFileCopyDecision(bool? shouldCopy)
    {
        _batchFileCopyDecision = shouldCopy;
    }

    /// <inheritdoc/>
    public IDisposable BeginFileCopyBatch()
    {
        _fileCopyAnswers = new Dictionary<string, bool?>();
        return new FileCopyBatch(this);
    }

    private sealed class FileCopyBatch : IDisposable
    {
        private readonly SetVariableLogic _owner;

        public FileCopyBatch(SetVariableLogic owner) => _owner = owner;

        public void Dispose() => _owner._fileCopyAnswers = null;
    }

    /// <summary>
    /// Asks what to do with a file outside the project and copies it in when the user says so. Fails, with
    /// the old value restored, when the user cancels.
    /// </summary>
    private GeneralResponse OfferToCopyIntoProject(VariableSave variable, string value, object? oldValue,
        ElementSave parentElement, InstanceSave? instance, StateSave stateSave)
    {
        // A project that was never saved has no directory to copy into, so there is nothing to ask.
        if (_projectState.ProjectDirectory is not { } projectDirectory)
        {
            return GeneralResponse.SuccessfulResponse;
        }

        // A file dropped from another drive has no relative form, so value can be absolute.
        FilePath filePath = FileManager.IsRelative(value)
            ? new FilePath(projectDirectory + value)
            : new FilePath(value);

        bool isInParentProject = _projectState.GumProjectSave?.ParentProjectRoot is { Length: > 0 } parentProjectRoot &&
            FileManager.IsRelativeTo(filePath.FullPath, projectDirectory + parentProjectRoot);
        if (isInParentProject || FileManager.IsRelativeTo(filePath.FullPath, projectDirectory))
        {
            return GeneralResponse.SuccessfulResponse;
        }

        if (_fileCopyAnswers == null || !_fileCopyAnswers.TryGetValue(value, out bool? shouldCopy))
        {
            shouldCopy = AskIfShouldCopy(value, projectDirectory);
            _fileCopyAnswers?.Add(value, shouldCopy);
        }

        if (shouldCopy == true)
        {
            string? copyError = PerformCopy(variable, value, projectDirectory);
            LogFileDecision(copyError == null ? "copied into the project" : $"copy failed ({copyError}), referenced where it is",
                value, parentElement, instance, stateSave);
        }
        else if (shouldCopy == false)
        {
            LogFileDecision("referenced where it is", value, parentElement, instance, stateSave);
        }
        else
        {
            LogFileDecision("canceled, previous value kept", value, parentElement, instance, stateSave);
            RestoreOldValue(stateSave, variable, oldValue);
            _guiCommands.RefreshVariableValues();
            // User cancelled rather than a validation failure. If callers need to
            // distinguish cancellation from real errors, this could return an
            // OptionallyAttemptedGeneralResponse with DidAttempt = false instead.
            return GeneralResponse.UnsuccessfulWith("File copy was cancelled");
        }

        return GeneralResponse.SuccessfulResponse;
    }

    private static void LogFileDecision(string decision, string file, ElementSave element, InstanceSave? instance, StateSave state)
    {
        if (ToolLog.IsEnabled)
        {
            ToolLog.Write("variable.file", detail: $"{decision}: {file} on {DescribeTarget(element, instance, state)}");
        }
    }

    private static string DescribeTarget(ElementSave element, InstanceSave? instance, StateSave state) =>
        $"{element.Name}{(instance == null ? "" : "." + instance.Name)} in state {state.Name}";

    private bool? AskIfShouldCopy(string value, string projectDirectory)
    {
        if (_batchFileCopyDecision.HasValue)
        {
            return _batchFileCopyDecision.Value;
        }

        bool? shouldCopy = false;

        // Ask the user what to do - make it relative?
        string message = "The file\n" + value + "\nis not relative to the project.  What would you like to do?";

        DialogChoices<string> choices = new()
        {
            ["reference-current"] = "Reference the file in its current location",
            ["copy-relative"] = "Copy the file relative to the Gum project and reference the copy"
        };

        string? result = _dialogService.ShowChoices(message, choices, canCancel: true);

        if (result == "copy-relative")
        {
            string targetAbsoluteFile = projectDirectory + FileManager.RemovePath(value);

            shouldCopy = true;

            // If the destination already exists, we gotta ask the user what they want to do.
            if (System.IO.File.Exists(targetAbsoluteFile))
            {
                message = "The destination file already exists.  Would you like to overwrite it?";
                choices.Clear();
                choices["yes"] = "Yes, overwrite the file";
                choices["no"] = "No, use the original file";

                result = _dialogService.ShowChoices(message, choices, canCancel:true);

                if (result == "yes")
                {
                    shouldCopy = true;
                }
                else if (result == "no")
                {
                    shouldCopy = false;
                }
                else
                {
                    shouldCopy = null;
                }
            }
        }
        else if (result == "reference-current")
        {
            shouldCopy = false;
        }
        else
        {
            shouldCopy = null;
        }

        return shouldCopy;
    }

    /// <summary>Copies the file and points <paramref name="variable"/> at the copy. Returns why it failed, or null.</summary>
    private string? PerformCopy(VariableSave variable, string value, string directory)
    {
        string targetAbsoluteFile = directory + FileManager.RemovePath(value);
        try
        {

            string sourceAbsoluteFile = value;
            if (FileManager.IsRelative(sourceAbsoluteFile))
            {
                sourceAbsoluteFile = directory + value;
            }
            sourceAbsoluteFile = FileManager.RemoveDotDotSlash(sourceAbsoluteFile);

            System.IO.File.Copy(sourceAbsoluteFile, targetAbsoluteFile, overwrite: true);
            CopyFilesListedBy(sourceAbsoluteFile, directory);

            variable.Value = FileManager.RemovePath(value);
            return null;
        }
        catch (Exception e)
        {
            _dialogService.ShowMessage("Error copying file:\n" + e.ToString());
            return e.Message;
        }
    }

    /// <summary>
    /// Copies the textures a copied animation chain lists into <paramref name="targetDirectory"/>, at the same
    /// path relative to the chain, so the copy still finds them. Textures relative to the project folder resolve
    /// the same before and after the copy, so they stay where they are.
    /// </summary>
    private static void CopyFilesListedBy(string sourceAbsoluteFile, string targetDirectory)
    {
        if (!AnimationChainTextureNames.IsChainFile(sourceAbsoluteFile) ||
            AnimationChainTextureNames.Read(sourceAbsoluteFile) is not { FileRelative: true } chain)
        {
            return;
        }

        string sourceDirectory = FileManager.GetDirectory(sourceAbsoluteFile);
        foreach (string texture in chain.Names)
        {
            if (System.IO.Path.IsPathRooted(texture))
            {
                continue;
            }

            string source = FileManager.RemoveDotDotSlash(sourceDirectory + texture);
            if (!System.IO.File.Exists(source))
            {
                continue;
            }

            string target = FileManager.RemoveDotDotSlash(targetDirectory + texture);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
            System.IO.File.Copy(source, target, overwrite: true);
        }
    }

    private void ReactIfChangedMemberIsParent(ElementSave parentElement, InstanceSave? instance, StateSave? stateSave, VariableSave? variable, string changedMember,
        VariableBehindName behind, object? oldValue, GeneralResponse response)
    {
        VariableBehindName? exposed = _parentRule.FindExposed(changedMember, instance);
        if (variable != null && behind.RootName == "Parent" && response.Succeeded)
        {
            if (variable.Value != null)
            {
                var newName = (string)variable.Value;
                // The Parent row also shows on the element itself, where there is no instance to check.
                if(behind.Instance != null && newName == behind.Instance.Name)
                {
                    response.Succeeded = false;
                    response.Message = $"The instance \"{newName}\" cannot set itself as its parent";
                }

                if(response.Succeeded && instance != null)
                {
                    bool closesLoop;
                    if (exposed != null && stateSave != null)
                    {
                        closesLoop = _parentRule.GetLoop(exposed, instance, stateSave, newName) != null;
                    }
                    else
                    {
                        // A slot path ("Tabs.ContentPanelInstance") is inside the instance it starts with.
                        string newParentName = newName.Split('.')[0];
                        var newParent = parentElement.Instances.FirstOrDefault(item => item.Name == newParentName);
                        // unset it before finding recursive children, in case there is a circular reference:
                        variable.Value = null;
                        var childrenInstances = parentElement.GetInstancesAndChildrenOf(new[] { instance });
                        closesLoop = newParent != null && childrenInstances.Contains(newParent);
                        variable.Value = newName;
                    }

                    if (closesLoop)
                    {
                        // uh oh, circular referenced detected, don't allow it!
                        response.Succeeded = false;
                        string message = "This parent assignment would produce a circular reference, which is not allowed.";
                        response.Message = message;
                        _dialogService.ShowMessage(message);
                    }
                }

                if(!response.Succeeded)
                {
                    variable.Value = oldValue;
                }
            }

            if (response.Succeeded)
            {
                _guiCommands.RefreshElementTreeView(parentElement);
            }
            else
            {
                _guiCommands.RefreshVariables(force: true);
            }
        }
    }

    static char[] equalsArray = new char[] { '=' };


    private void ReactIfChangedMemberIsTextureAddress(ElementSave parentElement, InstanceSave? instance, StateSave? stateSave, string changedMember,
        VariableBehindName behind, object? oldValue)
    {
        if (behind.RootName == "TextureAddress" && stateSave != null && !IsMakingDefault)
        {
            // What the edited state shows: its own value, else what it inherits.
            RecursiveVariableFinder rvf = new RecursiveVariableFinder(stateSave);

            var textureAddress = rvf.GetValue<TextureAddress>(GetQualifiedName(changedMember, instance));

            if (textureAddress == TextureAddress.Custom)
            {
                string? sourceFile = rvf.GetValue<string>(GetQualifiedName(behind.GetReadableName("SourceFile"), instance));

                if (!string.IsNullOrEmpty(sourceFile))
                {
                    string absolute = _projectManager.MakeAbsoluteIfNecessary(sourceFile);

                    if (System.IO.File.Exists(absolute))
                    {
                        if (absolute.ToLowerInvariant().EndsWith(".achx") || absolute.ToLowerInvariant().EndsWith(".achj"))
                        {
                            // I think this is already loaded here, because when the GUE has
                            // its ACXH set, the texture and texture coordinate values are set
                            // immediately...
                            // But I'm not 100% certain.
                            // update: okay, so it turns out what this does is it sets values on the Element itself
                            // so those values get saved to disk and displayed in the property grid. I could update the
                            // property grid here, but doing so would possibly immediately make the values be out-of-date
                            // because the animation chain can change the coordinates constantly as it animates. I'm not sure
                            // what to do here...
                        }
                        else
                        {
                            System.Drawing.Size? size = null;
                            string? failure = null;
                            try
                            {
                                size = ImageHeader.GetDimensions(absolute);
                                failure = size == null ? "no decoder recognized the file" : null;
                            }
                            catch (Exception e)
                            {
                                // A decoder or the disk failing must not fail the property change.
                                failure = e.Message;
                            }

                            if (failure != null)
                            {
                                _outputManager.AddError($"Could not read the size of \"{sourceFile}\" ({failure}), so the texture coordinates were left unchanged. Set them manually or add an IImageDecoder for this format.");
                            }

                            if (size != null)
                            {
                                StoreTextureCoordinates(parentElement, instance, stateSave, changedMember, behind, rvf, size.Value, oldValue);
                            }
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Stores the coordinates of a Custom texture address in the edited state: the area that was showing with
    /// <paramref name="oldAddress"/>. A stored crop that address did not use is ignored. Coordinates the component
    /// does not expose keep its values, so when those would show another area, nothing is stored.
    /// </summary>
    private void StoreTextureCoordinates(ElementSave parentElement, InstanceSave? instance, StateSave stateSave,
        string changedMember, VariableBehindName behind, RecursiveVariableFinder shown, System.Drawing.Size size, object? oldAddress)
    {
        if (stateSave == parentElement.DefaultState && instance == null)
        {
            return;
        }

        using OffCanvasElements? offCanvas = BuildIfNotOnCanvas(parentElement, instance, stateSave, changedMember, oldAddress);
        GraphicalUiElement? visual = behind.GetVisual(
            (instance != null ? offCanvas?.GetRepresentation(instance) : null) ?? GetCanvasRepresentation(parentElement, instance));

        // A state picked through another exposed variable can set a coordinate too, which only the visual shows.
        int GetShown(string coordinate) => (behind.IsExposed ? visual : null) is { } exposed
            ? coordinate switch
            {
                "TextureLeft" => exposed.TextureLeft,
                "TextureTop" => exposed.TextureTop,
                "TextureWidth" => exposed.TextureWidth,
                "TextureHeight" => exposed.TextureHeight,
                _ => throw new ArgumentOutOfRangeException(nameof(coordinate), coordinate, null)
            }
            : shown.GetValue<int>(GetQualifiedName(behind.GetReadableName(coordinate), instance));

        int left = 0;
        int top = 0;
        int width = 0;
        int height = 0;
        if (oldAddress is TextureAddress.Custom or TextureAddress.DimensionsBased)
        {
            left = GetShown("TextureLeft");
            top = GetShown("TextureTop");
        }
        if (oldAddress is TextureAddress.Custom)
        {
            width = GetShown("TextureWidth");
            height = GetShown("TextureHeight");
        }
        else if (oldAddress is TextureAddress.DimensionsBased)
        {
            // As GraphicalUiElement computes the area from its size.
            if (visual is { TextureWidthScale: not 0, TextureHeightScale: not 0 })
            {
                width = (int)(visual.AbsoluteWidth / visual.TextureWidthScale);
                height = (int)(visual.AbsoluteHeight / visual.TextureHeightScale);
            }
        }
        width = width == 0 ? size.Width : width;
        height = height == 0 ? size.Height : height;

        (string? StorableName, string Name, int Value)[] coordinates = new[]
            {
                ("TextureTop", top), ("TextureLeft", left), ("TextureWidth", width), ("TextureHeight", height)
            }
            .Select(item => (behind.GetStorableName(item.Item1), item.Item1, item.Item2)).ToArray();
        bool canStore = coordinates.All(item => item.StorableName != null || GetShown(item.Name) == item.Value);
        if (canStore)
        {
            foreach ((string? storableName, _, int value) in coordinates)
            {
                if (storableName != null)
                {
                    SetAndPropagate(parentElement, instance, stateSave, storableName, value, "int");
                }
            }
        }
        if (ToolLog.IsEnabled)
        {
            string outcome = canStore ? "stored" : "not stored, because the component does not expose all of them:";
            ToolLog.Write("variable.textureCoordinates",
                detail: $"{outcome} left {left}, top {top}, width {width}, height {height} on {DescribeTarget(parentElement, instance, stateSave)}, because Texture Address was set to Custom");
        }

        _wireframeCommands.Refresh();
    }

    /// <summary>
    /// Stores a value that follows from an edit in the state the edit was made in, and in the other states of its category.
    /// A locked variable keeps its value.
    /// </summary>
    private void SetAndPropagate(ElementSave element, InstanceSave? instance, StateSave state, string variableName, object value, string type)
    {
        if (new VariableLocks(element, instance, state).IsLocked(variableName))
        {
            return;
        }
        string qualifiedName = GetQualifiedName(variableName, instance);
        state.SetValue(qualifiedName, value, instance, type);
        PropagateInCategory(qualifiedName, element, state);
    }

    private static string GetQualifiedName(string variableName, InstanceSave? instance) =>
        instance != null ? instance.Name + "." + variableName : variableName;

}
