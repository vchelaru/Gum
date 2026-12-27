using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using Raylib_cs;
using RaylibGum.Tests.Helpers;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using static RaylibGum.Tests.Rendering.TextInkRender;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// #9970: the last whitespace character of a line does not count when the line is centered or right-aligned, as on
/// MonoGame (<c>BitmapFont.MeasureString</c> with <c>TrimRight</c>), and the caret and hit testing follow the letters.
/// </summary>
public class TextTrailingWhitespaceAlignmentTests : BaseTestClass
{
    private const float BoxLeft = 20;
    private const float BoxWidth = 150;

    private static Color[] RenderAligned(string markup, HorizontalAlignment alignment, Action<TextRuntime>? configure = null) =>
        Render(markup, BoxLeft, 20, text =>
        {
            text.WidthUnits = DimensionUnitType.Absolute;
            text.Width = BoxWidth;
            text.HorizontalAlignment = alignment;
            configure?.Invoke(text);
        });

    [Theory]
    // Wrapped at a space.
    [InlineData("WWWW iiiiiiiiii", "WWWW\niiiiiiiiii")]
    [InlineData("[Color=Red]WWWW iiiiiiiiii[/Color]", "[Color=Red]WWWW\niiiiiiiiii[/Color]")]
    [InlineData("WW[Color=Red]WW[/Color] iiiiiiiiii", "WW[Color=Red]WW[/Color]\niiiiiiiiii")]
    // The trailing space is as wide as its own run draws it.
    [InlineData("W[FontScale=3]W iiiiiiiiii[/FontScale]", "W[FontScale=3]W\niiiiiiiiii[/FontScale]")]
    // Typed before a line break, or at the end of a line that does not wrap.
    [InlineData("WWWW \nii", "WWWW\nii")]
    [InlineData("[Color=Red]WWWW [/Color]\nii", "[Color=Red]WWWW[/Color]\nii")]
    [InlineData("WWWW ", "WWWW")]
    [InlineData("[Color=Red]WWWW [/Color]", "[Color=Red]WWWW[/Color]")]
    public void Draw_LineEndingInASpace_IsPlacedAsWithoutTheSpace(string markup, string withoutTheSpace)
    {
        foreach (HorizontalAlignment alignment in new[] { HorizontalAlignment.Center, HorizontalAlignment.Right })
        {
            List<string> lines = new();
            Color[] actual = RenderAligned(markup, alignment, text => lines = ((Gum.Renderables.Text)text.RenderableComponent!).WrappedText);
            Color[] expected = RenderAligned(withoutTheSpace, alignment);

            lines[0].TrimEnd('\n').ShouldEndWith(" ", customMessage: "because the first line has to keep its space for this test to mean anything");
            new PixelGrid(CanvasWidth, CanvasHeight, actual)
                .CountDifferences(new PixelGrid(CanvasWidth, CanvasHeight, expected), tolerance: 2)
                .ShouldBe(0, $"{alignment}: {markup}");
        }
    }

    [Theory]
    [InlineData("WW   ")]
    [InlineData("WW   \nii")]
    [InlineData("[Color=Red]WW   [/Color]")]
    public void Draw_LineEndingInSeveralSpaces_DropsOnlyTheLast(string markup)
    {
        float space = 0;
        float left = InkBounds(RenderAligned("WW", HorizontalAlignment.Right, text =>
        {
            IFormsText drawn = (IFormsText)text.RenderableComponent!;
            space = drawn.GetDrawnCharacterAdvance(' ');
        })).Left;

        Color[] pixels = RenderAligned(markup, HorizontalAlignment.Right);

        // The first line's ink starts further left than the second's.
        InkBounds(pixels).Left.ShouldBe(left - 2 * space, tolerance: 1.01f);
    }

