using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Input;
using Gum.Managers;
using Gum.PropertyGridHelpers;
using Gum.ToolStates;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math;
using RenderingLibrary.Math.Geometry;
using System.Collections.Generic;
using System.Linq;
using MathHelper = ToolsUtilitiesStandard.Helpers.MathHelper;
using Vector2 = System.Numerics.Vector2;
using Color = System.Drawing.Color;
using Matrix = System.Numerics.Matrix4x4;
using System;
using Gum.ToolCommands;
using Gum.Services;
using Gum.Commands;
using Gum.Undo;
using Gum.Wireframe.Editors.Handlers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Wireframe.Editors.Visuals;

namespace Gum.Wireframe.Editors;

/// <summary>
/// Editor which includes ability to move, resize, and rotate an object.
/// </summary>
public class StandardWireframeEditor : WireframeEditor
{
    #region Fields/Properties

    ResizeHandlesVisual _resizeHandlesVisual;
    ResizeInputHandler _resizeInputHandler;
    RotationInputHandler _rotationInputHandler;
    RotationHandleVisual _rotationHandleVisual;
    LockedSelectionVisual _lockedSelectionVisual;
    HiddenSizeSelectionVisual _hiddenSizeSelectionVisual;

    List<GraphicalUiElement> selectedObjects =
        new List<GraphicalUiElement>();

    DimensionDisplayVisual widthDimensionDisplay;
    DimensionDisplayVisual heightDimensionDisplay;
    GradientGuideVisual _gradientGuideVisual;


    private readonly EditHandleRestrictions _editHandleRestrictions;
    private readonly IElementCommands _elementCommands;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly IVariableInCategoryPropagationLogic _variableInCategoryPropagationLogic;

    public InputLibrary.Cursor Cursor
    {
        get
        {
            return InputLibrary.Cursor.Self;
        }
    }

    public override bool HasCursorOverHandles
    {
        get
        {
            var cursor = InputLibrary.Cursor.Self;
            float worldX = cursor.GetWorldX();
            float worldY = cursor.GetWorldY();

            if (_resizeInputHandler.HasCursorOver(worldX, worldY))
            {
                return true;
            }
            else if(_rotationInputHandler.HasCursorOver(worldX, worldY))
            {
                return true;
            }
            return false;
        }
    }

    #endregion

    public StandardWireframeEditor(Layer layer,
        Color lineColor,
        Color textColor,
        global::Gum.Managers.IHotkeyManager hotkeyManager,
        ISelectionManager selectionManager,
        ISelectedState selectedState,
        IElementCommands elementCommands,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        ISetVariableLogic setVariableLogic,
        IUndoManager undoManager,
        IVariableInCategoryPropagationLogic variableInCategoryPropagationLogic,
        IWireframeObjectManager wireframeObjectManager,
        IUiSettingsService uiSettingsService,
        Camera camera,
        IGumCursorState cursor,
        IToolFontService toolFontService,
        IPluginManager pluginManager,
        ICanvasDisplayScale displayScale,
        IProjectRestrictions projectRestrictions,
        IVariableHighlightState variableHighlightState)
        : base(
              hotkeyManager,
              selectionManager,
              selectedState,
              elementCommands,
              guiCommands,
              fileCommands,
              setVariableLogic,
              undoManager,
              variableInCategoryPropagationLogic,
              wireframeObjectManager,
              uiSettingsService,
              layer,
              lineColor,
              textColor,
              camera,
              cursor,
              pluginManager,
              displayScale)
    {
        _editHandleRestrictions = new EditHandleRestrictions(projectRestrictions);
        _elementCommands = elementCommands;
        _wireframeObjectManager = wireframeObjectManager;
        _variableInCategoryPropagationLogic = variableInCategoryPropagationLogic;

        _resizeHandlesVisual = new ResizeHandlesVisual(_context, lineColor);
        _resizeHandlesVisual.ShowOrigin = true;

        _lockedSelectionVisual = new LockedSelectionVisual(_context, lineColor);
        _hiddenSizeSelectionVisual = new HiddenSizeSelectionVisual(_context, lineColor, ObjectFinder.Self);

        _resizeInputHandler = new ResizeInputHandler(_context, _resizeHandlesVisual);

        _rotationHandleVisual = new RotationHandleVisual(_context, Color.Yellow);
        _rotationInputHandler = new RotationInputHandler(_context, _rotationHandleVisual);

        VariableHighlightMatcher highlightMatcher = new VariableHighlightMatcher(variableHighlightState);
        widthDimensionDisplay = new DimensionDisplayVisual(_context, WidthOrHeight.Width, _resizeInputHandler, toolFontService, highlightMatcher);
        heightDimensionDisplay = new DimensionDisplayVisual(_context, WidthOrHeight.Height, _resizeInputHandler, toolFontService, highlightMatcher);
        _gradientGuideVisual = new GradientGuideVisual(_context, toolFontService, highlightMatcher);

        // Register handlers and visuals with base class
        // Handlers will be checked in priority order (Rotation=100, Resize=90, Move=80)
        _inputHandlers.Add(_rotationInputHandler);
        _inputHandlers.Add(_resizeInputHandler);
        _inputHandlers.Add(_moveInputHandler); // From base class

        _visuals.Add(_resizeHandlesVisual);
        _visuals.Add(_rotationHandleVisual);
        _visuals.Add(_lockedSelectionVisual);
        _visuals.Add(_hiddenSizeSelectionVisual);
        _visuals.Add(widthDimensionDisplay);
        _visuals.Add(heightDimensionDisplay);
        _visuals.Add(_gradientGuideVisual);
    }

