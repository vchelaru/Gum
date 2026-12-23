using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Microsoft.Xna.Framework.Graphics;
using Moq;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math.Geometry;
using Shouldly;
using Xunit;

using Text = RenderingLibrary.Graphics.Text;

namespace MonoGameGum.Tests.RenderingLibraries;

/// <summary>
/// Pins the wrapped lines, measured width and height of <see cref="Text"/> for a table of inputs, so
/// the allocation work in #6420 cannot change what wraps where. The expected values were recorded from
/// the implementation before that change.
/// </summary>
public class TextWrapCharacterizationTests : IDisposable
{
    private readonly bool _originalMidWord = Text.IsMidWordLineBreakEnabled;

    public void Dispose() => Text.IsMidWordLineBreakEnabled = _originalMidWord;

    public sealed record Case(
        string Name,
        string? Raw,
        float? Width = null,
        int? MaxLines = null,
        bool Ellipsis = false,
        bool MidWord = true,
        bool FontScaleRun = false,
        float? TruncateHeight = null);

    public static readonly Case[] Cases =
    {
        new("plain-w100", "the quick brown fox jumps over the lazy dog", Width: 100),
        new("plain-w60", "the quick brown fox jumps over the lazy dog", Width: 60),
        new("fits-one-line", "short text", Width: 1000),
        new("no-width", "the quick brown fox", Width: null),
        new("newlines", "line one\nline two\n\nline four", Width: 1000),
        new("indent-after-newline", "a. ab cd\n  ef gh", Width: 1000),
        new("indent-after-newline-wrapped", "a. ab cd\n  ef gh", Width: 40),
        new("newlines-wrapped", "line one is long\nline two is long too\n\nfour", Width: 70),
        new("crlf", "line one\r\nline two", Width: 60),
        new("leading-newline", "\nstart here", Width: 40),
        new("trailing-newline", "end here\n", Width: 1000),
        new("only-newline", "\n", Width: 1000),
        new("double-newline", "abc\n\ndef", Width: 30),
        new("long-word-midword", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa short", Width: 50),
        new("long-word-no-midword", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa short", Width: 50, MidWord: false),
        new("long-word-exact-fit", "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", Width: 60),
        new("trailing-space-fits", "trailing space ", Width: 1000),
        new("trailing-space-wrapped", "trailing space ", Width: 40),
        new("leading-double-spaces", "  leading and  double  spaces ", Width: 60),
        new("zero-width-space", "abcdefghij\u200Bklmnopqrstuvwxyz", Width: 60),
        new("hyphens", "well-known state-of-the-art thing", Width: 70),
        new("max-2-lines", "the quick brown fox jumps over the lazy dog", Width: 60, MaxLines: 2),
        new("max-2-lines-ellipsis", "the quick brown fox jumps over the lazy dog", Width: 60, MaxLines: 2, Ellipsis: true),
        new("max-1-line-ellipsis-long-word", "supercalifragilisticexpialidocious word", Width: 60, MaxLines: 1, Ellipsis: true),
        new("max-lines-newline", "a\nb\nc\nd", Width: 1000, MaxLines: 2),
        new("truncate-by-height", "the quick brown fox jumps over the lazy dog", Width: 60, TruncateHeight: 45),
        new("font-scale-run", "the quick brown fox jumps over", Width: 80, FontScaleRun: true),
        new("tabs", "tab\there and\tthere", Width: 60),
        new("many-spaces-at-wrap", "abcdef     ghijkl", Width: 50),
        new("only-spaces", "     ", Width: 10),
        new("crlf-wrapped", "line one is long\r\n\r\nline two", Width: 40),
        new("crlf-ellipsis", "one\r\ntwo\r\nthree", Width: 1000, MaxLines: 2, Ellipsis: true),
        new("hyphen-before-newline", "abc-\ndef-ghi", Width: 30),
        new("hyphen-at-end", "abcdef ghijk-", Width: 50),
        new("double-hyphen", "abc--def ghi", Width: 30),
        new("space-hyphen-space", "abc - def", Width: 20),
        new("hyphen-midword-off", "abcdefgh-ijklmnop", Width: 30, MidWord: false),
        new("hyphen-ellipsis", "well-known state-of-the-art", Width: 60, MaxLines: 1, Ellipsis: true),
        new("hyphen-max-lines", "a-b-c-d-e-f-g", Width: 10, MaxLines: 3),
        new("empty", "", Width: 60),
        new("null", null, Width: 60),
    };

    public static IEnumerable<object[]> CaseNames => Cases.Select(c => new object[] { c.Name });

    public static readonly Dictionary<string, string> Expected = new()
    {
        ["plain-w100"] = "the quick |brown fox |jumps over the |lazy dog #4 w=100 h=80",
        ["plain-w60"] = "the |quick |brown |fox |jumps |over the |lazy dog #7 w=59 h=140",
        ["fits-one-line"] = "short text #1 w=67 h=20",
        ["no-width"] = "the quick brown fox #1 w=135 h=20",
        ["newlines"] = "line one\\n|line two\\n|\\n|line four #4 w=64 h=80",
        ["indent-after-newline"] = "a. ab cd\\n|  ef gh #2 w=53 h=40",
        ["indent-after-newline-wrapped"] = "a. ab |cd\\n|  ef |gh #4 w=38 h=80",
        ["newlines-wrapped"] = "line one |is long\\n|line two |is long |too\\n|\\n|four #7 w=60 h=140",
        ["crlf"] = "line one\\n|line two #2 w=56 h=40",
        ["leading-newline"] = "\\n|start |here #3 w=40 h=60",
        ["trailing-newline"] = "end here\\n| #2 w=53 h=40",
        ["only-newline"] = "\\n| #2 w=0 h=40",
        ["double-newline"] = "abc\\n|\\n|def #3 w=24 h=60",
        ["long-word-midword"] = "aaaaaaa|aaaaaaa|aaaaaaa|aaaaaaa|aaaaaaa|aaaa |short #7 w=49 h=140",
        ["long-word-no-midword"] = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa |short #2 w=277 h=40",
        ["long-word-exact-fit"] = "bbbbbbb|bbbbbbb|bbbbbbb|bbbbbbb|bb #5 w=56 h=100",
        ["trailing-space-fits"] = "trailing space  #1 w=104 h=20",
        ["trailing-space-wrapped"] = "trail|ing |space | #4 w=42 h=80",
        ["leading-double-spaces"] = "  leading |and  |double  |spaces  #4 w=62 h=80",
        ["zero-width-space"] = "abcdefgh|ij|klmnopqr|stuvwxyz #4 w=60 h=80",
        ["hyphens"] = "well-|known |state-of-|the-art |thing #5 w=66 h=100",
        ["max-2-lines"] = "the |quick  #2 w=43 h=40",
        ["max-2-lines-ellipsis"] = "the |quic... #2 w=54 h=40",
        ["max-1-line-ellipsis-long-word"] = "supe... #1 w=53 h=20",
        ["max-lines-newline"] = "a\\n|b\\n #2 w=8 h=40",
        ["truncate-by-height"] = "the |quick  #2 w=43 h=40",
        ["font-scale-run"] = "the |quick |brow|n fox |jumps over #5 w=86 h=160",
        ["tabs"] = "tab\t|here and\t|there #3 w=57 h=60",
        ["many-spaces-at-wrap"] = "abcdef     |ghijkl #2 w=65 h=40",
        ["only-spaces"] = "     | #2 w=20 h=40",
        ["crlf-wrapped"] = "line |one |is |long\\n|\\n|line |two #7 w=32 h=140",
        ["crlf-ellipsis"] = "one\\n|two... #2 w=48 h=40",
        ["hyphen-before-newline"] = "abc|-\\n|def-|ghi #4 w=28 h=80",
        ["hyphen-at-end"] = "abcdef |ghijk- #2 w=49 h=40",
        ["double-hyphen"] = "abc|--|def |ghi #4 w=25 h=80",
        ["space-hyphen-space"] = "ab|c - |de|f #4 w=24 h=80",
        ["hyphen-midword-off"] = "abcdefgh-|ijklmnop #2 w=67 h=40",
        ["hyphen-ellipsis"] = "well-... #1 w=59 h=20",
        ["hyphen-max-lines"] = "a|-|b #3 w=8 h=60",
        ["empty"] = " #0 w=0 h=0",
        ["null"] = " #0 w=0 h=0",
    };

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void UpdateWrappedText_ProducesRecordedLinesAndSize(string name)
    {
        Case testCase = Cases.Single(c => c.Name == name);

        string actual = Describe(Build(testCase));

        Expected.ShouldContainKey(name);
        actual.ShouldBe(Expected[name]);
    }

    [Fact]
    public void UpdateWrappedText_AfterWidthAndTextChanges_MatchesAFreshText()
    {
        string[] texts =
        {
            "the quick brown fox jumps over the lazy dog",
            "pack my box with five dozen liquor jugs now",
            "the quick brown fox jumps over the lazy dog",
            "pack my box with five\ndozen liquor jugs now",
            "x",
            "the quick brown fox jumps over the lazy dog",
        };
        float[] widths = { 200, 60, 100, 60, 90, 45 };

        Text reused = new() { BitmapFont = CreateFont() };
        for (int step = 0; step < texts.Length; step++)
        {
            reused.Width = widths[step];
            reused.RawText = texts[step];

            Text fresh = new() { BitmapFont = CreateFont() };
            fresh.Width = widths[step];
            fresh.RawText = texts[step];

            reused.WrappedText.ShouldBe(fresh.WrappedText, $"step {step}");
            reused.WrappedTextWidth.ShouldBe(fresh.WrappedTextWidth, $"step {step}");
            reused.WrappedTextHeight.ShouldBe(fresh.WrappedTextHeight, $"step {step}");
        }
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Width_MatchesWrappingAgain(string name)
    {
        Case unwrapped = Cases.Single(c => c.Name == name) with { Width = null };
        float measured = Build(unwrapped).WrappedTextWidth;
        List<float?> widths = new() { measured - 1, measured, measured + 1 };
        if (Cases.Single(c => c.Name == name).Width is float caseWidth)
        {
            widths.Add(caseWidth);
        }

        foreach (float? width in widths)
        {
            Text text = Build(unwrapped);

            text.Width = width;
            ShouldMatchWrappingAgain(text, $"width {width}");

            text.Width = null;
            ShouldMatchWrappingAgain(text, $"width {width}, then null");
        }
    }

    [Fact]
    public void Width_MatchesWrappingAgain_ForAHyphenatedWord()
    {
        BitmapFont font = CreateFont();
        float measured = new Text { BitmapFont = font, Width = null, RawText = "aaa-bbb" }.WrappedTextWidth;
        float upToTheHyphen = new Text { BitmapFont = font, Width = null, RawText = "aaa-" }.WrappedTextWidth;

        foreach (float width in new[] { measured + 1, measured, measured - 1, upToTheHyphen })
        {
            Text text = new() { BitmapFont = font, Width = null, RawText = "aaa-bbb" };

            text.Width = width;

            ShouldMatchWrappingAgain(text, $"width {width}");
        }
    }

    [Fact]
    public void Width_MatchesWrappingAgain_WhenASpaceBeforeANewlineIsTrimmed()
    {
        // The space draws nothing, so the first line measures 24 trimmed but 29 at full advance.
        BitmapFont font = CreateFont(spacePixelWidth: 0, spaceAdvance: 5);
        Text text = new() { BitmapFont = font, Width = null, RawText = "aaaa \nbb" };

        text.Width = text.WrappedTextWidth;

        ShouldMatchWrappingAgain(text);
    }

    [Fact]
    public void Width_MatchesWrappingAgain_WhenOnlyTheDefaultFontMeasures()
    {
        BitmapFont? originalDefault = Text.DefaultBitmapFont;
        Text.DefaultBitmapFont = CreateFont();
        try
        {
            Text text = new() { BitmapFont = null, Width = null, RawText = "the quick brown fox" };

            text.Width = 60;

            text.WrappedText.Count.ShouldBeGreaterThan(1);
            ShouldMatchWrappingAgain(text);
        }
        finally
        {
            Text.DefaultBitmapFont = originalDefault;
        }
    }

    [Theory]
    [InlineData("fits", true)]
    [InlineData("exact", true)]
    [InlineData("null-width", true)]
    [InlineData("narrower", false)]
    [InlineData("newline", false)]
    [InlineData("several-lines", false)]
    [InlineData("one-truncated-line", false)]
    [InlineData("no-lines", false)]
    [InlineData("inline-variable", false)]
    [InlineData("truncate-line", false)]
    [InlineData("truncate-line-height-from-lines", true)]
    [InlineData("wrap-setting-changed", false)]
    [InlineData("override-unwrapped", true)]
    [InlineData("override-narrower", false)]
    public void Width_SkipsTheWrapOnlyWhenTheLinesCannotChange(string setup, bool expectedSkip)
    {
        Text text = new() { BitmapFont = CreateFont() };
        text.Width = setup switch
        {
            "several-lines" => 60,
            "one-truncated-line" => 40,
            "null-width" => 1000,
            _ => null
        };
        text.MaxNumberOfLines = setup switch
        {
            "one-truncated-line" => 1,
            "no-lines" => 0,
            _ => null
        };
        // With no break inside the word, it stays one line at an override narrower than it.
        Text.IsMidWordLineBreakEnabled = setup != "override-narrower";
        text.RawText = setup switch
        {
            "newline" => "short\ntext",
            "override-narrower" => "abcdefghij",
            _ => "short text and more"
        };
        float? width = setup switch
        {
            "null-width" => null,
            "exact" => text.WrappedTextWidth,
            "narrower" or "override-unwrapped" => text.WrappedTextWidth - 1,
            _ => text.WrappedTextWidth + 10
        };
        if (setup == "inline-variable")
        {
            text.InlineVariables.Add(new InlineVariable { VariableName = "Color", Value = "Red", StartIndex = 0, CharacterCount = 5 });
        }
        if (setup.StartsWith("truncate-line"))
        {
            text.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;
            text.IsHeightDependentOnLines = setup == "truncate-line-height-from-lines";
        }
        if (setup == "wrap-setting-changed")
        {
            Text.IsMidWordLineBreakEnabled = !Text.IsMidWordLineBreakEnabled;
        }
        text.WrapWidthOverride = setup switch
        {
            "override-unwrapped" => float.PositiveInfinity,
            "override-narrower" => 20,
            _ => null
        };
        int wrapsBefore = Text.UpdateWrappedTextCount;

        text.Width = width;

        (Text.UpdateWrappedTextCount == wrapsBefore).ShouldBe(expectedSkip);
        text.Width.ShouldBe(width);
        ShouldMatchWrappingAgain(text);
    }

    [Theory]
    [InlineData("AAAA \n", 1, false)]
    [InlineData("AAAA \r", null, false)]
    [InlineData("AAAA \u2028", null, false)]
    [InlineData("AAAA \r", 1, true)]
    [InlineData("aaaa \r", 1, false)]
    [InlineData("aaaa \u2028", 1, false)]
    public void Width_MatchesWrappingAgain_WithATrailingMandatoryBreak(string rawText, int? maxLines, bool ellipsis)
    {
        BitmapFont font = CreateFont(spacePixelWidth: 0, spaceAdvance: 5);
        Text text = new() { BitmapFont = font, Width = null, MaxNumberOfLines = maxLines,
            IsTruncatingWithEllipsisOnLastLine = ellipsis, RawText = rawText };

        text.Width = text.WrappedTextWidth;

        ShouldMatchWrappingAgain(text);
    }

    // Cut to nothing but its ellipsis, "..." is a line equal to the whole text.
    [Fact]
    public void Width_ForgetsTheEllipsis_WhenTheCutTextFitsAgain()
    {
        Text text = new() { BitmapFont = CreateFont(), Width = 5, MaxNumberOfLines = 1,
            IsTruncatingWithEllipsisOnLastLine = true, RawText = "..." };
        text.LastLineEllipsisStart.ShouldNotBeNull();

        text.Width = 1000;

        text.LastLineEllipsisStart.ShouldBeNull();
    }

    [Fact]
    public void Width_MeasuresAgain_WhenTheFontChangedInPlace()
    {
        BitmapFont font = CreateFont();
        Text text = new() { BitmapFont = font, Width = null, RawText = "aaaa" };
        float widthBefore = text.WrappedTextWidth;
        font.AddOrUpdateCharacter(new FontFileCharLine { Id = 'a', Width = 20, Height = 13, XAdvance = 20 }, 256, 256);

        text.Width = widthBefore + 1;

        text.WrappedText.Count.ShouldBeGreaterThan(1);
        ShouldMatchWrappingAgain(text);
    }

    [Fact]
    public void Width_ResizesTheBoundaryRectangle_WhenTheWrapIsSkipped()
    {
        Text text = new(new SystemManagers()) { BitmapFont = CreateFont(), RenderBoundary = true, Width = null, RawText = "short text" };
        float width = text.WrappedTextWidth + 10;

        text.Width = width;

        LinePrimitive bounds = (LinePrimitive)typeof(Text).GetField("mBounds", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(text)!;
        bounds.PointAt(1).X.ShouldBe(width);
    }

    // Sets every input of wrapping and measuring in random order. Whatever was set before, a changed width leaves
    // the text as a full wrap at that width would.
    [Fact]
    public void Width_MatchesWrappingAgain_OverRandomSettings()
    {
        float originalGlobalScale = SystemManagers.GlobalFontScale;
        string?[] texts = { "abc", "ab cd", "abc ", " abc", "self-delivering", "the quick brown fox", "...", "abc...", "ab\ncd", "ab\n", "ab\r\n", "\u200B", " ", "", null };
        float[] scales = { 0, 0.33f, 0.5f, 1, 1.7f, 3 };
        int skips = 0;
        try
        {
            for (int seed = 0; seed < SweepScale.Cases(4000); seed++)
            {
                Random random = new(seed);
                Text.IsMidWordLineBreakEnabled = true;
                SystemManagers.GlobalFontScale = 1;
                Text text = new() { BitmapFont = CreateFont(random.Next(5), random.Next(1, 8)), Width = null, RawText = "abc" };
                List<string> steps = new();
                for (int step = 0; step < 40; step++)
                {
                    int setting = random.Next(28);
                    switch (setting)
                    {
                        case 0: text.MaxNumberOfLines = random.Next(3) == 0 ? null : random.Next(4); break;
                        case 1: text.IsTruncatingWithEllipsisOnLastLine = random.Next(2) == 0; break;
                        case 2: text.TextOverflowVerticalMode = random.Next(2) == 0 ? TextOverflowVerticalMode.TruncateLine : TextOverflowVerticalMode.SpillOver; break;
                        case 3: text.IsHeightDependentOnLines = random.Next(2) == 0; break;
                        case 4: text.Height = random.Next(-5, 100); break;
                        case 5: text.LetterSpacing = random.Next(-24, 24) / 4f; break;
                        case 6: text.FontScale = scales[random.Next(scales.Length)]; break;
                        case 7: SystemManagers.GlobalFontScale = scales[random.Next(1, scales.Length)]; break;
                        case 8: text.LineHeightMultiplier = random.Next(1, 6) / 2f; break;
                        case 9: Text.IsMidWordLineBreakEnabled = random.Next(2) == 0; break;
                        case 10: text.WrapWidthOverride = random.Next(3) switch { 0 => null, 1 => float.PositiveInfinity, _ => random.Next(0, 80) }; break;
                        case 11: text.SetOversampledDisplayFont(CreateFont(random.Next(5), random.Next(1, 8))); break;
                        case 12: text.OversampleCompensationScale = scales[random.Next(1, scales.Length)]; break;
                        case 13: text.BitmapFont = random.Next(8) == 0 ? null : CreateFont(random.Next(5), random.Next(1, 8)); break;
                        case 14:
                            text.BitmapFont?.AddOrUpdateCharacter(new FontFileCharLine { Id = 'a' + random.Next(4), Width = random.Next(1, 20), Height = 13, XAdvance = random.Next(1, 20) }, 256, 256);
                            break;
                        case 15:
                            if (random.Next(2) == 0)
                            {
                                text.InlineVariables.Clear();
                                text.UpdateWrappedText();
                                text.UpdatePreRenderDimensions();
                            }
                            else
                            {
                                text.InlineVariables.Add(new InlineVariable { VariableName = "FontScale", Value = 2f, StartIndex = 0, CharacterCount = 1 });
                            }
                            break;
                        case < 19: text.RawText = texts[random.Next(texts.Length)]; break;
                        default:
                            float? width = random.Next(6) switch
                            {
                                0 or 1 => null,
                                2 => text.WrappedTextWidth,
                                3 => text.WrappedTextWidth + random.Next(-3, 4) / 2f,
                                4 => random.Next(-10, 1),
                                _ => random.Next(1, 200)
                            };
                            bool changes = width != text.Width;
                            int wrapsBefore = Text.UpdateWrappedTextCount;
                            text.Width = width;
                            steps.Add($"width {width}");
                            if (changes)
                            {
                                if (text.BitmapFont != null && Text.UpdateWrappedTextCount == wrapsBefore)
                                {
                                    skips++;
                                }
                                ShouldMatchWrappingAgain(text, $"seed {seed}: {string.Join(", ", steps)}");
                            }
                            continue;
                    }
                    steps.Add($"setting {setting}");
                }
            }
        }
        finally
        {
            SystemManagers.GlobalFontScale = originalGlobalScale;
        }
        skips.ShouldBeGreaterThan(SweepScale.Cases(4000), "because a sweep that rarely skips a wrap proves nothing");
    }

    // Compares with a copy that wraps in full, so nothing the text left out is repaired here.
    private static void ShouldMatchWrappingAgain(Text text, string? because = null)
    {
        Text wrappedAgain = text.Clone();
        wrappedAgain.UpdateWrappedText();
        wrappedAgain.UpdatePreRenderDimensions();

        text.WrappedText.ShouldBe(wrappedAgain.WrappedText, because);
        text.WrappedTextWidth.ShouldBe(wrappedAgain.WrappedTextWidth, because);
        text.WrappedTextHeight.ShouldBe(wrappedAgain.WrappedTextHeight, because);
        text.LastLineEllipsisStart.ShouldBe(wrappedAgain.LastLineEllipsisStart, because);
    }

    [Fact]
    public void RebuildLines_WhenWrappingThrows_ClearsThePreviousLinesScratch()
    {
        Mock<IWrappedText> wrappedText = new();
        wrappedText.Setup(t => t.RawText).Returns("one two");
        wrappedText.Setup(t => t.MeasureString(It.IsAny<string>(), It.IsAny<int>())).Throws<InvalidOperationException>();
        List<string> lines = new() { "old line" };
        List<string> previousLinesBuffer = new();

        Should.Throw<InvalidOperationException>(() => wrappedText.Object.RebuildLines(lines, previousLinesBuffer));

        previousLinesBuffer.ShouldBeEmpty();
    }

    // A line may break after a hyphen-minus, following UAX #14 (#8874). In the test font "self-" is 37 wide,
    // "delivering" 73 and "self-delivering" 110, so a width of 75 fits each part but not the whole word.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UpdateWrappedText_HyphenatedWordThatDoesNotFit_BreaksAfterTheHyphen(bool isMidWordLineBreakEnabled)
    {
        Text text = BuildText("self-delivering items", width: 75, isMidWordLineBreakEnabled);

        text.WrappedText.ShouldBe(new[] { "self-", "delivering ", "items" });
    }

    [Fact]
    public void UpdateWrappedText_HyphenatedWordThatFits_StaysOnOneLine()
    {
        Text text = BuildText("self-delivering items", width: 115, isMidWordLineBreakEnabled: true);

        text.WrappedText.ShouldBe(new[] { "self-delivering ", "items" });
    }

    [Fact]
    public void UpdateWrappedText_HyphenatedTextThatFits_IsOneLine()
    {
        Text text = BuildText("self-delivering items", width: 1000, isMidWordLineBreakEnabled: true);

        text.WrappedText.ShouldBe(new[] { "self-delivering items" });
    }

    [Fact]
    public void UpdateWrappedText_HyphenBeforeDigit_DoesNotBreak()
    {
        Text text = BuildText("abc-5678 x", width: 40, isMidWordLineBreakEnabled: false);

        text.WrappedText.ShouldBe(new[] { "abc-5678 ", "x" });
    }

    // Unicode 3.0 breaks after any hyphen before a letter (LB 15b); the word-initial exception (LB 20a) is Unicode 16.
    [Theory]
    [InlineData("x -abcdefg", new[] { "x -", "abcdefg" })]
    [InlineData("-abcdefg x", new[] { "-", "abcdefg ", "x" })]
    [InlineData("x\n-abcdefg", new[] { "x\n", "-", "abcdefg" })]
    public void UpdateWrappedText_HyphenStartingAWord_BreaksAfterTheHyphen(string raw, string[] expected)
    {
        Text text = BuildText(raw, width: 40, isMidWordLineBreakEnabled: false);

        text.WrappedText.ShouldBe(expected);
    }

    // A mandatory break (LB 3a) starts a new line even when the whole text fits on one, as '\n' does, and adds no width.
    [Theory]
    [InlineData(0x0A)]
    [InlineData(0x0D)]
    [InlineData(0x0C)]
    [InlineData(0x2028)]
    [InlineData(0x2029)]
    public void UpdateWrappedText_ShortTextWithAMandatoryBreak_StartsANewLine(int hardBreak)
    {
        string breakText = ((char)hardBreak).ToString();

        Text text = BuildText("abc" + breakText + "def", width: 1000, isMidWordLineBreakEnabled: true);

        text.WrappedText.ShouldBe(new[] { "abc" + breakText, "def" });
        text.WrappedTextWidth.ShouldBe(BuildText("abc\ndef", width: 1000, isMidWordLineBreakEnabled: true).WrappedTextWidth);
    }

    [Fact]
    public void UpdateWrappedText_NonBreakingHyphen_DoesNotBreak()
    {
        Text text = BuildText("self‑delivering items", width: 75, isMidWordLineBreakEnabled: false);

        text.WrappedText.ShouldBe(new[] { "self‑delivering ", "items" });
    }

    [Fact]
    public void UpdateWrappedText_HyphenatedWords_KeepEveryCharacterOfTheRawText()
    {
        const string raw = "well-known state-of-the-art self-delivering items";
        Text text = BuildText(raw, width: 50, isMidWordLineBreakEnabled: true);

        string.Concat(text.WrappedText).ShouldBe(raw);
    }

    // The display font of an oversampled text is only drawn, so it must not move a break.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UpdateWrappedText_AtHalfFontScale_BreaksAsFullScaleAtDoubleWidth(bool isOversampled)
    {
        const string raw = "self-delivering items here";
        Text fullScale = BuildText(raw, width: 75, isMidWordLineBreakEnabled: true);
        Text halfScale = new() { BitmapFont = CreateFont(), FontScale = 0.5f, Width = 37.5f };
        if (isOversampled)
        {
            halfScale.SetOversampledDisplayFont(CreateFont());
            halfScale.OversampleCompensationScale = 0.5f;
        }

        halfScale.RawText = raw;

        halfScale.WrappedText.ShouldBe(new[] { "self-", "delivering ", "items here" });
        halfScale.WrappedText.ShouldBe(fullScale.WrappedText);
    }

    [Fact]
    public void Draw_LineIndentedAfterANewline_StartsAfterTheSpaces()
    {
        Text text = BuildText("ab\n  ef", width: 1000, isMidWordLineBreakEnabled: true);
        text.BitmapFont!.Texture = (Texture2D)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Texture2D));
        List<(float X, float Y)> glyphs = new();
        SpriteRenderer spriteRenderer = new() { CurrentZoom = 1 };
        spriteRenderer.DrawObserver = (position, scale, source) =>
        {
            // The test font's space is 4 wide and its letters 6 or more.
            if (source!.Value.Width > 4)
            {
                glyphs.Add((position.X, position.Y));
            }
        };

        text.DrawCharacterByCharacterForTests(spriteRenderer);

        glyphs.Count.ShouldBe(4);
        glyphs[2].Y.ShouldBe(glyphs[0].Y + 20);
        glyphs[2].X.ShouldBe(glyphs[0].X + 2 * 4);
    }

    static Text BuildText(string raw, float width, bool isMidWordLineBreakEnabled)
    {
        Text.IsMidWordLineBreakEnabled = isMidWordLineBreakEnabled;
        Text text = new() { BitmapFont = CreateFont() };
        text.Width = width;
        text.RawText = raw;
        return text;
    }

    protected Text Build(Case testCase)
    {
        Text.IsMidWordLineBreakEnabled = testCase.MidWord;
        Text text = new() { BitmapFont = CreateFont() };
        text.Width = testCase.Width;
        text.MaxNumberOfLines = testCase.MaxLines;
        text.IsTruncatingWithEllipsisOnLastLine = testCase.Ellipsis;
        if (testCase.TruncateHeight != null)
        {
            text.Height = testCase.TruncateHeight.Value;
            text.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;
        }
        if (testCase.FontScaleRun)
        {
            text.InlineVariables.Add(new InlineVariable
            {
                VariableName = "FontScale",
                Value = 2f,
                StartIndex = 4,
                CharacterCount = 11
            });
        }
        text.RawText = testCase.Raw;
        if (testCase.FontScaleRun)
        {
            text.UpdateWrappedText();
        }
        return text;
    }

    public static string Describe(Text text)
    {
        string lines = string.Join("|", text.WrappedText.Select(l => l.Replace("\n", "\\n").Replace("\u200B", "\\u200B")));
        return $"{lines} #{text.WrappedText.Count} w={text.WrappedTextWidth} h={text.WrappedTextHeight}";
    }

    public static BitmapFont CreateFont() => CreateFont(spacePixelWidth: 4, spaceAdvance: 4);

    /// <param name="spacePixelWidth">How wide the space glyph draws; a trimmed measurement ends a line there.</param>
    /// <param name="spaceAdvance">How far the space glyph moves the next one.</param>
    public static BitmapFont CreateFont(int spacePixelWidth, int spaceAdvance)
    {
        StringBuilder sb = new();
        sb.AppendLine("info face=\"Arial\" size=-18 bold=0 italic=0 charset=\"\" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0");
        sb.AppendLine("common lineHeight=20 base=17 scaleW=256 scaleH=256 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4");
        sb.AppendLine("page id=0 file=\"x.png\"");
        string alphabet = " abcdefghijklmnopqrstuvwxyz0123456789-,.";
        sb.AppendLine($"chars count={alphabet.Length + 2}");
        foreach (char c in alphabet)
        {
            int width = c == ' ' ? spacePixelWidth : 6 + (c % 4);
            int advance = c == ' ' ? spaceAdvance : width;
            sb.AppendLine($"char id={(int)c} x=0 y=0 width={width} height=13 xoffset=0 yoffset=4 xadvance={advance} page=0 chnl=15");
        }
        sb.AppendLine("char id=8203 x=0 y=0 width=0 height=13 xoffset=0 yoffset=4 xadvance=0 page=0 chnl=15");
        sb.AppendLine("char id=8209 x=0 y=0 width=7 height=13 xoffset=0 yoffset=4 xadvance=7 page=0 chnl=15");
        BitmapFont font = new((Texture2D)null!, sb.ToString());
        font.SetFontPattern(256, 256);
        return font;
    }
}
