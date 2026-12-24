using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Dialogs;
using Gum.Input;
using Gum.Logic;
using Gum.Plugins;
using Gum.PropertyGridHelpers;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Wireframe;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Gum.SelectionHistory;
using Gum.Undo;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Gum.Plugins.InternalPlugins.VariableGrid;

namespace Gum.Managers;

public class HotkeyManager : IHotkeyManager
{
    // Delete, except on macOS where the key labeled "delete" sends Backspace and forward delete is the
    // alternate (null elsewhere). Both are set in the constructor.
    public KeyCombination Delete { get; private set; }

    public KeyCombination? DeleteAlt { get; private set; }

    public KeyCombination Copy { get; private set; } = KeyCombination.Ctrl(GumKey.C);
    public KeyCombination Paste { get; private set; } = KeyCombination.Ctrl(GumKey.V);
    public KeyCombination Cut { get; private set; } = KeyCombination.Ctrl(GumKey.X);
    public KeyCombination Duplicate { get; private set; } = KeyCombination.Ctrl(GumKey.D);
    public KeyCombination Undo { get; private set; } = KeyCombination.Ctrl(GumKey.Z);

    // Redo is Ctrl+Y with Ctrl+Shift+Z as the alternative, except on macOS where the convention is
    // the other way round (Shift+Cmd+Z, then Cmd+Y). Both are set in the constructor.
    public KeyCombination Redo { get; private set; }
    public KeyCombination RedoAlt { get; private set; }

    public KeyCombination ReorderUp { get; private set; } = KeyCombination.Alt(GumKey.Up);
    public KeyCombination ReorderDown { get; private set; } = KeyCombination.Alt(GumKey.Down);
    public KeyCombination GoToDefinition { get; private set; } = KeyCombination.Pressed(GumKey.F12);
    public KeyCombination Search { get; private set; } = KeyCombination.Ctrl(GumKey.F);

    // Ctrl+F stays the tree search everywhere, so the variable filter gets Ctrl+E - the Windows
    // convention for focusing a search field.
    public KeyCombination FocusVariableFilter { get; private set; } = KeyCombination.Ctrl(GumKey.E);

    public KeyCombination NudgeUp { get; private set; } = KeyCombination.Pressed(GumKey.Up);
    public KeyCombination NudgeDown { get; private set; } = KeyCombination.Pressed(GumKey.Down);
    public KeyCombination NudgeRight { get; private set; } = KeyCombination.Pressed(GumKey.Right);
    public KeyCombination NudgeLeft { get; private set; } = KeyCombination.Pressed(GumKey.Left);
    public KeyCombination NudgeUp5 { get; private set; } = KeyCombination.Shift(GumKey.Up);
    public KeyCombination NudgeDown5 { get; private set; } = KeyCombination.Shift(GumKey.Down);
    public KeyCombination NudgeRight5 { get; private set; } = KeyCombination.Shift(GumKey.Right);
    public KeyCombination NudgeLeft5 { get; private set; } = KeyCombination.Shift(GumKey.Left);

    public KeyCombination LockMovementToAxis { get; private set; } = KeyCombination.Shift();
    public KeyCombination MaintainResizeAspectRatio { get; private set; } = KeyCombination.Shift();
    public KeyCombination SnapRotationTo15Degrees { get; private set; } = KeyCombination.Shift();
    public KeyCombination MultiSelect { get; private set; } = KeyCombination.Shift();
    public KeyCombination ResizeFromCenter { get; private set; } = KeyCombination.Alt();
    public KeyCombination CancelDrag { get; private set; } = KeyCombination.Pressed(GumKey.Escape);

    public KeyCombination MoveCameraLeft { get; private set; } = KeyCombination.Ctrl(GumKey.Left);
    public KeyCombination MoveCameraRight { get; private set; } = KeyCombination.Ctrl(GumKey.Right);
    public KeyCombination MoveCameraUp { get; private set; } = KeyCombination.Ctrl(GumKey.Up);
    public KeyCombination MoveCameraDown { get; private set; } = KeyCombination.Ctrl(GumKey.Down);

