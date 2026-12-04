using System.Collections.Generic;
using System.Linq;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace SkiaGum.Tests.Renderer;

/// <summary>
/// A RoundedRectangleRuntime's stroke slot is parented to the fill, not the runtime. The walk's tracked
/// placement for it must equal its parent-chain absolute left, top and rotation, under rotated parents.
/// </summary>
public class HierarchicalOrdererStrokeSlotTests
{
    public HierarchicalOrdererStrokeSlotTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
    }

    [Fact]
    public void BuildDrawList_StrokeSlotUnderRotatedParents_TracksAbsolutePlacement()
    {
        ContainerRuntime offsetParent = new() { X = 40, Y = 30, Width = 300, Height = 300, Rotation = 15 };
        ContainerRuntime clip = new() { X = 10, Y = 20, Width = 200, Height = 200, ClipsChildren = true, Rotation = 20 };
        offsetParent.Children.Add(clip);
        RoundedRectangleRuntime shape = new() { X = 7, Y = 9, Width = 50, Height = 50, Rotation = 30 };
        clip.Children.Add(shape);
        offsetParent.UpdateLayout();
        IRenderableIpso fill = (IRenderableIpso)shape.RenderableComponent;
        IRenderableIpso stroke = fill.Children.Single();
        Dictionary<IRenderableIpso, (float Left, float Top, float Rotation)> seen = new();
        PlacedRectangleMapping record = (r, left, top, rotation) =>
        {
            seen[r] = (left, top, rotation);
            return new System.Drawing.Rectangle(-10000, -10000, 20000, 20000);
        };
        List<DrawCommand> commands = new();

        HierarchicalOrderer.Instance.BuildDrawList(new List<IRenderableIpso> { offsetParent }, commands, new ClipBoundsSource(record));

        seen.ShouldContainKey(stroke);
        seen[stroke].Left.ShouldBe(stroke.GetAbsoluteLeft(), 0.001f);
        seen[stroke].Top.ShouldBe(stroke.GetAbsoluteTop(), 0.001f);
        seen[stroke].Rotation.ShouldBe(stroke.GetAbsoluteRotation(), 0.001f);
        seen[stroke].Rotation.ShouldBe(65f, 0.001f);
    }
}
