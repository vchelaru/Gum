using System;
using Gum.GueDeriving;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;
#if RAYLIB_LINKED_TESTS
using Gum.Renderables;
#endif

namespace MonoGameGum.Tests.RenderingLibraries;

/// <summary>
/// Changing a property that decides the wrap or the measured size after the text is set gives the same lines and size
/// as setting it first, and setting the value it already has does not wrap again.
/// Linked into RaylibGum.Tests so both runtimes run the same cases.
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
        int wrapCountAfterChange = wrapCount;
        wrapCountAfterChange.ShouldBeLessThanOrEqualTo(1);

        Change(text, property);

        wrapCount.ShouldBe(wrapCountAfterChange, "the value did not change");
    }

    [Theory]
    [InlineData(nameof(Text.IsHeightDependentOnLines))]
    [InlineData(nameof(Text.IsTruncatingWithEllipsisOnLastLine))]
    [InlineData(nameof(Text.LineHeightMultiplier))]
    public void Setter_SpillOverDoesNotReadTheValue_DoesNotWrap(string property)
    {
        Text text = Make(TextOverflowVerticalMode.SpillOver);
        text.RawText = "one two three four five six seven eight nine ten eleven twelve";
        int wrapCount = Text.UpdateWrappedTextCount;

        Change(text, property);

        Text.UpdateWrappedTextCount.ShouldBe(wrapCount);
    }

    // With no height cap, a line cap alone also cuts lines, so the ellipsis has to show.
    [Fact]
    public void IsTruncatingWithEllipsisOnLastLine_SpillOverWithMaxNumberOfLines_ShowsTheEllipsis()
    {
        Text text = Make(TextOverflowVerticalMode.SpillOver);
        text.MaxNumberOfLines = 2;
        text.RawText = "a\nb\nc";

        text.IsTruncatingWithEllipsisOnLastLine = true;

        text.WrappedText.ShouldBe(new[] { "a\n", "b..." });
    }

    [Fact]
    public void NewTextRuntime_WrapsNoMoreThanItsConstructionNeeds()
    {
        // The first text also resolves the default font.
        _ = new TextRuntime();
        int wrapCount = Text.UpdateWrappedTextCount;

        _ = new TextRuntime();

        (Text.UpdateWrappedTextCount - wrapCount).ShouldBeLessThanOrEqualTo(7);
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
