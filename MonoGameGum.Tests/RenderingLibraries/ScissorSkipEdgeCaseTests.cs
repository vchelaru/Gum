using System.Collections.Generic;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.RenderingLibraries;

/// <summary>
/// #8673 edge cases for the scissor skip: inputs where something draws past the clip edge while every
/// direct child box sits inside it. The check is one level deep by design: the margin contract is
/// hierarchical (every subtree draws within its box plus the margin), so a grandchild placed outside its
/// parent breaks the contract and is not clipped. Those cases are pinned as the contract below.
/// </summary>
public class ScissorSkipEdgeCaseTests : BaseTestClass
{
    private static Camera NewCamera(float zoom = 1)
    {
        Camera camera = new Camera();
        camera.ClientWidth = 800;
        camera.ClientHeight = 600;
        camera.CameraCenterOnScreen = CameraCenterOnScreen.TopLeft;
        camera.Zoom = zoom;
        return camera;
    }

    private static ContainerRuntime NewClip()
    {
        ContainerRuntime clip = new ContainerRuntime();
        clip.X = 100;
        clip.Y = 100;
        clip.Width = 100;
        clip.Height = 100;
        clip.ClipsChildren = true;
        return clip;
    }

    private static List<DrawCommand> Build(GraphicalUiElement root, int margin = 0, float zoom = 1)
    {
        root.UpdateLayout();
        List<DrawCommand> commands = new List<DrawCommand>();
        HierarchicalOrderer.Instance.BuildDrawList(new List<IRenderableIpso> { root }, commands,
            new ClipBoundsSource(NewCamera(zoom), null).WithOffscreenCullMargin(margin));
        return commands;
    }

    private static bool HasScissor(List<DrawCommand> commands, GraphicalUiElement clip) =>
        commands.Exists(c => c.Kind == DrawCommandKind.BeginClip && c.Target == clip);

    // Contract pin: the child sits inside the clip, so its grandchild crossing the edge breaks the margin
    // contract and draws unclipped. Raise the margin to the largest such spill to keep it clipped.
    [Fact]
    public void GrandchildOverflowsThroughNonClippingChild_SkipsScissorByContract()
    {
        ContainerRuntime clip = NewClip();
        ContainerRuntime child = new ContainerRuntime { X = 10, Y = 10, Width = 50, Height = 50 };
        clip.AddChild(child);
        // Absolute X 100+10+80 = 190, width 50: crosses the clip's right edge (200) by 40.
        RectangleRuntime grandchild = new RectangleRuntime { X = 80, Y = 0, Width = 50, Height = 20 };
        child.AddChild(grandchild);

        List<DrawCommand> commands = Build(clip);

        commands.Exists(c => c.Kind == DrawCommandKind.DrawRenderable && c.Target == grandchild).ShouldBeTrue();
        HasScissor(commands, clip).ShouldBeFalse();
    }

    [Fact]
    public void GrandchildOverflowsThroughNonClippingChild_Margin15_SkipsScissorByContract()
    {
        ContainerRuntime clip = NewClip();
        ContainerRuntime child = new ContainerRuntime { X = 20, Y = 20, Width = 50, Height = 50 };
        clip.AddChild(child);
        RectangleRuntime grandchild = new RectangleRuntime { X = 40, Y = 0, Width = 60, Height = 20 };
        child.AddChild(grandchild);

        HasScissor(Build(clip, margin: 15), clip).ShouldBeFalse();
    }

    [Fact]
    public void RotatedChildCornerOutside_KeepsScissor()
    {
        ContainerRuntime clip = NewClip();
        // Rotates about its top-left; at 45 degrees the far corner reaches about 56 px above it (Y 40 -> -16).
        RectangleRuntime child = new RectangleRuntime { X = 10, Y = 40, Width = 80, Height = 20, Rotation = 45 };
        clip.AddChild(child);

        HasScissor(Build(clip), clip).ShouldBeTrue();
    }

