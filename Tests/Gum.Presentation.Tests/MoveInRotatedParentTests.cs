using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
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
using Gum.Undo;
using Gum.Wireframe;
using Gum.Wireframe.Editors;
using Gum.Wireframe.Editors.Handlers;
using Moq;
using Moq.AutoMock;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// Moves objects inside rotated parents with a drag and with the arrow keys, through the real layout (#9712). Kid is in
/// Panel, which is rotated; Other is in Flat, which is not.
/// </summary>
public class MoveInRotatedParentTests : BaseTestClass
{
    private readonly ScreenSave _screen = new ScreenSave { Name = "Screen" };
    private readonly StateSave _state;
    private readonly GumProjectSave _project = new GumProjectSave();
    private readonly GraphicalUiElement _root = new GraphicalUiElement(new InvisibleRenderable()) { Width = 800, Height = 600 };
    private readonly Dictionary<string, GraphicalUiElement> _visuals = new Dictionary<string, GraphicalUiElement>();
    private readonly Mock<IWireframeObjectManager> _wireframe = new Mock<IWireframeObjectManager>();
    private readonly Mock<ISelectedState> _selectedState = new Mock<ISelectedState>();
    private readonly Mock<IPluginManager> _pluginManager = new Mock<IPluginManager>();
    private readonly Mock<IHotkeyManager> _heldKeys = new Mock<IHotkeyManager>();
    private readonly Camera _camera = new Camera();
    private readonly ElementCommands _elementCommands;

    public MoveInRotatedParentTests()
    {
        _state = new StateSave { Name = "Default", ParentContainer = _screen };
        _screen.States.Add(_state);
        StandardElementSave container = new StandardElementSave { Name = "Container" };
        container.States.Add(new StateSave { Name = "Default", ParentContainer = container });
        _project.StandardElements.Add(container);
        _project.Screens.Add(_screen);
        ObjectFinder.Self.GumProjectSave = _project;

        _wireframe.SetupGet(wireframe => wireframe.RootGue).Returns(_root);
        _pluginManager.Setup(plugins => plugins.CreateGraphicalUiElement(_screen)).Returns(CreateScreenVisual);
        _selectedState.SetupGet(selected => selected.SelectedElement).Returns(_screen);
        _selectedState.SetupGet(selected => selected.SelectedStateSave).Returns(_state);
        _selectedState.SetupGet(selected => selected.CustomCurrentStateSave).Returns((StateSave?)null);
        Mock<IProjectManager> projectManager = new Mock<IProjectManager>();
        projectManager.SetupGet(manager => manager.GumProjectSave).Returns(_project);
        _elementCommands = new ElementCommands(_selectedState.Object, Mock.Of<IGuiCommands>(), Mock.Of<IFileCommands>(),
            Mock.Of<IVariableInCategoryPropagationLogic>(), _wireframe.Object, _pluginManager.Object, projectManager.Object,
            Mock.Of<IProjectState>(), new InstanceCreationLogic(), new StateCreationLogic(), new ExposedNameSync(), new CategoryVariablePropagator(),
            new VariableReferenceCascade());
    }

    #region Arrow keys

    [Theory]
    [InlineData(0, 1, 0, 11, 20)]
    [InlineData(90, 1, 0, 10, 21)]
    [InlineData(90, 0, 5, 5, 20)]
    [InlineData(180, 1, 0, 9, 20)]
    [InlineData(270, 1, 0, 10, 19)]
    [InlineData(-90, 5, 0, 10, 15)]
    [InlineData(450, 1, 0, 10, 21)]
    public void Nudge_AtARightAngle_FollowsTheScreenInWholeNumbers(float rotation, float x, float y, float expectedX, float expectedY)
    {
        AddPanelAndKid(rotation);
        Select("Kid");
        Vector2 start = OnCanvas("Kid");

        _elementCommands.MoveSelectedObjectsBy(x, y).ShouldBeTrue();

        (Stored("Kid.X"), Stored("Kid.Y")).ShouldBe((expectedX, expectedY));
        ShouldBeAt("Kid", start + new Vector2(x, y));
    }

