using Gum;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using SkiaGum;
using SkiaSharp;
using System.Collections.Generic;
using System.Linq;
using Topten.RichTextKit;

namespace SkiaGum.Tests.Renderables;

/// <summary>
/// #9973: a centered or right-aligned line partly revealed by MaxLettersToShow is placed by the width of the whole
/// line, as on MonoGame, so its letters appear where the full text draws them.
/// </summary>
public class TextRevealAlignmentTests : BaseTestClass
{
    private const int CanvasWidth = 240;
    private const int CanvasHeight = 160;

    private static Text CreateText(string rawText, HorizontalAlignment alignment, int? letters)
    {
        Text text = new();
        text.FontName = "Arial";
        text.FontSize = 24;
        text.Width = 200;
        text.Height = 150;
        text.X = 20;
        text.HorizontalAlignment = alignment;
        text.RawText = rawText;
        text.MaxLettersToShow = letters;
        return text;
    }

    // The first frame paints through a different path than the later ones.
    private static byte[] RenderAlpha(Text text, int frames)
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(CanvasWidth, CanvasHeight, SKColorType.Rgba8888, SKAlphaType.Premul));
        SystemManagers managers = new SystemManagers { Canvas = surface.Canvas };
        for (int i = 0; i < frames; i++)
        {
            surface.Canvas.Clear(SKColors.Transparent);
            text.Render(managers);
        }
        using SKImage image = surface.Snapshot();
        using SKBitmap bitmap = SKBitmap.FromImage(image);
        return bitmap.Pixels.Select(pixel => pixel.Alpha).ToArray();
    }

    [Theory]
    [InlineData("WXAMKE")]
    [InlineData("W[Color=Red]XAM[/Color]KE")]
    [InlineData("WXAM KEHWX AMKWX MH")]
    [InlineData("[Color=Red]WXAM KEHWX[/Color] AMKWX MH")]
    [InlineData("WXAM \nKE")]
    [InlineData("WX[FontScale=2]AM[/FontScale]")]
    [InlineData("W[Custom=RevealSpin]X[/Custom]AMKE")]
    public void Render_EveryRevealStep_DrawsTheLettersWhereTheFullTextDoes(string rawText)
    {
        Text.Customizations["RevealSpin"] = (index, block) => new LetterCustomization { RotationDegrees = 30, ScaleX = 1.5f };
        foreach (HorizontalAlignment alignment in new[] { HorizontalAlignment.Center, HorizontalAlignment.Right })
        {
            foreach (int frames in new[] { 1, 3 })
            {
                Text fullText = CreateText(rawText, alignment, letters: null);
                byte[] full = RenderAlpha(fullText, frames);
                int letterCount = string.Concat(fullText.WrappedText).Length;

                for (int letters = 1; letters < letterCount; letters++)
                {
                    byte[] revealed = RenderAlpha(CreateText(rawText, alignment, letters), frames);

                    revealed.Count(alpha => alpha > 128).ShouldBeGreaterThan(0);
                    int misplaced = revealed.Zip(full).Count(pair => pair.First > pair.Second + 8);
                    misplaced.ShouldBe(0, $"{alignment}, {letters} letters of {rawText}, frame {frames}");
                }
            }
        }
    }

    // Letters of a right-to-left line are revealed from its right end.
    [Theory]
    [InlineData(HorizontalAlignment.Left)]
    [InlineData(HorizontalAlignment.Center)]
    [InlineData(HorizontalAlignment.Right)]
    public void GetPaintTextBlock_RightToLeftLine_KeepsTheFirstLetterInPlace(HorizontalAlignment alignment)
    {
        Text text = CreateText("\u05D0\u05D1\u05D2\u05D3\u05D4", alignment, letters: null);
        TextBlock full = text.GetCachedTextBlock();
        float expected = full.FontRuns[0].GlyphPositions.ToArray().Max(position => position.X);

        text.MaxLettersToShow = 2;
        TextBlock revealed = text.GetPaintTextBlock(full);

        revealed.FontRuns[0].GlyphPositions.ToArray().Max(position => position.X).ShouldBe(expected, 0.1f);
    }

    [Theory]
    [InlineData("WXAMKE", HorizontalAlignment.Center)]
    [InlineData("WXAMKE", HorizontalAlignment.Right)]
    [InlineData("W[Color=Red]XAM[/Color]KE", HorizontalAlignment.Center)]
    public void HitTest_DuringAReveal_FindsTheDrawnLetters(string rawText, HorizontalAlignment alignment)
    {
        Text text = CreateText(rawText, alignment, letters: 2);
        byte[] alpha = RenderAlpha(text, frames: 1);
        List<int> inkColumns = Enumerable.Range(0, alpha.Length).Where(i => alpha[i] > 128).Select(i => i % CanvasWidth).ToList();
        float y = text.LineHeightInPixels / 2f;

        text.GetCharacterIndexAtPosition(inkColumns.Min() + 2, y, TextHitMode.CharacterUnderPoint).ShouldBe(0);
        text.GetCharacterIndexAtPosition(inkColumns.Max() - 2, y, TextHitMode.CharacterUnderPoint).ShouldBe(1);
        text.GetCharacterIndexAtPosition(inkColumns.Min() - 3, y, TextHitMode.CharacterUnderPoint).ShouldBe(-1);
    }

    // A built-in effect moves a letter by its distance from the start of its line, wherever the line is placed.
    [Fact]
    public void Render_EffectLettersDuringAReveal_KeepTheirDistanceFromTheLineStart()
    {
        System.Func<double> savedClock = BbCodeTextEffect.TimeSeconds;
        try
        {
            BbCodeTextEffect.TimeSeconds = () => 0.3;
            byte[] full = RenderAlpha(CreateText("[Wave]WXAMKE[/Wave]", HorizontalAlignment.Center, letters: null), frames: 1);
            byte[] revealed = RenderAlpha(CreateText("[Wave]WXAMKE[/Wave]", HorizontalAlignment.Center, letters: 3), frames: 1);

            revealed.Count(alpha => alpha > 128).ShouldBeGreaterThan(0);
            revealed.Zip(full).Count(pair => pair.First > pair.Second + 8).ShouldBe(0);
        }
        finally
        {
            BbCodeTextEffect.TimeSeconds = savedClock;
        }
    }
}
