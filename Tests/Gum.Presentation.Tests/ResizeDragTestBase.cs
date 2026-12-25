using System;
using System.Collections.Generic;
using System.Linq;
using EditorTabPlugin_XNA.Utilities;
using Gum.Commands;
using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Input;
using Gum.Managers;
using Gum.Plugins;
using Gum.PropertyGridHelpers;
using Gum.ProjectServices.Editing;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Wireframe;
using Gum.Wireframe.Editors;
using Gum.Wireframe.Editors.Handlers;
using Gum.Wireframe.Editors.Visuals;
using Moq;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>Drags a resize handle of objects in <see cref="_root"/> through the real layout and the real <see cref="ElementCommands"/>.</summary>
public abstract class ResizeDragTestBase : BaseTestClass
{
    private protected readonly float _fontScale = GraphicalUiElement.GlobalFontScale;
    private protected readonly ISystemManagers? _systemManagers = ISystemManagers.Default;
    private protected readonly Camera _camera = new Camera();
    private protected readonly ScreenSave _screen = new ScreenSave { Name = "Screen" };
    private protected readonly StateSave _state;
    private protected readonly GraphicalUiElement _root = new GraphicalUiElement(new InvisibleRenderable()) { Width = 200, Height = 150 };
    private protected readonly List<InstanceSave> _instances = new List<InstanceSave>();
    private protected readonly List<GraphicalUiElement> _visuals = new List<GraphicalUiElement>();
    private protected readonly Mock<IWireframeObjectManager> _wireframe = new Mock<IWireframeObjectManager>();
    private protected readonly Mock<IGumCursorState> _cursor = new Mock<IGumCursorState>();
    private protected readonly Mock<ISelectionManager> _selection = new Mock<ISelectionManager>();
    private protected bool _isResizeFromCenterHeld;
    private protected bool _isKeepAspectRatioHeld;
    private protected bool _restrictToUnitValues;
    private protected bool _isXMovementEnabled = true;
    private protected bool _isYMovementEnabled = true;
    /// <summary>Whether the handles go around the objects, so that several objects share the drag by their sizes. Otherwise each takes all of it.</summary>
    private protected bool _haveHandlesSize;

    protected ResizeDragTestBase()
    {
        _state = new StateSave { Name = "Default", ParentContainer = _screen };
        _screen.States.Add(_state);
        StandardElementSave container = new StandardElementSave { Name = "Container" };
        container.States.Add(new StateSave { Name = "Default", ParentContainer = container });
        GumProjectSave project = new GumProjectSave();
        project.StandardElements.Add(container);
        project.Screens.Add(_screen);
        ObjectFinder.Self.GumProjectSave = project;
        _wireframe.SetupGet(wireframe => wireframe.RootGue).Returns(_root);
        // The layout reads the zoom for ScreenPixel here.
        ISystemManagers.Default = Mock.Of<ISystemManagers>(managers => managers.Renderer == Mock.Of<IRenderer>(renderer => renderer.Camera == _camera));
    }

    public override void Dispose()
    {
        GraphicalUiElement.GlobalFontScale = _fontScale;
        ISystemManagers.Default = _systemManagers!;
        base.Dispose();
    }

    private protected float Stored(string name) => (float)_state.GetValue(name)!;

    private protected void Clear()
    {
        _root.Children.Clear();
        _instances.Clear();
        _visuals.Clear();
        _screen.Instances.Clear();
        _state.Variables.Clear();
    }