    [Fact]
    public void Nudge_AtAnotherAngle_FollowsTheScreenAndKeepsTheFractions()
    {
        AddPanelAndKid(rotation: 10);
        Select("Kid");
        Vector2 start = OnCanvas("Kid");

        for (int i = 0; i < 20; i++)
        {
            _elementCommands.MoveSelectedObjectsBy(1, 0);
        }

        Stored("Kid.X").ShouldBe(10 + 20 * MathF.Cos(MathF.PI / 18), tolerance: .001);
        ShouldBeAt("Kid", start + new Vector2(20, 0));
    }

    [Fact]
    public void Nudge_WithDifferentParents_TurnsEachIntoItsOwn()
    {
        AddPanelAndKid(rotation: 90);
        AddFlatAndOther();
        Select("Kid", "Other");

        _elementCommands.MoveSelectedObjectsBy(5, 0);

        (Stored("Kid.X"), Stored("Kid.Y")).ShouldBe((10, 25));
        (Stored("Other.X"), Stored("Other.Y")).ShouldBe((35, 40));
    }

    // The canvas shows another element, so the visual comes from the plugin manager.
    [Fact]
    public void Nudge_InAnElementTheCanvasDoesNotShow_FollowsTheScreen()
    {
        AddPanelAndKid(rotation: 90);
        _state.SetValue("Kid.Parent", "Panel", "string");
        Select("Kid");
        _selectedState.SetupGet(selected => selected.SelectedElement).Returns(new ScreenSave { Name = "Shown" });

        _elementCommands.MoveSelectedInstancesOffCanvasBy(5, 0).ShouldBeTrue();

        (Stored("Kid.X"), Stored("Kid.Y")).ShouldBe((10, 25));
    }

    // Right on the screen is Y here, so Y is the variable that is reported as set.
    [Fact]
    public void ArrowKey_ReportsTheVariableThatChanged()
    {
        AddPanelAndKid(rotation: 90);
        Select("Kid");
        HotkeyManager hotkeys = CreateHotkeyManager();

        hotkeys.ProcessCmdKeyWireframe(GumKey.Right, isShiftDown: false, isCtrlDown: false, isAltDown: false).ShouldBeTrue();

        InstanceSave kid = _screen.GetInstance("Kid")!;
        _pluginManager.Verify(plugins => plugins.VariableSet(_screen, kid, "Y", 20f, true), Times.Once);
        _pluginManager.Verify(plugins => plugins.VariableSet(_screen, kid, "X", It.IsAny<object?>(), It.IsAny<bool>()), Times.Never);
    }

    /// <summary>Rounded when the key is let go, so a held key still follows the screen.</summary>
    [Theory]
    [InlineData(true, 10, 20, 30, 17)]
    [InlineData(false, 10, 20, 29.696f, 16.527f)]
    [InlineData(true, 10.4f, 20, 30.096f, 17)]
    public void ArrowKey_WithRestrictToUnitValues_RoundsWhatItMadeFractional(bool isRestricted, float x, float y, float expectedX, float expectedY)
    {
        AddPanelAndKid(rotation: -10, x, y);
        _project.RestrictToUnitValues = isRestricted;
        Select("Kid");
        HotkeyManager hotkeys = CreateHotkeyManager();

        for (int i = 0; i < 20; i++)
        {
            hotkeys.ProcessCmdKeyWireframe(GumKey.Right, isShiftDown: false, isCtrlDown: false, isAltDown: false);
        }
        hotkeys.HandleKeyUpWireframe();

        Stored("Kid.X").ShouldBe(expectedX, tolerance: .001);
        Stored("Kid.Y").ShouldBe(expectedY, tolerance: .001);
        _visuals["Kid"].Y.ShouldBe(Stored("Kid.Y"));
    }