    [Fact]
    public void Draw_WithLetterSpacing_KeepsTheGapBeforeTheTrailingSpace()
    {
        const float spacing = 6;
        // The spacing in drawn units is doubled by the harness's FontScale of 2.
        float left = InkBounds(RenderAligned("WW", HorizontalAlignment.Right, text => text.LetterSpacing = spacing)).Left;

        InkBounds(RenderAligned("WW ", HorizontalAlignment.Right, text => text.LetterSpacing = spacing)).Left
            .ShouldBe(left - spacing * 2, tolerance: 1.01f);
        InkBounds(RenderAligned("[Color=Red]WW [/Color]", HorizontalAlignment.Right, text => text.LetterSpacing = spacing)).Left
            .ShouldBe(left - spacing * 2, tolerance: 1.01f);
    }

    [Theory]
    [InlineData("WWWW iiiiiiiiii", HorizontalAlignment.Center)]
    [InlineData("WWWW iiiiiiiiii", HorizontalAlignment.Right)]
    [InlineData("[Color=Red]WWWW iiiiiiiiii[/Color]", HorizontalAlignment.Center)]
    [InlineData("[Color=Red]WWWW [/Color]\nii", HorizontalAlignment.Right)]
    public void HitTest_OnAWrappedLine_FindsTheDrawnLetters(string markup, HorizontalAlignment alignment)
    {
        TextRuntime? runtime = null;
        // The first line is the widest, so the ink's left edge is the first letter's.
        Bounds ink = InkBounds(RenderAligned(markup, alignment, text => runtime = text));

        runtime!.GetCharacterIndexAtPosition(ink.Left - 2, ink.Top + 2, TextHitMode.CharacterUnderPoint).ShouldBe(-1);
        runtime.GetCharacterIndexAtPosition(ink.Left + 2, ink.Top + 2, TextHitMode.CharacterUnderPoint).ShouldBe(0);
        runtime.GetCharacterIndexAtPosition(ink.Right - 2, ink.Top + 2, TextHitMode.CharacterUnderPoint).ShouldBe(3);
    }

    [Theory]
    [InlineData(HorizontalAlignment.Center)]
    [InlineData(HorizontalAlignment.Right)]
    public void TextBox_CaretAndSelectionOnAWrappedLine_AreAtTheDrawnLetters(HorizontalAlignment alignment)
    {
        TextBox textBox = new() { TextWrapping = Gum.Forms.TextWrapping.Wrap, Width = 100, Height = 100 };
        TextRuntime text = (TextRuntime)textBox.Visual.GetGraphicalUiElementByName("TextInstance")!;
        GraphicalUiElement caret = textBox.Visual.GetGraphicalUiElementByName("CaretInstance")!;
        text.HorizontalAlignment = alignment;
        text.Color = Color.Red;

        float caretX = 0;
        float selectionX = 0;
        PixelGrid pixels = RaylibPixelHarness.Render(200, 120, Color.Black, container =>
        {
            container.Children.Add(textBox.Visual);
            textBox.Text = "WWWW iiiiiiiiiiiiiiiiiii";
            container.UpdateLayout();
            textBox.CaretIndex = 0;
            caretX = caret.AbsoluteX;
            textBox.SelectionStart = 0;
            textBox.SelectionLength = 4;
            selectionX = textBox.Visual.GetGraphicalUiElementByName("SelectionInstance")!.AbsoluteX;
            textBox.SelectionLength = 0;
        });

        text.WrappedText[0].ShouldBe("WWWW ");
        int inkLeft = Enumerable.Range(0, pixels.Width).First(x =>
            Enumerable.Range(0, (int)(text.AbsoluteTop + text.AbsoluteHeight / 2)).Any(y => pixels[x, y].R > 128 && pixels[x, y].G < 60));
        ((float)inkLeft).ShouldBe(caretX, tolerance: 1.51f);
        ((float)inkLeft).ShouldBe(selectionX, tolerance: 1.51f);
        textBox.GetLineXOffsetForHorizontalAlignment("WWWW ").ShouldBe(textBox.GetLineXOffsetForHorizontalAlignment("WWWW"), tolerance: 0.01f);
    }
}
