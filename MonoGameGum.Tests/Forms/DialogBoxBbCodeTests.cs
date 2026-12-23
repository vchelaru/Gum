using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.Forms.Controls.Games;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;
#if RAYLIB_LINKED_TESTS
using Gum.Renderables;
using RaylibGum.Renderables;
#endif

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// DialogBox with BBCode text: tags are not letters, so the typewriter reveal and the page split count only the
/// displayed text. Linked into SkiaGum.Tests and RaylibGum.Tests so every runtime runs the same cases.
/// </summary>
public class DialogBoxBbCodeTests : BaseTestClass
{
    private sealed class TaggedDialogBoxVisual : InteractiveGue
    {
        public TextRuntime TextInstance { get; }

        public TaggedDialogBoxVisual(bool paginating) : base(new InvisibleRenderable())
        {
            HasEvents = true;
            Width = 400;
            Height = 100;
            TextInstance = new TextRuntime { Name = "TextInstance", Text = string.Empty };
            if (paginating)
            {
                TextInstance.Width = 200;
                TextInstance.Height = 42;
                TextInstance.WidthUnits = DimensionUnitType.Absolute;
                TextInstance.HeightUnits = DimensionUnitType.Absolute;
                TextInstance.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;
            }
            AddChild(TextInstance);
            AddChild(new ContainerRuntime { Name = "ContinueIndicatorInstance", Visible = false });
            FormsControlAsObject = new DialogBox(this);
        }

        public IFormsText Core => (IFormsText)TextInstance.RenderableComponent!;
    }

    private static (DialogBox DialogBox, TaggedDialogBoxVisual Visual) Create(bool paginating = false)
    {
        TaggedDialogBoxVisual visual = new(paginating);
        return ((DialogBox)visual.FormsControlAsObject!, visual);
    }

    private static void Tick(DialogBox dialogBox, double seconds) =>
        ((IUpdateEveryFrame)dialogBox).Activity(seconds);

    [Theory]
    [InlineData("[Color=Red]hello[/Color] world", "hello world")]
    [InlineData("a[FontScale=2]bc[/FontScale]d", "abcd")]
    [InlineData("press [Glyph=0x42] now", "press B now")]
    [InlineData("[color=red]x[/COLOR]y", "xy")]
    public void Show_TaggedText_ShowsEveryDisplayedLetterAtOnce(string markup, string displayed)
    {
        var (dialogBox, visual) = Create();
        dialogBox.LettersPerSecond = 0;

        dialogBox.Show(markup);

        string.Concat(visual.Core.WrappedText).ShouldBe(displayed);
        (visual.Core.MaxLettersToShow ?? 0).ShouldBeGreaterThanOrEqualTo(displayed.Length);
    }

    // At 10 letters a second the five displayed letters are all out after 0.5 seconds, so typing is finished
    // then; the tags must not add letters to wait for.
    [Fact]
    public void Show_TaggedTextTyping_FinishesWhenTheDisplayedLettersAreOut()
    {
        var (dialogBox, visual) = Create();
        dialogBox.LettersPerSecond = 10;
        int finished = 0;
        dialogBox.FinishedTypingPage += (_, _) => finished++;

        dialogBox.Show("[Color=Red]ab[/Color]c[Glyph=0x42]d");

        visual.Core.MaxLettersToShow.ShouldBe(0);
        Tick(dialogBox, 0.25);
        visual.Core.MaxLettersToShow.ShouldBe(2, "a tag opening after the second letter is not a letter");
        finished.ShouldBe(0);
        Tick(dialogBox, 0.3);
        finished.ShouldBe(1, "all five displayed letters are out");
    }