    public KeyCombination ZoomCameraIn { get; private set; } = KeyCombination.Ctrl(GumKey.Add);
    public KeyCombination ZoomCameraInAlternative { get; private set; } = KeyCombination.Ctrl(GumKey.Oemplus);

    public KeyCombination ZoomCameraOut { get; private set; } = KeyCombination.Ctrl(GumKey.Subtract);
    public KeyCombination ZoomCameraOutAlternative { get; private set; } = KeyCombination.Ctrl(GumKey.OemMinus);

    public KeyCombination Rename { get; private set; } = KeyCombination.Pressed(GumKey.F2);

    public KeyCombination NavigateBack { get; private set; } = KeyCombination.Alt(GumKey.Left);
    public KeyCombination NavigateForward { get; private set; } = KeyCombination.Alt(GumKey.Right);

    public KeyCombination ShowHotkeys { get; private set; } = KeyCombination.Ctrl(GumKey.OemQuestion);

    public KeyCombination FocusSelection { get; private set; } = KeyCombination.Pressed(GumKey.F);

    public KeyCombination SaveAll { get; private set; } = KeyCombination.Ctrl(GumKey.S);

    // If adding any new keys here, modify HotkeyViewModel


    private readonly ICopyPasteLogic _copyPasteLogic;
    private readonly IGuiCommands _guiCommands;
    private readonly ISelectedState _selectedState;
    private readonly IElementCommands _elementCommands;
    private readonly IDialogService _dialogService;
    private readonly IFileCommands _fileCommands;
    private readonly ISetVariableLogic _setVariableLogic;
    private readonly IUiSettingsService _uiSettingsService;
    private readonly IUndoManager _undoManager;
    private readonly IEditCommands _editCommands;
    private readonly IReorderLogic _reorderLogic;
    private readonly IPluginManager _pluginManager;
    private readonly ISelectionHistory _selectionHistory;
    private readonly IModifierKeyState _modifierKeyState;
    private readonly INameVerifier _nameVerifier;
    private readonly IMessenger _messenger;


    public HotkeyManager(IGuiCommands guiCommands,
        ISelectedState selectedState,
        IElementCommands elementCommands,
        IDialogService dialogService,
        IFileCommands fileCommands,
        ISetVariableLogic setVariableLogic,
        IUiSettingsService uiSettingsService,
        ICopyPasteLogic copyPasteLogic,
        IUndoManager undoManager,
        IEditCommands editCommands,
        IReorderLogic reorderLogic,
        IPluginManager pluginManager,
        ISelectionHistory selectionHistory,
        IModifierKeyState modifierKeyState,
        IOperatingSystemInfo operatingSystemInfo,
        INameVerifier nameVerifier,
        IMessenger messenger)
    {
        KeyCombination ctrlY = KeyCombination.Ctrl(GumKey.Y);
        KeyCombination ctrlShiftZ = new KeyCombination { IsCtrlDown = true, IsShiftDown = true, Key = GumKey.Z };
        Redo = operatingSystemInfo.IsMacOS ? ctrlShiftZ : ctrlY;
        RedoAlt = operatingSystemInfo.IsMacOS ? ctrlY : ctrlShiftZ;
        Delete = KeyCombination.Pressed(operatingSystemInfo.IsMacOS ? GumKey.Back : GumKey.Delete);
        DeleteAlt = operatingSystemInfo.IsMacOS ? KeyCombination.Pressed(GumKey.Delete) : null;

        _positionsBeforeNudge = new Dictionary<InstanceSave, Vector2>();
        _nudgedStates = new Dictionary<ElementSave, (StateSave State, StateSaveCategory? Category, GestureStartState Start)>();
        _copyPasteLogic = copyPasteLogic;
        _guiCommands = guiCommands;
        _selectedState = selectedState;
        _elementCommands = elementCommands;
        _dialogService = dialogService;
        _fileCommands = fileCommands;
        _setVariableLogic = setVariableLogic;
        _uiSettingsService = uiSettingsService;
        _undoManager = undoManager;
        _editCommands = editCommands;
        _reorderLogic = reorderLogic;
        _pluginManager = pluginManager;
        _selectionHistory = selectionHistory;
        _modifierKeyState = modifierKeyState;
        _nameVerifier = nameVerifier;
        _messenger = messenger;
    }

