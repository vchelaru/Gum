using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using MonoGameGum.TestsCommon;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A TextRuntime whose properties change after its text is set shows the lines and size of one that had those values
/// all along, and building texts and controls wraps no more often because of it.
/// </summary>
public class TextWrapInputChangeTests : BaseTestClass
{
    const string LongText = "one two three four five six seven eight nine ten eleven twelve";

    [Theory]
    [InlineData(nameof(TextRuntime.IsTruncatingWithEllipsisOnLastLine))]
    [InlineData(nameof(TextRuntime.TextOverflowHorizontalMode))]
    [InlineData(nameof(TextRuntime.LineHeightMultiplier))]
    public void Property_ChangedAfterText_MatchesSettingItFirst(string property)
    {
        TextRuntime expected = MakeTruncating();
        Change(expected, property);
        expected.Text = LongText;
        TextRuntime text = MakeTruncating();
        text.Text = LongText;
        string before = Describe(text);

        Change(text, property);

        Describe(text).ShouldBe(Describe(expected));
        Describe(text).ShouldNotBe(before, "the case must change the lines or the size");
    }

    [Fact]
    public void Renderable_PropertiesChangedInAnyOrder_MatchesAFreshText()
    {
        Dictionary<int, Action<Text>> start = new Dictionary<int, Action<Text>>
        {
            [0] = text => text.RawText = LongText,
            [1] = text => text.Width = 90,
            [2] = text => text.Height = 60,
            [4] = text => text.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine,
        };

        CompareWithFresh(start, () => new Text(), RandomRenderableSetter, Describe);
    }

    [Fact]
    public void Runtime_PropertiesChangedInAnyOrder_MatchesAFreshText()
    {
        Dictionary<int, Action<TextRuntime>> start = new Dictionary<int, Action<TextRuntime>>
        {
            [0] = text => text.Text = LongText,
            [1] = text => text.Width = 90,
            [2] = text => text.Height = 60,
            [4] = text => text.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine,
            [6] = text => text.HeightUnits = DimensionUnitType.Absolute,
            [10] = text => text.WidthUnits = DimensionUnitType.Absolute,
        };

        CompareWithFresh(start, () => new TextRuntime(), RandomRuntimeSetter, Describe);
    }

    // Changes random properties one at a time, comparing with a new text after each. Property 0 is the text itself,
    // which the new text gets last, so nothing changes after it.
    private static void CompareWithFresh<T>(Dictionary<int, Action<T>> start, Func<T> create,
        Func<int, Random, Action<T>> pickSetter, Func<T, string> describe)
    {
        Random random = new Random(9683);
        List<string> mismatches = new List<string>();
        for (int sequence = 0; sequence < 200; sequence++)
        {
            Dictionary<int, Action<T>> values = new Dictionary<int, Action<T>>(start);
            T reused = CreateWith(values, create);
            for (int step = 0; step < 10; step++)
            {
                int property = random.Next(11);
                values[property] = pickSetter(property, random);
                values[property](reused);

                string expected = describe(CreateWith(values, create));
                string actual = describe(reused);
                if (actual != expected)
                {
                    mismatches.Add($"{sequence}.{step} property {property}: {actual} instead of {expected}");
                }
            }
        }

        mismatches.Count.ShouldBe(0, string.Join("\n", mismatches.Take(10)));
    }

    private static T CreateWith<T>(Dictionary<int, Action<T>> values, Func<T> create)
    {
        T text = create();
        foreach (KeyValuePair<int, Action<T>> value in values.OrderByDescending(item => item.Key))
        {
            value.Value(text);
        }
        return text;
    }

    // Layout writes IsHeightDependentOnLines, so reporting it would ask for another layout from inside one.
    [Fact]
    public void Setter_ReportsALayoutInputChange_UnlessLayoutWritesTheProperty()
    {
        Text text = new Text { TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine, RawText = LongText };
        int reports = 0;
        ((ILayoutInputRenderable)text).LayoutInputChanged = () => reports++;

        text.IsHeightDependentOnLines = true;
        reports.ShouldBe(0);

        text.IsTruncatingWithEllipsisOnLastLine = true;
        reports.ShouldBe(1);
    }

    [Theory]
    [InlineData("Text", 11)]
    [InlineData("ListBox", 160)]
    [InlineData("Screen", 360)]
    public void Building_WrapsNoMoreThanItNeeds(string whatToBuild, int maxWraps)
    {
        // The first build also resolves fonts.
        Build(whatToBuild);

        WorkCounters work = WorkCounters.Measure(() => Build(whatToBuild));

        work.WrapPasses.ShouldBeLessThanOrEqualTo(maxWraps);
    }

    private static void Build(string whatToBuild)
    {
        switch (whatToBuild)
        {
            case "Text":
                _ = new TextRuntime { Text = LongText };
                break;
            case "ListBox":
                ListBox listBox = new ListBox();
                for (int i = 0; i < 20; i++)
                {
                    listBox.Items.Add($"Item {i}");
                }
                listBox.Visual.UpdateLayout();
                break;
            case "Screen":
                StackPanel panel = new StackPanel();
                for (int i = 0; i < 10; i++)
                {
                    panel.AddChild(new Button { Text = $"Button {i}" });
                    panel.AddChild(new Label { Text = $"Label {i}" });
                    panel.AddChild(new CheckBox { Text = $"Check {i}" });
                }
                panel.Visual.UpdateLayout();
                break;
            default:
                throw new ArgumentException(whatToBuild);
        }
    }