    [Fact]
    public void Click_WhileTypingTaggedText_RevealsTheWholePage()
    {
        var (dialogBox, visual) = Create();
        dialogBox.LettersPerSecond = 10;

        dialogBox.Show("[Color=Red]abcdef[/Color]gh");
        Tick(dialogBox, 0.3);
        visual.CallClick();

        (visual.Core.MaxLettersToShow ?? 0).ShouldBeGreaterThanOrEqualTo(8);
        dialogBox.IsVisible.ShouldBeTrue("the first click finishes typing, it does not dismiss");
    }

    [Fact]
    public void Click_AfterTaggedTextIsTypedOut_DismissesTheDialog()
    {
        var (dialogBox, visual) = Create();
        dialogBox.LettersPerSecond = 10;

        dialogBox.Show("[Color=Red]abcdef[/Color]gh");
        Tick(dialogBox, 0.9);
        visual.CallClick();

        dialogBox.IsVisible.ShouldBeFalse("all eight displayed letters were typed out, so the click dismisses");
    }

    // Every page keeps all of its own lines: none is cut off by the box, so no letter is lost between pages.
    [Theory]
    [InlineData("one two three four five six seven [FontScale=2]eight nine ten eleven[/FontScale] twelve thirteen fourteen fifteen sixteen")]
    [InlineData("[FontScale=1.5]one two three four five six seven eight nine ten eleven twelve thirteen[/FontScale]")]
    [InlineData("[Color=Red]one two three four five six seven eight nine ten[/Color] eleven twelve thirteen fourteen fifteen sixteen seventeen")]
    public void Show_PaginatedTaggedText_EveryPageShowsAllOfItsLetters(string markup)
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;

        dialogBox.Show(markup);

        List<string> shown = new();
        int guard = 0;
        while (true)
        {
            string raw = Strip(visual.Core.RawText ?? string.Empty);
            string drawn = string.Concat(visual.Core.WrappedText);
            Normalize(drawn).ShouldBe(Normalize(raw), $"page {shown.Count} must not be truncated by the box");
            shown.Add(raw);
            if (dialogBox.PagesRemaining == 0 || ++guard > 20)
            {
                break;
            }
            visual.CallClick();
        }

