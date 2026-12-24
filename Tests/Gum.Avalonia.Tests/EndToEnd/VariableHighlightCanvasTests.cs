using Avalonia;
using Avalonia.Input;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using RenderingLibrary;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>A hovered or focused Variables tab row shows its Width or Height guide on the canvas (#9050).</summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class VariableHighlightCanvasTests
{
    [Fact]
    public void HoveredAndFocusedSizeRows_ShowTheirGuides_OnEverySelectedObject()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave button = canvas.Project.AddComponent("Button");
            canvas.AddInstance(button, "Box", "Rectangle", x: 100, y: 100, width: 80, height: 40);
            canvas.AddInstance(button, "Other", "Rectangle", x: 300, y: 100, width: 60, height: 30);
            canvas.Tree.Click(canvas.Tree.NodeFor(button.GetInstance("Box")!));
            VariableGridHarness grid = canvas.Tree.Grid;
            grid.Settle();
            canvas.Frame();
            ShownDimensions().ShouldBeEmpty(canvas.Describe());

            grid.Input.Hover(grid.Input.CenterOf(grid.TextField("Width")));
            canvas.Frame();
            ShownDimensions().ShouldBe("80.0", canvas.Describe());

            // A focused Width field and a hovered Height row show both guides.
            grid.TextField("Width").Focus();
            grid.Input.Hover(grid.Input.CenterOf(grid.TextField("Height")));
            canvas.Frame();
            ShownDimensions().ShouldBe("40.0 | 80.0", canvas.Describe());

            grid.Input.Hover(new Point(1, 1599));
            grid.TextField("X").Focus();
            canvas.Frame();
            ShownDimensions().ShouldBeEmpty();

            // With both instances selected, the Width row measures each.
            canvas.Tree.Click(canvas.Tree.NodeFor(button.GetInstance("Other")!), RawInputModifiers.Control);
            grid.Settle();
            grid.Input.Hover(grid.Input.CenterOf(grid.TextField("Width")));
            canvas.Frame();
            ShownDimensions().ShouldBe("60.0 | 80.0", canvas.Describe());
            grid.Input.Hover(new Point(1, 1599));
        });
    }

    private static string ShownDimensions() => string.Join(" | ",
        SystemManagers.Default.TextManager.Texts
            .Where(text => text.Name == "Dimension display text" && text.Visible)
            .Select(text => text.RawText ?? "")
            .OrderBy(text => text));
}