    // Nothing here is rotated, so the fraction was there before.
    [Fact]
    public void ArrowKey_WithRestrictToUnitValuesAndNoRotation_KeepsAnOlderFraction()
    {
        AddPanelAndKid(rotation: 0, x: 10.4f);
        _project.RestrictToUnitValues = true;
        Select("Kid");
        HotkeyManager hotkeys = CreateHotkeyManager();

        hotkeys.ProcessCmdKeyWireframe(GumKey.Right, isShiftDown: false, isCtrlDown: false, isAltDown: false);
        hotkeys.HandleKeyUpWireframe();

        Stored("Kid.X").ShouldBe(11.4f);
    }

    #endregion

    #region Drag

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    [InlineData(30)]
    [InlineData(-137)]
    public void Drag_InManySteps_EndsWhereOneStepDoes(float rotation)
    {
        AddPanelAndKid(rotation);
        Select("Kid");
        Vector2 start = OnCanvas("Kid");

        Drag(Enumerable.Range(1, 20).Select(step => new Vector2(step * 7, step * 3)).ToArray());

        ShouldBeAt("Kid", start + new Vector2(140, 60));
        Vector2 stepped = new Vector2(Stored("Kid.X"), Stored("Kid.Y"));

        _state.SetValue("Kid.X", 10f, "float");
        _state.SetValue("Kid.Y", 20f, "float");
        (_visuals["Kid"].X, _visuals["Kid"].Y) = (10, 20);
        Drag(new Vector2(140, 60));

        Stored("Kid.X").ShouldBe(stepped.X, tolerance: .001);
        Stored("Kid.Y").ShouldBe(stepped.Y, tolerance: .001);
        if (rotation % 90 == 0)
        {
            stepped.ShouldBe(new Vector2(MathF.Round(stepped.X), MathF.Round(stepped.Y)));
        }
    }

    // Steps of 7 screen pixels are 7 thirds of a canvas pixel here, which add up to a little less than the whole.
    [Theory]
    [InlineData(90)]
    [InlineData(0)]
    public void Drag_InManySteps_OnAZoomedCanvas_EndsUnderTheCursor(float rotation)
    {
        _camera.Zoom = 3;
        AddPanelAndKid(rotation);
        Select("Kid");
        Vector2 start = OnCanvas("Kid");

        Drag(Enumerable.Range(1, 15).Select(step => new Vector2(step * 7, step * -7)).ToArray());

        ShouldBeAt("Kid", start + new Vector2(35, -35));
    }

    [Theory]
    [InlineData("Kid,Other")]
    [InlineData("Other,Kid")]
    public void Drag_WithDifferentParents_MovesBothWithTheCursor(string selection)
    {
        AddPanelAndKid(rotation: 90);
        AddFlatAndOther();
        Select(selection.Split(','));
        (Vector2 kid, Vector2 other) = (OnCanvas("Kid"), OnCanvas("Other"));

        Drag(new Vector2(12, 5), new Vector2(23, 9));

        ShouldBeAt("Kid", kid + new Vector2(23, 9));
        ShouldBeAt("Other", other + new Vector2(23, 9));
    }

