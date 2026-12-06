using Microsoft.Xna.Framework.Graphics;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// A Container's Alpha fades its children without a render target; other parents do not pass their
/// alpha down. Each scene draws a white 60x60 fill over a black clear, so the red channel at (30, 30)
/// is the fill's effective alpha.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class ContainerAlphaCascadeTests : BaseTestClass
{
    private const int Size = 100;

#pragma warning disable CS0618 // ColoredRectangleRuntime is obsolete; simplest solid fill.
    [Fact]
    public void ColoredRectangleParent_DoesNotFadeItsChildren()
    {
        ColoredRectangleRuntime parent = new() { Width = Size, Height = Size, Color = XnaColor.Black, Alpha = 128 };
        parent.AddChild(new ColoredRectangleRuntime { X = 20, Y = 20, Width = 60, Height = 60, Color = XnaColor.White });

        XnaColor[] pixels = Capture(parent);

        AssertGray(pixels, 30, 30, 255);
    }

    [Fact]
    public void Container_FadesItsChildren()
    {
        ContainerRuntime container = new() { Width = Size, Height = Size, Alpha = 128 };
        container.AddChild(new ColoredRectangleRuntime { X = 20, Y = 20, Width = 60, Height = 60, Color = XnaColor.White });

        XnaColor[] pixels = Capture(container);

        AssertGray(pixels, 30, 30, 128);
    }

    [Fact]
    public void NestedContainers_MultiplyTheirAlpha()
    {
        ContainerRuntime outer = new() { Width = Size, Height = Size, Alpha = 128 };
        ContainerRuntime inner = new() { Width = Size, Height = Size, Alpha = 128 };
        outer.AddChild(inner);
        inner.AddChild(new ColoredRectangleRuntime { X = 20, Y = 20, Width = 60, Height = 60, Color = XnaColor.White, Alpha = 128 });

        XnaColor[] pixels = Capture(outer);

        // 255 * 128/255 * 128/255 * 128/255
        AssertGray(pixels, 30, 30, 32);
    }

    [Fact]
    public void ContainerUnderNonContainer_StillMultipliesContainerAncestors()
    {
        ContainerRuntime outer = new() { Width = Size, Height = Size, Alpha = 128 };
        ColoredRectangleRuntime middle = new() { Width = Size, Height = Size, Color = XnaColor.Black, Alpha = 128 };
        outer.AddChild(middle);
        middle.AddChild(new ColoredRectangleRuntime { X = 20, Y = 20, Width = 60, Height = 60, Color = XnaColor.White });

        XnaColor[] pixels = Capture(outer);

        AssertGray(pixels, 30, 30, 128);
    }

    [Fact]
    public void RenderTargetContainer_FadesItsChildrenOnce()
    {
        ContainerRuntime container = new() { Width = Size, Height = Size, Alpha = 128, IsRenderTarget = true };
        container.AddChild(new ColoredRectangleRuntime { X = 20, Y = 20, Width = 60, Height = 60, Color = XnaColor.White });

        XnaColor[] pixels = Capture(container);

        AssertGray(pixels, 30, 30, 128);
    }

    [Fact]
    public void RenderTargetContainer_InsideFadedContainer_CompositesAtTheProduct()
    {
        ContainerRuntime outer = new() { Width = Size, Height = Size, Alpha = 128 };
        ContainerRuntime renderTarget = new() { Width = Size, Height = Size, Alpha = 128, IsRenderTarget = true };
        outer.AddChild(renderTarget);
        renderTarget.AddChild(new ColoredRectangleRuntime { X = 20, Y = 20, Width = 60, Height = 60, Color = XnaColor.White });

        XnaColor[] pixels = Capture(outer);

        AssertGray(pixels, 30, 30, 64);
    }

    [Fact]
    public void SiblingAfterFadedContainer_StaysOpaque()
    {
        ContainerRuntime root = new() { Width = Size, Height = Size };
        ContainerRuntime faded = new() { Width = 50, Height = Size, Alpha = 128 };
        ContainerRuntime nested = new() { Width = 50, Height = Size, Alpha = 128 };
        faded.AddChild(nested);
        nested.AddChild(new ColoredRectangleRuntime { X = 10, Y = 20, Width = 30, Height = 60, Color = XnaColor.White });
        root.AddChild(faded);
        root.AddChild(new ColoredRectangleRuntime { X = 60, Y = 20, Width = 30, Height = 60, Color = XnaColor.White });

        XnaColor[] pixels = Capture(root);

        AssertGray(pixels, 20, 50, 64);
        AssertGray(pixels, 70, 50, 255);
    }

    [Fact]
    public void FadedContainerInsideRenderTarget_FadesOnceRelativeToTarget()
    {
        ContainerRuntime outer = new() { Width = Size, Height = Size, Alpha = 128 };
        ContainerRuntime renderTarget = new() { Width = Size, Height = Size, IsRenderTarget = true };
        ContainerRuntime inner = new() { Width = Size, Height = Size, Alpha = 128 };
        outer.AddChild(renderTarget);
        renderTarget.AddChild(inner);
        inner.AddChild(new ColoredRectangleRuntime { X = 20, Y = 20, Width = 30, Height = 60, Color = XnaColor.White });
        renderTarget.AddChild(new ColoredRectangleRuntime { X = 60, Y = 20, Width = 30, Height = 60, Color = XnaColor.White });

        XnaColor[] pixels = Capture(outer);

        AssertGray(pixels, 30, 50, 64);
        AssertGray(pixels, 70, 50, 128);
    }
#pragma warning restore CS0618

    [Fact]
    public void Container_FadesShapeFillAndGradientChildren()
    {
        ContainerRuntime container = new() { Width = Size, Height = Size, Alpha = 128 };
        container.AddChild(new RoundedRectangleRuntime { X = 20, Y = 20, Width = 30, Height = 60, CornerRadius = 0, Color = XnaColor.White });
        RoundedRectangleRuntime gradient = new()
        {
            X = 50, Y = 20, Width = 30, Height = 60, CornerRadius = 0, UseGradient = true,
            Red1 = 255, Green1 = 255, Blue1 = 255, Alpha1 = 255, Red2 = 255, Green2 = 255, Blue2 = 255, Alpha2 = 255,
        };
        container.AddChild(gradient);

        XnaColor[] pixels = Capture(container);

        AssertGray(pixels, 30, 50, 128);
        AssertGray(pixels, 65, 50, 128);
    }

    [Fact]
    public void ContainerAtAlphaZero_HidesItsChildrenAndKeepsItsStackSpace()
    {
        ContainerRuntime stack = new() { Width = Size, Height = Size, ChildrenLayout = Gum.Managers.ChildrenLayout.TopToBottomStack };
        ContainerRuntime hidden = new() { Width = Size, Height = 40, Alpha = 0 };
#pragma warning disable CS0618
        hidden.AddChild(new ColoredRectangleRuntime { Width = Size, Height = 40, Color = XnaColor.White });
        ColoredRectangleRuntime below = new() { Width = Size, Height = 40, Color = XnaColor.White };
#pragma warning restore CS0618
        stack.AddChild(hidden);
        stack.AddChild(below);

        XnaColor[] pixels = Capture(stack);

        below.GetAbsoluteTop().ShouldBe(40);
        AssertGray(pixels, 50, 20, 0);
        AssertGray(pixels, 50, 60, 255);
    }

    [Fact]
    public void Container_FadesTextChild()
    {
        ContainerRuntime opaque = new() { Width = Size, Height = Size };
        opaque.AddChild(WhiteText());
        ContainerRuntime faded = new() { Width = Size, Height = Size, Alpha = 128 };
        faded.AddChild(WhiteText());

        int opaqueRed = MaxRed(Capture(opaque));
        int fadedRed = MaxRed(Capture(faded));

        opaqueRed.ShouldBeGreaterThan(250);
        fadedRed.ShouldBeInRange(125, 131);
    }

    private static readonly string TestFontPath = System.IO.Path.GetFullPath(
        System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", "SkiaGum.Tests", "Assets", "Fonts", "TestFont.ttf"));

    private static TextRuntime WhiteText() => new()
    {
        X = 10, Y = 30, Width = 80, UseCustomFont = true, CustomFontFile = TestFontPath, FontSize = 30,
        Text = "MMMM", Color = XnaColor.White,
    };

    private static int MaxRed(XnaColor[] pixels)
    {
        int max = 0;
        foreach (XnaColor pixel in pixels)
        {
            max = System.Math.Max(max, pixel.R);
        }
        return max;
    }

    private static void AssertGray(XnaColor[] pixels, int x, int y, int expected)
    {
        XnaColor actual = pixels[(y * Size) + x];
        System.Math.Abs(actual.R - expected).ShouldBeLessThanOrEqualTo(2, $"R at ({x}, {y}) was {actual.R}");
        System.Math.Abs(actual.G - expected).ShouldBeLessThanOrEqualTo(2, $"G at ({x}, {y}) was {actual.G}");
        System.Math.Abs(actual.B - expected).ShouldBeLessThanOrEqualTo(2, $"B at ({x}, {y}) was {actual.B}");
    }

    private static XnaColor[] Capture(GraphicalUiElement root)
    {
        using ShapeGameLease game = new ShapeGameLease();

        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;
        Renderer renderer = managers.Renderer;

        root.AddToManagers(managers, null);
        root.UpdateLayout();

        using RenderTarget2D capture = new(gd, Size, Size, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);

        for (int i = 0; i < 2; i++)
        {
            gd.SetRenderTarget(capture);
            gd.Clear(XnaColor.Black);
            renderer.Draw(managers);
        }
        gd.SetRenderTarget(null);

        XnaColor[] pixels = new XnaColor[Size * Size];
        capture.GetData(pixels);

        root.RemoveFromManagers();
        return pixels;
    }
}