    private protected void Add(string name, DimensionUnitType units, float x, float y, float width, float height, float contentWidth, float contentHeight,
        HorizontalAlignment xOrigin = HorizontalAlignment.Left, VerticalAlignment yOrigin = VerticalAlignment.Top, GraphicalUiElement? parent = null)
    {
        InstanceSave instance = new InstanceSave { Name = name, BaseType = "Container", ParentContainer = _screen };
        _screen.Instances.Add(instance);
        _instances.Add(instance);
        foreach ((string variable, object value) in new (string, object)[]
        {
            ("X", x), ("Y", y), ("Width", width), ("Height", height),
            ("WidthUnits", units), ("HeightUnits", units), ("XOrigin", xOrigin), ("YOrigin", yOrigin),
        })
        {
            _state.Variables.Add(new VariableSave { Name = $"{name}.{variable}", Value = value, Type = value.GetType().Name, SetsValue = true });
        }

        GraphicalUiElement visual = new GraphicalUiElement(new InvisibleRenderable())
        {
            Name = name, Tag = instance, X = x, Y = y, Width = width, Height = height,
            WidthUnits = units, HeightUnits = units, XOrigin = xOrigin, YOrigin = yOrigin,
        };
        visual.Children.Add(new GraphicalUiElement(new InvisibleRenderable()) { Width = contentWidth, Height = contentHeight });
        (parent ?? _root).Children.Add(visual);
        _visuals.Add(visual);
        _wireframe.Setup(wireframe => wireframe.GetRepresentation(instance, It.IsAny<List<ElementWithState>?>())).Returns(visual);
    }

    /// <summary>A parent for <see cref="Add"/> that the project knows nothing about.</summary>
    private protected static GraphicalUiElement AddParent(GraphicalUiElement parent, float x, float y, float width, float height, float rotation, bool isFlipped = false)
    {
        GraphicalUiElement visual = new GraphicalUiElement(new InvisibleRenderable())
        {
            X = x, Y = y, Width = width, Height = height, Rotation = rotation, FlipHorizontal = isFlipped,
        };
        parent.Children.Add(visual);
        return visual;
    }

    private protected void SetRotation(string name, float rotation)
    {
        _state.SetValue($"{name}.Rotation", rotation, "float");
        _visuals.Single(visual => visual.Name == name).Rotation = rotation;
    }

    private protected void SetPositionUnits(string name, PositionUnitType xUnits, PositionUnitType yUnits)
    {
        _state.SetValue($"{name}.XUnits", xUnits, nameof(PositionUnitType));
        _state.SetValue($"{name}.YUnits", yUnits, nameof(PositionUnitType));
        GraphicalUiElement visual = _visuals.Single(visual => visual.Name == name);
        visual.XUnits = UnitConverter.ConvertToGeneralUnit(xUnits);
        visual.YUnits = UnitConverter.ConvertToGeneralUnit(yUnits);
    }

    private protected void Drag(ResizeSide side, params (float X, float Y)[] offsets) => Drag(snapToGrid: true, side, offsets);

    private protected void Drag(bool snapToGrid, ResizeSide side, params (float X, float Y)[] offsets) => Drag(snapToGrid, side, offsets, () => { });

