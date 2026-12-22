using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace SkiaGum.Tests.GueDeriving;

/// <summary>
/// <c>GetCharacterIndexAtPosition</c> with <c>TextHitMode.CharacterUnderPoint</c> (#9435): the character drawn under the point, or
/// -1. The two-argument form keeps returning the nearest gap, where a caret goes.
/// </summary>
public class TextHitTestCharacterTests
{
    public TextHitTestCharacterTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
    }

    private static TextRuntime Make(string text)
    {
        TextRuntime textRuntime = new();
        textRuntime.Text = text;
        return textRuntime;
    }

    private static float Measure(TextRuntime textRuntime, string prefix) =>
        ((IFormsText)textRuntime.RenderableComponent!).MeasureDrawnString(prefix, HorizontalMeasurementStyle.Full);

    [Theory]
    [InlineData(1f)]
    [InlineData(2f)]
    public void Character_IsFoundAcrossItsWholeDrawnWidth(float fontScale)
    {
        const string text = "ab cd";
        TextRuntime sut = Make(text);
        sut.FontScale = fontScale;

        for (int i = 0; i < text.Length; i++)
        {
            float left = Measure(sut, text.Substring(0, i));
            float right = Measure(sut, text.Substring(0, i + 1));
            foreach (float fraction in new[] { 0.1f, 0.4f, 0.6f, 0.9f })
            {
                float x = left + (right - left) * fraction;
                sut.GetCharacterIndexAtPosition(x, 4, TextHitMode.CharacterUnderPoint).ShouldBe(i, $"{fraction} across character {i}");
                sut.GetCharacterIndexAtPosition(x, 4).ShouldBe(fraction < 0.5f ? i : i + 1, $"caret, {fraction} across character {i}");
            }
        }
    }

    [Fact]
    public void Point_OutsideTheText_FindsNothing()
    {
        TextRuntime sut = Make("ab cd");
        float right = Measure(sut, "ab cd");
        float bottom = sut.AbsoluteHeight;

        sut.GetCharacterIndexAtPosition(-1, 4, TextHitMode.CharacterUnderPoint).ShouldBe(-1, "left");
        sut.GetCharacterIndexAtPosition(right + 2, 4, TextHitMode.CharacterUnderPoint).ShouldBe(-1, "right");
        sut.GetCharacterIndexAtPosition(2, -1, TextHitMode.CharacterUnderPoint).ShouldBe(-1, "above");
        sut.GetCharacterIndexAtPosition(2, bottom + 2, TextHitMode.CharacterUnderPoint).ShouldBe(-1, "below");
        Make("").GetCharacterIndexAtPosition(0, 0, TextHitMode.CharacterUnderPoint).ShouldBe(-1, "empty text");
    }

    [Fact]
    public void Space_AndBlankAreaWithinTheLine_BelongToTheirCharacter()
    {
        TextRuntime sut = Make("a .");
        float space = (Measure(sut, "a") + Measure(sut, "a ")) / 2;
        float period = (Measure(sut, "a ") + Measure(sut, "a .")) / 2;

        sut.GetCharacterIndexAtPosition(space, 4, TextHitMode.CharacterUnderPoint).ShouldBe(1);
        // The period is drawn at the bottom of the line; the area above it is blank.
        sut.GetCharacterIndexAtPosition(period, 1, TextHitMode.CharacterUnderPoint).ShouldBe(2);
        sut.GetCharacterIndexAtPosition(period, sut.AbsoluteHeight - 1, TextHitMode.CharacterUnderPoint).ShouldBe(2);
    }

    [Fact]
    public void NearestCaretPosition_IsWithinTheText_AndIsWhatTheTwoArgumentFormReturns()
    {
        TextRuntime sut = Make("ab cd");
        float right = Measure(sut, "ab cd");

        for (float x = -10; x < right + 10; x += 1.5f)
        {
            foreach (float y in new[] { -5f, 4f, 500f })
            {
                sut.GetCharacterIndexAtPosition(x, y, TextHitMode.NearestCaretPosition)
                    .ShouldBe(sut.GetCharacterIndexAtPosition(x, y), $"x {x}, y {y}");
            }
        }
        sut.GetCharacterIndexAtPosition(-10, 4, TextHitMode.NearestCaretPosition).ShouldBe(0);
        sut.GetCharacterIndexAtPosition(right + 10, 4, TextHitMode.NearestCaretPosition).ShouldBe("ab cd".Length);
    }

    [Fact]
    public void Link_IsFoundOverExactlyItsCharacters()
    {
        TextRuntime sut = Make("ab [Link=x]cd[/Link]");
        float linkLeft = Measure(sut, "ab ");
        float linkRight = Measure(sut, "ab cd");

        for (float x = -3.25f; x < linkRight + 10; x += 0.5f)
        {
            int index = sut.GetCharacterIndexAtPosition(x, 4, TextHitMode.CharacterUnderPoint);
            string? argument = sut.GetTagAtIndex("Link", index)?.Argument;
            // A quarter pixel around each edge is left to the renderer's rounding.
            if (System.Math.Abs(x - linkLeft) > 0.3f && System.Math.Abs(x - linkRight) > 0.3f)
            {
                argument.ShouldBe(x > linkLeft && x < linkRight ? "x" : null, $"x {x}, link {linkLeft} to {linkRight}");
            }
        }
    }

    [Fact]
    public void LineWrappedAfterAHyphen_EmptySpaceToItsRight_FindsNothing()
    {
        TextRuntime sut = Make("well-[Link=x]known[/Link]");
        float wellWidth = Measure(sut, "well-");
        sut.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        sut.Width = Measure(sut, "well-kn");
        sut.WrappedText.Count.ShouldBe(2);
        float lineHeight = sut.AbsoluteHeight / 2;

        sut.GetCharacterIndexAtPosition(wellWidth - 1, 4, TextHitMode.CharacterUnderPoint).ShouldBe(4);
        sut.GetCharacterIndexAtPosition(wellWidth + 2, 4, TextHitMode.CharacterUnderPoint).ShouldBe(-1);
        sut.GetCharacterIndexAtPosition(2, lineHeight + 4, TextHitMode.CharacterUnderPoint).ShouldBe(5);
    }

    [Theory]
    [InlineData(HorizontalAlignment.Center)]
    [InlineData(HorizontalAlignment.Right)]
    public void AlignedText_FindsCharactersWhereTheyAreDrawn(HorizontalAlignment alignment)
    {
        TextRuntime sut = Make("ab");
        float width = Measure(sut, "ab");
        sut.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        sut.Width = 200;
        sut.HorizontalAlignment = alignment;
        float left = alignment == HorizontalAlignment.Center ? (200 - width) / 2 : 200 - width;

        sut.GetCharacterIndexAtPosition(left - 2, 4, TextHitMode.CharacterUnderPoint).ShouldBe(-1);
        sut.GetCharacterIndexAtPosition(left + 2, 4, TextHitMode.CharacterUnderPoint).ShouldBe(0);
        sut.GetCharacterIndexAtPosition(left + width - 2, 4, TextHitMode.CharacterUnderPoint).ShouldBe(1);
    }

    [Fact]
    public void CharacterHiddenByMaxLettersToShow_IsNotFound()
    {
        TextRuntime sut = Make("abcd");
        sut.MaxLettersToShow = 2;

        sut.GetCharacterIndexAtPosition(Measure(sut, "a") + 2, 4, TextHitMode.CharacterUnderPoint).ShouldBe(1);
        sut.GetCharacterIndexAtPosition(Measure(sut, "ab") + 2, 4, TextHitMode.CharacterUnderPoint).ShouldBe(-1);
    }

    [Fact]
    public void LineBreak_IsNotFound()
    {
        TextRuntime sut = Make("ab\ncd");

        sut.GetCharacterIndexAtPosition(Measure(sut, "ab") + 1, 4, TextHitMode.CharacterUnderPoint).ShouldBe(-1);
    }

    [Fact]
    public void ScaledRun_FindsCharactersAtTheirDrawnSize()
    {
        TextRuntime plain = Make("ab");
        float a = Measure(plain, "a");
        float b = Measure(plain, "ab") - a;
        TextRuntime sut = Make("[FontScale=3]a[/FontScale]b");

        sut.GetCharacterIndexAtPosition(a * 2.8f, 4, TextHitMode.CharacterUnderPoint).ShouldBe(0);
        sut.GetCharacterIndexAtPosition(a * 3 + b * 0.8f, 4, TextHitMode.CharacterUnderPoint).ShouldBe(1);
    }

    [Fact]
    public void RightToLeftText_FindsTheCharacterDrawnUnderThePoint()
    {
        // Hebrew alef, bet, gimel: alef is drawn rightmost.
        TextRuntime sut = Make("\u05D0\u05D1\u05D2");
        float width = Measure(sut, "\u05D0\u05D1\u05D2");

        sut.GetCharacterIndexAtPosition(1, 4, TextHitMode.CharacterUnderPoint).ShouldBe(2);
        sut.GetCharacterIndexAtPosition(width - 1, 4, TextHitMode.CharacterUnderPoint).ShouldBe(0);
        sut.GetCharacterIndexAtPosition(width + 3, 4, TextHitMode.CharacterUnderPoint).ShouldBe(-1);
    }

    [Fact]
    public void EmojiBeforeALink_KeepsTheIndexInUtf16()
    {
        TextRuntime sut = Make("\U0001F600[Link=x]cd[/Link]");
        float emoji = Measure(sut, "\U0001F600");

        sut.GetCharacterIndexAtPosition(emoji * 0.8f, 4, TextHitMode.CharacterUnderPoint).ShouldBe(0);
        sut.GetCharacterIndexAtPosition(emoji + 2, 4, TextHitMode.CharacterUnderPoint).ShouldBe(2);
    }
}