    /// <summary>
    /// A line sets Panel's X or Y, so Panel makes only part of the movement and Kid the rest. Deep, which is in Kid, is then
    /// carried by both.
    /// </summary>
    [Theory]
    [InlineData(90, "X", "Panel,Kid")]
    [InlineData(90, "X", "Kid,Panel")]
    [InlineData(90, "Y", "Kid,Panel")]
    [InlineData(180, "X", "Kid,Panel")]
    [InlineData(30, "X", "Panel,Kid")]
    [InlineData(30, "Y", "Kid,Panel")]
    [InlineData(90, "X", "Deep,Kid,Panel")]
    [InlineData(30, "X", "Panel,Deep")]
    [InlineData(0, "X", "Kid,Panel")]
    public void Move_WithAParentALineHoldsAlongOneAxis_PutsEveryChildUnderTheCursor(float rotation, string heldVariable, string selection)
    {
        foreach (bool isDrag in new[] { true, false })
        {
            Clear();
            AddPanelAndKid(rotation);
            Add("Deep", "Kid", 5, 6, 20, 20, rotation: 0);
            Add("Mark", null, 300, 200, 5, 5, rotation: 0);
            _state.VariableLists.Add(new VariableListSave<string>
            {
                Name = "Panel.VariableReferences", Type = "string", Value = new List<string> { $"{heldVariable} = Mark.{heldVariable}" }
            });
            Select(selection.Split(','));
            Dictionary<string, Vector2> start = _visuals.Keys.ToDictionary(name => name, OnCanvas);

            if (isDrag)
            {
                Drag(new Vector2(12, 5), new Vector2(23, 9));
            }
            else
            {
                _elementCommands.MoveSelectedObjectsBy(23, 9);
            }

            ShouldBeAt("Panel", start["Panel"] + (heldVariable == "X" ? new Vector2(0, 9) : new Vector2(23, 0)));
            foreach (string child in selection.Split(',').Where(name => name != "Panel"))
            {
                ShouldBeAt(child, start[child] + new Vector2(23, 9));
            }
            (Stored("Deep.X"), Stored("Deep.Y")).ShouldBe(selection == "Panel,Deep" ? (Stored("Deep.X"), Stored("Deep.Y")) : (5, 6));
        }
    }

