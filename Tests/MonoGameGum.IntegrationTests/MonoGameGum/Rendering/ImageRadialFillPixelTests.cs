using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Renderables;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using Shouldly;
using System;
using Xunit;
using GumSprite = RenderingLibrary.Graphics.Sprite;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// Issue #7060: a Forms <see cref="Image"/> with <see cref="ImageFillMode.Radial"/> draws, through
/// Gum.Shapes, only the wedge swept clockwise from the top. Real GL, Apos.Shapes. The image is 100x100
/// at (20, 20), so its center is (70, 70).
/// </summary>
[Collection(SharedGame.CollectionName)]
public class ImageRadialFillPixelTests : BaseTestClass
{
    private const int CaptureSize = 160;

    private static readonly XnaColor Red = new XnaColor((byte)255, (byte)0, (byte)0, (byte)255);
    private static readonly XnaColor Blue = new XnaColor((byte)0, (byte)0, (byte)255, (byte)255);

    [Fact]
    public void Radial_AtZero_DrawsNothing()
    {
        XnaColor[] pixels = Render(fillAmount: 0);

        IsDrawn(pixels, 95, 45).ShouldBeFalse();
        IsDrawn(pixels, 45, 95).ShouldBeFalse();
    }

    [Fact]
    public void Radial_AtAQuarter_DrawsTheTopRightQuarter()
    {
        XnaColor[] pixels = Render(fillAmount: .25f);

        IsDrawn(pixels, 95, 45).ShouldBeTrue();
        IsDrawn(pixels, 45, 45).ShouldBeFalse();
        IsDrawn(pixels, 95, 95).ShouldBeFalse();
        IsDrawn(pixels, 45, 95).ShouldBeFalse();
    }

    [Fact]
    public void Radial_AtAnEighth_CutsTheQuarterAlongTheHand()
    {
        XnaColor[] pixels = Render(fillAmount: .125f);

        // 14 degrees clockwise from the top: swept. 77 degrees: not yet.
        IsDrawn(pixels, 80, 30).ShouldBeTrue();
        IsDrawn(pixels, 115, 60).ShouldBeFalse();
        IsDrawn(pixels, 45, 45).ShouldBeFalse();
    }

    [Fact]
    public void Radial_AtAHalf_DrawsTheRightHalf()
    {
        XnaColor[] pixels = Render(fillAmount: .5f);

        IsDrawn(pixels, 95, 45).ShouldBeTrue();
        IsDrawn(pixels, 95, 95).ShouldBeTrue();
        IsDrawn(pixels, 45, 45).ShouldBeFalse();
        IsDrawn(pixels, 45, 95).ShouldBeFalse();
        // Right half of the texture is blue.
        pixels[(70 * CaptureSize) + 110].ShouldBe(Blue);
    }

    [Fact]
    public void Radial_AtOne_DrawsTheWholeImage()
    {
        XnaColor[] pixels = Render(fillAmount: 1);

        IsDrawn(pixels, 95, 45).ShouldBeTrue();
        IsDrawn(pixels, 95, 95).ShouldBeTrue();
        IsDrawn(pixels, 45, 45).ShouldBeTrue();
        IsDrawn(pixels, 45, 95).ShouldBeTrue();
    }

    [Fact]
    public void Radial_UnderFlippedParent_ShowsTheSameTexelsAsTheUnfilledImage()
    {
        XnaColor[] whole = Render(fillAmount: 1, isParentFlipped: true);
        XnaColor[] half = Render(fillAmount: .5f, isParentFlipped: true);

        // The flip mirrors the texture, so the right half of the screen shows the texture's red left half.
        whole[(70 * CaptureSize) + 110].ShouldBe(Red);
        half[(70 * CaptureSize) + 110].ShouldBe(Red);
        half[(70 * CaptureSize) + 95].ShouldBe(whole[(70 * CaptureSize) + 95]);
        IsDrawn(half, 45, 70).ShouldBeFalse();
    }

    [Fact]
    public void Radial_BetweenShapesAndSprites_KeepsDrawOrder()
    {
        using ShapeGameLease game = new ShapeGameLease();
        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;

        using Texture2D texture = new Texture2D(gd, 1, 1);
        texture.SetData(new[] { Blue });

        // Sprite, shape, radial image, shape, sprite, each overlapping the one before by half.
        ContainerRuntime root = new() { Width = CaptureSize, Height = CaptureSize };
#pragma warning disable CS0618 // ColoredRectangleRuntime is obsolete; simplest SpriteBatch fill.
        ColoredRectangleRuntime first = new() { X = 0, Y = 0, Width = 60, Height = 60, Color = Red };
        ColoredRectangleRuntime last = new() { X = 120, Y = 0, Width = 60, Height = 60, Color = new XnaColor((byte)0, (byte)255, (byte)255, (byte)255) };
#pragma warning restore CS0618
        RectangleRuntime second = new() { X = 30, Y = 0, Width = 60, Height = 60, IsFilled = true, FillColor = new XnaColor((byte)0, (byte)255, (byte)0, (byte)255) };
        RectangleRuntime fourth = new() { X = 90, Y = 0, Width = 60, Height = 60, IsFilled = true, FillColor = new XnaColor((byte)255, (byte)0, (byte)255, (byte)255) };
        Image image = new();
        ((GumSprite)image.Visual.RenderableComponent!).Texture = texture;
        image.Visual.X = 60;
        image.Visual.Width = 60;
        image.Visual.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        image.Visual.Height = 60;
        image.Visual.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        image.FillMode = ImageFillMode.Radial;
        image.FillAmount = .75f;
        root.AddChild(first);
        root.AddChild(second);
        root.AddChild(image.Visual);
        root.AddChild(fourth);
        root.AddChild(last);
        root.AddToManagers(managers, null);
        root.UpdateLayout();

        image.Visual.BatchKey.ShouldBe("Apos.Shapes.Texture");
        XnaColor[] pixels = DrawToCapture(gd, managers);
        root.RemoveFromManagers();

        pixels[(45 * CaptureSize) + 45].ShouldBe(new XnaColor((byte)0, (byte)255, (byte)0, (byte)255));
        // The image's swept bottom-left covers the shape; its unswept top-left lets the shape show.
        pixels[(45 * CaptureSize) + 75].ShouldBe(Blue);
        pixels[(15 * CaptureSize) + 75].ShouldBe(new XnaColor((byte)0, (byte)255, (byte)0, (byte)255));
        pixels[(45 * CaptureSize) + 105].ShouldBe(new XnaColor((byte)255, (byte)0, (byte)255, (byte)255));
        pixels[(45 * CaptureSize) + 135].ShouldBe(new XnaColor((byte)0, (byte)255, (byte)255, (byte)255));
    }

