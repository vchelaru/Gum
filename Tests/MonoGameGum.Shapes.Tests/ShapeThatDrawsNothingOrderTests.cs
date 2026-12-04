using System.Collections.Generic;
using System.Linq;
using Gum.Renderables;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace MonoGameGum.Shapes.Tests;

/// <summary>
/// A shape that draws no pixels (a transparent fill slot, a zero-width stroke slot) is left out of
/// the draw list, while its children are still drawn. A transparent shape that still changes pixels
/// (an alpha-only blend, a dropshadow) is kept.
/// </summary>
public class ShapeThatDrawsNothingOrderTests
{
    public static IEnumerable<object[]> Orderers()
    {
        yield return new object[] { "Hierarchical" };
        yield return new object[] { "BatchKeyGrouped" };
    }

    private static List<IRenderableIpso> Drawn(string ordererName, IRenderableIpso root)
    {
        IRenderableOrderer orderer = ordererName == "Hierarchical"
            ? new HierarchicalOrderer()
            : new BatchKeyGroupedOrderer();
        Layer layer = new Layer();
        layer.Add(root);
        List<DrawCommand> commands = new();
        orderer.BuildDrawList(layer, commands);
        return commands.Where(c => c.Kind == DrawCommandKind.DrawRenderable).Select(c => c.Target).ToList();
    }

    private static Circle TransparentFill() => new()
    {
        Width = 40, Height = 40, IsFilled = true, StrokeWidth = 0, Color = new Microsoft.Xna.Framework.Color(255, 0, 0, 0),
    };

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_TransparentFillWithStrokeChild_EmitsOnlyTheStroke(string orderer)
    {
        Circle fill = TransparentFill();
        Circle stroke = new() { Width = 40, Height = 40, IsFilled = false, StrokeWidth = 2, Color = Microsoft.Xna.Framework.Color.White };
        stroke.Parent = fill;

        Drawn(orderer, fill).ShouldBe(new IRenderableIpso[] { stroke });
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_ZeroWidthStroke_IsLeftOut(string orderer)
    {
        RoundedRectangle stroke = new() { Width = 40, Height = 40, IsFilled = false, StrokeWidth = 0, Color = Microsoft.Xna.Framework.Color.White };

        Drawn(orderer, stroke).ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_TransparentFillUnderAlphaOnlyBlend_IsEmitted(string orderer)
    {
        Circle fill = TransparentFill();
        fill.Blend = Gum.RenderingLibrary.Blend.ReplaceAlpha;

        Drawn(orderer, fill).ShouldBe(new IRenderableIpso[] { fill });
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_TransparentFillWithDropshadow_IsEmitted(string orderer)
    {
        Circle fill = TransparentFill();
        fill.HasDropshadow = true;

        Drawn(orderer, fill).ShouldBe(new IRenderableIpso[] { fill });
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_TransparentFillThatClipsChildren_IsEmitted(string orderer)
    {
        Circle fill = TransparentFill();
        fill.ClipsChildren = true;

        Drawn(orderer, fill).ShouldBe(new IRenderableIpso[] { fill });
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_TransparentFillAsRenderTarget_IsEmitted(string orderer)
    {
        Circle fill = TransparentFill();
        fill.IsRenderTarget = true;

        Drawn(orderer, fill).ShouldBe(new IRenderableIpso[] { fill });
    }

    [Theory]
    [MemberData(nameof(Orderers))]
    public void BuildDrawList_OpaqueFill_IsEmitted(string orderer)
    {
        Circle fill = TransparentFill();
        fill.Color = Microsoft.Xna.Framework.Color.White;

        Drawn(orderer, fill).ShouldBe(new IRenderableIpso[] { fill });
    }
}
