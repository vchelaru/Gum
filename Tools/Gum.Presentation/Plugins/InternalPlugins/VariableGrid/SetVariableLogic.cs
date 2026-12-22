using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Diagnostics;
using Gum.Managers;
using Gum.Plugins;
using Gum.ToolStates;
using Gum.Wireframe;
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
    private readonly IProjectRestrictions _projectRestrictions;
    private readonly IBaseTypeChangeLogic _baseTypeChange;
    private readonly IFontManager _fontManager;
    private readonly IFileCommands _fileCommands;
    private readonly ISelectedState _selectedState;
    private readonly INameVerifier _nameVerifier;
    private readonly IRenameLogic _renameLogic;
    private readonly IElementCommands _elementCommands;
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

    public SetVariableLogic(ISelectedState selectedState,
        INameVerifier nameVerifier,
        IRenameLogic renameLogic,
        IElementCommands elementCommands,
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
        _elementCommands = elementCommands;
        _undoManager = undoManager;
        _wireframeCommands = wireframeCommands;
        _variableReferenceLogic = variableReferenceLogic;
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

            if(response.Succeeded)
            {
                // The undo is recorded when this lock is released, after the plugins have reacted:
                // a plugin's edit to the element (the inheritance plugin replacing the inherited
                // instances after a BaseType change) belongs to the same undo step. While it is
                // held, a refresh that reselects cannot move the undo baseline past the change.
                UndoLock? undoLock = null;
                try
                {
                    if (parentElement != null && currentState != null)
                    {
                        string qualifiedName = unqualifiedMember;
                        if (instance != null)
                        {
                            qualifiedName = $"{instance.Name}.{unqualifiedMember}";
                        }

                        using (ToolLog.Begin("DoVariableReferenceReaction", detail: qualifiedName))
                        {
                            _variableReferenceLogic.DoVariableReferenceReaction(parentElement, instance, unqualifiedMember, currentState, qualifiedName, trySave,
                                isFullCommit, oldValue);
                        }

                        using (ToolLog.Begin("PropagateVariablesInCategory", detail: qualifiedName))
                        {
                        // Only a change to a state of the selected category spreads to its other states. A
                        // write to the default state (a new instance's Parent while a category state is
                        // selected) must not copy the value into that category.
                        StateSaveCategory? selectedCategory = _selectedState.SelectedStateCategorySave;
                        _variableInCategoryPropagationLogic.PropagateVariablesInCategory(qualifiedName, parentElement,
                            selectedCategory?.States.Contains(currentState) == true ? selectedCategory : null);
                        }

                        if (recordUndo)
                        {
                            undoLock = _undoManager.RequestLock();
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
            if (trySave)
            {
                using (ToolLog.Begin("TryAutoSaveElement"))
                {
                    _fileCommands.TryAutoSaveElement(parentElement);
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


    public void RefreshInResponseToVariableChange(string unqualifiedMember, ElementSave parentElement, InstanceSave? instance)
    {
        var needsToRefreshEntireElement = VariablesRequiringRefresh.ContainsKey(unqualifiedMember);

        if (needsToRefreshEntireElement)
        {
            var refreshType = VariablesRequiringRefresh[unqualifiedMember];
            if(refreshType == VariableRefreshType.FullGridRefresh)
            {
                _guiCommands.RefreshElementTreeView(parentElement);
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
        else if (IsStateVariable(unqualifiedMember, parentElement, instance))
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
            var fontFileResponse = ReactIfChangedMemberIsFontFile(parentElement, instance, rootVariableName, oldValue);
            if (!fontFileResponse.Succeeded)
            {
                response = fontFileResponse;
                return response;
            }

            ReactIfChangedMemberIsFont(instance, rootVariableName);

            ReactIfChangedMemberIsCustomFont(parentElement, rootVariableName, oldValue);

            ReactIfChangedMemberIsUnitType(parentElement, rootVariableName, oldValue);

            var sourceFileResponse = ReactIfChangedMemberIsSourceFile(parentElement, instance, rootVariableName, oldValue);
            if (!sourceFileResponse.Succeeded)
            {
                response = sourceFileResponse;
            }

            ReactIfChangedMemberIsTextureAddress(parentElement, rootVariableName, oldValue);

            ReactIfChangedMemberIsParent(parentElement, instance, changedVariable, rootVariableName, oldValue, response);

            ReactIfChangedMemberIsDefaultChildContainer(changedVariable, rootVariableName);

            ReactIfChangedMemberIsRenderTargetTextureSource(changedVariable, rootVariableName);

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

                if(instanceContainer != null)
                {
                    _fileCommands.TryAutoSaveObject(instanceContainer);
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

    private void ReactIfChangedMemberIsRenderTargetTextureSource(VariableSave? variable, string rootVariableName)
    {
        if (variable != null && rootVariableName == "RenderTargetTextureSource")
        {
            if ((variable.Value as string) == "<NONE>")
            {
                variable.Value = null;
            }
        }
    }

    private void ReactIfChangedMemberIsDefaultChildContainer(VariableSave? variable, string rootVariableName)
    {
        if (variable != null && rootVariableName == "DefaultChildContainer")
        {
            if ((variable.Value as string) == "<NONE>")
            {
                variable.Value = null;
            }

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
    ///
    /// The recursive resolution at the top handles exposed variables: e.g., if a component
    /// exposes an inner Text's "FontSize" as "LabelFontSize", we must unwrap to the root
    /// name "FontSize" before checking whether it's a font property.
    /// </summary>
    private void ReactIfChangedMemberIsFont(InstanceSave? instance, string changedMember)
    {
        // Resolve exposed variables to their root font property name. For example, a component
        // might expose an inner Text instance's "FontSize" as "LabelFontSize". We need to
        // unwrap to "FontSize" so the check below recognizes it as a font property.
        var instanceElement = instance != null ? ObjectFinder.Self.GetElementSave(instance) : null;
        if (instanceElement != null)
        {
            var variable = instanceElement.GetDefaultStateOrThrow().Variables
                .FirstOrDefault(item => item.ExposedAsName == changedMember);

            if (variable != null)
            {
                var innerInstance = instanceElement.GetInstance(variable.SourceObject);
                ReactIfChangedMemberIsFont(innerInstance, variable.GetRootName());
                return;
            }
        }

        if (changedMember == "Font" || changedMember == "FontSize" || changedMember == "OutlineThickness" ||
            changedMember == "UseFontSmoothing" || changedMember == "IsItalic" || changedMember == "IsBold")
        {
            StateSave? stateSave = _selectedState.SelectedStateSave;

            // If the user has a category selected but no state in the category, then use the default:
            if (stateSave == null && _selectedState.SelectedStateCategorySave != null)
            {
                stateSave = _selectedState.SelectedElement?.DefaultState;
            }

            if (stateSave != null && _projectState.GumProjectSave is { } project)
            {
                _fontManager.GenerateMissingFontsForReferencingElements(
                    project, stateSave);
            }
        }
    }

    private GeneralResponse ReactIfChangedMemberIsFontFile(ElementSave parentElement, InstanceSave? instance, string changedMember, object? oldValue)
    {
        ////////////Early Out /////////////////////////////
        if (changedMember != "Font")
        {
            return GeneralResponse.SuccessfulResponse;
        }

        var instancePrefix = instance != null ? $"{instance.Name}." : "";
        var variableFullName = $"{instancePrefix}{changedMember}";
        VariableSave? variable = _selectedState.SelectedStateSave?.GetVariableSave(variableFullName);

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
            var projectDirectory = _projectState.ProjectDirectory;
            var filePath = FileManager.IsRelative(value)
                ? new FilePath(projectDirectory + value)
                : new FilePath(value);

            // See if this is relative to the project. A project that was never saved has no
            // directory to copy into, so there is nothing to ask.
            var shouldAskToCopy = projectDirectory != null && !FileManager.IsRelativeTo(
                filePath.FullPath,
                projectDirectory);

            if (shouldAskToCopy &&
                _projectState.GumProjectSave?.ParentProjectRoot is { Length: > 0 } parentProjectRoot &&
                 FileManager.IsRelativeTo(filePath.FullPath, projectDirectory + parentProjectRoot))
            {
                shouldAskToCopy = false;
            }

            var cancel = false;

            if (shouldAskToCopy && projectDirectory != null)
            {
                var shouldCopy = AskIfShouldCopy(value, projectDirectory);
                if (shouldCopy == true)
                {
                    PerformCopy(variable, value, projectDirectory);
                }
                else if (shouldCopy == null)
                {
                    cancel = true;
                }
            }

            if (cancel)
            {
                variable.Value = oldValue;
                _guiCommands.RefreshVariableValues();
                return GeneralResponse.UnsuccessfulWith("File copy was cancelled");
            }

            // Font is not an IsFile variable, so StateSave.SetValue does not store it the way a project
            // spells file references; a picked absolute path or a typed backslash path is fixed here.
            if (variable.Value is string pickedPath)
            {
                variable.Value = FileManager.ToStoredFilePath(pickedPath, projectDirectory);
            }
        }

        return GeneralResponse.SuccessfulResponse;
    }

    private void ReactIfChangedMemberIsCustomFont(ElementSave parentElement, string changedMember, object? oldValue)
    {
        // FIXME: This react needs a proper if condition
    }

    private void ReactIfChangedMemberIsUnitType(ElementSave parentElement, string changedMember, object? oldValueAsObject)
    {
        bool wasAnythingSet = false;
        string? variableToSet = null;
        StateSave? stateSave = _selectedState.SelectedStateSave;
        float valueToSet = 0;

        var wereUnitValuesChanged =
            changedMember == "XUnits" || changedMember == "YUnits" || changedMember == "WidthUnits" || changedMember == "HeightUnits";

        var shouldAttemptValueChange = wereUnitValuesChanged && _projectState.GumProjectSave?.ConvertVariablesOnUnitTypeChange == true;

        // Units are only edited on a selected state (the Alignment tab and grid both require one).
        if (shouldAttemptValueChange && stateSave != null)
        {
            GeneralUnitType oldValue;

            if (UnitConverter.TryConvertToGeneralUnit(oldValueAsObject, out oldValue))
            {
                using IDisposable unsnapped = _wireframeObjectManager.LayoutWithoutSnapping();
                IRenderableIpso? currentIpso =
                    _wireframeObjectManager.GetSelectedRepresentation();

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

                object? unitTypeAsObject = _elementCommands.GetCurrentValueForVariable(changedMember, _selectedState.SelectedInstance);
                GeneralUnitType unitType = UnitConverter.ConvertToGeneralUnit(unitTypeAsObject);


                // XUnits -> X, YUnits -> Y, WidthUnits -> Width, HeightUnits -> Height
                string unitVariable = changedMember.Substring(0, changedMember.Length - "Units".Length);
                variableToSet = unitVariable;
                XOrY xOrY = changedMember is "XUnits" or "WidthUnits" ? XOrY.X : XOrY.Y;

                float valueOnObject = 0;
                if (AttemptToPersistPositionsOnUnitChanges && stateSave.TryGetValue<float>(GetQualifiedName(unitVariable), out valueOnObject))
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
            InstanceSave? instanceSave = _selectedState.SelectedInstance;

            string unqualifiedVariableToSet = variableToSet;
            if (_selectedState.SelectedInstance != null)
            {
                variableToSet = _selectedState.SelectedInstance.Name + "." + variableToSet;
            }

            stateSave.SetValue(variableToSet, valueToSet, instanceSave);

            // Force update everything on the spot. We know we can just set this value instead of forcing a full refresh:
            var gue = _wireframeObjectManager.GetSelectedRepresentation();

            if (gue != null)
            {
                gue.SetProperty(unqualifiedVariableToSet, valueToSet);
            }
            _guiCommands.RefreshVariables(force: true);


        }
    }

    private GeneralResponse ReactIfChangedMemberIsSourceFile(ElementSave parentElement, InstanceSave? instance, string changedMember, object? oldValue)
    {
        ////////////Early Out /////////////////////////////

        string variableFullName;

        var instancePrefix = instance != null ? $"{instance.Name}." : "";

        variableFullName = $"{instancePrefix}{changedMember}";

        StateSave? selectedStateSave = _selectedState.SelectedStateSave;
        VariableSave? variable = selectedStateSave?.GetVariableSave(variableFullName);

        bool isSourcefile = variable?.GetRootName() == "SourceFile";

        string? sourceFileValue = variable?.Value as string;

        if (variable == null || selectedStateSave == null || !isSourcefile || string.IsNullOrWhiteSpace(sourceFileValue))
        {
            return GeneralResponse.SuccessfulResponse;
        }

        ////////////End Early Out/////////////////////////

        string? errorMessage = GetWhySourcefileIsInvalid(sourceFileValue, parentElement, instance, changedMember);

        if (!string.IsNullOrEmpty(errorMessage))
        {
            _dialogService.ShowMessage(errorMessage);

            if (oldValue != null)
            {
                // Case 3: variable had a previous value — restore it
                variable.Value = oldValue;
            }
            else if (!string.IsNullOrEmpty(variable.ExposedAsName))
            {
                // Case 2: variable is part of the exposed variable system and must remain
                // in the state with SetsValue=false. Removing it would break exposed variable resolution.
                variable.Value = null;
                variable.SetsValue = false;
            }
            else
            {
                // Case 1: variable didn't exist before the property grid created it — remove entirely.
                selectedStateSave.Variables.Remove(variable);
            }
            return GeneralResponse.UnsuccessfulWith(errorMessage);
        }
        else
        {
            string? value;

            value = variable.Value as string;
            StateSave stateSave = selectedStateSave;

            if (!string.IsNullOrEmpty(value))
            {
                var projectDirectory = _projectState.ProjectDirectory;
                // A file dropped from another drive has no relative form, so value can be absolute.
                var filePath = FileManager.IsRelative(value)
                    ? new FilePath(projectDirectory + value)
                    : new FilePath(value);

                // See if this is relative to the project. A project that was never saved has no
                // directory to copy into, so there is nothing to ask.
                var shouldAskToCopy = projectDirectory != null && !FileManager.IsRelativeTo(
                    filePath.FullPath,
                    projectDirectory) && !FileManager.IsUrl(value);

                if (shouldAskToCopy &&
                    _projectState.GumProjectSave?.ParentProjectRoot is { Length: > 0 } parentProjectRoot &&
                     FileManager.IsRelativeTo(filePath.FullPath, projectDirectory + parentProjectRoot))
                {
                    shouldAskToCopy = false;
                }

                var cancel = false;

                if (shouldAskToCopy && projectDirectory != null)
                {
                    var shouldCopy = AskIfShouldCopy(value, projectDirectory);
                    if (shouldCopy == true)
                    {
                        PerformCopy(variable, value, projectDirectory);
                    }
                    else if (shouldCopy == null)
                    {
                        cancel = true;
                    }
                }

                if (cancel)
                {
                    variable.Value = oldValue;
                    _guiCommands.RefreshVariableValues();
                    // User cancelled rather than a validation failure. If callers need to
                    // distinguish cancellation from real errors, this could return an
                    // OptionallyAttemptedGeneralResponse with DidAttempt = false instead.
                    return GeneralResponse.UnsuccessfulWith("File copy was cancelled");
                }

                if (!cancel && (filePath.Extension == "achx" || filePath.Extension == "achj"))
                {
                    stateSave.SetValue($"{instancePrefix}TextureAddress", Gum.Managers.TextureAddress.Custom, "TextureAddress");
                    _guiCommands.RefreshVariables(force: true);
                }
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

    private void PerformCopy(VariableSave variable, string value, string directory)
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

        }
        catch (Exception e)
        {
            _dialogService.ShowMessage("Error copying file:\n" + e.ToString());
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

    private void ReactIfChangedMemberIsParent(ElementSave parentElement, InstanceSave? instance, VariableSave? variable, string changedMember, object? oldValue, GeneralResponse response)
    {
        // Eventually need to handle tunneled variables
        if (variable != null && changedMember == "Parent" && response.Succeeded)
        {
            if ((variable.Value as string) == "<NONE>")
            {
                variable.Value = null;
            }

            if (variable.Value != null)
            {
                var newName = (string)variable.Value;
                // The Parent row also shows on the element itself, where there is no instance to check.
                if(instance != null && newName == instance.Name)
                {
                    response.Succeeded = false;
                    response.Message = $"The instance \"{newName}\" cannot set itself as its parent";
                }

                if(response.Succeeded && instance != null)
                {
                    var newParent = parentElement.Instances.FirstOrDefault(item => item.Name == newName);
                    var newValue = variable.Value;
                    // unset it before finding recursive children, in case there is a circular reference:
                    variable.Value = null;
                    var childrenInstances = GetRecursiveChildrenOf(parentElement, instance);

                    if (newParent != null && childrenInstances.Contains(newParent))
                    {
                        // uh oh, circular referenced detected, don't allow it!
                        response.Succeeded = false;
                        string message = "This parent assignment would produce a circular reference, which is not allowed.";
                        response.Message = message;
                        _dialogService.ShowMessage(message);
                    }
                    else
                    {
                        // set it back:
                        variable.Value = newValue;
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


    private List<InstanceSave> GetRecursiveChildrenOf(ElementSave parent, InstanceSave instance)
    {
        var defaultState = parent.GetDefaultStateOrThrow();
        List<InstanceSave> toReturn = new List<InstanceSave>();
        List<InstanceSave> directChildren = new List<InstanceSave>();
        foreach (var potentialChild in parent.Instances)
        {
            var foundParentVariable = defaultState.Variables
                .FirstOrDefault(item => item.Name == $"{potentialChild.Name}.Parent" && item.Value as string == instance.Name);

            if (foundParentVariable != null)
            {
                directChildren.Add(potentialChild);
            }
        }

        toReturn.AddRange(directChildren);

        foreach (var child in directChildren)
        {
            var childrenOfChild = GetRecursiveChildrenOf(parent, child);
            toReturn.AddRange(childrenOfChild);
        }

        return toReturn;
    }

    private void ReactIfChangedMemberIsTextureAddress(ElementSave parentElement, string changedMember, object? oldValue)
    {
        if (changedMember == "TextureAddress")
        {
            RecursiveVariableFinder rvf;

            var instance = _selectedState.SelectedInstance;
            if (instance != null)
            {
                rvf = new RecursiveVariableFinder(instance, parentElement);
            }
            else
            {
                rvf = new RecursiveVariableFinder(parentElement.GetDefaultStateOrThrow());
            }

            var textureAddress = rvf.GetValue<TextureAddress>("TextureAddress");

            if (textureAddress == TextureAddress.Custom)
            {
                string? sourceFile = rvf.GetValue<string>("SourceFile");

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

                            if (size != null && instance != null)
                            {
                                parentElement.GetDefaultStateOrThrow().SetValue(instance.Name + ".TextureTop", 0, "int");
                                parentElement.GetDefaultStateOrThrow().SetValue(instance.Name + ".TextureLeft", 0, "int");
                                parentElement.GetDefaultStateOrThrow().SetValue(instance.Name + ".TextureWidth", size.Value.Width, "int");
                                parentElement.GetDefaultStateOrThrow().SetValue(instance.Name + ".TextureHeight", size.Value.Height, "int");

                                _wireframeCommands.Refresh();
                            }
                        }
                    }
                }
            }
        }
    }

    string GetQualifiedName(string variableName)
    {
        if (_selectedState.SelectedInstance != null)
        {
            return _selectedState.SelectedInstance.Name + "." + variableName;
        }
        else
        {
            return variableName;
        }
    }

    public GeneralResponse PropertyValueChangedOnBehaviorInstance(string memberName, object? oldValue,
        BehaviorSave behavior, BehaviorInstanceSave instance)
    {
        if (memberName == "Name")
        {
            // The grid's Name row always has the previous name.
            string oldName = (string)oldValue!;
            var renameResponse = _renameLogic.HandleRename(behavior, instance, oldName, NameChangeAction.Rename);
            if (!renameResponse.Succeeded)
            {
                return renameResponse;
            }
            _pluginManager.InstanceRename(null, instance, oldName);
            _pluginManager.BehaviorInstanceRename(behavior, instance);
        }
        return GeneralResponse.SuccessfulResponse;
    }

}