    // Four lines tall, and narrow enough that the text wraps to more than that.
    private static TextRuntime MakeTruncating()
    {
        TextRuntime text = new TextRuntime();
        Text renderable = (Text)text.RenderableComponent!;
        text.WidthUnits = DimensionUnitType.Absolute;
        text.Width = renderable.MeasureString("one two three");
        text.HeightUnits = DimensionUnitType.Absolute;
        text.Height = renderable.LineHeightInPixels * 4;
        text.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;
        return text;
    }

    private static void Change(TextRuntime text, string property)
    {
        switch (property)
        {
            case nameof(TextRuntime.IsTruncatingWithEllipsisOnLastLine): text.IsTruncatingWithEllipsisOnLastLine = true; break;
            case nameof(TextRuntime.TextOverflowHorizontalMode): text.TextOverflowHorizontalMode = TextOverflowHorizontalMode.EllipsisLetter; break;
            case nameof(TextRuntime.LineHeightMultiplier): text.LineHeightMultiplier = 2; break;
            default: throw new ArgumentException(property);
        }
    }

    private static T Pick<T>(Random random, params T[] values) => values[random.Next(values.Length)];

    private static Action<Text> RandomRenderableSetter(int property, Random random)
    {
        switch (property)
        {
            case 0: string raw = Pick(random, LongText, "a\nb\nc\nd\ne\nf", "short", ""); return text => text.RawText = raw;
            case 1: float? width = Pick<float?>(random, null, 40, 90, 200); return text => text.Width = width;
            case 2: float height = Pick(random, 20f, 60f, 110f); return text => text.Height = height;
            case 3: int? maxLines = Pick<int?>(random, null, 1, 3); return text => text.MaxNumberOfLines = maxLines;
            case 4: TextOverflowVerticalMode mode = Pick(random, TextOverflowVerticalMode.SpillOver, TextOverflowVerticalMode.TruncateLine); return text => text.TextOverflowVerticalMode = mode;
            case 5: bool ellipsis = Pick(random, true, false); return text => text.IsTruncatingWithEllipsisOnLastLine = ellipsis;
            case 6: bool dependent = Pick(random, true, false); return text => text.IsHeightDependentOnLines = dependent;
            case 7: float multiplier = Pick(random, 0.5f, 1f, 1.5f, 2f); return text => text.LineHeightMultiplier = multiplier;
            case 8: float fontScale = Pick(random, 0f, 0.5f, 1f, 1.5f); return text => text.FontScale = fontScale;
            case 9: float spacing = Pick(random, -1f, 0f, 3f); return text => text.LetterSpacing = spacing;
            default: float? wrapWidth = Pick<float?>(random, null, 60, float.PositiveInfinity); return text => text.WrapWidthOverride = wrapWidth;
        }
    }

    private static Action<TextRuntime> RandomRuntimeSetter(int property, Random random)
    {
        switch (property)
        {
            case 0: string raw = Pick(random, LongText, "a\nb\nc\nd\ne\nf", "one [FontScale=2]two three four[/FontScale] five six", "short"); return text => text.Text = raw;
            case 1: float width = Pick(random, 40f, 90f, 200f); return text => text.Width = width;
            case 2: float height = Pick(random, 20f, 60f, 110f); return text => text.Height = height;
            case 3: int? maxLines = Pick<int?>(random, null, 1, 3); return text => text.MaxNumberOfLines = maxLines;
            case 4: TextOverflowVerticalMode mode = Pick(random, TextOverflowVerticalMode.SpillOver, TextOverflowVerticalMode.TruncateLine); return text =>
            {
                text.TextOverflowVerticalMode = mode;
                // Unlike the other setters, this one leaves the layout to the caller.
                text.UpdateLayout();
            };
            case 5: bool ellipsis = Pick(random, true, false); return text => text.IsTruncatingWithEllipsisOnLastLine = ellipsis;
            case 6: DimensionUnitType heightUnits = Pick(random, DimensionUnitType.Absolute, DimensionUnitType.RelativeToChildren); return text => text.HeightUnits = heightUnits;
            case 7: float multiplier = Pick(random, 0.5f, 1f, 1.5f, 2f); return text => text.LineHeightMultiplier = multiplier;
            case 8: float fontScale = Pick(random, 0.5f, 1f, 1.5f); return text => text.FontScale = fontScale;
            case 9: float spacing = Pick(random, -1f, 0f, 3f); return text => text.LetterSpacing = spacing;
            default: DimensionUnitType widthUnits = Pick(random, DimensionUnitType.Absolute, DimensionUnitType.RelativeToChildren); return text => text.WidthUnits = widthUnits;
        }
    }

    private static string Describe(TextRuntime text) => Describe((Text)text.RenderableComponent!);

    private static string Describe(Text text) =>
        $"{string.Join("|", text.WrappedText)} {text.WrappedTextWidth}x{text.WrappedTextHeight}";
}
