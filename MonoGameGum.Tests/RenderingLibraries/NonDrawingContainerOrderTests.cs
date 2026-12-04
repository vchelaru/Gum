using System.Collections.Generic;
using System.Linq;
using Gum.GueDeriving;
using Gum.Wireframe;
using MonoGameGum.TestsCommon;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.RenderingLibraries;

/// <summary>
/// A plain container draws nothing, so the orderers leave it out of the draw list while still
/// walking its children. A container that changes how its children render (a render target, a
/// clip, a non-default alpha or blend) is still emitted.
/// </summary>
public class NonDrawingContainerOrderTests : BaseTestClass
{
    public static IEnumerable<object[]> Orderers()
    {
        yield return new object[] { "Hierarchical" };
        yield return new object[] { "BatchKeyGrouped" };
    }

    private static List<DrawCommand> Build(string ordererName, params GraphicalUiElement[] roots)
    {
        IRenderableOrderer orderer = ordererName == "Hierarchical"
            ? new HierarchicalOrderer()
            : new BatchKeyGroupedOrderer();
        List<DrawCommand> commands = new List<DrawCommand>();
        orderer.BuildDrawList(roots.Cast<IRenderableIpso>().ToList(), commands);
        return commands;
    }

    private static ContainerRuntime ContainerWithSprite(string name, float x, out SpriteRuntime sprite)
    {
        ContainerRuntime container = new() { Name = name, X = x, Width = 40, Height = 40 };
        sprite = new SpriteRuntime { Name = name + "Sprite", Width = 40, Height = 40 };
        container.AddChild(sprite);
        container.UpdateLayout();
        return container;
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_PlainContainer_EmitsOnlyItsChild(string orderer)
    {
        ContainerRuntime container = ContainerWithSprite("c", 0, out SpriteRuntime sprite);

        List<DrawCommand> commands = Build(orderer, container);

        commands.Select(c => c.Target).ShouldBe(new IRenderableIpso[] { sprite });
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_RenderTargetContainer_IsEmitted(string orderer)
    {
        ContainerRuntime container = ContainerWithSprite("c", 0, out _);
        container.IsRenderTarget = true;

        List<DrawCommand> commands = Build(orderer, container);

        commands.ShouldContain(c => c.Kind == DrawCommandKind.DrawRenderable && ReferenceEquals(c.Target, container));
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_ClippingContainer_IsEmittedInsideItsClip(string orderer)
    {
        ContainerRuntime container = ContainerWithSprite("c", 0, out SpriteRuntime sprite);
        container.ClipsChildren = true;

        List<DrawCommand> commands = Build(orderer, container);

        commands.Select(c => (c.Kind, c.Target)).ShouldBe(new (DrawCommandKind, IRenderableIpso)[]
        {
            (DrawCommandKind.BeginClip, container),
            (DrawCommandKind.DrawRenderable, container),
            (DrawCommandKind.DrawRenderable, sprite),
            (DrawCommandKind.EndClip, container),
        });
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_ContainerWithAlpha_IsEmitted(string orderer)
    {
        ContainerRuntime container = ContainerWithSprite("c", 0, out _);
        container.Alpha = 128;

        List<DrawCommand> commands = Build(orderer, container);

        commands.ShouldContain(c => ReferenceEquals(c.Target, container));
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_ContainerWithAdditiveBlend_IsEmitted(string orderer)
    {
        ContainerRuntime container = ContainerWithSprite("c", 0, out _);
        container.Blend = Gum.RenderingLibrary.Blend.Additive;

        List<DrawCommand> commands = Build(orderer, container);

        commands.ShouldContain(c => ReferenceEquals(c.Target, container));
    }

    private class DrawingContainer : ContainerRuntime
    {
        public override void Render(ISystemManagers managers) => base.Render(managers);
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_ContainerSubclassOverridingRender_IsEmitted(string orderer)
    {
        DrawingContainer container = new() { Width = 40, Height = 40 };

        List<DrawCommand> commands = Build(orderer, container);

        commands.ShouldContain(c => ReferenceEquals(c.Target, container));
    }

    private static List<DrawCommand> BuildRenderable(string ordererName, IRenderableIpso root)
    {
        IRenderableOrderer orderer = ordererName == "Hierarchical"
            ? new HierarchicalOrderer()
            : new BatchKeyGroupedOrderer();
        List<DrawCommand> commands = new List<DrawCommand>();
        orderer.BuildDrawList(new List<IRenderableIpso> { root }, commands);
        return commands;
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_UnwrappedInvisibleRenderable_IsLeftOut(string orderer)
    {
        InvisibleRenderable container = new() { Width = 40, Height = 40 };

        BuildRenderable(orderer, container).ShouldBeEmpty();
    }

    private class DerivedInvisibleRenderable : InvisibleRenderable
    {
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_InvisibleRenderableSubclass_IsEmitted(string orderer)
    {
        DerivedInvisibleRenderable container = new() { Width = 40, Height = 40 };

        BuildRenderable(orderer, container).ShouldContain(c => ReferenceEquals(c.Target, container));
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_OverlappingPlainContainers_KeepTheirChildrenInDepthFirstOrder(string orderer)
    {
        ContainerRuntime first = ContainerWithSprite("a", 0, out SpriteRuntime firstSprite);
        ContainerRuntime second = ContainerWithSprite("b", 20, out SpriteRuntime secondSprite);

        List<DrawCommand> commands = Build(orderer, first, second);

        commands.Select(c => c.Target).ShouldBe(new IRenderableIpso[] { firstSprite, secondSprite });
    }
}
