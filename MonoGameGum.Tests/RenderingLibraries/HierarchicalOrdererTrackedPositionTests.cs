using System;
using System.Collections.Generic;
using System.Linq;
using Gum.GueDeriving;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.RenderingLibraries;

/// <summary>
/// With a camera, <see cref="HierarchicalOrderer"/> builds each renderable's absolute position from its
/// parent's as it walks instead of re-walking the parent chain. These compare it against a mapping
/// that goes through the same camera but reads every position from the chain, so the draw list must
/// match command for command.
/// </summary>
public class HierarchicalOrdererTrackedPositionTests : BaseTestClass
{
    private static List<DrawCommand> BuildWithCamera(IList<IRenderableIpso> roots, Camera camera)
    {
        List<DrawCommand> commands = new();
        HierarchicalOrderer.Instance.BuildDrawList(roots, commands, new ClipBoundsSource(camera));
        return commands;
    }

    private static List<DrawCommand> BuildWithChainMapping(IList<IRenderableIpso> roots, Camera camera)
    {
        Func<IRenderableIpso, System.Drawing.Rectangle> scissor = r => camera.GetScissorRectangleFor(null, r);
        Func<IRenderableIpso, System.Drawing.Rectangle> cull = r => camera.GetCullTestBoundsFor(null, r);
        List<DrawCommand> commands = new();
        HierarchicalOrderer.Instance.BuildDrawList(roots, commands, new ClipBoundsSource(scissor, cull));
        return commands;
    }

    private static void ShouldMatchChainMapping(IList<IRenderableIpso> roots)
    {
        Camera camera = OrdererCullPerfProbeTests.ProbeCamera();
        List<DrawCommand> tracked = BuildWithCamera(roots, camera);
        List<DrawCommand> chain = BuildWithChainMapping(roots, camera);

        tracked.Select(c => (c.Kind, c.Target, c.EnclosingBoundsClip)).ShouldBe(chain.Select(c => (c.Kind, c.Target, c.EnclosingBoundsClip)));
    }

    [Fact]
    public void BuildDrawList_ClippedSceneWithScrolledChildren_MatchesChainMapping()
    {
        ContainerRuntime scene = OrdererCullPerfProbeTests.BuildProbeScene();
        ContainerRuntime firstClip = (ContainerRuntime)scene.Children[0];
        ColoredRectangleRuntime scrolledOff = new() { X = 0, Y = 400, Width = 12, Height = 12 };
        firstClip.Children.Add(scrolledOff);
        ColoredRectangleRuntime crossingBoundsClip = new() { X = 85, Y = 0, Width = 12, Height = 12 };
        ((ContainerRuntime)scene.Children[3]).Children.Add(crossingBoundsClip);
        scene.UpdateLayout();
        List<IRenderableIpso> roots = new() { scene };

        List<DrawCommand> tracked = BuildWithCamera(roots, OrdererCullPerfProbeTests.ProbeCamera());

        // Liveness: the cull and the Bounds clip both removed something.
        tracked.ShouldNotContain(c => c.Target == scrolledOff);
        tracked.ShouldNotContain(c => c.Target == crossingBoundsClip);
        ShouldMatchChainMapping(roots);
    }

    [Fact]
    public void BuildDrawList_RootWhoseParentIsOutsideTheWalk_UsesItsAbsolutePosition()
    {
        ContainerRuntime offsetParent = new() { X = 200, Y = 150, Width = 200, Height = 200 };
        ContainerRuntime clip = new() { X = 10, Y = 10, Width = 50, Height = 50, ClipsChildren = true };
        offsetParent.Children.Add(clip);
        ColoredRectangleRuntime inside = new() { X = 5, Y = 5, Width = 10, Height = 10 };
        ColoredRectangleRuntime outside = new() { X = 5, Y = 120, Width = 10, Height = 10 };
        clip.Children.Add(inside);
        clip.Children.Add(outside);
        offsetParent.UpdateLayout();
        List<IRenderableIpso> roots = new() { clip };

        List<DrawCommand> tracked = BuildWithCamera(roots, OrdererCullPerfProbeTests.ProbeCamera());

        tracked.ShouldContain(c => c.Target == inside);
        tracked.ShouldNotContain(c => c.Target == outside);
        ShouldMatchChainMapping(roots);
    }
}