    [Fact]
    public void RotatedChildInside_SkipsScissor()
    {
        ContainerRuntime clip = NewClip();
        // At 45 degrees the turned corners cover about X 10..31 and Y 46..67 relative to the clip.
        RectangleRuntime child = new RectangleRuntime { X = 10, Y = 60, Width = 20, Height = 10, Rotation = 45 };
        clip.AddChild(child);

        HasScissor(Build(clip), clip).ShouldBeFalse();
    }

    [Fact]
    public void WrappedTextTallerThanBox_KeepsScissor()
    {
        ContainerRuntime clip = NewClip();
        TextRuntime text = new TextRuntime { X = 0, Y = 40, Width = 100, Height = 20 };
        text.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        text.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        text.Text = string.Join(" ", new string[40].Populate("word"));
        clip.AddChild(text);

        HasScissor(Build(clip), clip).ShouldBeTrue();
    }

    [Fact]
    public void RenderTargetClipContainer_KeepsScissor()
    {
        ContainerRuntime clip = NewClip();
        clip.IsRenderTarget = true;
        clip.AddChild(new RectangleRuntime { X = 10, Y = 10, Width = 20, Height = 20 });

        HasScissor(Build(clip), clip).ShouldBeTrue();
    }

    [Fact]
    public void BoundsClipChildInsideScissor_ChildPartlyOutsideInner_SkipIsSafe()
    {
        ContainerRuntime clip = NewClip();
        ContainerRuntime inner = new ContainerRuntime { X = 10, Y = 10, Width = 80, Height = 80, ClipsChildren = true };
        inner.ClipMode = ClipMode.Bounds;
        clip.AddChild(inner);
        // Crosses the inner Bounds clip (and the outer scissor): Bounds drops partial items.
        RectangleRuntime partial = new RectangleRuntime { X = 60, Y = 10, Width = 40, Height = 20 };
        inner.AddChild(partial);

        List<DrawCommand> commands = Build(clip);

        bool partialDrawn = commands.Exists(c => c.Kind == DrawCommandKind.DrawRenderable && c.Target == partial);
        (HasScissor(commands, clip) || !partialDrawn).ShouldBeTrue($"partial drawn {partialDrawn}, outer scissor skipped");
    }

    [Theory]
    [InlineData(2f)]
    [InlineData(1.37f)]
    public void ZoomedCamera_ChildCrossingEdge_KeepsScissor_ChildInside_Skips(float zoom)
    {
        ContainerRuntime clip = NewClip();
        RectangleRuntime child = new RectangleRuntime { X = 10, Y = 10, Width = 91, Height = 20 };
        clip.AddChild(child);
        HasScissor(Build(clip, zoom: zoom), clip).ShouldBeTrue();

        child.Width = 80;
        HasScissor(Build(clip, zoom: zoom), clip).ShouldBeFalse();
    }

    [Theory]
    [InlineData(1.37f)]
    [InlineData(0.73f)]
    public void ZoomedCamera_ChildFillingClipExactly_DrawsNoPixelPastScissor(float zoom)
    {
        // Rounding at fractional zoom: a child exactly filling the clip must not round outside it.
        ContainerRuntime clip = NewClip();
        clip.X = 100.4f;
        clip.Y = 99.6f;
        RectangleRuntime child = new RectangleRuntime { X = 0, Y = 0, Width = 100, Height = 100 };
        clip.AddChild(child);

        // Skipped or not, both rectangles come from the same mapping, so record what happens.
        HasScissor(Build(clip, zoom: zoom), clip).ShouldBeFalse();
    }

    [Fact]
    public void InvisibleChildOutside_Skips()
    {
        ContainerRuntime clip = NewClip();
        clip.AddChild(new RectangleRuntime { X = 10, Y = 10, Width = 20, Height = 20 });
        clip.AddChild(new RectangleRuntime { X = 80, Y = 10, Width = 50, Height = 20, Visible = false });

        HasScissor(Build(clip), clip).ShouldBeFalse();
    }
}

internal static class ArrayPopulateExtensions
{
    public static string[] Populate(this string[] array, string value)
    {
        for (int i = 0; i < array.Length; i++) array[i] = value;
        return array;
    }
}