    // Y is what moves Kid along the screen's X here, and only X is locked.
    [Fact]
    public void Drag_WithTheChildsXLocked_StillMovesItAlongTheOtherAxis()
    {
        AddPanelAndKid(rotation: 90);
        Add("Mark", null, 10, 0, 5, 5, rotation: 0);
        _state.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Kid.VariableReferences", Type = "string", Value = new List<string> { "X = Mark.X" }
        });
        Select("Kid");
        Vector2 start = OnCanvas("Kid");

        Drag(context => context.IsXMovementEnabled = false, new Vector2(12, 5), new Vector2(23, 9));

        ShouldBeAt("Kid", start + new Vector2(23, 0));
    }

    [Theory]
    [InlineData(90)]
    [InlineData(30)]
    public void Drag_WithTheAxisLocked_KeepsToTheScreensAxisWhenItSwitches(float rotation)
    {
        AddPanelAndKid(rotation);
        Select("Kid");
        Vector2 start = OnCanvas("Kid");
        KeyCombination shift = KeyCombination.Shift();
        _heldKeys.SetupGet(keys => keys.LockMovementToAxis).Returns(shift);
        _heldKeys.Setup(keys => keys.IsPressedInControl(shift)).Returns(true);

        Drag(new Vector2(20, 7));
        ShouldBeAt("Kid", start + new Vector2(20, 0));
        Drag(new Vector2(20, 7), new Vector2(22, 40));
        ShouldBeAt("Kid", start + new Vector2(20, 40));
    }

    [Theory]
    [InlineData(90)]
    [InlineData(270)]
    [InlineData(30)]
    public void Drag_WithSnapToGrid_LandsOnTheGrid(float rotation)
    {
        AddPanelAndKid(rotation);
        Select("Kid");
        Vector2 start = OnCanvas("Kid");

        Drag(context => context.SnapToGrid = true, Enumerable.Range(1, 10).Select(step => new Vector2(step * 7, step * 3)).ToArray());

        Vector2 unsnapped = start + new Vector2(70, 30);
        ShouldBeAt("Kid", new Vector2(GridSnapper.Snap(unsnapped.X, 16), GridSnapper.Snap(unsnapped.Y, 16)));
    }

    /// <summary>
    /// A larger Y moves an object up with the inverted center unit, and a larger X moves it left in a flipped parent (#9737).
    /// </summary>
    [Theory]
    [InlineData(PositionUnitType.PixelsFromLeft, PositionUnitType.PixelsFromTop)]
    [InlineData(PositionUnitType.PixelsFromCenterX, PositionUnitType.PixelsFromCenterY)]
    [InlineData(PositionUnitType.PixelsFromRight, PositionUnitType.PixelsFromBottom)]
    [InlineData(PositionUnitType.PixelsFromCenterX, PositionUnitType.PixelsFromCenterYInverted)]
    [InlineData(PositionUnitType.PixelsFromLeft, PositionUnitType.PixelsFromBaseline)]
    public void Drag_WithSnapToGrid_InEveryPixelUnit_LandsOnTheGrid(PositionUnitType xUnits, PositionUnitType yUnits)
    {
        foreach (float rotation in new[] { 0f, 90, 30 })
        {
            foreach (bool isPanelFlipped in new[] { false, true })
            {
                foreach (float zoom in new[] { 1f, 2 })
                {
                    foreach (int steps in new[] { 1, 7 })
                    {
                        string context = $"rotation {rotation}, flipped {isPanelFlipped}, zoom {zoom}, {steps} steps";
                        Clear();
                        _camera.Zoom = zoom;
                        AddPanelAndKid(rotation, x: -11.6f, y: 8.4f);
                        SetUnits("Kid", xUnits, yUnits);
                        _visuals["Panel"].FlipHorizontal = isPanelFlipped;
                        Select("Kid");
                        Vector2 start = OnCanvas("Kid");

                        Drag(editor => editor.SnapToGrid = true,
                            Enumerable.Range(1, steps).Select(step => new Vector2(56, -77) * zoom * step / steps).ToArray());

                        Vector2 unsnapped = start + new Vector2(56, -77);
                        ShouldBeAt("Kid", new Vector2(GridSnapper.Snap(unsnapped.X, 16), GridSnapper.Snap(unsnapped.Y, 16)), context);
                        (_visuals["Kid"].X, _visuals["Kid"].Y).ShouldBe((Stored("Kid.X"), Stored("Kid.Y")), context);
                    }
                }
            }
        }
    }

    // Building an element to measure it is too slow for every step of a drag.
    [Fact]
    public void Drag_WithSnapToGridInAnElementTheCanvasDoesNotShow_LandsOnTheGridAndBuildsItOnlyAtTheEnd()
    {
        AddPanelAndKid(rotation: 90);
        _state.SetValue("Kid.Parent", "Panel", "string");
        ScreenSave shown = new ScreenSave { Name = "Shown" };
        StateSave shownState = new StateSave { Name = "Default", ParentContainer = shown };
        shown.States.Add(shownState);
        InstanceSave top = new InstanceSave { Name = "Top", BaseType = "Container", ParentContainer = shown };
        shown.Instances.Add(top);
        shownState.SetValue("Top.X", 0f, "float");
        shownState.SetValue("Top.Y", 0f, "float");
        GraphicalUiElement topVisual = new GraphicalUiElement(new InvisibleRenderable()) { Name = "Top", Tag = top };
        _visuals["Top"] = topVisual;
        _wireframe.Setup(wireframe => wireframe.GetRepresentation(top, It.IsAny<List<ElementWithState>?>())).Returns(topVisual);
        _selectedState.SetupGet(selected => selected.SelectedInstances).Returns(new List<InstanceSave> { top, _screen.GetInstance("Kid")! });
        _selectedState.SetupGet(selected => selected.SelectedInstance).Returns(top);
        _selectedState.SetupGet(selected => selected.SelectedElement).Returns(shown);
        _selectedState.SetupGet(selected => selected.SelectedStateSave).Returns(shownState);

        Drag(context => context.SnapToGrid = true, Enumerable.Range(1, 40).Select(step => new Vector2(step * 2, step)).ToArray());

        // From 320, 190 to 400, 230, next to the lines at 400 and 224: 80 right and 34 down.
        (Stored("Kid.X"), Stored("Kid.Y")).ShouldBe((-24, 100));
        _pluginManager.Verify(plugins => plugins.CreateGraphicalUiElement(_screen), Times.AtMost(10));
    }

    [Theory]
    [InlineData(90, "Kid", "Screen/Default: Kid (rotated parent: 1 right adds X 0, Y 1; 1 down adds X -1, Y 0)")]
    [InlineData(0, "Kid", "Screen/Default: Kid")]
    [InlineData(90, "Kid,Panel", "skipped Kid (moves with its selected parent); Screen/Default: Panel")]
    public void Drag_LogsHowTheMovementIsTurned(float rotation, string selection, string expected)
    {
        using CapturedToolLog log = new CapturedToolLog();
        AddPanelAndKid(rotation);
        Select(selection.Split(','));

        Drag(new Vector2(12, 5));

        log.Lines("edit.drag").ShouldHaveSingleItem().ShouldEndWith(expected);
    }

    #endregion

    private HotkeyManager CreateHotkeyManager()
    {
        AutoMocker mocker = new AutoMocker();
        mocker.Use(_selectedState.Object);
        mocker.Use<IElementCommands>(_elementCommands);
        mocker.Use(_pluginManager.Object);
        return mocker.CreateInstance<HotkeyManager>();
    }

    private float Stored(string name) => (float)_state.GetValue(name)!;

    private Vector2 OnCanvas(string name) => new Vector2(_visuals[name].AbsoluteX, _visuals[name].AbsoluteY);

    private void ShouldBeAt(string name, Vector2 expected, string context = "")
    {
        OnCanvas(name).X.ShouldBe(expected.X, tolerance: .002, $"{name}'s X on the canvas {context}");
        OnCanvas(name).Y.ShouldBe(expected.Y, tolerance: .002, $"{name}'s Y on the canvas {context}");
    }

    private void SetUnits(string name, PositionUnitType xUnits, PositionUnitType yUnits)
    {
        _state.SetValue($"{name}.XUnits", xUnits, nameof(PositionUnitType));
        _state.SetValue($"{name}.YUnits", yUnits, nameof(PositionUnitType));
        _visuals[name].XUnits = UnitConverter.ConvertToGeneralUnit(xUnits);
        _visuals[name].YUnits = UnitConverter.ConvertToGeneralUnit(yUnits);
    }

    private void Clear()
    {
        _root.Children.Clear();
        _visuals.Clear();
        _screen.Instances.Clear();
        _state.Variables.Clear();
        _state.VariableLists.Clear();
    }

    private void AddPanelAndKid(float rotation, float x = 10, float y = 20)
    {
        Add("Panel", null, 300, 200, 200, 150, rotation);
        Add("Kid", "Panel", x, y, 60, 60, rotation: 0);
    }

    private void AddFlatAndOther()
    {
        Add("Flat", null, 500, 300, 100, 100, rotation: 0);
        Add("Other", "Flat", 30, 40, 20, 20, rotation: 0);
    }

    private void Add(string name, string? parent, float x, float y, float width, float height, float rotation)
    {
        InstanceSave instance = new InstanceSave { Name = name, BaseType = "Container", ParentContainer = _screen };
        _screen.Instances.Add(instance);
        foreach ((string variable, float value) in new[] { ("X", x), ("Y", y), ("Width", width), ("Height", height), ("Rotation", rotation) })
        {
            _state.SetValue($"{name}.{variable}", value, "float");
        }
        _state.SetValue($"{name}.XUnits", PositionUnitType.PixelsFromLeft, nameof(PositionUnitType));
        _state.SetValue($"{name}.YUnits", PositionUnitType.PixelsFromTop, nameof(PositionUnitType));
        GraphicalUiElement visual = new GraphicalUiElement(new InvisibleRenderable())
        {
            Name = name, Tag = instance, X = x, Y = y, Width = width, Height = height, Rotation = rotation, ElementGueContainingThis = _root,
        };
        (parent == null ? _root : _visuals[parent]).Children.Add(visual);
        _visuals[name] = visual;
        _wireframe.Setup(wireframe => wireframe.GetRepresentation(instance, It.IsAny<List<ElementWithState>?>())).Returns(visual);
    }

    /// <summary>A new visual of the screen with the stored values, as the canvas does not show it.</summary>
    private GraphicalUiElement CreateScreenVisual()
    {
        GraphicalUiElement root = new GraphicalUiElement(new InvisibleRenderable()) { Width = 800, Height = 600 };
        Dictionary<string, GraphicalUiElement> visuals = new Dictionary<string, GraphicalUiElement>();
        foreach (InstanceSave instance in _screen.Instances)
        {
            string name = instance.Name;
            GraphicalUiElement visual = new GraphicalUiElement(new InvisibleRenderable())
            {
                Name = name, Tag = instance, X = Stored($"{name}.X"), Y = Stored($"{name}.Y"), Width = Stored($"{name}.Width"),
                Height = Stored($"{name}.Height"), Rotation = Stored($"{name}.Rotation"), ElementGueContainingThis = root,
            };
            (_state.GetValue($"{name}.Parent") is string parent ? visuals[parent] : root).Children.Add(visual);
            visuals[name] = visual;
        }
        return root;
    }

    private void Select(params string[] names)
    {
        List<InstanceSave> instances = names.Select(name => _screen.GetInstance(name)!).ToList();
        _selectedState.SetupGet(selected => selected.SelectedInstances).Returns(instances);
        _selectedState.SetupGet(selected => selected.SelectedInstance).Returns(instances[0]);
        _wireframe.Setup(wireframe => wireframe.GetSelectedRepresentation()).Returns(_visuals[names[0]]);
    }

    private void Drag(params Vector2[] offsets) => Drag(_ => { }, offsets);

    /// <summary>Drags the body through <paramref name="offsets"/>, each relative to the push, and releases.</summary>
    private void Drag(Action<EditorContext> configure, params Vector2[] offsets)
    {
        Mock<ISelectionManager> selection = new Mock<ISelectionManager>();
        selection.SetupGet(manager => manager.HasSelection).Returns(true);
        selection.SetupGet(manager => manager.IsOverBody).Returns(true);
        selection.SetupGet(manager => manager.SelectedGues)
            .Returns(_selectedState.Object.SelectedInstances.Except(_selectedState.Object.GetSelectedInstancesOffCanvas()).Select(instance => _visuals[instance.Name]).ToList());
        Vector2 position = Vector2.Zero;
        Vector2 change = Vector2.Zero;
        Mock<IGumCursorState> cursor = new Mock<IGumCursorState>();
        cursor.SetupGet(state => state.X).Returns(() => position.X);
        cursor.SetupGet(state => state.Y).Returns(() => position.Y);
        cursor.SetupGet(state => state.XChange).Returns(() => change.X);
        cursor.SetupGet(state => state.YChange).Returns(() => change.Y);
        cursor.SetupGet(state => state.PrimaryDown).Returns(true);
        EditorContext context = EditorContextTestHelper.Create(selectedState: _selectedState.Object, selectionManager: selection.Object,
            wireframeObjectManager: _wireframe.Object, hotkeyManager: _heldKeys.Object, cursor: cursor.Object, camera: _camera,
            elementCommands: _elementCommands, pluginManager: _pluginManager.Object);
        context.GridSize = 16;
        configure(context);
        MoveInputHandler handler = new MoveInputHandler(context);

        context.GrabbedState.HandlePush();
        handler.HandlePush(0, 0).ShouldBeTrue();
        foreach (Vector2 offset in offsets)
        {
            change = offset - position;
            position = offset;
            handler.HandleDrag();
        }
        handler.HandleRelease();
    }
}
