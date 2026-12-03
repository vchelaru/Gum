using Gum.DataTypes;
using Gum.Forms.Controls.Games;
using Gum.Localization;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using Gum.GueDeriving;
using SkiaGum.Tests.Forms.Linked;

namespace SkiaGum.Tests.Forms;

/// <summary>
/// Skia twin of the MonoGame DialogBoxTests pagination-of-translated-text cases: a key whose translation overflows
/// the page splits into the same pages as that translation shown directly (#8800).
/// </summary>
public class DialogBoxLocalizationSkiaTests : SkiaFormsTestBase
{
    private static (DialogBox dialogBox, TextRuntime text) CreatePaginatingDialogBox()
    {
        ContainerRuntime visual = new() { HasEvents = true, Width = 400, Height = 100 };
        TextRuntime text = new()
        {
            Name = "TextInstance",
            Text = string.Empty,
            Width = 200,
            Height = 42,
            WidthUnits = DimensionUnitType.Absolute,
            HeightUnits = DimensionUnitType.Absolute,
            TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine,
        };
        visual.AddChild(text);
        DialogBox dialogBox = new(visual) { LettersPerSecond = 0 };
        return (dialogBox, text);
    }

    private static List<string> ShowAndCollectPages(string shown)
    {
        var (dialogBox, text) = CreatePaginatingDialogBox();
        dialogBox.Show(shown);
        List<string> pages = new() { ((Text)text.RenderableComponent!).RawText ?? string.Empty };
        while (dialogBox.PagesRemaining > 0)
        {
            ((InteractiveGue)dialogBox.Visual).CallClick();
            pages.Add(((Text)text.RenderableComponent!).RawText ?? string.Empty);
        }
        return pages;
    }

    [Fact]
    public void Show_WithTranslationThatOverflowsThePage_ShouldShowTheSamePagesAsTheTranslation()
    {
        const string translation =
            "This is sentence one of a fairly long passage. " +
            "This is sentence two which keeps going on and on. " +
            "Sentence three adds even more text to push past the height. " +
            "Sentence four ensures we definitely overflow the visible area.";
        List<string> expected = ShowAndCollectPages(translation);
        expected.Count.ShouldBeGreaterThan(1, "sanity: the text must overflow");

        LocalizationService localizationService = new();
        localizationService.AddDatabase(
            new Dictionary<string, string[]> { { "Greeting", new[] { translation } } },
            new List<string> { "English" });
        CustomSetPropertyOnRenderable.LocalizationService = localizationService;

        List<string> shown = ShowAndCollectPages("Greeting");

        shown.ShouldBe(expected);
    }
}
