using Gum.DataTypes;
using Gum.Forms.Controls.Games;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace RaylibGum.Tests.Forms;

/// <summary>
/// DialogBox splits text into pages by <see cref="IFormsText.GetDrawnLineTop"/> when a tag changes a line's size.
/// </summary>
public class DialogBoxSizeTagTests : BaseTestClass
{
    [Theory]
    [InlineData("one two three four five six seven [FontScale=2]eight nine ten eleven[/FontScale] twelve thirteen fourteen fifteen sixteen")]
    [InlineData("[FontScale=1.5]one two three four five six seven eight nine ten eleven twelve thirteen[/FontScale]")]
    public void Show_TextWithSizeTags_CutsNoWordsOffAnyPage(string markup)
    {
        InteractiveGue visual = new(new InvisibleRenderable()) { HasEvents = true, Width = 400, Height = 100 };
        TextRuntime text = new()
        {
            Name = "TextInstance",
            WidthUnits = DimensionUnitType.Absolute,
            Width = 200,
            HeightUnits = DimensionUnitType.Absolute,
            Height = 42,
            TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine,
        };
        visual.AddChild(text);
        visual.AddChild(new ContainerRuntime { Name = "ContinueIndicatorInstance", Visible = false });
        DialogBox dialogBox = new(visual) { LettersPerSecond = 0 };
        visual.FormsControlAsObject = dialogBox;

        dialogBox.Show(markup);

        List<string> shownWords = new();
        int pageCount = 1;
        AddWords();
        while (dialogBox.PagesRemaining > 0 && pageCount < 20)
        {
            visual.CallClick();
            pageCount++;
            AddWords();
        }

        pageCount.ShouldBeGreaterThan(1);
        string plain = System.Text.RegularExpressions.Regex.Replace(markup, @"\[[^\]]*\]", string.Empty);
        shownWords.ShouldBe(plain.Split(' '));

        void AddWords() => shownWords.AddRange(string.Join(" ", ((IFormsText)text.RenderableComponent!).WrappedText)
            .Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries));
    }
}