        Normalize(string.Concat(shown)).ShouldBe(Normalize(Strip(markup)));
    }

    // A word wider than the box breaks across lines as a Text does, and every one of its letters is drawn on some page.
    [Theory]
    [InlineData("one two Supercalifragilisticexpialidociousandthensomemoreletters three four five six seven eight")]
    [InlineData("one two [Color=Red]Supercalifragilisticexpialidociousandthensomemoreletters[/Color] three four five six seven eight")]
    [InlineData("Supercalifragilisticexpialidociousandthensomemorelettersthatkeepgoingpastthreelinesofthebox")]
    public void Show_PaginatedWordWiderThanTheBox_DrawsEveryLetterOnSomePage(string markup)
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;

        dialogBox.Show(markup);

        List<string> drawn = new();
        int guard = 0;
        while (true)
        {
            drawn.Add(string.Concat(visual.Core.WrappedText));
            if (dialogBox.PagesRemaining == 0 || ++guard > 20)
            {
                break;
            }
            visual.CallClick();
        }

        RemoveWhitespace(string.Concat(drawn)).ShouldBe(RemoveWhitespace(Strip(markup)));
    }

    private static string RemoveWhitespace(string value) =>
        string.Concat(value.Where(character => !char.IsWhiteSpace(character)));

    [Fact]
    public void Show_EmptyTextInAPaginatingBox_ShowsOneEmptyPage()
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;

        dialogBox.Show(string.Empty);

        dialogBox.IsVisible.ShouldBeTrue();
        dialogBox.PagesRemaining.ShouldBe(0);
        string.Concat(visual.Core.WrappedText).ShouldBe(string.Empty, "the measuring text must not stay in the Text");
    }

    // A line taller than the box still gets its own page, and the page shows it.
    [Theory]
    [InlineData("[FontScale=5]hi[/FontScale]")]
    [InlineData("one two three [FontScale=5]hi[/FontScale] four five six seven eight nine ten eleven twelve")]
    public void Show_PaginatedLineTallerThanTheBox_ShowsTheLine(string markup)
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;

        dialogBox.Show(markup);

        List<string> shown = new();
        int guard = 0;
        while (true)
        {
            shown.Add(string.Concat(visual.Core.WrappedText));
            if (dialogBox.PagesRemaining == 0 || ++guard > 20)
            {
                break;
            }
            visual.CallClick();
        }

        Normalize(string.Concat(shown.Select(page => page + " "))).ShouldBe(Normalize(Strip(markup)));
    }

    // Pages split at blank lines show the same lines, page for page, as the source text.
    [Theory]
    [InlineData("one two\n\nthree four\n\nfive six", new[] { "one two", "three four", "five six" })]
    [InlineData("[Color=Red]one two[/Color]\n\nthree [Color=Blue]four[/Color]\n\nfive six", new[] { "one two", "three four", "five six" })]
    [InlineData("one\n\n\n\nfive", new[] { "one", "", "five" })]
    public void Show_PaginatedTextWithBlankLines_ShowsTheSamePages(string markup, string[] expectedPages)
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;

        dialogBox.Show(markup);

        ShowEveryPage(dialogBox, visual).ShouldBe(expectedPages);
    }

    // A page that ends in a blank line cuts nothing the reader can see, so it never draws the ellipsis (#8347).
    [Theory]
    [InlineData("one two\n\nthree four\n\nfive six", new[] { "one two", "three four", "five six" })]
    [InlineData("[Color=Red]one two[/Color]\n\nthree [Color=Blue]four[/Color]\n\nfive six", new[] { "one two", "three four", "five six" })]
    [InlineData("one\n\n\n\nfive", new[] { "one", "", "five" })]
    public void Show_PaginatedTextWithBlankLinesAndEllipsis_ShowsNoEllipsis(string markup, string[] expectedPages)
    {
        var (dialogBox, visual) = Create(paginating: true);
        visual.TextInstance.IsTruncatingWithEllipsisOnLastLine = true;
        dialogBox.LettersPerSecond = 0;

        dialogBox.Show(markup);

        ShowEveryPage(dialogBox, visual).ShouldBe(expectedPages);
    }

    // A page holds one '\n' between its lines, as the source text did (#9002).
    [Theory]
    [InlineData("a\nb\nc\nd\ne\nf", new[] { "a\nb", "c\nd", "e\nf" })]
    [InlineData("a\r\nb\r\nc\r\nd\r\ne\r\nf", new[] { "a\nb", "c\nd", "e\nf" })]
    public void Show_PaginatedTextWithNewlines_PageHasOneNewlineBetweenLines(string text, string[] expectedPages)
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;

        dialogBox.Show(text);

        ShowEveryPageText(dialogBox, visual).ShouldBe(expectedPages);
    }

    // A page's text joins its drawn lines, wrapped or broken by '\n', with exactly one '\n' (#9002).
    [Fact]
    public void Show_PaginatedWrappedTextWithNewlines_PageTextMatchesItsDrawnLines()
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;

        dialogBox.Show("one two three four five six seven eight nine ten\neleven\ntwelve thirteen fourteen fifteen sixteen seventeen\neighteen");

        int pages = 0;
        while (true)
        {
            string drawn = string.Join("\n", visual.Core.WrappedText.Select(line => line.TrimEnd('\n', '\r').TrimEnd(' ')));
            Strip(visual.Core.RawText ?? string.Empty).TrimEnd('\n').ShouldBe(drawn, $"page {pages}");
            pages++;
            if (dialogBox.PagesRemaining == 0 || pages > 20)
            {
                break;
            }
            visual.CallClick();
        }
        pages.ShouldBeGreaterThan(1);
    }

    // A tag spanning lines broken by '\n' styles the same letters on every page as in the whole text (#9002).
    [Theory]
    [InlineData("[Color=Red]a\nb[/Color]\nc\n[Color=Blue]d\ne[/Color]\nf")]
    [InlineData("[Color=Red]a\r\nb[/Color]\r\nc\r\n[Color=Blue]d\r\ne[/Color]\r\nf")]
    public void Show_PaginatedTagsSpanningNewlines_StyleTheSameLetters(string markup)
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;

        dialogBox.Show(markup);

        string[] expected = { "[Color=Red]a\nb[/Color]", "c\n[Color=Blue]d[/Color]", "[Color=Blue]e[/Color]\nf" };
        for (int i = 0; i < expected.Length; i++)
        {
            AssertPageMarkup(visual, expected[i], $"page {i}");
            if (i < expected.Length - 1)
            {
                visual.CallClick();
            }
        }
        dialogBox.PagesRemaining.ShouldBe(0);
    }

    // Typing a multi-page '\n' text reveals each page letter by letter, finishes each page once, and
    // each page keeps one '\n' and its color at the same letters.
    [Fact]
    public void TypingPaginatedTagsSpanningNewlines_TypesEachPageWithItsColors()
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 10;
        int finished = 0;
        dialogBox.FinishedTypingPage += (_, _) => finished++;

        dialogBox.Show("[Color=Red]ab\ncd[/Color]\nef\n[Color=Blue]gh\nij[/Color]\nkl");

        string[] expected = { "[Color=Red]ab\ncd[/Color]", "ef\n[Color=Blue]gh[/Color]", "[Color=Blue]ij[/Color]\nkl" };
        for (int i = 0; i < expected.Length; i++)
        {
            visual.Core.MaxLettersToShow.ShouldBe(0, $"page {i} starts hidden");
            Tick(dialogBox, 0.15);
            visual.Core.MaxLettersToShow.ShouldBe(1, $"page {i} one letter in");
            finished.ShouldBe(i, $"page {i} not finished after one letter");
            Tick(dialogBox, 0.5);
            finished.ShouldBe(i + 1, $"page {i} finished once its 4 letters are out");
            AssertPageMarkup(visual, expected[i], $"page {i}");
            Strip(visual.Core.RawText ?? string.Empty).ShouldNotContain("\n\n");
            if (i < expected.Length - 1)
            {
                visual.CallClick();
            }
        }
        dialogBox.PagesRemaining.ShouldBe(0);
    }

    // Text with no newline still pages and keeps every word.
    [Fact]
    public void PaginatedTextWithoutNewlines_KeepsEveryWord()
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;
        string text = "one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen";

        dialogBox.Show(text);

        var pages = ShowEveryPageText(dialogBox, visual);
        pages.Count.ShouldBeGreaterThan(1);
        string.Join(" ", pages.Select(p => p.Replace("\n", " ").Trim())).ShouldBe(text);
    }

    // The box fits two lines, or ten when tall. A page takes the smaller of that and MaxNumberOfLines, and the lines past
    // it go on the next pages.
    [Theory]
    [InlineData("a\nb\nc\nd\ne", 1, 42, new[] { "a", "b", "c", "d", "e" })]
    [InlineData("a\nb\nc\nd\ne", 3, 42, new[] { "a\nb", "c\nd", "e" })]
    [InlineData("a\nb\nc\nd\ne", 3, 210, new[] { "a\nb\nc", "d\ne" })]
    [InlineData("a\nb\nc\nd\ne", 5, 210, new[] { "a\nb\nc\nd\ne" })]
    [InlineData("a\n[Color=Red]b\nc\nd[/Color]\ne", 1, 42, new[] { "a", "b", "c", "d", "e" })]
    [InlineData("a\n[Color=Red]b\nc\nd[/Color]\ne", 3, 42, new[] { "a\nb", "c\nd", "e" })]
    [InlineData("a\n[Color=Red]b\nc\nd[/Color]\ne", 3, 210, new[] { "a\nb\nc", "d\ne" })]
    // Two double-height lines are taller than two plain ones, and the tall box has room for them.
    [InlineData("[FontScale=2]a\nb\nc[/FontScale]\nd\ne", 2, 210, new[] { "a\nb", "c\nd", "e" })]
    [InlineData("[FontScale=2]a\nb\nc[/FontScale]\nd\ne", 3, 42, new[] { "a", "b", "c", "d\ne" })]
    public void Show_TextWithMaxNumberOfLines_PutsTheLinesPastItOnTheNextPages(
        string markup, int maxNumberOfLines, float boxHeight, string[] expectedPages)
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;
        visual.TextInstance.Height = boxHeight;
        visual.TextInstance.MaxNumberOfLines = maxNumberOfLines;

        dialogBox.Show(markup);

        ShowEveryPage(dialogBox, visual).ShouldBe(expectedPages);
        visual.TextInstance.MaxNumberOfLines.ShouldBe(maxNumberOfLines);
    }

    // MaxNumberOfLines pages the text even when the height does not limit it.
    [Theory]
    [InlineData("a\nb\nc", DimensionUnitType.Absolute, TextOverflowVerticalMode.SpillOver)]
    [InlineData("a\nb\nc", DimensionUnitType.RelativeToChildren, TextOverflowVerticalMode.TruncateLine)]
    [InlineData("[FontScale=2]a\nb\nc[/FontScale]", DimensionUnitType.Absolute, TextOverflowVerticalMode.SpillOver)]
    [InlineData("[FontScale=2]a\nb\nc[/FontScale]", DimensionUnitType.RelativeToChildren, TextOverflowVerticalMode.TruncateLine)]
    public void Show_TextWithMaxNumberOfLinesAndNoHeightLimit_PagesByLineCount(
        string markup, DimensionUnitType heightUnits, TextOverflowVerticalMode overflowMode)
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;
        visual.TextInstance.HeightUnits = heightUnits;
        visual.TextInstance.Height = 0;
        visual.TextInstance.TextOverflowVerticalMode = overflowMode;
        visual.TextInstance.MaxNumberOfLines = 2;

        dialogBox.Show(markup);

        ShowEveryPage(dialogBox, visual).ShouldBe(new[] { "a\nb", "c" });
    }

    // Height relative to children is the shown page's height, not the whole message's.
    [Theory]
    [InlineData("a\nb\nc\nd", 1, 1)]
    [InlineData("[FontScale=2]a\nb\nc\nd[/FontScale]", 1, 1)]
    [InlineData("a\nb\nc\nd", 3, 1)]
    public void Show_TextWithMaxNumberOfLinesAndRelativeHeight_IsAsTallAsThePage(
        string markup, int maxNumberOfLines, int secondPageLines)
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;
        visual.TextInstance.HeightUnits = DimensionUnitType.RelativeToChildren;
        visual.TextInstance.Height = 0;
        visual.TextInstance.MaxNumberOfLines = maxNumberOfLines;

        dialogBox.Show(markup);

        visual.TextInstance.GetAbsoluteHeight().ShouldBe(visual.Core.GetDrawnLineTop(maxNumberOfLines), 1f);
        visual.CallClick();
        visual.TextInstance.GetAbsoluteHeight().ShouldBe(visual.Core.GetDrawnLineTop(secondPageLines), 1f);
    }

    [Theory]
    [InlineData("a\n\nb", 1)]
    [InlineData("a\n \nb", 1)]
    [InlineData("a\n[Color=Red]\nb[/Color]", 1)]
    [InlineData("a\nb\n\n\nc", 2)]
    public void Show_BlankPageWithRelativeHeight_IsOneLineHigh(string markup, int maxNumberOfLines)
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;
        visual.TextInstance.HeightUnits = DimensionUnitType.RelativeToChildren;
        visual.TextInstance.Height = 0;
        visual.TextInstance.MaxNumberOfLines = maxNumberOfLines;
        dialogBox.Show(markup);
        float lineHeight = visual.Core.GetDrawnLineTop(1);

        visual.CallClick();

        string.Concat(visual.Core.WrappedText).Trim().ShouldBe(string.Empty);
        visual.TextInstance.GetAbsoluteHeight().ShouldBe(lineHeight, 1f);
        visual.CallClick();
        string.Concat(visual.Core.WrappedText).Trim().ShouldBe(markup.Contains('c') ? "c" : "b");
        dialogBox.PagesRemaining.ShouldBe(0);
    }

    [Fact]
    public void Show_WhenASizeChangedHandlerThrows_KeepsMaxNumberOfLinesAndOverflowMode()
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;
        visual.HeightUnits = DimensionUnitType.RelativeToChildren;
        visual.Height = 0;
        visual.TextInstance.HeightUnits = DimensionUnitType.RelativeToChildren;
        visual.TextInstance.Height = 0;
        visual.TextInstance.MaxNumberOfLines = 2;
        ContainerRuntime parent = new() { HeightUnits = DimensionUnitType.RelativeToChildren, Height = 0 };
        parent.AddChild(visual);
        bool hasThrown = false;
        parent.SizeChanged += (_, _) =>
        {
            if (!hasThrown)
            {
                hasThrown = true;
                throw new System.InvalidOperationException("from the game");
            }
        };

        Should.Throw<System.InvalidOperationException>(() => dialogBox.Show("a\nb\nc\nd"));

        visual.TextInstance.MaxNumberOfLines.ShouldBe(2);
        visual.TextInstance.TextOverflowVerticalMode.ShouldBe(TextOverflowVerticalMode.TruncateLine);
    }

    [Fact]
    public void Show_TextWithMaxNumberOfLinesZero_StaysOnOnePage()
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;
        visual.TextInstance.MaxNumberOfLines = 0;

        dialogBox.Show("a\nb\nc\nd\ne");

        dialogBox.PagesRemaining.ShouldBe(0);
    }

    [Fact]
    public void Show_SizeTagsWithSpillOverAndNoMaxNumberOfLines_StaysOnOnePage()
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;
        visual.TextInstance.TextOverflowVerticalMode = TextOverflowVerticalMode.SpillOver;

        dialogBox.Show("[FontScale=2]a\nb\nc[/FontScale]");

        ShowEveryPage(dialogBox, visual).ShouldBe(new[] { "a\nb\nc" });
    }

    [Theory]
    [InlineData("one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen")]
    [InlineData("one two [Color=Red]three four five six seven eight nine ten eleven[/Color] twelve thirteen fourteen fifteen sixteen")]
    [InlineData("one two [FontScale=2]three four five six seven eight[/FontScale] nine ten eleven twelve thirteen fourteen fifteen sixteen")]
    public void Show_WrappedTextWithMaxNumberOfLines_DrawsEveryWordOnceAndAgainForTheNextText(string markup)
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;
        visual.TextInstance.Height = 210;
        visual.TextInstance.MaxNumberOfLines = 1;

        dialogBox.Show(markup);
        List<string> longPages = ShowEveryPage(dialogBox, visual);
        dialogBox.Show("short");
        List<string> shortPages = ShowEveryPage(dialogBox, visual);
        dialogBox.Show(markup);
        List<string> longPagesAgain = ShowEveryPage(dialogBox, visual);

        Normalize(string.Join(" ", longPages)).ShouldBe(Strip(markup));
        longPages.ShouldAllBe(page => !page.Contains('\n'));
        shortPages.ShouldBe(new[] { "short" });
        longPagesAgain.ShouldBe(longPages);
    }

    private static List<string> ShowEveryPageText(DialogBox dialogBox, TaggedDialogBoxVisual visual)
    {
        List<string> pages = new();
        int guard = 0;
        while (true)
        {
            pages.Add(Strip(visual.Core.RawText ?? string.Empty).TrimEnd('\n'));
            if (dialogBox.PagesRemaining == 0 || ++guard > 20)
            {
                break;
            }
            visual.CallClick();
        }
        return pages;
    }

    // Skia's RawText holds the markup; MonoGame's holds the stripped text and the tags as inline variables, so it is
    // compared against a Text given the expected markup directly.
    private static void AssertPageMarkup(TaggedDialogBoxVisual visual, string expectedMarkup, string because)
    {
#if SKIA_LINKED_TESTS
        (visual.Core.RawText ?? string.Empty).TrimEnd('\n').ShouldBe(expectedMarkup, because);
#else
        var reference = new TextRuntime { Text = expectedMarkup };
        var expectedCore = (Text)reference.RenderableComponent!;
        var actualCore = (Text)visual.TextInstance.RenderableComponent!;
        (actualCore.RawText ?? string.Empty).TrimEnd('\n').ShouldBe(expectedCore.RawText, because);
        string Describe(Text core) => string.Join(";", core.InlineVariables
            .Select(variable => $"{variable.VariableName}={variable.Value}@{variable.StartIndex}+{variable.CharacterCount}"));
        Describe(actualCore).ShouldBe(Describe(expectedCore), because);
#endif
    }

    // Each page's drawn lines, newline-free and joined by '\n', without the blank lines it ends in.