    public bool IsPressedInControl(KeyCombination combo)
    {
        if (combo.IsCtrlDown && !_modifierKeyState.IsCtrlDown) return false;
        if (combo.IsShiftDown && !_modifierKeyState.IsShiftDown) return false;
        if (combo.IsAltDown && !_modifierKeyState.IsAltDown) return false;

        // Pre-existing behavior, preserved as-is: the live modifier-key read only ever reports the
        // held modifiers, never a key code, so a combo with Key set never actually matched here -
        // only combos with Key == null (checked purely by the modifier guards above) can return
        // true. Left as a known residual quirk rather than fixed here (Ruler.cs calls this with
        // NudgeUp/Down/Left/Right, which have Key set, so those calls always report "not pressed").
        return combo.Key == null;
    }

    #region App Wide Keys


    public bool PreviewKeyDownAppWide(GumKeyEventArgs e, bool enableEntireAppZoom, IUndoTarget? undoTarget)
    {
        return PreviewKeyDownAppWideInternal(e, enableEntireAppZoom, undoTarget);
    }

    public bool PreviewKeyDownAppWide(GumKeyEventArgs e, bool enableEntireAppZoom = true)
    {
        return PreviewKeyDownAppWideInternal(e, enableEntireAppZoom);
    }

    private bool PreviewKeyDownAppWideInternal(GumKeyEventArgs e, bool enableEntireAppZoom = true, IUndoTarget? undoTarget = null)
    {
        Action? match = true switch
        {
            _ when Search.IsPressed(e)  => _guiCommands.FocusSearch,
            _ when FocusVariableFilter.IsPressed(e) => _guiCommands.FocusVariableFilter,
            _ when RedoAlt.IsPressed(e) || Redo.IsPressed(e) => undoTarget != null ? undoTarget.PerformRedo : _undoManager.PerformRedo,
            _ when Undo.IsPressed(e) => undoTarget != null ? undoTarget.PerformUndo : _undoManager.PerformUndo,
            _ when NavigateBack.IsPressed(e) => _selectionHistory.NavigateBack,
            _ when NavigateForward.IsPressed(e) => _selectionHistory.NavigateForward,
            _ when ShowHotkeys.IsPressed(e) => _guiCommands.ShowHotkeys,
            _ when SaveAll.IsPressed(e) => _fileCommands.SaveAll,
            _ when ZoomDirection() is { } dir && enableEntireAppZoom => () => _uiSettingsService.BaseFontSize += dir,
            _ => null
        };

        if (match is not null)
        {
            e.Handled = true;
            _undoManager.FinishOpenGesture("shortcut");
            match.Invoke();
        }

        return match is not null;

        double? ZoomDirection() =>
            ZoomCameraIn.IsPressed(e) || ZoomCameraInAlternative.IsPressed(e) ? 1 :
            ZoomCameraOut.IsPressed(e) || ZoomCameraOutAlternative.IsPressed(e) ? -1 :
            null;
    }


    #endregion


    #region Element Tree View

    public void HandleKeyDownElementTreeView(GumKeyEventArgs e)
    {
        if (PreviewKeyDownAppWideInternal(e))
        {
            e.Handled = true;
            return;
        }

        HandleCopyCutPaste(e);
        HandleDelete(e);
        HandleReorder(e);
        TryHandleCtrlF(e);
        HandleGoToDefinition(e);
        HandleRename(e);
        HandleFocusSelection(e);
    }

    private void HandleFocusSelection(GumKeyEventArgs e)
    {
        if (FocusSelection.IsPressed(e))
        {
            _messenger.Send(ZoomCanvasToFitSelectionMessage.FocusOnSelection());
            e.Handled = true;
        }
    }

