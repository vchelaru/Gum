using Gum.DataTypes;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Wireframe;
using Shouldly;
using Bubblegum = Gum.Themes.Bubblegum;
using DarkPro = Gum.Themes.DarkPro;
using ForestGlade = Gum.Themes.ForestGlade;
using Meadow = Gum.Themes.Meadow;
using Neon = Gum.Themes.Neon;
using Template = Gum.Themes.Template;

namespace Gum.Themes.Tests;

/// <summary>
/// In every theme whose Slider has a fill, the fill covers the track from its left edge to the center of the
/// thumb, or from its bottom edge on a vertical slider. #9969, #10024
/// </summary>
public class ThemedSliderFillTests
{
    public static IEnumerable<object[]> Themes()
    {
        yield return new object[] { "Bubblegum", (Func<bool, InteractiveGue>)(c => new Bubblegum.SliderVisual(tryCreateFormsObject: c)), "BubblegumSliderFill" };
        yield return new object[] { "DarkPro", (Func<bool, InteractiveGue>)(c => new DarkPro.SliderVisual(tryCreateFormsObject: c)), "DarkProSliderFill" };
        yield return new object[] { "ForestGlade", (Func<bool, InteractiveGue>)(c => new ForestGlade.SliderVisual(tryCreateFormsObject: c)), "ForestGladeSliderFill" };
        yield return new object[] { "Meadow", (Func<bool, InteractiveGue>)(c => new Meadow.SliderVisual(tryCreateFormsObject: c)), "MeadowSliderFill" };
        yield return new object[] { "Neon", (Func<bool, InteractiveGue>)(c => new Neon.SliderVisual(tryCreateFormsObject: c)), "NeonSliderFill" };
        yield return new object[] { "Template", (Func<bool, InteractiveGue>)(c => new Template.SliderVisual(tryCreateFormsObject: c)), "SliderFill" };
        yield return new object[] { "Template variant", (Func<bool, InteractiveGue>)(c => new Template.Variants.SliderVisual(tryCreateFormsObject: c)), "SliderFill" };
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void Fill_ShouldBeEmpty_WhenTheSliderIsNew(string theme, Func<bool, InteractiveGue> createVisual, string fillName)
    {
        InteractiveGue visualFirst = createVisual(true);

        AssertFill((Slider)visualFirst.FormsControlAsObject!, fillName, expectedPercent: 0, theme + " visual first");
        AssertFill(CreateSlider(createVisual), fillName, expectedPercent: 0, theme + " control first");
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void Fill_ShouldEndAtTheThumb_WhenTheRangeIsSetAfterTheValue(string theme, Func<bool, InteractiveGue> createVisual, string fillName)
    {
        Slider slider = CreateSlider(createVisual);
        slider.Value = 20;

        slider.Maximum = 50;
        AssertFill(slider, fillName, expectedPercent: 40, theme + " Maximum");

        slider.Minimum = 10;
        AssertFill(slider, fillName, expectedPercent: 25, theme + " Minimum");
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void Fill_ShouldEndAtTheThumb_WhenTheRangeOfAShownSliderChanges(string theme, Func<bool, InteractiveGue> createVisual, string fillName)
    {
        Slider slider = CreateSlider(createVisual);
        slider.Minimum = 0;
        slider.Maximum = 50;
        slider.Value = 20;
        slider.Visual.UpdateLayout();

        slider.Maximum = 80;
        AssertFill(slider, fillName, expectedPercent: 25, theme + " Maximum");

        slider.Minimum = 20;
        AssertFill(slider, fillName, expectedPercent: 0, theme + " Minimum");
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void Fill_ShouldEndAtTheThumb_WhenTheValueChanges(string theme, Func<bool, InteractiveGue> createVisual, string fillName)
    {
        Slider slider = CreateSlider(createVisual);

        foreach (int value in new[] { 30, 100, 5, 0 })
        {
            slider.Value = value;
            AssertFill(slider, fillName, expectedPercent: value, $"{theme} {value}");
        }
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void Fill_ShouldEndAtTheThumb_WhenAResizeKeepsTheThumbInPlace(string theme, Func<bool, InteractiveGue> createVisual, string fillName)
    {
        Slider slider = CreateSlider(createVisual);
        slider.Value = 20;
        slider.Visual.UpdateLayout();
        GraphicalUiElement track = slider.Track!;
        float thumbMargin = slider.Visual.AbsoluteWidth - track.AbsoluteWidth;

        // Half the track at twice the percentage is the same pixel.
        slider.Visual.SuspendLayout(recursive: true);
        slider.Visual.Width = thumbMargin + track.AbsoluteWidth / 2;
        slider.Value = 40;
        slider.Visual.ResumeLayout(recursive: true);

        AssertFill(slider, fillName, expectedPercent: 40, theme);
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void Fill_OfAVerticalSlider_ShouldReachFromTheBottomToTheThumb(string theme, Func<bool, InteractiveGue> createVisual, string fillName)
    {
        Slider slider = CreateSlider(createVisual);
        slider.Orientation = Orientation.Vertical;
        GraphicalUiElement fill = slider.Visual.GetGraphicalUiElementByName(fillName)!;
        GraphicalUiElement thumb = slider.Visual.GetGraphicalUiElementByName("ThumbInstance")!;

        void AssertVerticalFill(float expectedPercent, string label)
        {
            GraphicalUiElement track = slider.Track!;
            fill.AbsoluteHeight.ShouldBe(track.AbsoluteHeight * expectedPercent / 100, 0.01f, label);
            (fill.AbsoluteTop + fill.AbsoluteHeight).ShouldBe(track.AbsoluteTop + track.AbsoluteHeight, 0.01f, label);
            fill.AbsoluteTop.ShouldBe(thumb.AbsoluteTop + thumb.AbsoluteHeight / 2, 0.01f, label);
        }

        foreach (int value in new[] { 30, 100, 0, 20 })
        {
            slider.Value = value;
            AssertVerticalFill(value, $"{theme} {value}");
        }
        slider.Maximum = 50;
        AssertVerticalFill(40, theme + " Maximum");
        slider.Visual.Height = 300;
        AssertVerticalFill(40, theme + " resized");
        slider.Visual.RefreshStyles();
        AssertVerticalFill(40, theme + " after RefreshStyles");
    }

    private static Slider CreateSlider(Func<bool, InteractiveGue> createVisual)
    {
        Slider slider = new(createVisual(false));
        slider.Visual.WidthUnits = DimensionUnitType.Absolute;
        slider.Visual.Width = 220;
        return slider;
    }

    private static void AssertFill(Slider slider, string fillName, float expectedPercent, string label)
    {
        GraphicalUiElement track = slider.Track!;
        GraphicalUiElement thumb = slider.Visual.GetGraphicalUiElementByName("ThumbInstance")!;
        GraphicalUiElement fill = slider.Visual.GetGraphicalUiElementByName(fillName)!;
        float expectedLength = track.AbsoluteWidth * expectedPercent / 100;
        float thumbCenter = thumb.AbsoluteLeft + thumb.AbsoluteWidth / 2;

        track.AbsoluteWidth.ShouldBeGreaterThan(0, label);
        fill.AbsoluteLeft.ShouldBe(track.AbsoluteLeft, 0.01f, label);
        fill.AbsoluteWidth.ShouldBe(expectedLength, 0.01f, label);
        (fill.AbsoluteLeft + fill.AbsoluteWidth).ShouldBe(thumbCenter, 0.01f, label);
    }
}
