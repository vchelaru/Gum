using Gum.DataTypes;
using Gum.Forms.Controls.Games;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Reading where the lines of a tagged text are drawn passes over its lines once, however many lines are read, and not at all without a
/// size tag. Linked
/// into RaylibGum.Tests.
/// </summary>
public class TextDrawnLineTopCostTests : BaseTestClass
{
    private const int LineCount = 60;

    private static string TaggedLines(string tag) =>
        string.Join("\n", Enumerable.Range(0, LineCount).Select(_ => $"[{tag}]H[/{tag.Split('=')[0]}]H"));

    [Theory]
    [InlineData("FontScale=2", TextHitMode.NearestCaretPosition, LineCount)]
    [InlineData("FontScale=2", TextHitMode.CharacterUnderPoint, LineCount)]
    [InlineData("Color=Red", TextHitMode.NearestCaretPosition, 0)]
    [InlineData("Color=Red", TextHitMode.CharacterUnderPoint, 0)]
    public void GetCharacterIndexAtPosition_OnTheLastTaggedLine_ReadsEachLineHeightAtMostOnce(string tag, TextHitMode mode, int expectedReads)
    {
        TextRuntime text = new() { Text = TaggedLines(tag) };
        IFormsText core = (IFormsText)text.RenderableComponent!;
        core.WrappedText.Count.ShouldBe(LineCount);
        float lastLineTop = core.GetDrawnLineTop(LineCount - 1);

        int before = StyledTextMeasurement.LineHeightsRead;
        int index = text.GetCharacterIndexAtPosition(1, lastLineTop + 1, mode);
        int read = StyledTextMeasurement.LineHeightsRead - before;

        index.ShouldBe(core.WrappedText.Take(LineCount - 1).Sum(line => line.Length));
        read.ShouldBe(expectedReads);
    }

    [Fact]
    public void GetDrawnLineTopReader_GivesTheTopsOfGetDrawnLineTop()
    {
        foreach (string markup in new[] { "a\n[FontScale=3]b[/FontScale]\nc", "[Color=Red]a[/Color]\nb", "a\nb", "" })
        {
            TextRuntime text = new() { Text = markup, LineHeightMultiplier = 1.5f };
            IFormsText core = (IFormsText)text.RenderableComponent!;

            Func<int, float> reader = core.GetDrawnLineTopReader();

            for (int i = 0; i <= core.WrappedText.Count; i++)
            {
                reader(i).ShouldBe(core.GetDrawnLineTop(i), $"line {i} of \"{markup}\"");
            }
        }
    }

    [Fact]
    public void DialogBoxShow_WithASizeTag_ReadsEachLineHeightOnce()
    {
        InteractiveGue visual = new(new InvisibleRenderable()) { HasEvents = true, Width = 400, Height = 100 };
        visual.AddChild(new TextRuntime
        {
            Name = "TextInstance",
            WidthUnits = DimensionUnitType.Absolute,
            Width = 200,
            HeightUnits = DimensionUnitType.Absolute,
            Height = 80,
            TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine,
        });
        visual.AddChild(new ContainerRuntime { Name = "ContinueIndicatorInstance", Visible = false });
        DialogBox dialogBox = new(visual) { LettersPerSecond = 0 };

        int before = StyledTextMeasurement.LineHeightsRead;
        dialogBox.Show(TaggedLines("FontScale=2"));

        (StyledTextMeasurement.LineHeightsRead - before).ShouldBe(LineCount);
        dialogBox.PagesRemaining.ShouldBeGreaterThan(0);
    }
}
