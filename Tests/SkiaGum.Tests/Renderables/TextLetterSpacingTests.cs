using Gum;
using Gum.DataTypes;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using Gum.GueDeriving;
using SkiaGum.Renderables;
using SkiaSharp;

namespace SkiaGum.Tests.Renderables;

// Issue #8587: RichTextKit spaces after every letter, the last included; Gum measures, wraps and aligns as if
// there were no spacing after a line's last letter, as MonoGame and raylib do.
public class TextLetterSpacingTests : BaseTestClass
{
    const int SurfaceWidth = 300;
    const int SurfaceHeight = 100;

    [Fact]
    public void MeasureString_LetterSpacing_AddsBetweenLettersOnly()
    {
        TextRuntime runtime = CreateRuntime("AA");
        Text text = (Text)runtime.RenderableComponent!;
        float plainPair = text.MeasureString("AA");
        float plainSingle = text.MeasureString("A");

        runtime.LetterSpacing = 10;

        text.MeasureString("AA").ShouldBe(plainPair + 10, 0.01f);
        text.MeasureString("A").ShouldBe(plainSingle, 0.01f);
    }

    [Fact]
    public void SetProperty_LetterSpacing_UpdatesTheAutoSizedWidth()
    {
        // A loaded project applies LetterSpacing through SetProperty, which must reach TextRuntime's setter
        // (it updates layout), not only the renderable.
        TextRuntime runtime = CreateRuntime("AAA");
        runtime.WidthUnits = DimensionUnitType.RelativeToChildren;
        runtime.Width = 0;
        float plainWidth = runtime.AbsoluteWidth;

        runtime.SetProperty("LetterSpacing", 4f);

        runtime.AbsoluteWidth.ShouldBe(plainWidth + 2 * 4, 0.5f);
    }

    [Fact]
    public void RelativeToChildrenWidth_LetterSpacing_IsTheMeasuredWidthTimesFontScale()
    {
        TextRuntime runtime = CreateRuntime("AA AA");
        runtime.WidthUnits = DimensionUnitType.RelativeToChildren;
        runtime.Width = 0;
        runtime.FontScale = 2;
        float plainWidth = runtime.AbsoluteWidth;

        runtime.LetterSpacing = 3;

        runtime.AbsoluteWidth.ShouldBe(plainWidth + 4 * 3 * 2, 0.01f);
        ((Text)runtime.RenderableComponent!).GetCachedTextBlock().Lines.Count.ShouldBe(1);
    }

    [Fact]
    public void FixedWidth_LetterSpacing_TextAsWideAsItsLettersStaysOnOneLine()
    {
        TextRuntime runtime = CreateRuntime("AA AA");
        runtime.LetterSpacing = 10;
        Text text = (Text)runtime.RenderableComponent!;
        runtime.Width = text.MeasureString("AA AA");

        text.GetCachedTextBlock().Lines.Count.ShouldBe(1);

        runtime.Width -= 1;
        text.GetCachedTextBlock().Lines.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData(HorizontalAlignment.Left)]
    [InlineData(HorizontalAlignment.Center)]
    [InlineData(HorizontalAlignment.Right)]
    public void Draw_LetterSpacing_InkSpreadsFromTheAlignedEdge(HorizontalAlignment alignment)
    {
        (int plainLeft, int plainRight) = InkColumns(alignment, 0);
        (int spacedLeft, int spacedRight) = InkColumns(alignment, 20);

        // Two letters get one gap of 20: left keeps the left edge, right the right edge, center splits it.
        switch (alignment)
        {
            case HorizontalAlignment.Left:
                ((float)spacedLeft).ShouldBe(plainLeft, 1f);
                ((float)spacedRight).ShouldBe(plainRight + 20, 1f);
                break;
            case HorizontalAlignment.Center:
                ((float)spacedLeft).ShouldBe(plainLeft - 10, 1f);
                ((float)spacedRight).ShouldBe(plainRight + 10, 1f);
                break;
            case HorizontalAlignment.Right:
                ((float)spacedLeft).ShouldBe(plainLeft - 20, 1f);
                ((float)spacedRight).ShouldBe(plainRight, 1f);
                break;
        }
    }

    [Fact]
    public void GetCharacterIndexAtPosition_LetterSpacingRightAligned_HitsTheDrawnLetter()
    {
        TextRuntime runtime = CreateRuntime("AA");
        runtime.Width = 200;
        runtime.HorizontalAlignment = HorizontalAlignment.Right;
        runtime.LetterSpacing = 20;
        Text text = (Text)runtime.RenderableComponent!;
        float letter = text.MeasureString("A");

        // The first letter is drawn one letter and one spacing left of the right edge. As on MonoGame, a click
        // splits at the middle of the letter's advance plus the spacing after it.
        float firstLetterLeft = 200 - 2 * letter - 20;
        float split = firstLetterLeft + (letter + 20) / 2;
        text.GetCharacterIndexAtPosition(split - 2, 5).ShouldBe(0);
        text.GetCharacterIndexAtPosition(split + 2, 5).ShouldBe(1);
        text.GetCharacterIndexAtPosition(200 - letter * 0.1f, 5).ShouldBe(2);
    }

    static (int Left, int Right) InkColumns(HorizontalAlignment alignment, float letterSpacing)
    {
        TextRuntime runtime = CreateRuntime("AA");
        runtime.Width = 200;
        runtime.HorizontalAlignment = alignment;
        runtime.LetterSpacing = letterSpacing;
        runtime.Color = SKColors.White;

        using SKSurface surface = SKSurface.Create(new SKImageInfo(SurfaceWidth, SurfaceHeight));
        GumService.Default.Initialize(surface.Canvas, SurfaceWidth, SurfaceHeight);
        GumService.Default.Root.Children.Add(runtime);
        surface.Canvas.Clear(SKColors.Black);
        GumService.Default.Draw();
        using SKImage image = surface.Snapshot();
        using SKBitmap bitmap = SKBitmap.FromImage(image);

        int left = int.MaxValue;
        int right = int.MinValue;
        for (int x = 0; x < bitmap.Width; x++)
        {
            for (int y = 0; y < bitmap.Height; y++)
            {
                if (bitmap.GetPixel(x, y).Red > 128)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    break;
                }
            }
        }
        return (left, right);
    }

    static TextRuntime CreateRuntime(string s)
    {
        TextRuntime runtime = new();
        runtime.WidthUnits = DimensionUnitType.Absolute;
        runtime.Width = 1000;
        runtime.FontSize = 40;
        runtime.Text = s;
        return runtime;
    }
}
