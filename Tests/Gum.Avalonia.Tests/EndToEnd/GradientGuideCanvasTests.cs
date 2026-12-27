using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Renderables;
using Gum.ToolStates;
using Microsoft.Extensions.DependencyInjection;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>The canvas's radial gradient guides draw with Gum.Shapes, not as plain arcs with jagged edges (#9977).</summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class GradientGuideCanvasTests
{
    [Fact]
    public void RadialGuide_DrawsItsCirclesWithGumShapes()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave card = canvas.Project.AddComponent("Card");
            InstanceSave box = canvas.AddInstance(card, "Box", "Rectangle", x: 20, y: 20, width: 100, height: 100);
            card.DefaultState!.SetValue("Box.IsFilled", true, "bool");
            card.DefaultState!.SetValue("Box.UseGradient", true, "bool");
            card.DefaultState!.SetValue("Box.GradientType", GradientType.Radial, "GradientType");
            canvas.Tree.SaveAll();
            canvas.Tree.Click(canvas.Tree.NodeFor(box));
            canvas.Wireframe.RefreshAll(forceLayout: true);
            IVariableHighlightState highlight = TestAppBuilder.Services.GetRequiredService<IVariableHighlightState>();

            highlight.SetFocused("inner row", new[] { new HighlightedVariable(box, "GradientInnerRadius") });
            canvas.Frame();

            List<IRenderableIpso> arcs = Renderer.Self.Layers.SelectMany(layer => layer.Renderables)
                .OfType<IRenderableIpso>().Where(item => item is IArcRenderable && ((IVisible)item).Visible).ToList();
            highlight.ClearFocused("inner row");
            arcs.ShouldNotBeEmpty();
            arcs.ShouldAllBe(arc => arc is RenderableShapeBase);
            canvas.AssertOracles();
        });
    }
}