    [Fact]
    public void Radial_ShapesReferencedButShapeRendererNotInitialized_DrawsTheWholeImageInTheSpriteBatch()
    {
        using PlainGameLease game = new PlainGameLease();
        AposShapeRuntime.RegisterRuntimeTypes();
        if (ShapeRenderer.Self.IsInitialized)
        {
            ShapeRenderer.Self.Uninitialize();
        }
        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;

        using Texture2D texture = new Texture2D(gd, 1, 1);
        texture.SetData(new[] { Blue });
        ContainerRuntime root = new() { Width = CaptureSize, Height = CaptureSize };
        Image image = new();
        ((GumSprite)image.Visual.RenderableComponent!).Texture = texture;
        image.Visual.Width = 60;
        image.Visual.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        image.Visual.Height = 60;
        image.Visual.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        image.FillMode = ImageFillMode.Radial;
        image.FillAmount = .25f;
        root.AddChild(image.Visual);
        root.AddToManagers(managers, null);
        root.UpdateLayout();

        image.Visual.BatchKey.ShouldBe("SpriteBatch");
        XnaColor[] pixels = DrawToCapture(gd, managers);
        root.RemoveFromManagers();

        pixels[(15 * CaptureSize) + 45].ShouldBe(Blue);
        pixels[(45 * CaptureSize) + 45].ShouldBe(Blue);
        pixels[(45 * CaptureSize) + 15].ShouldBe(Blue);
        pixels[(15 * CaptureSize) + 15].ShouldBe(Blue);
    }

    // Gum initialized without UseShapes.
    private sealed class PlainGameLease : SharedGameLease
    {
        public PlainGameLease()
        {
            Gum.GumService.Default.Initialize(Game, Gum.Forms.DefaultVisualsVersion.V3);
        }

        protected override void OnDispose()
        {
            if (Gum.GumService.Default.IsInitialized)
            {
                Gum.GumService.Default.Uninitialize();
            }
        }
    }

    private static XnaColor[] DrawToCapture(GraphicsDevice gd, SystemManagers managers)
    {
        using RenderTarget2D capture = new(gd, CaptureSize, CaptureSize, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        gd.SetRenderTarget(capture);
        gd.Clear(XnaColor.Black);
        managers.Renderer.Draw(managers);
        gd.SetRenderTarget(null);
        XnaColor[] pixels = new XnaColor[CaptureSize * CaptureSize];
        capture.GetData(pixels);
        return pixels;
    }

    private static bool IsDrawn(XnaColor[] pixels, int x, int y)
    {
        XnaColor pixel = pixels[(y * CaptureSize) + x];
        return pixel.R > 128 || pixel.B > 128;
    }

    private static XnaColor[] Render(float fillAmount, bool isParentFlipped = false)
    {
        using ShapeGameLease game = new ShapeGameLease();
        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;

        // Left half red, right half blue.
        using Texture2D texture = new Texture2D(gd, 4, 4);
        XnaColor[] texels = new XnaColor[16];
        for (int i = 0; i < texels.Length; i++)
        {
            texels[i] = i % 4 < 2 ? Red : Blue;
        }
        texture.SetData(texels);

        ContainerRuntime root = new();
        root.Width = CaptureSize;
        root.Height = CaptureSize;

        ContainerRuntime parent = new()
        {
            X = 20,
            Y = 20,
            Width = 100,
            Height = 100,
            FlipHorizontal = isParentFlipped,
        };
        root.AddChild(parent);

        Image image = new();
        ((GumSprite)image.Visual.RenderableComponent!).Texture = texture;
        image.Visual.Width = 100;
        image.Visual.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        image.Visual.Height = 100;
        image.Visual.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        image.FillMode = ImageFillMode.Radial;
        image.FillAmount = fillAmount;
        parent.AddChild(image.Visual);

        root.AddToManagers(managers, null);
        root.UpdateLayout();

        using RenderTarget2D capture = new(gd, CaptureSize, CaptureSize, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        gd.SetRenderTarget(capture);
        gd.Clear(XnaColor.Black);
        managers.Renderer.Draw(managers);
        gd.SetRenderTarget(null);

        XnaColor[] pixels = new XnaColor[CaptureSize * CaptureSize];
        capture.GetData(pixels);
        root.RemoveFromManagers();
        return pixels;
    }
}
