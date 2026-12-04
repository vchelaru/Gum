using System.Collections.Generic;
using System.Drawing;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.RenderingLibraries;

/// <summary>
/// #8673: a scissor clip container skips its scissor for a frame when every visible direct child sits at
/// least <see cref="ClipBoundsSource.OffscreenCullMarginInPixels"/> inside its edges, because the margin
/// contract says no subtree draws further than that past its own box.
/// </summary>
public class ScissorSkipOrdererTests : BaseTestClass
{
    public static TheoryData<string> Orderers => new() { "hierarchical" };

    private readonly Dictionary<IRenderableIpso, Rectangle> _bounds = new();
    private int _margin;

    private InvisibleRenderable Add(IRenderableIpso? parent, Rectangle bounds, bool draws = true)
    {
        InvisibleRenderable renderable = new InvisibleRenderable();
        // Any non-default alpha makes the orderers treat it as drawing something.
        renderable.Alpha = draws ? 254 : 255;
        _bounds[renderable] = bounds;
        if (parent != null)
        {
            ((IRenderableIpso)renderable).SetParentDirect(parent);
            parent.Children.Add(renderable);
        }
        return renderable;
    }

    private InvisibleRenderable BuildClip(bool containerDraws, params Rectangle[] children)
    {
        InvisibleRenderable clip = Add(null, new Rectangle(0, 0, 100, 100), containerDraws);
        clip.ClipsChildren = true;
        foreach (Rectangle child in children)
        {
            Add(clip, child);
        }
        return clip;
    }

    private List<DrawCommand> Build(string orderer, IRenderableIpso root)
    {
        Rectangle GetBounds(IRenderableIpso r) => _bounds[r];
        List<DrawCommand> commands = new List<DrawCommand>();
        IRenderableOrderer instance = orderer == "grouped" ? BatchKeyGroupedOrderer.Instance : HierarchicalOrderer.Instance;
        instance.BuildDrawList(new List<IRenderableIpso> { root }, commands,
            new ClipBoundsSource(GetBounds).WithOffscreenCullMargin(_margin));
        commands.FindAll(c => c.Kind == DrawCommandKind.BeginClip).Count
            .ShouldBe(commands.FindAll(c => c.Kind == DrawCommandKind.EndClip).Count);
        return commands;
    }

    private bool BuildHasScissor(string orderer, IRenderableIpso root) =>
        Build(orderer, root).Exists(c => c.Kind == DrawCommandKind.BeginClip);

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_AllChildrenInsideMargin_SkipsScissor(string orderer)
    {
        _margin = 10;
        InvisibleRenderable clip = BuildClip(false, new Rectangle(10, 10, 80, 30), new Rectangle(10, 50, 80, 40));

        BuildHasScissor(orderer, clip).ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_ChildWithinMarginOfEdge_KeepsScissor(string orderer)
    {
        _margin = 10;
        InvisibleRenderable clip = BuildClip(false, new Rectangle(10, 10, 80, 30), new Rectangle(10, 50, 81, 40));

        BuildHasScissor(orderer, clip).ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_MarginZero_ChildTouchingEdgeSkipsAndCrossingKeeps(string orderer)
    {
        _margin = 0;
        BuildHasScissor(orderer, BuildClip(false, new Rectangle(0, 0, 100, 100))).ShouldBeFalse();
        BuildHasScissor(orderer, BuildClip(false, new Rectangle(0, 0, 100, 101))).ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_InvisibleOrCulledChildOutside_StillSkipsScissor(string orderer)
    {
        _margin = 10;
        InvisibleRenderable clip = BuildClip(false, new Rectangle(10, 10, 80, 30));
        Add(clip, new Rectangle(0, 90, 100, 40)).Visible = false;
        // Fully outside the clip by more than the margin: culled, so it never draws.
        Add(clip, new Rectangle(0, 200, 100, 40));

        BuildHasScissor(orderer, clip).ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_ContainerDrawsItselfWithMargin_KeepsScissor(string orderer)
    {
        // The container's own drawing sits inside its own scissor today, so its spill (up to the margin)
        // would show if the scissor were skipped.
        _margin = 10;
        InvisibleRenderable clip = BuildClip(true, new Rectangle(10, 10, 80, 30));

        BuildHasScissor(orderer, clip).ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_ContainerDrawsItselfWithMarginZero_SkipsScissor(string orderer)
    {
        _margin = 0;
        InvisibleRenderable clip = BuildClip(true, new Rectangle(10, 10, 80, 30));

        BuildHasScissor(orderer, clip).ShouldBeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void BuildDrawList_NestedClipInsideSkippedContainer_KeepsOnlyInnerScissor(int margin)
    {
        _margin = margin;
        InvisibleRenderable outer = BuildClip(false);
        InvisibleRenderable inner = Add(outer, new Rectangle(20, 20, 60, 60), draws: false);
        inner.ClipsChildren = true;
        // Crosses the inner clip's edge, but stays inside the outer clip's margin.
        Add(inner, new Rectangle(30, 30, 60, 10));

        List<DrawCommand> begins = Build("hierarchical", outer).FindAll(c => c.Kind == DrawCommandKind.BeginClip);

        begins.Count.ShouldBe(1);
        begins[0].Target.ShouldBe(inner);
    }

    [Fact]
    public void BuildDrawList_NestedClipsBothFit_SkipsBoth()
    {
        _margin = 0;
        InvisibleRenderable outer = BuildClip(false);
        InvisibleRenderable inner = Add(outer, new Rectangle(20, 20, 60, 60), draws: false);
        inner.ClipsChildren = true;
        Add(inner, new Rectangle(30, 30, 40, 10));

        BuildHasScissor("hierarchical", outer).ShouldBeFalse();
    }

    [Fact]
    public void BuildDrawList_ScissorClipInsideBoundsClip_KeepsScissor()
    {
        // Inside a Bounds clip the scissor also stands in for the enclosing Bounds test, so it stays.
        _margin = 0;
        global::Gum.GueDeriving.ContainerRuntime boundsClip = new();
        boundsClip.ClipsChildren = true;
        boundsClip.ClipMode = ClipMode.Bounds;
        _bounds[boundsClip] = new Rectangle(0, 0, 100, 100);
        InvisibleRenderable scissor = Add(boundsClip, new Rectangle(10, 10, 80, 80), draws: false);
        scissor.ClipsChildren = true;
        Add(scissor, new Rectangle(20, 20, 20, 20));

        List<DrawCommand> begins = Build("hierarchical", boundsClip).FindAll(c => c.Kind == DrawCommandKind.BeginClip);

        begins.Count.ShouldBe(1);
        begins[0].Target.ShouldBe(scissor);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(15, true)]
    public void BuildDrawList_ChildJustOutsideClip_CulledOnlyBeyondMargin(int margin, bool drawn)
    {
        // The old default margin of 15 kept a child 10px outside the clip; 0 culls it.
        _margin = margin;
        InvisibleRenderable clip = BuildClip(false);
        InvisibleRenderable outside = Add(clip, new Rectangle(110, 0, 20, 20));

        Build("hierarchical", clip).Exists(c => c.Kind == DrawCommandKind.DrawRenderable && c.Target == outside)
            .ShouldBe(drawn);
    }

    [Fact]
    public void BuildDrawList_GroupedOrderer_KeepsScissor()
    {
        // Only the hierarchical walk can drop the scissor at no cost; the grouped orderer keeps it.
        _margin = 0;
        InvisibleRenderable clip = BuildClip(false, new Rectangle(10, 10, 80, 30));

        BuildHasScissor("grouped", clip).ShouldBeTrue();
    }
}
