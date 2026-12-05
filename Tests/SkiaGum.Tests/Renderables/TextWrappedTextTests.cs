using MonoGameGum.TestsCommon;
using Shouldly;

namespace SkiaGum.Tests.Renderables;

/// <summary>WrappedText follows every input that changes the wrap, and reading it allocates nothing beyond the layout (#8218).</summary>
public class TextWrappedTextTests : BaseTestClass
{
    private const string WrappingText = "Alpha beta gamma delta epsilon zeta";

    private static Text CreateText(string rawText, float? width = 120)
    {
        Text text = new Text();
        text.RawText = rawText;
        text.FontSize = 18;
        text.Width = width;
        return text;
    }

    private static long MeasureAllocatedBytes(Action action)
    {
        long before = AllocationMeasurer.ThreadBytes;
        action();
        return AllocationMeasurer.ThreadBytes - before;
    }

    [Fact]
    public void Clone_TextChangedOnClone_LeavesSourceWrappedTextUnchanged()
    {
        Text source = CreateText(WrappingText);
        List<string> expected = new List<string>(source.WrappedText);

        Text clone = source.Clone();
        clone.RawText = "Other";
        clone.WrappedText.ShouldBe(CreateText("Other").WrappedText);

        source.WrappedText.ShouldBe(expected);
    }

    [Fact]
    public void WrappedText_FontSizeChanged_MatchesFresh()
    {
        Text text = CreateText(WrappingText);
        _ = text.WrappedText;

        text.FontSize = 30;

        Text fresh = CreateText(WrappingText);
        fresh.FontSize = 30;
        text.WrappedText.ShouldBe(fresh.WrappedText);
    }

    [Fact]
    public void WrappedText_ReadTwiceWithNoChange_AllocatesNothing()
    {
        AllocationMeasurer.Drain();
        Text text = CreateText(WrappingText);
        _ = text.WrappedText;

        long bytes = MeasureAllocatedBytes(() =>
        {
            _ = text.WrappedText;
            _ = text.WrappedText;
        });

        bytes.ShouldBe(0);
    }

    [Fact]
    public void WrappedText_ReadAfterSingleLineTextChange_AllocatesNothingBeyondLayout()
    {
        AllocationMeasurer.Drain();
        // Single-line texts, so each line is the whole layout string and needs no Substring.
        Text text = CreateText("Score: 1", width: null);
        for (int i = 0; i < 4; i++)
        {
            text.RawText = i % 2 == 0 ? "Score: 22" : "Score: 1";
            _ = text.WrappedText;
        }

        text.RawText = "Score: 22";
        // RichTextKit lays the block out lazily on the first Lines read; do that outside the measured read.
        _ = text.GetCachedTextBlock().Lines.Count;
        long bytes = MeasureAllocatedBytes(() => _ = text.WrappedText);

        bytes.ShouldBe(0);
        text.WrappedText.ShouldBe(new[] { "Score: 22" });
    }

    // Hyphen breaks follow UAX #14 like the shared wrap loop the other runtimes use (#8874). Each width fits
    // the text before the break and the word after it, but not both on one line.
    private static float WidthFitting(params string[] parts)
    {
        Text measurer = CreateText("", width: null);
        return parts.Max(measurer.MeasureString) + 1;
    }

    [Fact]
    public void WrappedText_HyphenatedWordThatDoesNotFit_BreaksAfterTheHyphen()
    {
        Text text = CreateText("Self-delivering items", WidthFitting("Self-", "delivering"));

        text.WrappedText.ShouldBe(new[] { "Self-", "delivering ", "items" });
    }

    [Fact]
    public void WrappedText_HyphenatedTextThatFits_IsOneLine()
    {
        Text text = CreateText("Self-delivering items", width: 1000);

        text.WrappedText.ShouldBe(new[] { "Self-delivering items" });
    }

    [Fact]
    public void WrappedText_HyphenBeforeDigit_DoesNotBreak()
    {
        Text text = CreateText("word abc-5678", WidthFitting("word abc-", "abc-5678"));

        text.WrappedText.ShouldBe(new[] { "word ", "abc-5678" });
    }

    // RichTextKit has no UAX #14 rule LB20a, so Skia still breaks after a word-initial hyphen where the other
    // runtimes don't (#8887). When that is fixed this should expect "x " | "-abcdefg".
    [Fact]
    public void WrappedText_HyphenStartingAWord_BreaksAfterTheHyphen_KnownDifference()
    {
        Text text = CreateText("x -abcdefg", WidthFitting("x -", "-abcdefg"));

        text.WrappedText.ShouldBe(new[] { "x -", "abcdefg" });
    }

    [Fact]
    public void WrappedText_NonBreakingHyphen_DoesNotBreak()
    {
        Text text = CreateText("word self‑delivering", WidthFitting("word self‑", "self‑delivering"));

        text.WrappedText.ShouldBe(new[] { "word ", "self‑delivering" });
    }

    [Fact]
    public void WrappedText_WidthChanged_MatchesFresh()
    {
        Text text = CreateText(WrappingText, width: 300);
        int wideLineCount = text.WrappedText.Count;

        text.Width = 80;

        text.WrappedText.ShouldBe(CreateText(WrappingText, width: 80).WrappedText);
        text.WrappedText.Count.ShouldBeGreaterThan(wideLineCount);
    }
}
