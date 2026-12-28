using Gum.Forms.Controls;
using Gum.Wireframe;
using Shouldly;
using Bubblegum = Gum.Themes.Bubblegum;
using DarkPro = Gum.Themes.DarkPro;
using Editor = Gum.Themes.Editor;
using ForestGlade = Gum.Themes.ForestGlade;
using Hazard = Gum.Themes.Hazard;
using Meadow = Gum.Themes.Meadow;
using Neon = Gum.Themes.Neon;
using Retro95 = Gum.Themes.Retro95;
using Template = Gum.Themes.Template;

namespace Gum.Themes.Tests;

/// <summary>
/// The code themes have no vertical layout of their own for a Slider, so only its thumb follows the Orientation, and
/// changing back leaves the theme as it was. #10024
/// </summary>
public class ThemedSliderOrientationTests
{
    public static IEnumerable<object[]> Themes()
    {
        yield return new object[] { "Bubblegum", (Func<InteractiveGue>)(() => new Bubblegum.SliderVisual()) };
        yield return new object[] { "DarkPro", (Func<InteractiveGue>)(() => new DarkPro.SliderVisual()) };
        yield return new object[] { "Editor", (Func<InteractiveGue>)(() => new Editor.SliderVisual()) };
        yield return new object[] { "ForestGlade", (Func<InteractiveGue>)(() => new ForestGlade.SliderVisual()) };
        yield return new object[] { "Hazard", (Func<InteractiveGue>)(() => new Hazard.SliderVisual()) };
        yield return new object[] { "Meadow", (Func<InteractiveGue>)(() => new Meadow.SliderVisual()) };
        yield return new object[] { "Neon", (Func<InteractiveGue>)(() => new Neon.SliderVisual()) };
        yield return new object[] { "Retro95", (Func<InteractiveGue>)(() => new Retro95.SliderVisual()) };
        yield return new object[] { "Template", (Func<InteractiveGue>)(() => new Template.SliderVisual()) };
        yield return new object[] { "Template variant", (Func<InteractiveGue>)(() => new Template.Variants.SliderVisual()) };
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void Vertical_MovesTheThumbUpTheMiddleOfTheTrack(string theme, Func<InteractiveGue> createVisual)
    {
        Slider slider = (Slider)createVisual().FormsControlAsObject!;
        slider.Orientation = Orientation.Vertical;
        GraphicalUiElement track = slider.Track!;
        GraphicalUiElement thumb = slider.Visual.GetGraphicalUiElementByName("ThumbInstance")!;

        foreach (int value in new[] { 0, 75, 100 })
        {
            slider.Value = value;

            float expectedCenter = track.AbsoluteTop + track.AbsoluteHeight * (100 - value) / 100;
            (thumb.AbsoluteTop + thumb.AbsoluteHeight / 2).ShouldBe(expectedCenter, 0.01f, $"{theme} {value}");
            (thumb.AbsoluteLeft + thumb.AbsoluteWidth / 2).ShouldBe(track.AbsoluteLeft + track.AbsoluteWidth / 2, 0.01f, $"{theme} {value}");
        }
        track.AbsoluteHeight.ShouldBeGreaterThan(track.AbsoluteWidth, theme);
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void Orientation_ChangedBackAndForth_RestoresTheTheme(string theme, Func<InteractiveGue> createVisual)
    {
        Slider slider = (Slider)createVisual().FormsControlAsObject!;
        slider.Value = 30;
        // Shows the focus indicator, which is only laid out while visible.
        slider.IsFocused = true;
        List<string> before = DescribeLayout(slider.Visual);

        slider.Orientation = Orientation.Vertical;
        slider.Orientation = Orientation.Horizontal;

        DescribeLayout(slider.Visual).ShouldBe(before, theme);
    }

    private static List<string> DescribeLayout(GraphicalUiElement root)
    {
        List<string> lines = new List<string>
        {
            $"{root.Name} {root.AbsoluteLeft} {root.AbsoluteTop} {root.AbsoluteWidth} {root.AbsoluteHeight}"
        };
        foreach (GraphicalUiElement child in root.Children)
        {
            lines.AddRange(DescribeLayout(child));
        }
        return lines;
    }
}
