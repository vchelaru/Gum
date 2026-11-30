using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using SkiaGum.Renderables;
using SkiaSharp;
using System.Linq;

namespace SkiaGum.Tests.GueDeriving;

/// <summary>
/// The gradient on a Circle or Rectangle starts at the body color: the fill slot's Red1..Alpha1 at
/// FillColor and the stroke slot's at StrokeColor, whenever a gradient is drawn or the start is read,
/// however the colors and the gradient were set and in whatever order.
/// </summary>
public class ShapeGradientStartTests
{
    public ShapeGradientStartTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
    }

    private static (RenderableShapeBase fill, RenderableShapeBase stroke) Slots(object? renderableComponent)
    {
        RenderableShapeBase fill = (RenderableShapeBase)renderableComponent!;
        RenderableShapeBase stroke = (RenderableShapeBase)((IRenderableIpso)fill).Children.Single();
        return (fill, stroke);
    }

    private static void ShouldStartAt(RenderableShapeBase slot, SKColor expected)
    {
        new SKColor((byte)slot.Red1, (byte)slot.Green1, (byte)slot.Blue1, (byte)slot.Alpha1).ShouldBe(expected);
    }

    [Fact]
    public void Circle_UseGradientAfterColorChanges_StartsAtCurrentBodyColors()
    {
        CircleRuntime sut = new() { IsFilled = true };
        sut.FillColor = new SKColor(10, 20, 30, 40);
        sut.StrokeRed = 50;
        sut.StrokeGreen = 60;
        sut.StrokeBlue = 70;
        sut.StrokeAlpha = 80;

        sut.UseGradient = true;

        var (fill, stroke) = Slots(sut.RenderableComponent);
        ShouldStartAt(fill, new SKColor(10, 20, 30, 40));
        ShouldStartAt(stroke, new SKColor(50, 60, 70, 80));
    }

    [Fact]
    public void Rectangle_UseGradientAfterColorChanges_StartsAtCurrentBodyColors()
    {
        RectangleRuntime sut = new() { IsFilled = true };
        sut.FillRed = 10;
        sut.FillGreen = 20;
        sut.FillBlue = 30;
        sut.FillAlpha = 40;
        sut.StrokeColor = new SKColor(50, 60, 70, 80);

        sut.UseGradient = true;

        var (fill, stroke) = Slots(sut.RenderableComponent);
        ShouldStartAt(fill, new SKColor(10, 20, 30, 40));
        ShouldStartAt(stroke, new SKColor(50, 60, 70, 80));
    }

    [Fact]
    public void Circle_ColorChangesWhileGradientOnAndAfterReenable_FollowBodyColors()
    {
        CircleRuntime sut = new() { IsFilled = true, UseGradient = true };
        sut.FillColor = new SKColor(1, 2, 3, 4);
        sut.StrokeColor = new SKColor(5, 6, 7, 8);
        var (fill, stroke) = Slots(sut.RenderableComponent);
        ShouldStartAt(fill, new SKColor(1, 2, 3, 4));
        ShouldStartAt(stroke, new SKColor(5, 6, 7, 8));

        sut.UseGradient = false;
        sut.FillColor = new SKColor(11, 12, 13, 14);
        sut.StrokeColor = new SKColor(15, 16, 17, 18);
        sut.IsFilled = false;
        sut.UseGradient = true;

        ShouldStartAt(fill, new SKColor(11, 12, 13, 14));
        ShouldStartAt(stroke, new SKColor(15, 16, 17, 18));
        stroke.UseGradient.ShouldBeTrue();
        fill.UseGradient.ShouldBeFalse();
    }

    [Fact]
    public void Rectangle_Clone_StartsAtBodyColorsWithGradientOnOrTurnedOnLater()
    {
        RectangleRuntime gradientOn = new() { IsFilled = true, UseGradient = true };
        gradientOn.FillColor = new SKColor(10, 20, 30, 40);
        gradientOn.StrokeColor = new SKColor(50, 60, 70, 80);
        RectangleRuntime gradientOff = new() { IsFilled = true };
        gradientOff.FillColor = new SKColor(90, 91, 92, 93);
        gradientOff.StrokeColor = new SKColor(94, 95, 96, 97);

        RectangleRuntime cloneOn = (RectangleRuntime)gradientOn.Clone();
        RectangleRuntime cloneOff = (RectangleRuntime)gradientOff.Clone();
        cloneOff.UseGradient = true;

        var (onFill, onStroke) = Slots(cloneOn.RenderableComponent);
        ShouldStartAt(onFill, new SKColor(10, 20, 30, 40));
        ShouldStartAt(onStroke, new SKColor(50, 60, 70, 80));
        var (offFill, offStroke) = Slots(cloneOff.RenderableComponent);
        ShouldStartAt(offFill, new SKColor(90, 91, 92, 93));
        ShouldStartAt(offStroke, new SKColor(94, 95, 96, 97));
    }

    [Fact]
    public void Circle_Clone_StartsAtBodyColorsWhenGradientTurnedOnLater()
    {
        CircleRuntime source = new() { IsFilled = true };
        source.FillColor = new SKColor(90, 91, 92, 93);
        source.StrokeColor = new SKColor(94, 95, 96, 97);

        CircleRuntime clone = (CircleRuntime)source.Clone();
        clone.UseGradient = true;

        var (fill, stroke) = Slots(clone.RenderableComponent);
        ShouldStartAt(fill, new SKColor(90, 91, 92, 93));
        ShouldStartAt(stroke, new SKColor(94, 95, 96, 97));
    }

    // The runtime's Red1..Alpha1 (reached by GetProperty and variable references on Skia) read the fill
    // slot's start, which follows FillColor even while the gradient is off.
    [Fact]
    public void Circle_GradientStartRead_WhileGradientOff_IsFillColor()
    {
        CircleRuntime sut = new() { IsFilled = true };

        sut.FillColor = new SKColor(10, 20, 30, 40);

        SkiaShapeRuntime asBase = sut;
        new SKColor((byte)asBase.Red1, (byte)asBase.Green1, (byte)asBase.Blue1, (byte)asBase.Alpha1)
            .ShouldBe(new SKColor(10, 20, 30, 40));
    }
}
