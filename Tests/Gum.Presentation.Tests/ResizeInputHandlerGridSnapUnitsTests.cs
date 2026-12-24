using System;
using System.Collections.Generic;
using System.Linq;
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

/// <summary>
/// Drags a resize handle through the real layout, mostly with snap to grid on, for size units whose stored value is not
/// the size on the canvas (#9706).
/// </summary>
public class ResizeInputHandlerGridSnapUnitsTests : BaseTestClass
{
    // Down, past the opposite edge, and back: every step writes the value again.
    private static readonly (float X, float Y)[] Steps = { (9, 7), (-31, -23), (190, 170), (-190, -170), (43, 37) };

    private readonly float _fontScale = GraphicalUiElement.GlobalFontScale;
    private readonly ISystemManagers? _systemManagers = ISystemManagers.Default;
    private readonly Camera _camera = new Camera();
    private readonly ScreenSave _screen = new ScreenSave { Name = "Screen" };
    private readonly StateSave _state;
    private readonly GraphicalUiElement _root = new GraphicalUiElement(new InvisibleRenderable()) { Width = 200, Height = 150 };
    private readonly List<InstanceSave> _instances = new List<InstanceSave>();
    private readonly List<GraphicalUiElement> _visuals = new List<GraphicalUiElement>();
    private readonly Mock<IWireframeObjectManager> _wireframe = new Mock<IWireframeObjectManager>();
    private readonly Mock<IGumCursorState> _cursor = new Mock<IGumCursorState>();

    public ResizeInputHandlerGridSnapUnitsTests()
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

    [Fact]
    public void ContentSized_RightHandle_ChangesThePaddingByTheSnappedDrag()
    {
        // 140 of content and 20 of padding from 0: the edge at 160 is dragged to 180, and 176 is the nearest line.
        Add("Box", DimensionUnitType.RelativeToChildren, x: 0, y: 0, width: 20, height: 20, contentWidth: 140, contentHeight: 76);

        Drag(ResizeSide.Right, (20, 0));

        Stored("Box.Width").ShouldBe(36);
        _visuals[0].AbsoluteWidth.ShouldBe(176);
        Stored("Box.Height").ShouldBe(20);
        Stored("Box.X").ShouldBe(0);
    }

    /// <summary>An object of the same place and size in pixels is dragged the same way, and shows where it should land.</summary>
    [Theory]
    [InlineData(DimensionUnitType.RelativeToChildren, 20, 16)]
    [InlineData(DimensionUnitType.RelativeToParent, -40, -54)]
    [InlineData(DimensionUnitType.AbsoluteMultipliedByFontScale, 80, 48)]
    [InlineData(DimensionUnitType.ScreenPixel, 320, 192)]
    public void EveryHandleAndOrigin_LandsWhereAnObjectInPixelsDoes(DimensionUnitType units, float width, float height)
    {
        GraphicalUiElement.GlobalFontScale = 2;
        _camera.Zoom = units == DimensionUnitType.ScreenPixel ? 2 : 1;
        float unitsPerPixel = units switch
        {
            DimensionUnitType.AbsoluteMultipliedByFontScale => .5f,
            DimensionUnitType.ScreenPixel => 2,
            _ => 1,
        };
        foreach (ResizeSide side in Enum.GetValues<ResizeSide>())
        {
            if (side == ResizeSide.None)
            {
                continue;
            }
            foreach ((HorizontalAlignment xOrigin, VerticalAlignment yOrigin) in new[]
            {
                (HorizontalAlignment.Left, VerticalAlignment.Top),
                (HorizontalAlignment.Center, VerticalAlignment.Center),
                (HorizontalAlignment.Right, VerticalAlignment.Bottom),
            })
            {
                string context = $"{units}, {side}, {xOrigin}";
                Clear();
                // 160 by 96 on the canvas in both.
                Add("Box", units, 93, 71, width, height, contentWidth: 140, contentHeight: 80, xOrigin, yOrigin);
                _visuals[0].AbsoluteWidth.ShouldBe(160, context);
                _visuals[0].AbsoluteHeight.ShouldBe(96, context);
                float[][] actual = DragAndGetBoxes(side);
                (float storedWidth, float storedHeight) = (Stored("Box.Width"), Stored("Box.Height"));

                Clear();
                Add("Box", DimensionUnitType.Absolute, 93, 71, 160, 96, contentWidth: 140, contentHeight: 80, xOrigin, yOrigin);
                float[][] expected = DragAndGetBoxes(side);

                for (int step = 0; step < Steps.Length; step++)
                {
                    actual[step].ShouldBe(expected[step], tolerance: .01, $"{context}, step {step}");
                }
                storedWidth.ShouldBe(width + (expected[^1][2] - 160) * unitsPerPixel, tolerance: .01, context);
                storedHeight.ShouldBe(height + (expected[^1][3] - 96) * unitsPerPixel, tolerance: .01, context);
            }
        }
    }