    #region Activity

    protected override bool ShouldProcessActivity(ICollection<GraphicalUiElement> selectedObjects)
    {
        return selectedObjects.Count != 0
            && _context.SelectedState.SelectedStateSave != null
            && _context.SelectedState.CustomCurrentStateSave == null;
    }

    protected override void OnActivityComplete(ICollection<GraphicalUiElement> selectedObjects)
    {
        bool shouldSkip = selectedObjects.Any(item => item.Tag is ScreenSave);

        if (!shouldSkip)
        {
            UpdateLockedVariables(selectedObjects);
        }
    }

    private void UpdateLockedVariables(ICollection<GraphicalUiElement> selectedObjects)
    {
        var item = selectedObjects.FirstOrDefault();

        _context.IsXMovementEnabled = true;
        _context.IsYMovementEnabled = true;
        _context.IsWidthChangeEnabled = true;
        _context.IsHeightChangeEnabled = true;
        _context.IsRotationEnabled = true;


        if (item == null) return;

        var tag = item.Tag;

        RecursiveVariableFinder? rfv = null;

        if (tag is InstanceSave { ParentContainer: { } instanceContainer } instance)
        {
            rfv = new RecursiveVariableFinder(instance, instanceContainer);
        }
        if(tag is ElementSave element)
        {
            // SelectedStateSave is null when a category node is selected (no state to check)
            var selectedStateSave = _context.SelectedState.SelectedStateSave;
            if(selectedStateSave != null)
            {
                rfv = new RecursiveVariableFinder(selectedStateSave);
            }
        }

        _editHandleRestrictions.Apply(_context, tag);
        _resizeHandlesVisual.ShowOrigin = _editHandleRestrictions.GetShouldShowOrigin(tag);
        _resizeHandlesVisual.ShowXOffsetLine = _editHandleRestrictions.GetShouldShowXOffsetLine(tag);
        _resizeHandlesVisual.ShowYOffsetLine = _editHandleRestrictions.GetShouldShowYOffsetLine(tag);

        var variableReferences = rfv?.GetVariableList("VariableReferences");

        if(variableReferences != null)
        {
            var list = variableReferences.ValueAsIList;

            foreach (string variableReference in list)
            {
                var split = variableReference.Split('=', 2);

                if(split.Length == 2)
                {
                    var variable = split[0].Trim();

                    if(variable == "X")
                    {
                        _context.IsXMovementEnabled = false;
                    }
                    if(variable == "Y")
                    {
                        _context.IsYMovementEnabled = false;

                    }
                    if (variable == "Width")
                    {
                        _context.IsWidthChangeEnabled = false;
                    }
                    if (variable == "Height")
                    {
                        _context.IsHeightChangeEnabled = false;
                    }
                    if (variable == "Rotation")
                    {
                        _context.IsRotationEnabled = false;
                    }
                }
            }
        }

        if (tag is InstanceSave instanceSave)
        {
            var instanceElement = ObjectFinder.Self.GetElementSave(instanceSave);
            if (instanceElement != null)
            {
                if (ObjectFinder.Self.IsVariableHiddenRecursively(instanceElement, "X"))
                    _context.IsXMovementEnabled = false;
                if (ObjectFinder.Self.IsVariableHiddenRecursively(instanceElement, "Y"))
                    _context.IsYMovementEnabled = false;
                if (ObjectFinder.Self.IsVariableHiddenRecursively(instanceElement, "Width"))
                    _context.IsWidthChangeEnabled = false;
                if (ObjectFinder.Self.IsVariableHiddenRecursively(instanceElement, "Height"))
                    _context.IsHeightChangeEnabled = false;
                if (ObjectFinder.Self.IsVariableHiddenRecursively(instanceElement, "Rotation"))
                    _context.IsRotationEnabled = false;
            }
        }
    }


    #endregion

    #region Update To

    public override void UpdateToSelection(ICollection<GraphicalUiElement> selectedObjects)
    {
        this.selectedObjects.Clear();
        this.selectedObjects.AddRange(selectedObjects);

        UpdateLockedVariables(selectedObjects);

        // Base class handles updating context, visuals, and handlers
        base.UpdateToSelection(selectedObjects);
    }

    #endregion



}
