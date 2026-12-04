using System.Collections.Generic;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.RenderingLibraries;

/// <summary>
/// A renderable parented to an element's contained renderable (a shape runtime's slot) gets the same tracked
/// left, top and rotation from the walk as its parent-chain absolute values, rotated parents and its own offset included.
/// </summary>
public class HierarchicalOrdererPlacedUnderTests : BaseTestClass
{
    [Fact]
    public void BuildDrawList_SlotUnderRotatedContainedRenderable_TracksAbsolutePlacement()
    {
        ContainerRuntime offsetParent = new() { X = 40, Y = 30, Width = 300, Height = 300, Rotation = 15 };
        ContainerRuntime clip = new() { X = 10, Y = 20, Width = 200, Height = 200, ClipsChildren = true, Rotation = 20 };
        offsetParent.Children.Add(clip);
        ContainerRuntime element = new() { X = 7, Y = 9, Width = 50, Height = 50, Rotation = 30 };
        clip.Children.Add(element);
        offsetParent.UpdateLayout();
        InvisibleRenderable slot = new() { X = 3, Y = 4, Rotation = 11, Width = 5, Height = 5 };
        ((IRenderableIpso)slot).Parent = (IRenderableIpso)element.RenderableComponent;
        Dictionary<IRenderableIpso, (float Left, float Top, float Rotation)> seen = new();
        PlacedRectangleMapping record = (r, left, top, rotation) =>
        {
            seen[r] = (left, top, rotation);
            return new System.Drawing.Rectangle(-10000, -10000, 20000, 20000);
        };
        List<DrawCommand> commands = new();

        HierarchicalOrderer.Instance.BuildDrawList(new List<IRenderableIpso> { offsetParent }, commands, new ClipBoundsSource(record));

        seen.ShouldContainKey(slot);
        seen[slot].Left.ShouldBe(slot.GetAbsoluteLeft(), 0.001f);
        seen[slot].Top.ShouldBe(slot.GetAbsoluteTop(), 0.001f);
        seen[slot].Rotation.ShouldBe(((IRenderableIpso)slot).GetAbsoluteRotation(), 0.001f);
        seen[element].Rotation.ShouldBe(((IRenderableIpso)element).GetAbsoluteRotation(), 0.001f);
    }
}