    private void HandleRename(GumKeyEventArgs e)
    {
        if(Rename.IsPressed(e))
        {
            if (_selectedState.SelectedInstance is { } locked && _selectedState.IsVariableLocked(locked, "Name"))
            {
                e.Handled = true;
            }
            else if(_selectedState.SelectedInstance is { } selectedInstance)
            {
                string oldName = selectedInstance.Name;
                GetUserStringOptions options = new()
                {
                    InitialValue = oldName,
                    PreSelect = true,
                    Validator = v =>
                        _nameVerifier.IsInstanceNameValid(v, selectedInstance, selectedInstance.ParentContainer, out string? whyNotValid)
                            ? null
                            : whyNotValid
                };
                
                if (_dialogService.GetUserString("Enter new name", "Rename Instance", options) is { } newName)
                {
                    selectedInstance.Name = newName;
                    _setVariableLogic.PropertyValueChanged("Name", oldName,
                        selectedInstance,
                        selectedInstance.ParentContainer?.DefaultState,
                        refresh: true,
                        recordUndo: true,
                        trySave: true);
                }
                e.Handled = true;
            }
            else if(_selectedState.SelectedElement is { } selectedElement and not StandardElementSave)
            {
                _dialogService.Show<RenameElementDialogViewModel>(vm =>
                {
                    vm.ElementSave = selectedElement;
                });
                e.Handled = true;
            }
            else if(_selectedState.SelectedBehavior is { } selectedBehavior)
            {
                _editCommands.AskToRenameBehavior(selectedBehavior);
                e.Handled = true;
            }
            else if(_selectedState.SelectedTreeNode is { } selectedTreeNode
                && (selectedTreeNode.IsScreensFolderTreeNode() || selectedTreeNode.IsComponentsFolderTreeNode()))
            {
                _dialogService.Show<RenameFolderDialogViewModel>(vm =>
                {
                    vm.FolderNode = selectedTreeNode;
                });
                e.Handled = true;
            }
        }
    }

    private void TryHandleCtrlF(GumKeyEventArgs e)
    {

        if(Search.IsPressed(e))
        {
            _guiCommands.FocusSearch();
            e.Handled = true;
        }
    }

    private void HandleReorder(GumKeyEventArgs e)
    {
        if(ReorderUp.IsPressed(e))
        {
            _reorderLogic.MoveSelectedInstanceBackward();
            e.Handled = true;
        }
        if(ReorderDown.IsPressed(e))
        {
            _reorderLogic.MoveSelectedInstanceForward();
            e.Handled = true;
        }
    }

