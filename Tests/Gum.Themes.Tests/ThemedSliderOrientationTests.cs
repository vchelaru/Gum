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
/// Every code theme lays its Slider out along the Orientation, and changing back leaves the theme as it was. #10024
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

    /// <summary>
    /// A vertical slider is the horizontal one turned a quarter counterclockwise: each part of the track is as far from the
    /// bottom as it was from the left, and as thick. Off by half a pixel at most, where a part is centered on a half pixel.
    /// </summary>
    [Theory]
    [MemberData(nameof(Themes))]
    public void Vertical_TurnsEveryPartOfTheTrack(string theme, Func<InteractiveGue> createVisual)
    {
        Slider horizontal = (Slider)createVisual().FormsControlAsObject!;
        Slider vertical = (Slider)createVisual().FormsControlAsObject!;
        // At 50 the thumb is centered both ways, so placing it raises no event for a fill that follows it.
        foreach (int value in new[] { 50, 0, 30, 100 })
        {
            horizontal.Value = value;
            vertical.Orientation = Orientation.Horizontal;
            vertical.Value = value;

            vertical.Orientation = Orientation.Vertical;

            (vertical.Visual.AbsoluteWidth, vertical.Visual.AbsoluteHeight)
                .ShouldBe((horizontal.Visual.AbsoluteHeight, horizontal.Visual.AbsoluteWidth), theme);
            GraphicalUiElement track = horizontal.Track!;
            GraphicalUiElement turnedTrack = vertical.Track!;
            turnedTrack.Children.Count.ShouldBe(track.Children.Count, theme);
            for (int i = 0; i < track.Children.Count; i++)
            {
                GraphicalUiElement part = (GraphicalUiElement)track.Children[i];
                GraphicalUiElement turned = (GraphicalUiElement)turnedTrack.Children[i];
                string label = $"{theme} {part.Name} at {value}";
                turned.AbsoluteHeight.ShouldBe(part.AbsoluteWidth, 0.01f, label);
                turned.AbsoluteWidth.ShouldBe(part.AbsoluteHeight, 0.01f, label);
                (turnedTrack.AbsoluteTop + turnedTrack.AbsoluteHeight - turned.AbsoluteTop - turned.AbsoluteHeight)
                    .ShouldBe(part.AbsoluteLeft - track.AbsoluteLeft, 0.51f, label);
                (turned.AbsoluteLeft - turnedTrack.AbsoluteLeft).ShouldBe(part.AbsoluteTop - track.AbsoluteTop, 0.51f, label);
            }
        }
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