#if !SKIA_LINKED_TESTS
    // Each page re-adds the tags that span it (BbCodeParser.AddTags), so an effect keeps its parameters on every page.
    [Fact]
    public void Show_PaginatedEffectText_KeepsTheEffectParametersOnEveryPage()
    {
        var (dialogBox, visual) = Create(paginating: true);
        dialogBox.LettersPerSecond = 0;

        dialogBox.Show("[Wave amp=50 freq=2]one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen[/Wave]");

        int pages = 0;
        while (true)
        {
            var core = (Text)visual.TextInstance.RenderableComponent!;
            var call = (ParameterizedLetterCustomizationCall)core.InlineVariables[0].Value!;
            call.BuiltInEffect!.Amplitude.ShouldBe(50f, $"page {pages}");
            call.BuiltInEffect!.Frequency.ShouldBe(2f, $"page {pages}");
            pages++;
            if (dialogBox.PagesRemaining == 0 || pages > 20)
            {
                break;
            }
            visual.CallClick();
        }

        pages.ShouldBeGreaterThan(1);
    }
#endif

    private static List<string> ShowEveryPage(DialogBox dialogBox, TaggedDialogBoxVisual visual)
    {
        List<string> pages = new();
        int guard = 0;
        while (true)
        {
            string page = string.Join("\n", visual.Core.WrappedText.Select(line => line.TrimEnd('\n', '\r'))).TrimEnd('\n');
#if SKIA_LINKED_TESTS
            // Skia's WrappedText holds the uncut lines; the ellipsis is a run of the laid-out block.
            var block = ((SkiaGum.Text)visual.TextInstance.RenderableComponent!).GetTextBlock();
            if (block.Lines.SelectMany(line => line.Runs).Any(run => run.RunKind == Topten.RichTextKit.FontRunKind.Ellipsis))
            {
                page += "...";
            }
#endif
            pages.Add(page);
            if (dialogBox.PagesRemaining == 0 || ++guard > 20)
            {
                break;
            }
            visual.CallClick();
        }
        return pages;
    }

    // RawText holds the stripped text on MonoGame and the markup on Skia, so pages are compared stripped.
    private static string Strip(string markup) =>
        BbCodeParser.RemoveTags(markup, BbCodeParser.Parse(markup, BbCodeParser.KnownTags));

    private static string Normalize(string value) =>
        string.Join(" ", value.Split(new[] { ' ', '\n', '\r' }, System.StringSplitOptions.RemoveEmptyEntries));
}