    void HandleDelete(GumKeyEventArgs e)
    {
        if (this.IsDeletePressed(e))
        {
            _editCommands.DeleteSelection();

            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    void HandleGoToDefinition(GumKeyEventArgs e)
    {
        if (GoToDefinition.IsPressed(e))
        {
            DataTypes.ElementSave? elementToGoTo = null;
            if (_selectedState.SelectedInstance != null)
            {
                elementToGoTo = ObjectFinder.Self.GetElementSave(_selectedState.SelectedInstance);
            }
            else if (_selectedState.SelectedElement?.BaseType is { } baseType && !string.IsNullOrWhiteSpace(baseType))
            {
                elementToGoTo = ObjectFinder.Self.GetElementSave(baseType);
            }

            if (elementToGoTo != null)
            {
                _selectedState.SelectedElement = elementToGoTo;
            }
        }
    }

    void HandleCopyCutPaste(GumKeyEventArgs e)
    {
        if(Copy.IsPressed(e))
        {
            _copyPasteLogic.OnCopy(CopyType.InstanceOrElement);
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        if(Paste.IsPressed(e))
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            _copyPasteLogic.OnPaste(CopyType.InstanceOrElement);
        }
        if(Cut.IsPressed(e))
        {
            _copyPasteLogic.OnCut(CopyType.InstanceOrElement);
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        if(Duplicate.IsPressed(e))
        {
            _copyPasteLogic.OnDuplicate(CopyType.InstanceOrElement);
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    #endregion

    #region Wireframe Control

    public void HandleEditorKeyDown(GumKeyEventArgs e)
    {
        if (PreviewKeyDownAppWideInternal(e, enableEntireAppZoom: false))
        {
            e.Handled = true;
            return;
        }

        if (IsEditShortcut(e))
        {
            _undoManager.FinishOpenGesture("shortcut");
        }

        HandleCopyCutPaste(e);

        HandleDelete(e);
        // Up moves the control "up" in the tree view, but when you are in the wireframe
        // up should move it the opposite direction. We'll see how it goes...
        // Update - inverting is not a good idea because it will work differently when
        // dealing with stack layouts, and that's more complexity than I want to handle
        HandleReorder(e);

        HandleGoToDefinition(e);
        HandleFocusSelection(e);
    }

    // The keys HandleEditorKeyDown acts on. A modifier or Space alone leaves a drag or a held arrow key going.
    private bool IsEditShortcut(GumKeyEventArgs e) =>
        Copy.IsPressed(e) || Paste.IsPressed(e) || Cut.IsPressed(e) || Duplicate.IsPressed(e) || this.IsDeletePressed(e) ||
        ReorderUp.IsPressed(e) || ReorderDown.IsPressed(e) || GoToDefinition.IsPressed(e) || FocusSelection.IsPressed(e);

    public void HandleKeyUpWireframe() => FinishNudge();

    private void FinishNudge()
    {
        if (_isNudging)
        {
            _isNudging = false;
            _undoManager.ReleaseOpenGesture();
            // As at the end of a drag: the elements whose lines read the new position are saved in the same undo step.
            using (_undoManager.RequestLock())
            using (_fileCommands.BeginAutoSaveBatch())
            using (_pluginManager.BeginVariableSetBatch())
            {
                foreach ((InstanceSave instance, Vector2 before) in _positionsBeforeNudge)
                {
                    _elementCommands.RoundPositionMadeFractional(instance, before.X, before.Y);
                }
                foreach ((ElementSave element, (StateSave state, StateSaveCategory? category, GestureStartState start)) in _nudgedStates)
                {
                    if (start.RemoveVariablesAddedWithoutChange(state, category))
                    {
                        _guiCommands.RefreshStateTreeView();
                        _guiCommands.RefreshVariables(force: true);
                    }
                    _fileCommands.TryAutoSaveElement(element);
                    _setVariableLogic.ReactToChangedVariables(element, state, start.Before, refresh: true);
                }
            }
            _undoManager.RecordUndo();
            _nudgedStates.Clear();
            _positionsBeforeNudge.Clear();
        }
    }

    private void DropNudge()
    {
        _isNudging = false;
        _nudgedStates.Clear();
        _positionsBeforeNudge.Clear();
    }

    bool _isNudging;

    // The elements the nudge under way changed, each with the state it writes and what that held before; the selection can
    // hold instances of several.
    private readonly Dictionary<ElementSave, (StateSave State, StateSaveCategory? Category, GestureStartState Start)> _nudgedStates;

    // The X and Y of each instance the nudge under way moves.
    private readonly Dictionary<InstanceSave, Vector2> _positionsBeforeNudge;

    public bool ProcessCmdKeyWireframe(GumKey? key, bool isShiftDown, bool isCtrlDown, bool isAltDown)
    {
        GumKeyEventArgs e = new()
        {
            Key = key,
            IsShiftDown = isShiftDown,
            IsCtrlDown = isCtrlDown,
            IsAltDown = isAltDown
        };

        return HandleNudge(e);
    }

    private bool HandleNudge(GumKeyEventArgs e)
    {
        // Ctrl+arrow pans the camera and Alt+arrow reorders the selected instance elsewhere - neither
        // should also nudge the selection here, regardless of which key combo would otherwise match.
        if (e.IsCtrlDown || e.IsAltDown)
        {
            return false;
        }

        int nudgeX = 0;
        int nudgeY = 0;

        if (NudgeUp5.IsPressed(e)) nudgeY = -5;
        else if (NudgeDown5.IsPressed(e)) nudgeY = 5;
        else if (NudgeUp.IsPressed(e)) nudgeY = -1;
        else if (NudgeDown.IsPressed(e)) nudgeY = 1;

        if (NudgeRight5.IsPressed(e)) nudgeX = 5;
        else if (NudgeLeft5.IsPressed(e)) nudgeX = -5;
        else if (NudgeRight.IsPressed(e)) nudgeX = 1;
        else if (NudgeLeft.IsPressed(e)) nudgeX = -1;

        bool handled = false;

        if (nudgeX != 0 || nudgeY != 0)
        {
            if (!_isNudging)
            {
                // A mouse drag still going.
                _undoManager.FinishOpenGesture("arrow key");
            }
            List<NudgedObject> nudged = GetObjectsToNudge()
                .Select(item => WithMovement(item, nudgeX, nudgeY))
                .Where(item => item.MovesX || item.MovesY)
                .ToList();
            // The first press only: a held key repeats.
            if (!_isNudging)
            {
                SelectionEditLog.WriteMove("edit.nudge", _selectedState, _elementCommands);
            }
            if (nudged.Count == 0)
            {
                return false;
            }

            if (_isNudging)
            {
                _undoManager.ReleaseOpenGesture();
            }
            else
            {
                _isNudging = true;
                _undoManager.RecordState();
            }

            foreach (ElementSave element in nudged.Select(item => item.Element).OfType<ElementSave>())
            {
                // The selected category belongs to the selected element; another element is nudged in its Default state.
                bool isSelected = element == _selectedState.SelectedElement;
                StateSave? state = isSelected ? _selectedState.SelectedStateSave : element.DefaultState;
                StateSaveCategory? category = isSelected ? _selectedState.SelectedStateCategorySave : null;
                if (state != null && !_nudgedStates.ContainsKey(element))
                {
                    _nudgedStates.Add(element, (state, category, new GestureStartState(state, category)));
                }
            }
            foreach (NudgedObject item in nudged)
            {
                if (item.Instance != null)
                {
                    _positionsBeforeNudge.TryAdd(item.Instance, new Vector2(item.OldX, item.OldY));
                }
            }
            handled = true;
            using (_pluginManager.BeginVariableSetBatch())
            {
                _elementCommands.MoveSelectedObjectsBy(nudgeX, nudgeY);
                foreach ((ElementSave? element, InstanceSave? instance, float oldX, float oldY, bool movesX, bool movesY) in nudged)
                {
                    if (movesX)
                    {
                        _pluginManager.VariableSet(element, instance, "X", oldX);
                    }
                    if (movesY)
                    {
                        _pluginManager.VariableSet(element, instance, "Y", oldY);
                    }
                }
            }
            _undoManager.HoldOpenGesture("nudge", FinishNudge, DropNudge);
        }
        return handled;
    }

    private record struct NudgedObject(ElementSave? Element, InstanceSave? Instance, float OldX, float OldY,
        bool MovesX = false, bool MovesY = false);

    private NudgedObject WithMovement(NudgedObject item, int nudgeX, int nudgeY)
    {
        if (item.Instance == null)
        {
            return item with
            {
                MovesX = nudgeX != 0 && !_selectedState.IsVariableLocked(null, "X"),
                MovesY = nudgeY != 0 && !_selectedState.IsVariableLocked(null, "Y"),
            };
        }
        // Inside a rotated parent, a nudge along one axis of the screen can change the other variable or both.
        Vector2 change = _elementCommands.GetPositionChange(item.Instance, nudgeX, nudgeY);
        return item with { MovesX = change.X != 0, MovesY = change.Y != 0 };
    }

    /// <summary>
    /// What an arrow key moves: the selected instances that can move, each with its own element, or the
    /// selected element when no instance is selected.
    /// </summary>
    private List<NudgedObject> GetObjectsToNudge()
    {
        List<InstanceSave> instances = _selectedState.SelectedInstances.ToList();
        if (instances.Count == 0 && _selectedState.SelectedInstance is { } onlyInstance)
        {
            instances.Add(onlyInstance);
        }
        if (instances.Count == 0)
        {
            return new List<NudgedObject> { new NudgedObject(_selectedState.SelectedElement, null, 0, 0) };
        }

        List<NudgedObject> toReturn = new List<NudgedObject>();
        foreach (InstanceSave instance in instances)
        {
            // A behavior's instance has no element and no position, and one whose type is missing has no X or Y.
            if (!instance.Locked &&
                instance.ParentContainer is { } element &&
                instance.GetValueFromThisOrBase(element, "X") is float x &&
                instance.GetValueFromThisOrBase(element, "Y") is float y)
            {
                toReturn.Add(new NudgedObject(element, instance, x, y));
            }
        }
        return toReturn;
    }


    #endregion
}