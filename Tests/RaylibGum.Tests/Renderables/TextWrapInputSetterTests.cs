using Gum.Renderables;
using RenderingLibrary.Graphics;
using Shouldly;

namespace RaylibGum.Tests.Renderables;

/// <summary>
/// Changing a property that decides the wrap or the measured size after the text is set gives the same lines and size
/// as setting it first, and setting the value it already has does not wrap again.
/// </summary>
public class TextWrapInputSetterTests : BaseTestClass
{
    [Theory]
    [InlineData(nameof(Text.FontScale), TextOverflowVerticalMode.SpillOver)]
    [InlineData(nameof(Text.FontScale), TextOverflowVerticalMode.TruncateLine)]
    [InlineData(nameof(Text.LetterSpacing), TextOverflowVerticalMode.SpillOver)]
    [InlineData(nameof(Text.LineHeightMultiplier), TextOverflowVerticalMode.SpillOver)]
    [InlineData(nameof(Text.LineHeightMultiplier), TextOverflowVerticalMode.TruncateLine)]
    [InlineData(nameof(Text.IsTruncatingWithEllipsisOnLastLine), TextOverflowVerticalMode.TruncateLine)]
    [InlineData(nameof(Text.IsHeightDependentOnLines), TextOverflowVerticalMode.TruncateLine)]
    public void Setter_ChangedAfterText_MatchesSettingItFirst(string property, TextOverflowVerticalMode mode)
    {
        const string rawText = "one two three four five six seven eight nine ten eleven twelve";
        Text expected = Make(mode);
        Change(expected, property);
        expected.RawText = rawText;
        Text text = Make(mode);
        text.RawText = rawText;
        string before = Describe(text);
        int wrapCount = 0;
        text.OnGlyphGrowthCheck = () => wrapCount++;

        Change(text, property);

        Describe(text).ShouldBe(Describe(expected));
        Describe(text).ShouldNotBe(before, "the case must change the lines or the size");
        wrapCount.ShouldBe(1);

        Change(text, property);

        wrapCount.ShouldBe(1, "the value did not change");
    }

    // Four lines tall, and narrow enough that the text wraps to more than that.
    private static Text Make(TextOverflowVerticalMode mode)
    {
        Text text = new Text { TextOverflowVerticalMode = mode };
        text.Width = text.MeasureString("one two three");
        text.Height = text.LineHeightInPixels * 4;
        return text;
    }

    private static void Change(Text text, string property)
    {
        switch (property)
        {
            case nameof(Text.FontScale): text.FontScale = 1.5f; break;
            case nameof(Text.LetterSpacing): text.LetterSpacing = 1; break;
            case nameof(Text.LineHeightMultiplier): text.LineHeightMultiplier = 2; break;
            case nameof(Text.IsTruncatingWithEllipsisOnLastLine): text.IsTruncatingWithEllipsisOnLastLine = true; break;
            case nameof(Text.IsHeightDependentOnLines): text.IsHeightDependentOnLines = true; break;
            default: throw new ArgumentException(property);
        }
    }

    private static string Describe(Text text) =>
        $"{string.Join("|", text.WrappedText)} {text.WrappedTextWidth}x{text.WrappedTextHeight}";
}
