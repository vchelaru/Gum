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

    /// <summary>
    /// The swept part of a see-through image looks the same as the image without a fill, which the
    /// SpriteBatch draws, whether the texture or the image's own color is see-through.
    /// </summary>
    [Theory]
    [InlineData(TextureKind.Opaque, 255, false)]
    [InlineData(TextureKind.Opaque, 128, false)]
    [InlineData(TextureKind.StraightSeeThrough, 255, false)]
    [InlineData(TextureKind.StraightSeeThrough, 128, false)]
    [InlineData(TextureKind.StraightSeeThrough, 128, true)]
    [InlineData(TextureKind.PremultipliedSeeThrough, 255, false)]
    [InlineData(TextureKind.PremultipliedSeeThrough, 128, false)]
    public void Radial_SeeThrough_MatchesTheUnfilledImage(TextureKind kind, int imageAlpha, bool isInRenderTarget)
    {
        using ShapeGameLease game = new ShapeGameLease();
        XnaColor backdrop = new XnaColor((byte)20, (byte)40, (byte)200, (byte)255);

        XnaColor[] whole = RenderCentered(game.GraphicsDevice, kind, 1, 0, false, imageAlpha, isInRenderTarget, backdrop);
        XnaColor[] most = RenderCentered(game.GraphicsDevice, kind, .8f, 0, false, imageAlpha, isInRenderTarget, backdrop);

        // Right, bottom-left (whole quarters) and the swept part of the top-left quarter.
        foreach ((int x, int y) in new[] { (110, 60), (50, 110), (40, 74) })
        {
            XnaColor expected = whole[(y * CaptureSize) + x];
            XnaColor actual = most[(y * CaptureSize) + x];
            expected.ShouldNotBe(backdrop);
            string message = $"at ({x}, {y}): expected {expected}, got {actual}";
            ((int)actual.R).ShouldBeInRange(expected.R - 2, expected.R + 2, message);
            ((int)actual.G).ShouldBeInRange(expected.G - 2, expected.G + 2, message);
            ((int)actual.B).ShouldBeInRange(expected.B - 2, expected.B + 2, message);
        }
        most[(40 * CaptureSize) + 70].ShouldBe(backdrop);
    }

    [Fact]
    public void Radial_SeeThroughInAClippedParent_StopsAtTheParentsEdge()
    {
        using ShapeGameLease game = new ShapeGameLease();

        XnaColor[] pixels = RenderCentered(game.GraphicsDevice, TextureKind.StraightSeeThrough, .8f, 0, false, 255, false, XnaColor.Black, clipWidth: 110);

        ((int)pixels[(60 * CaptureSize) + 105].G).ShouldBeInRange(126, 130);
        ((int)pixels[(110 * CaptureSize) + 50].G).ShouldBeInRange(126, 130);
        pixels[(60 * CaptureSize) + 115].ShouldBe(XnaColor.Black);
    }

    /// <summary>The filter, a layer's own filter and wrap reach a radial image the way they reach the unfilled one.</summary>
    [Theory]
    [InlineData(TextureKind.StraightSeeThrough, TextureFilter.Point, null, false)]
    [InlineData(TextureKind.StraightSeeThrough, TextureFilter.Linear, null, false)]
    [InlineData(TextureKind.StraightSeeThrough, TextureFilter.Point, true, false)]
    [InlineData(TextureKind.StraightSeeThrough, TextureFilter.Linear, false, false)]
    [InlineData(TextureKind.StraightSeeThrough, TextureFilter.Point, null, true)]
    [InlineData(TextureKind.PremultipliedSeeThrough, TextureFilter.Point, null, false)]
    [InlineData(TextureKind.PremultipliedSeeThrough, TextureFilter.Linear, null, false)]
    [InlineData(TextureKind.PremultipliedSeeThrough, TextureFilter.Point, null, true)]
    public void Radial_StretchedTexture_IsFilteredLikeTheUnfilledImage(TextureKind kind, TextureFilter filter, bool? layerIsLinear, bool wrap)
    {
        using ShapeGameLease game = new ShapeGameLease();
        global::RenderingLibrary.Graphics.Renderer.TextureFilter = filter;

        XnaColor[] whole = RenderCentered(game.GraphicsDevice, kind, 1, 0, false, 255, false, XnaColor.Black, layerIsLinear: layerIsLinear, wrap: wrap);
        XnaColor[] most = RenderCentered(game.GraphicsDevice, kind, .8f, 0, false, 255, false, XnaColor.Black, layerIsLinear: layerIsLinear, wrap: wrap);

        // A row across the swept bottom half. Red is 0 in the texture's left texel and 128 in its right one.
        int partial = 0;
        int bright = 0;
        for (int x = 32; x < 128; x++)
        {
            int expected = whole[(110 * CaptureSize) + x].R;
            int actual = most[(110 * CaptureSize) + x].R;
            actual.ShouldBeInRange(expected - 2, expected + 2, $"at x {x}");
            if (actual > 10 && actual < 118)
            {
                partial++;
            }
            if (actual >= 118)
            {
                bright++;
            }
        }
        if (layerIsLinear ?? filter == TextureFilter.Linear)
        {
            partial.ShouldBeGreaterThan(20);
        }
        else
        {
            partial.ShouldBe(0);
        }
        // Tiled or not, half of the row shows the right texel.
        bright.ShouldBeGreaterThan(15);
    }

    /// <summary>The cut along the hand fades over 1.5 pixels at any angle, on turned and flipped images too.</summary>
    [Theory]
    [InlineData(TextureKind.Opaque)]
    [InlineData(TextureKind.StraightSeeThrough)]
    [InlineData(TextureKind.PremultipliedSeeThrough)]
    public void Radial_CutAlongTheHand_IsSmooth(TextureKind kind)
    {
        using ShapeGameLease game = new ShapeGameLease();
        foreach ((float fillAmount, float rotation, bool isFlipped) in new[]
        {
            (.07f, 0f, false), (.2f, 0f, false), (.4f, 0f, false), (.62f, 0f, false), (.9f, 0f, false),
            (.2f, 25f, false), (.62f, -40f, false), (.2f, 0f, true), (.62f, 0f, true),
        })
        {
            string message = $"fill {fillAmount}, rotation {rotation}, flipped {isFlipped}";
            XnaColor[] pixels = RenderCentered(game.GraphicsDevice, kind, fillAmount, rotation, isFlipped, 255, false, XnaColor.Black);

            // The hand's screen angle, clockwise from the top. The image is square and turns counterclockwise.
            double angle = (fillAmount * 2 * Math.PI) - (rotation * Math.PI / 180);
            double handX = Math.Sin(angle);
            double handY = -Math.Cos(angle);
            double solid = kind == TextureKind.Opaque ? 255 : 128;
            int partial = 0;
            for (int y = 0; y < CaptureSize; y++)
            {
                for (int x = 0; x < CaptureSize; x++)
                {
                    double fromCenterX = x + .5 - (CaptureSize / 2);
                    double fromCenterY = y + .5 - (CaptureSize / 2);
                    double along = (fromCenterX * handX) + (fromCenterY * handY);
                    double swept = (fromCenterX * handY) - (fromCenterY * handX);
                    // Clear of the center, where the sweep's other edge is, and of the image's border.
                    if (along < 15 || along > 45 || Math.Abs(swept) > 4)
                    {
                        continue;
                    }

                    double coverage = pixels[(y * CaptureSize) + x].G / solid;
                    // Apos.Shapes fades outward from the edge, eased at both ends.
                    double ramp = Math.Clamp((swept + 1.5) / 1.5, 0, 1);
                    double ideal = ramp * ramp * (3 - (2 * ramp));
                    Math.Abs(coverage - ideal).ShouldBeLessThan(.05, $"{message}, at ({x}, {y}): coverage {coverage}, {swept} px from the hand");
                    if (coverage > .2 && coverage < .8)
                    {
                        partial++;
                    }
                }
            }
            partial.ShouldBeGreaterThan(10, message);
        }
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

    private static XnaColor[] DrawToCapture(GraphicsDevice gd, SystemManagers managers, XnaColor? backdrop = null)
    {
        using RenderTarget2D capture = new(gd, CaptureSize, CaptureSize, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        gd.SetRenderTarget(capture);
        gd.Clear(backdrop ?? XnaColor.Black);
        managers.Renderer.Draw(managers);
        gd.SetRenderTarget(null);
        XnaColor[] pixels = new XnaColor[CaptureSize * CaptureSize];
        capture.GetData(pixels);
        return pixels;
    }

    public enum TextureKind
    {
        Opaque,
        StraightSeeThrough,
        PremultipliedSeeThrough,
    }

    public override void Dispose()
    {
        global::RenderingLibrary.Graphics.Renderer.UsePremultipliedAlpha = false;
        global::RenderingLibrary.Graphics.Renderer.TextureFilter = TextureFilter.Point;
        base.Dispose();
    }

    // A 100x100 image centered in the capture: green on its left half, yellow on its right.
    private static XnaColor[] RenderCentered(GraphicsDevice gd, TextureKind kind, float fillAmount, float rotation,
        bool isFlipped, int imageAlpha, bool isInRenderTarget, XnaColor backdrop, float clipWidth = CaptureSize,
        bool? layerIsLinear = null, bool wrap = false)
    {
        global::RenderingLibrary.Graphics.Renderer.UsePremultipliedAlpha = kind == TextureKind.PremultipliedSeeThrough;
        SystemManagers managers = SystemManagers.Default;
        byte alpha = kind == TextureKind.Opaque ? (byte)255 : (byte)128;
        byte bright = kind == TextureKind.PremultipliedSeeThrough ? alpha : (byte)255;
        XnaColor left = new XnaColor((byte)0, bright, (byte)0, alpha);
        XnaColor right = new XnaColor(bright, bright, (byte)0, alpha);
        using Texture2D texture = new Texture2D(gd, 2, 1);
        texture.SetData(new[] { left, right });

        ContainerRuntime root = new() { Width = CaptureSize, Height = CaptureSize, IsRenderTarget = isInRenderTarget, FlipHorizontal = isFlipped };
        Image image = new();
        GumSprite sprite = (GumSprite)image.Visual.RenderableComponent!;
        sprite.Texture = texture;
        sprite.Alpha = imageAlpha;
        if (wrap)
        {
            // Two copies of the texture across.
            sprite.Wrap = true;
            sprite.SourceRectangle = new System.Drawing.Rectangle(0, 0, 4, 1);
        }
        image.Visual.Width = 100;
        image.Visual.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        image.Visual.Height = 100;
        image.Visual.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        image.Visual.Anchor(Gum.Wireframe.Anchor.Center);
        image.Visual.Rotation = rotation;
        image.FillMode = ImageFillMode.Radial;
        image.FillAmount = fillAmount;
        root.AddChild(image.Visual);
        if (clipWidth < CaptureSize)
        {
            // Keeps the image where it is and cuts off the right part of the capture.
            image.Visual.Anchor(Gum.Wireframe.Anchor.TopLeft);
            image.Visual.X = 30;
            image.Visual.Y = 30;
            root.Width = clipWidth;
            root.ClipsChildren = true;
        }
        global::RenderingLibrary.Graphics.Layer? layer = layerIsLinear == null ? null : managers.Renderer.AddLayer();
        if (layer != null)
        {
            layer.IsLinearFilteringEnabled = layerIsLinear;
        }
        root.AddToManagers(managers, layer);
        root.UpdateLayout();
        XnaColor[] pixels = DrawToCapture(gd, managers, backdrop);
        root.RemoveFromManagers();
        if (layer != null)
        {
            managers.Renderer.RemoveLayer(layer);
        }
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