    /// <summary>Drags the handle through <paramref name="offsets"/>, each relative to the push, and releases.</summary>
    private protected void Drag(bool snapToGrid, ResizeSide side, (float X, float Y)[] offsets, Action afterStep, float startX = 0, float startY = 0)
    {
        Mock<ISelectedState> selectedState = new Mock<ISelectedState>();
        selectedState.SetupGet(selected => selected.SelectedElement).Returns(_screen);
        selectedState.SetupGet(selected => selected.SelectedStateSave).Returns(_state);
        selectedState.SetupGet(selected => selected.CustomCurrentStateSave).Returns((StateSave?)null);
        selectedState.SetupGet(selected => selected.SelectedInstances).Returns(_instances);
        selectedState.SetupGet(selected => selected.SelectedInstance).Returns(_instances[0]);
        selectedState.SetupGet(selected => selected.SelectedIpso).Returns(_visuals[0]);
        selectedState.Setup(selected => selected.GetTopLevelElementStack())
            .Returns(() => new List<ElementWithState> { new ElementWithState(_screen) });

        Mock<IResizeHandlesVisual> handles = new Mock<IResizeHandlesVisual>();
        handles.SetupGet(visual => visual.Visible).Returns(true);
        // The real ones are only measured when updated, not while the objects change one after another.
        (float Width, float Height) handlesSize = GetHandlesSize();
        handles.Setup(visual => visual.Update()).Callback(() => handlesSize = GetHandlesSize());
        handles.SetupGet(visual => visual.HandlesWidth).Returns(() => handlesSize.Width);
        handles.SetupGet(visual => visual.HandlesHeight).Returns(() => handlesSize.Height);
        handles.Setup(visual => visual.GetSideOver(It.IsAny<float>(), It.IsAny<float>())).Returns(side);
        _selection.SetupGet(manager => manager.HasSelection).Returns(true);
        _selection.SetupGet(manager => manager.SelectedGues).Returns(_visuals);
        KeyCombination alt = KeyCombination.Alt();
        KeyCombination shift = KeyCombination.Shift();
        Mock<IHotkeyManager> hotkeys = new Mock<IHotkeyManager>();
        hotkeys.SetupGet(keys => keys.ResizeFromCenter).Returns(alt);
        hotkeys.SetupGet(keys => keys.LockMovementToAxis).Returns(shift);
        hotkeys.Setup(keys => keys.IsPressedInControl(alt)).Returns(() => _isResizeFromCenterHeld);
        hotkeys.Setup(keys => keys.IsPressedInControl(shift)).Returns(() => _isKeepAspectRatioHeld);

        ElementCommands elementCommands = new ElementCommands(selectedState.Object, Mock.Of<IGuiCommands>(), Mock.Of<IFileCommands>(),
            Mock.Of<IVariableInCategoryPropagationLogic>(), _wireframe.Object, Mock.Of<IPluginManager>(),
            Mock.Of<IProjectManager>(manager => manager.GumProjectSave == ObjectFinder.Self.GumProjectSave),
            Mock.Of<IProjectState>(), new InstanceCreationLogic(), new StateCreationLogic(), new ExposedNameSync(), new CategoryVariablePropagator(),
            new VariableReferenceCascade());
        EditorContext context = EditorContextTestHelper.Create(selectedState: selectedState.Object, selectionManager: _selection.Object, hotkeyManager: hotkeys.Object,
            wireframeObjectManager: _wireframe.Object, cursor: _cursor.Object, camera: _camera, elementCommands: elementCommands);
        context.SnapToGrid = snapToGrid;
        context.GridSize = 16;
        context.RestrictToUnitValues = _restrictToUnitValues;
        context.IsXMovementEnabled = _isXMovementEnabled;
        context.IsYMovementEnabled = _isYMovementEnabled;
        ResizeInputHandler handler = new ResizeInputHandler(context, handles.Object);

        (float x, float y) = (startX, startY);
        _cursor.SetupGet(cursor => cursor.X).Returns(() => x);
        _cursor.SetupGet(cursor => cursor.Y).Returns(() => y);
        _cursor.SetupGet(cursor => cursor.PrimaryDown).Returns(true);
        _cursor.SetupGet(cursor => cursor.PrimaryPush).Returns(true);
        handler.UpdateHover(x, y);
        context.GrabbedState.HandlePush();
        handler.HandlePush(x, y).ShouldBeTrue();
        _cursor.SetupGet(cursor => cursor.PrimaryPush).Returns(false);
        foreach ((float offsetX, float offsetY) in offsets)
        {
            _cursor.SetupGet(cursor => cursor.XChange).Returns(startX + offsetX - x);
            _cursor.SetupGet(cursor => cursor.YChange).Returns(startY + offsetY - y);
            (x, y) = (startX + offsetX, startY + offsetY);
            handler.HandleDrag();
            afterStep();
        }
        handler.HandleRelease();
    }
    // As the real handles measure it.
    private (float Width, float Height) GetHandlesSize()
    {
        if (!_haveHandlesSize)
        {
            return (0, 0);
        }
        if (_visuals.Count == 1)
        {
            (float left, float top, float right, float bottom) = ((IRenderableIpso)_visuals[0]).GetBounds();
            return (right - left, bottom - top);
        }
        SelectionBox box = SelectionBox.Of(_visuals);
        return (box.Width, box.Height);
    }
}
