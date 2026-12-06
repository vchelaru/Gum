using Gum.GueDeriving;
using Gum.Wireframe;
using Raylib_cs;
using Shouldly;
using static Raylib_cs.Raylib;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// A Container's Alpha fades its children without a render target; other parents do not pass their
/// alpha down. Each scene draws a white fill over a black clear, so the red channel at the center is
/// the fill's effective alpha. The fills are centered, so the render texture's vertical flip does not matter.
/// </summary>
#pragma warning disable CS0618 // ColoredRectangleRuntime is obsolete; simplest solid fill.
public class ContainerAlphaCascadeTests : BaseTestClass
{
    private const int Size = 100;

    [Fact]
    public void ColoredRectangleParent_DoesNotFadeItsChildren()
    {
        ColoredRectangleRuntime parent = new() { Width = Size, Height = Size, Color = new Color(0, 0, 0, 128) };
        parent.AddChild(WhiteFill());

        CenterRed(parent).ShouldBeInRange(253, 255);
    }

    [Fact]
    public void Container_FadesItsChildren()
    {
        ContainerRuntime container = new() { Width = Size, Height = Size, Alpha = 128 };
        container.AddChild(WhiteFill());

        CenterRed(container).ShouldBeInRange(126, 130);
    }

    [Fact]
    public void NestedContainers_MultiplyTheirAlpha()
    {
        ContainerRuntime outer = new() { Width = Size, Height = Size, Alpha = 128 };
        ContainerRuntime inner = new() { Width = Size, Height = Size, Alpha = 128 };
        outer.AddChild(inner);
        inner.AddChild(WhiteFill());

        CenterRed(outer).ShouldBeInRange(62, 66);
    }

    [Fact]
    public void Container_FadesFilledShapeChild()
    {
        ContainerRuntime container = new() { Width = Size, Height = Size, Alpha = 128 };
        container.AddChild(new RectangleRuntime
        {
            X = 20, Y = 20, Width = 60, Height = 60, IsFilled = true, FillColor = Color.White,
        });

        CenterRed(container).ShouldBeInRange(126, 130);
    }

    [Fact]
    public void RenderTargetContainer_FadesItsChildrenOnce()
    {
        ContainerRuntime container = new() { Width = Size, Height = Size, Alpha = 128, IsRenderTarget = true };
        container.AddChild(WhiteFill());

        CenterRed(container).ShouldBeInRange(126, 130);
    }

    [Fact]
    public void RenderTargetContainer_InsideFadedContainer_CompositesAtTheProduct()
    {
        ContainerRuntime outer = new() { Width = Size, Height = Size, Alpha = 128 };
        ContainerRuntime renderTarget = new() { Width = Size, Height = Size, Alpha = 128, IsRenderTarget = true };
        outer.AddChild(renderTarget);
        renderTarget.AddChild(WhiteFill());

        CenterRed(outer).ShouldBeInRange(62, 66);
    }

    [Fact]
    public void Container_FadesTextChild()
    {
        ContainerRuntime opaque = new() { Width = Size, Height = Size };
        opaque.AddChild(WhiteText());
        ContainerRuntime faded = new() { Width = Size, Height = Size, Alpha = 128 };
        faded.AddChild(WhiteText());

        int opaqueRed = Read(opaque, MaxRed);
        int fadedRed = Read(faded, MaxRed);

        opaqueRed.ShouldBeGreaterThan(250);
        fadedRed.ShouldBeInRange(125, 131);
    }

    private static TextRuntime WhiteText() => new()
    {
        X = 10, Y = 30, Width = 80, Text = "MMMM", FontSize = 30, Red = 255, Green = 255, Blue = 255,
    };

    private static int MaxRed(Image image)
    {
        int max = 0;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                max = System.Math.Max(max, GetImageColor(image, x, y).R);
            }
        }
        return max;
    }

    private static ColoredRectangleRuntime WhiteFill() =>
        new() { X = 20, Y = 20, Width = 60, Height = 60, Color = Color.White };

    private static int CenterRed(GraphicalUiElement root) =>
        Read(root, image => GetImageColor(image, Size / 2, Size / 2).R);

    private static int Read(GraphicalUiElement root, System.Func<Image, int> read)
    {
        Gum.GumService.Default.Root.Children.Add(root);
        Gum.GumService.Default.Root.UpdateLayout();

        RenderTexture2D host = LoadRenderTexture(Size, Size);
        try
        {
            BeginDrawing();
            BeginTextureMode(host);
            ClearBackground(Color.Black);
            Gum.GumService.Default.Draw();
            EndTextureMode();
            EndDrawing();
            Image image = LoadImageFromTexture(host.Texture);
            try
            {
                return read(image);
            }
            finally
            {
                UnloadImage(image);
            }
        }
        finally
        {
            UnloadRenderTexture(host);
            Gum.GumService.Default.Root.Children.Clear();
        }
    }
}
