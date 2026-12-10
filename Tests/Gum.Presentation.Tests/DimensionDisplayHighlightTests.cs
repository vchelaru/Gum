using Gum.DataTypes;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Gum.ToolStates;
using Gum.Wireframe;
using Gum.Wireframe.Editors;
using Gum.Wireframe.Editors.Handlers;
using Gum.Wireframe.Editors.Visuals;
using Moq;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math.Geometry;
using Shouldly;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Presentation.Tests;

/// <summary>Width and Height guides for the variables hovered or focused in the Variables tab (#9050).</summary>
public class DimensionDisplayHighlightTests : BaseTestClass
{
    private readonly SystemManagers? _previousDefault;
    private readonly VariableHighlightState _highlightState = new VariableHighlightState();
    private readonly EditorContext _context;
    private readonly DimensionDisplayVisual _widthDisplay;
    private readonly DimensionDisplayVisual _heightDisplay;
    private readonly Mock<IResizeHandlesVisual> _resizeHandles = new Mock<IResizeHandlesVisual>();
    private readonly ResizeInputHandler _resizeInputHandler;

    public DimensionDisplayHighlightTests()
    {
        _previousDefault = SystemManagers.Default;
        SystemManagers.Default = new SystemManagers
        {
            Renderer = new Renderer(),
            ShapeManager = new ShapeManager(),
            TextManager = new TextManager()
        };
        _context = EditorContextTestHelper.Create();
        _resizeInputHandler = new ResizeInputHandler(_context, _resizeHandles.Object);
        VariableHighlightMatcher matcher = new VariableHighlightMatcher(_highlightState);
        _widthDisplay = new DimensionDisplayVisual(_context, WidthOrHeight.Width, _resizeInputHandler, Mock.Of<IToolFontService>(), matcher);
        _heightDisplay = new DimensionDisplayVisual(_context, WidthOrHeight.Height, _resizeInputHandler, Mock.Of<IToolFontService>(), matcher);
    }

    public override void Dispose()
    {
        SystemManagers.Default = _previousDefault!;
        base.Dispose();
    }

    private GraphicalUiElement Select(object tag, float width, float height)
    {
        GraphicalUiElement element = new GraphicalUiElement(new InvisibleRenderable()) { Tag = tag, Width = width, Height = height };
        _context.SelectedObjects.Add(element);
        return element;
    }

    private List<string> ShownTexts()
    {
        _widthDisplay.Update();
        _heightDisplay.Update();
        return _context.OverlayLayer.Renderables.OfType<Text>()
            .Where(text => text.Visible)
            .Select(text => text.RawText ?? "")
            .OrderBy(text => text)
            .ToList();
    }

    [Theory]
    [InlineData(ResizeSide.Right, "80.0")]
    [InlineData(ResizeSide.Bottom, "40.0")]
    [InlineData(ResizeSide.BottomRight, "40.0,80.0")]
    public void HoveredResizeSide_WithNoHighlight_ShowsThatSidesGuide(ResizeSide side, string expected)
    {
        InstanceSave box = new InstanceSave { Name = "Box" };
        Select(box, width: 80, height: 40);
        _resizeHandles.SetupGet(handles => handles.Visible).Returns(true);
        _resizeHandles.Setup(handles => handles.GetSideOver(It.IsAny<float>(), It.IsAny<float>())).Returns(side);

        _resizeInputHandler.UpdateHover(0, 0);

        _highlightState.HasHighlight.ShouldBeFalse();
        string.Join(",", ShownTexts()).ShouldBe(expected);

        _resizeHandles.Setup(handles => handles.GetSideOver(It.IsAny<float>(), It.IsAny<float>())).Returns(ResizeSide.None);
        _resizeInputHandler.UpdateHover(0, 0);
        ShownTexts().ShouldBeEmpty();
    }

    [Fact]
    public void FocusedWidthAndHoveredHeight_ShowBothGuides()
    {
        InstanceSave box = new InstanceSave { Name = "Box" };
        Select(box, width: 80, height: 40);
        ShownTexts().ShouldBeEmpty();

        _highlightState.SetFocused("width row", new[] { new HighlightedVariable(box, "Width") });
        _highlightState.SetHovered("height row", new[] { new HighlightedVariable(box, "Height") });

        ShownTexts().ShouldBe(new[] { "40.0", "80.0" });

        _highlightState.ClearFocused("width row");
        _highlightState.ClearHovered("height row");
        ShownTexts().ShouldBeEmpty();
    }

    [Fact]
    public void ElementAndEverySelectedInstance_ShowTheirGuides()
    {
        ComponentSave button = new ComponentSave { Name = "Button" };
        Select(button, width: 150, height: 60);
        ShownTexts().ShouldBeEmpty();
        _highlightState.SetHovered("row", new[] { new HighlightedVariable(button, "Width") });
        ShownTexts().ShouldBe(new[] { "150.0" });

        _context.SelectedObjects.Clear();
        InstanceSave a = new InstanceSave { Name = "A" };
        InstanceSave b = new InstanceSave { Name = "B" };
        InstanceSave c = new InstanceSave { Name = "C" };
        Select(a, width: 10, height: 1);
        Select(b, width: 20, height: 1);
        Select(c, width: 30, height: 1);
        _highlightState.SetHovered("row", new[] { new HighlightedVariable(a, "Width"), new HighlightedVariable(b, "Width"), new HighlightedVariable(c, "Width") });

        ShownTexts().ShouldBe(new[] { "10.0", "20.0", "30.0" });

        // Fewer highlighted objects hide the extra guides.
        _highlightState.SetHovered("row", new[] { new HighlightedVariable(b, "Width") });
        ShownTexts().ShouldBe(new[] { "20.0" });
    }

    [Fact]
    public void ExposedVariable_ShowsTheGuideOnTheInnerObject()
    {
        ComponentSave button = new ComponentSave { Name = "Button" };
        InstanceSave caption = new InstanceSave { Name = "Caption" };
        GraphicalUiElement selected = Select(button, width: 150, height: 60);
        GraphicalUiElement inner = new GraphicalUiElement(new InvisibleRenderable()) { Tag = caption, Width = 70, Height = 20 };
        inner.ElementGueContainingThis = selected;
        inner.Parent = selected;

        _highlightState.SetHovered("row", new[] { new HighlightedVariable(caption, "Width") });

        ShownTexts().ShouldBe(new[] { "70.0" });
    }

    [Fact]
    public void Guide_DrawsAboveOriginLinesCreatedAfterIt()
    {
        InstanceSave box = new InstanceSave { Name = "Box" };
        GraphicalUiElement element = Select(box, width: 80, height: 40);
        _highlightState.SetHovered("row", new[] { new HighlightedVariable(box, "Width") });
        // The selection's origin lines are made on selection, after the guides already exist.
        OriginDisplay origin = new OriginDisplay(_context.OverlayLayer, _context.DisplayScale);
        try
        {
            origin.UpdateTo(element);
            ShownTexts().ShouldBe(new[] { "80.0" });

            _context.OverlayLayer.SortRenderables();
            List<IRenderableIpso> drawOrder = _context.OverlayLayer.Renderables.ToList();
            int lastOriginLine = drawOrder.FindLastIndex(item => item.Name?.StartsWith("Origin") == true);
            int firstGuidePart = drawOrder.FindIndex(item =>
                item.Name is "MiddleLine" or "EndCap 1" or "EndCap 2" or "Dimension display text");

            lastOriginLine.ShouldBeGreaterThanOrEqualTo(0);
            firstGuidePart.ShouldBeGreaterThan(lastOriginLine);
        }
        finally
        {
            origin.Destroy();
        }
    }
}