    /// <summary>
    /// A larger Y moves an object up with the inverted center unit, and a larger X moves it left in a flipped parent
    /// (#9737). An object in the same place measured from the top left of an unflipped parent is dragged the same way.
    /// </summary>
    [Theory]
    [InlineData(PositionUnitType.PixelsFromLeft, PositionUnitType.PixelsFromBaseline)]
    [InlineData(PositionUnitType.PixelsFromCenterX, PositionUnitType.PixelsFromCenterY)]
    [InlineData(PositionUnitType.PixelsFromRight, PositionUnitType.PixelsFromBottom)]
    [InlineData(PositionUnitType.PixelsFromCenterX, PositionUnitType.PixelsFromCenterYInverted)]
    public void EveryPositionUnit_LandsWhereAnObjectFromTheTopLeftDoes(PositionUnitType xUnits, PositionUnitType yUnits)
    {
        foreach (bool isParentFlipped in new[] { false, true })
        {
            foreach ((bool snapToGrid, float zoom, float rotation) in new[] { (true, 1f, 0f), (true, 2, 0), (true, 1, 90), (false, 1, 0) })
            {
                // Between them these move every edge.
                foreach (ResizeSide side in new[] { ResizeSide.TopLeft, ResizeSide.BottomRight })
                {
                    foreach ((HorizontalAlignment xOrigin, VerticalAlignment yOrigin, float ratio) in new[]
                    {
                        (HorizontalAlignment.Left, VerticalAlignment.Top, 0f),
                        (HorizontalAlignment.Center, VerticalAlignment.Center, .5f),
                        (HorizontalAlignment.Right, VerticalAlignment.Bottom, 1),
                    })
                    {
                        string context = $"flipped {isParentFlipped}, snap {snapToGrid}, zoom {zoom}, rotation {rotation}, {side}, {xOrigin}";
                        _camera.Zoom = zoom;
                        Clear();
                        (_root.FlipHorizontal, _root.Rotation) = (isParentFlipped, 0);
                        // Fractions, so no edge is halfway between two grid lines.
                        Add("Box", DimensionUnitType.Absolute, 13.3f, 11.2f, 160, 96, contentWidth: 0, contentHeight: 0, xOrigin, yOrigin);
                        SetPositionUnits("Box", xUnits, yUnits);
                        (float left, float top) = (_visuals[0].AbsoluteLeft, _visuals[0].AbsoluteTop);
                        _root.Rotation = rotation;
                        float[][] actual = DragAndGetBoxes(side, snapToGrid);
                        (_visuals[0].X, _visuals[0].Y).ShouldBe((Stored("Box.X"), Stored("Box.Y")), context);

                        Clear();
                        _root.FlipHorizontal = false;
                        // A flipped parent measures from the object's other side.
                        (float xRatio, HorizontalAlignment expectedXOrigin) = isParentFlipped ? (1 - ratio, xOrigin.Flip()) : (ratio, xOrigin);
                        Add("Box", DimensionUnitType.Absolute, left + xRatio * 160, top + ratio * 96, 160, 96,
                            contentWidth: 0, contentHeight: 0, expectedXOrigin, yOrigin);
                        float[][] expected = DragAndGetBoxes(side, snapToGrid);

                        for (int step = 0; step < Steps.Length; step++)
                        {
                            actual[step].ShouldBe(expected[step], tolerance: .01, $"{context}, step {step}");
                        }
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(1)]
    [InlineData(.5f)]
    public void ScreenPixel_WithoutSnap_ChangesTheSizeByTheDragInScreenPixels(float zoom)
    {
        _camera.Zoom = zoom;
        Add("Box", DimensionUnitType.ScreenPixel, x: 0, y: 0, width: 100, height: 80, contentWidth: 10, contentHeight: 10);

        Drag(snapToGrid: false, ResizeSide.BottomRight, (20, 10), (40, 24));

        (Stored("Box.Width"), Stored("Box.Height")).ShouldBe((140, 104));
        (_visuals[0].AbsoluteWidth, _visuals[0].AbsoluteHeight).ShouldBe((140 / zoom, 104 / zoom));
    }

    // The parent is 200 wide and the content with its padding 160, so the drag changes the padding and not the width.
    [Fact]
    public void MaxParentOrChildren_FilledByTheParent_ChangesThePaddingByTheDragAndNoMoreOnEveryStep()
    {
        Add("Box", DimensionUnitType.RelativeToMaxParentOrChildren, x: 0, y: 0, width: 20, height: 20, contentWidth: 140, contentHeight: 76);

        Drag(ResizeSide.BottomRight, (-20, -20), (-21, -21), (-22, -22), (-23, -23));

        // 200 to 177 snaps to 176, and 150 to 127 snaps to 128.
        Stored("Box.Width").ShouldBe(-4);
        Stored("Box.Height").ShouldBe(-2);
        _visuals[0].AbsoluteWidth.ShouldBe(200);
    }

    [Fact]
    public void MaxParentOrChildren_FilledByItsChildren_ChangesThePaddingByTheSnappedDrag()
    {
        Add("Box", DimensionUnitType.RelativeToMaxParentOrChildren, x: 0, y: 0, width: 20, height: 20, contentWidth: 236, contentHeight: 172);

        Drag(ResizeSide.TopLeft, (-10, -5), (-20, -10));

        // The left edge goes from 0 to -16 and the top edge from 0 to -16.
        (Stored("Box.X"), Stored("Box.Y"), Stored("Box.Width"), Stored("Box.Height")).ShouldBe((-16, -16, 36, 36));
        (_visuals[0].AbsoluteWidth, _visuals[0].AbsoluteHeight).ShouldBe((272, 208));
    }

    [Fact]
    public void SeveralSelected_EachSnapsInItsOwnUnits()
    {
        Add("Pixels", DimensionUnitType.Absolute, x: 0, y: 0, width: 160, height: 96, contentWidth: 0, contentHeight: 0);
        Add("Content", DimensionUnitType.RelativeToChildren, x: 3, y: 0, width: 20, height: 20, contentWidth: 140, contentHeight: 76);
        Add("Parent", DimensionUnitType.RelativeToParent, x: 0, y: 0, width: -40, height: -54, contentWidth: 0, contentHeight: 0);

        Drag(ResizeSide.Right, (9, 0), (20, 0));

        Stored("Pixels.Width").ShouldBe(176);
        // From 3 the edge goes to 183, which snaps to 176: 173 wide.
        Stored("Content.Width").ShouldBe(33);
        Stored("Parent.Width").ShouldBe(-24);
    }

    [Fact]
    public void Release_LogsTheGridAndWhatWasWritten()
    {
        using CapturedToolLog log = new CapturedToolLog();
        Add("Box", DimensionUnitType.RelativeToChildren, x: 0, y: 0, width: 20, height: 20, contentWidth: 140, contentHeight: 76);

        Drag(ResizeSide.Right, (20, 0));
        Drag(snapToGrid: false, ResizeSide.Right, (20, 0));

        string[] lines = log.Lines("edit.resize");
        lines.Length.ShouldBe(2);
        lines[0].ShouldContain("Right, snap to grid 16: Box X 0, Y 0, Width 36 RelativeToChildren, Height 20 RelativeToChildren");
        lines[1].ShouldContain("Right, snap to grid off: Box X 0, Y 0, Width 56 RelativeToChildren");
    }

    private float Stored(string name) => (float)_state.GetValue(name)!;

    private void Clear()
    {
        _root.Children.Clear();
        _instances.Clear();
        _visuals.Clear();
        _screen.Instances.Clear();
        _state.Variables.Clear();
    }

    private void Add(string name, DimensionUnitType units, float x, float y, float width, float height, float contentWidth, float contentHeight,
        HorizontalAlignment xOrigin = HorizontalAlignment.Left, VerticalAlignment yOrigin = VerticalAlignment.Top)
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
        _root.Children.Add(visual);
        _visuals.Add(visual);
        _wireframe.Setup(wireframe => wireframe.GetRepresentation(instance, It.IsAny<List<ElementWithState>?>())).Returns(visual);
    }

    private void SetPositionUnits(string name, PositionUnitType xUnits, PositionUnitType yUnits)
    {
        _state.SetValue($"{name}.XUnits", xUnits, nameof(PositionUnitType));
        _state.SetValue($"{name}.YUnits", yUnits, nameof(PositionUnitType));
        GraphicalUiElement visual = _visuals.Single(visual => visual.Name == name);
        visual.XUnits = UnitConverter.ConvertToGeneralUnit(xUnits);
        visual.YUnits = UnitConverter.ConvertToGeneralUnit(yUnits);
    }

    /// <summary>Left, top, width and height after each of <see cref="Steps"/>.</summary>
    private float[][] DragAndGetBoxes(ResizeSide side, bool snapToGrid = true)
    {
        List<float[]> boxes = new List<float[]>();
        Drag(snapToGrid, side, Steps, () => boxes.Add(new[]
        {
            _visuals[0].AbsoluteLeft, _visuals[0].AbsoluteTop, _visuals[0].AbsoluteWidth, _visuals[0].AbsoluteHeight
        }));
        return boxes.ToArray();
    }

    private void Drag(ResizeSide side, params (float X, float Y)[] offsets) => Drag(snapToGrid: true, side, offsets);

    private void Drag(bool snapToGrid, ResizeSide side, params (float X, float Y)[] offsets) => Drag(snapToGrid, side, offsets, () => { });

    /// <summary>Drags the handle through <paramref name="offsets"/>, each relative to the push, and releases.</summary>
    private void Drag(bool snapToGrid, ResizeSide side, (float X, float Y)[] offsets, Action afterStep)
    {
        Mock<ISelectedState> selectedState = new Mock<ISelectedState>();
        selectedState.SetupGet(selected => selected.SelectedElement).Returns(_screen);
        selectedState.SetupGet(selected => selected.SelectedStateSave).Returns(_state);
        selectedState.SetupGet(selected => selected.CustomCurrentStateSave).Returns((StateSave?)null);
        selectedState.SetupGet(selected => selected.SelectedInstances).Returns(_instances);
        selectedState.SetupGet(selected => selected.SelectedInstance).Returns(_instances[0]);
        selectedState.Setup(selected => selected.GetTopLevelElementStack())
            .Returns(() => new List<ElementWithState> { new ElementWithState(_screen) });

        Mock<IResizeHandlesVisual> handles = new Mock<IResizeHandlesVisual>();
        handles.SetupGet(visual => visual.Visible).Returns(true);
        handles.Setup(visual => visual.GetSideOver(It.IsAny<float>(), It.IsAny<float>())).Returns(side);
        Mock<ISelectionManager> selection = new Mock<ISelectionManager>();
        selection.SetupGet(manager => manager.HasSelection).Returns(true);
        selection.SetupGet(manager => manager.SelectedGues).Returns(_visuals);

        ElementCommands elementCommands = new ElementCommands(selectedState.Object, Mock.Of<IGuiCommands>(), Mock.Of<IFileCommands>(),
            Mock.Of<IVariableInCategoryPropagationLogic>(), _wireframe.Object, Mock.Of<IPluginManager>(), Mock.Of<IProjectManager>(),
            Mock.Of<IProjectState>(), new InstanceCreationLogic(), new StateCreationLogic(), new ExposedNameSync(), new CategoryVariablePropagator());
        EditorContext context = EditorContextTestHelper.Create(selectedState: selectedState.Object, selectionManager: selection.Object,
            wireframeObjectManager: _wireframe.Object, cursor: _cursor.Object, camera: _camera, elementCommands: elementCommands);
        context.SnapToGrid = snapToGrid;
        context.GridSize = 16;
        ResizeInputHandler handler = new ResizeInputHandler(context, handles.Object);

        (float x, float y) = (0, 0);
        _cursor.SetupGet(cursor => cursor.X).Returns(() => x);
        _cursor.SetupGet(cursor => cursor.Y).Returns(() => y);
        _cursor.SetupGet(cursor => cursor.PrimaryDown).Returns(true);
        _cursor.SetupGet(cursor => cursor.PrimaryPush).Returns(true);
        handler.UpdateHover(0, 0);
        context.GrabbedState.HandlePush();
        handler.HandlePush(0, 0).ShouldBeTrue();
        _cursor.SetupGet(cursor => cursor.PrimaryPush).Returns(false);
        foreach ((float offsetX, float offsetY) in offsets)
        {
            _cursor.SetupGet(cursor => cursor.XChange).Returns(offsetX - x);
            _cursor.SetupGet(cursor => cursor.YChange).Returns(offsetY - y);
            (x, y) = (offsetX, offsetY);
            handler.HandleDrag();
            afterStep();
        }
        handler.HandleRelease();
    }
}
