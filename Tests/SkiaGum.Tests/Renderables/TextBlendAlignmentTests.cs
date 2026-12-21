using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using SkiaSharp;

namespace SkiaGum.Tests.Renderables;

/// <summary>
/// Text with a blend draws through a layer clipped to the text. The clip must follow where the lines
/// are actually drawn, which centered, right-aligned and wrapped text shift inside the text's box.
/// </summary>
public class TextBlendAlignmentTests
{
    private const int CanvasWidth = 240;
    private const int CanvasHeight = 120;

    public static IEnumerable<object[]> AlignmentCases()
    {
        foreach (HorizontalAlignment horizontal in new[] { HorizontalAlignment.Left, HorizontalAlignment.Center, HorizontalAlignment.Right })
        {
            foreach (VerticalAlignment vertical in new[] { VerticalAlignment.Top, VerticalAlignment.Center, VerticalAlignment.Bottom })
            {
                foreach (bool hasDropshadow in new[] { false, true })
                {
                    yield return new object[] { horizontal, vertical, hasDropshadow };
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(AlignmentCases))]
    public void AdditiveText_DrawsTheSamePixelsAsNormalText_ForEveryAlignment(
        HorizontalAlignment horizontal, VerticalAlignment vertical, bool hasDropshadow)
    {
        // Over a transparent backdrop Additive and Normal composite the same, so any pixel missing from
        // the Additive render was clipped away.
        SKRectI normal = GetDrawnBounds(Render(null, horizontal, vertical, hasDropshadow, "Additive"));
        SKRectI additive = GetDrawnBounds(Render(Blend.Additive, horizontal, vertical, hasDropshadow, "Additive"));

        normal.IsEmpty.ShouldBeFalse();
        additive.ShouldBe(normal);
    }

    [Theory]
    [InlineData(HorizontalAlignment.Center)]
    [InlineData(HorizontalAlignment.Right)]
    public void AdditiveWrappedText_DrawsEveryLineInFull(HorizontalAlignment horizontal)
    {
        // Lines of different widths, each shifted by its own alignment offset.
        const string text = "Wide first line\nab";
        SKRectI normal = GetDrawnBounds(Render(null, horizontal, VerticalAlignment.Center, false, text));
        SKRectI additive = GetDrawnBounds(Render(Blend.Additive, horizontal, VerticalAlignment.Center, false, text));

        normal.IsEmpty.ShouldBeFalse();
        additive.ShouldBe(normal);
    }

    [Theory]
    [InlineData(HorizontalAlignment.Center)]
    [InlineData(HorizontalAlignment.Right)]
    public void ReplaceAlphaText_ChangesEveryPixelTheTextDraws(HorizontalAlignment horizontal)
    {
        SKRectI drawn = GetDrawnBounds(Render(null, horizontal, VerticalAlignment.Center, false, "Additive"));

        using SKSurface surface = SKSurface.Create(new SKImageInfo(CanvasWidth, CanvasHeight));
        Gum.GumService.Default.Initialize(surface.Canvas, CanvasWidth, CanvasHeight);
        ContainerRuntime renderTarget = new() { Width = CanvasWidth, Height = CanvasHeight, IsRenderTarget = true };
        renderTarget.Children.Add(new RectangleRuntime
        {
            Width = CanvasWidth, Height = CanvasHeight, IsFilled = true, StrokeWidth = 0, FillColor = SKColors.Red,
        });
        renderTarget.Children.Add(CreateText(Blend.ReplaceAlpha, horizontal, VerticalAlignment.Center, false, "Additive"));
        Gum.GumService.Default.Root.Children.Add(renderTarget);
        Gum.GumService.Default.Draw();

        using SKImage image = surface.Snapshot();
        using SKBitmap bitmap = SKBitmap.FromImage(image);
        SKRectI changed = GetBounds(bitmap, color => color != SKColors.Red);

        changed.Left.ShouldBeLessThanOrEqualTo(drawn.Left);
        changed.Right.ShouldBeGreaterThanOrEqualTo(drawn.Right);
    }

    private static TextRuntime CreateText(Blend? blend, HorizontalAlignment horizontal, VerticalAlignment vertical,
        bool hasDropshadow, string text)
    {
        TextRuntime result = new()
        {
            X = 20, Y = 20,
            Width = 200, Height = 80,
            WidthUnits = DimensionUnitType.Absolute,
            HeightUnits = DimensionUnitType.Absolute,
            FontSize = 24,
            Text = text,
            HorizontalAlignment = horizontal,
            VerticalAlignment = vertical,
            Blend = blend,
        };
        if (hasDropshadow)
        {
            result.HasDropshadow = true;
            result.DropshadowOffsetX = 2;
            result.DropshadowOffsetY = 2;
            result.DropshadowBlurX = 2;
            result.DropshadowBlurY = 2;
        }
        return result;
    }

    private static SKBitmap Render(Blend? blend, HorizontalAlignment horizontal, VerticalAlignment vertical,
        bool hasDropshadow, string text)
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(CanvasWidth, CanvasHeight));
        Gum.GumService.Default.Initialize(surface.Canvas, CanvasWidth, CanvasHeight);
        Gum.GumService.Default.Root.Children.Add(CreateText(blend, horizontal, vertical, hasDropshadow, text));
        Gum.GumService.Default.Draw();

        using SKImage image = surface.Snapshot();
        return SKBitmap.FromImage(image);
    }

    private static SKRectI GetDrawnBounds(SKBitmap bitmap)
    {
        using (bitmap)
        {
            return GetBounds(bitmap, color => color.Alpha > 0);
        }
    }

    private static SKRectI GetBounds(SKBitmap bitmap, Func<SKColor, bool> isDrawn)
    {
        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                if (isDrawn(bitmap.GetPixel(x, y)))
                {
                    left = Math.Min(left, x);
                    top = Math.Min(top, y);
                    right = Math.Max(right, x + 1);
                    bottom = Math.Max(bottom, y + 1);
                }
            }
        }
        return left == int.MaxValue ? SKRectI.Empty : new SKRectI(left, top, right, bottom);
    }
}
