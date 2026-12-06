using Gum;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using SkiaSharp;

namespace SkiaGum.Tests.Renderables;

/// <summary>
/// A Container's Alpha fades its children without a render target; other parents do not pass their
/// alpha down. The scenes match MonoGameGum.IntegrationTests' and RaylibGum.Tests'
/// <c>ContainerAlphaCascadeTests</c>: white content over a black canvas, so the red channel is the
/// content's effective alpha.
/// </summary>
public class ContainerAlphaCascadeTests
{
    private const int Size = 100;

    [Fact]
    public void FilledRectangleParent_DoesNotFadeItsChildren()
    {
        RectangleRuntime parent = new() { Width = Size, Height = Size, IsFilled = true, StrokeWidth = 0, FillColor = SKColors.Black.WithAlpha(128) };
        parent.Children.Add(WhiteFill());

        CenterRed(parent).ShouldBeInRange(253, 255);
    }

    [Fact]
    public void Container_FadesItsChildren()
    {
        ContainerRuntime container = new() { Width = Size, Height = Size, Alpha = 128 };
        container.Children.Add(WhiteFill());

        CenterRed(container).ShouldBeInRange(126, 130);
    }

    [Fact]
    public void NestedContainers_MultiplyTheirAlpha()
    {
        ContainerRuntime outer = new() { Width = Size, Height = Size, Alpha = 128 };
        ContainerRuntime inner = new() { Width = Size, Height = Size, Alpha = 128 };
        outer.Children.Add(inner);
        inner.Children.Add(WhiteFill());

        CenterRed(outer).ShouldBeInRange(62, 66);
    }

    [Fact]
    public void Container_FadesSpriteChild()
    {
        using SKBitmap texture = new(4, 4);
        texture.Erase(SKColors.White);
        ContainerRuntime container = new() { Width = Size, Height = Size, Alpha = 128 };
        container.Children.Add(new SpriteRuntime
        {
            Texture = texture, X = 20, Y = 20, Width = 60, Height = 60,
            WidthUnits = DimensionUnitType.Absolute, HeightUnits = DimensionUnitType.Absolute,
        });

        CenterRed(container).ShouldBeInRange(126, 130);
    }

    [Fact]
    public void RenderTargetContainer_FadesItsChildrenOnce()
    {
        ContainerRuntime container = new() { Width = Size, Height = Size, Alpha = 128, IsRenderTarget = true };
        container.Children.Add(WhiteFill());

        CenterRed(container).ShouldBeInRange(126, 130);
    }

    [Fact]
    public void RenderTargetContainer_InsideFadedContainer_CompositesAtTheProduct()
    {
        ContainerRuntime outer = new() { Width = Size, Height = Size, Alpha = 128 };
        ContainerRuntime renderTarget = new() { Width = Size, Height = Size, Alpha = 128, IsRenderTarget = true };
        outer.Children.Add(renderTarget);
        renderTarget.Children.Add(WhiteFill());

        CenterRed(outer).ShouldBeInRange(62, 66);
    }

    [Fact]
    public void Container_FadesTextChild()
    {
        ContainerRuntime opaque = new() { Width = Size, Height = Size };
        opaque.Children.Add(WhiteText());
        ContainerRuntime faded = new() { Width = Size, Height = Size, Alpha = 128 };
        faded.Children.Add(WhiteText());

        int opaqueRed = MaxRed(opaque);
        int fadedRed = MaxRed(faded);

        opaqueRed.ShouldBeGreaterThan(250);
        fadedRed.ShouldBeInRange(125, 131);
    }

    private static RectangleRuntime WhiteFill() => new()
    {
        X = 20, Y = 20, Width = 60, Height = 60, IsFilled = true, StrokeWidth = 0, FillColor = SKColors.White,
    };

    private static TextRuntime WhiteText() => new()
    {
        X = 10, Y = 30, Width = 80, Text = "MMMM", FontSize = 30, Color = SKColors.White,
    };

    private static int CenterRed(GraphicalUiElement root)
    {
        using SKBitmap bitmap = Render(root);
        return bitmap.GetPixel(Size / 2, Size / 2).Red;
    }

    private static int MaxRed(GraphicalUiElement root)
    {
        using SKBitmap bitmap = Render(root);
        int max = 0;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                max = System.Math.Max(max, bitmap.GetPixel(x, y).Red);
            }
        }
        return max;
    }

    private static SKBitmap Render(GraphicalUiElement root)
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(Size, Size));
        surface.Canvas.Clear(SKColors.Black);
        GumService.Default.Initialize(surface.Canvas, Size, Size);
        GumService.Default.Root.Children.Add(root);

        GumService.Default.Draw();

        using SKImage image = surface.Snapshot();
        return SKBitmap.FromImage(image);
    }
}
