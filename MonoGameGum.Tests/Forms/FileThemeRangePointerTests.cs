using Gum.Automation;
using Gum.Forms.Controls;
using Gum.Forms.Controls.Primitives;
using Gum.Wireframe;
using Shouldly;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Pointer behavior of Slider and ScrollBar parts (thumb drag across the range, track click) built
/// from each packaged theme's files.
/// </summary>
public class FileThemeRangePointerTests : FileThemeInputTestBase
{
    private void DragThumb(ThumbRangeBase range, int fromOffset, int toX, int toY)
    {
        toX = System.Math.Clamp(toX, 1, (int)GraphicalUiElement.CanvasWidth - 1);
        toY = System.Math.Clamp(toY, 1, (int)GraphicalUiElement.CanvasHeight - 1);
        GraphicalUiElement thumb = range.Visual.GetGraphicalUiElementByName("ThumbInstance")!;
        int x = CenterX(thumb);
        int y = CenterY(thumb);
        Driver.MoveTo(x, y);
        Driver.SetButton(MouseButton.Primary, held: true);
        for (int i = 1; i <= 6; i++)
        {
            Driver.MoveTo(x + (toX - x) * i / 6, y + (toY - y) * i / 6);
        }
        Driver.SetButton(MouseButton.Primary, held: false);
    }

    [Theory]
    [MemberData(nameof(AllThemes))]
    public void DragThumb_HorizontalSlider_ReachesMaximumAndMinimum(string theme)
    {
        Slider slider = Place<Slider>(LoadTheme(theme), "Slider");
        slider.Minimum = 0;
        slider.Maximum = 100;
        slider.Value = 50;
        Driver.Step(2);
        GraphicalUiElement track = slider.Visual.GetGraphicalUiElementByName("TrackInstance")!;

        DragThumb(slider, 0, (int)(track.AbsoluteLeft + track.AbsoluteWidth + 200), CenterY(track));
        slider.Value.ShouldBe(100, 1.0, theme + " drag far right");

        DragThumb(slider, 0, (int)(track.AbsoluteLeft - 200), CenterY(track));
        slider.Value.ShouldBe(0, 1.0, theme + " drag far left");
    }

    [Theory]
    [MemberData(nameof(RepresentativeThemes))]
    public void DragThumb_Slider_FollowsCursorToTheMidpoint(string theme)
    {
        Slider slider = Place<Slider>(LoadTheme(theme), "Slider");
        slider.Minimum = 0;
        slider.Maximum = 100;
        slider.Value = 0;
        Driver.Step(2);
        GraphicalUiElement track = slider.Visual.GetGraphicalUiElementByName("TrackInstance")!;

        DragThumb(slider, 0, CenterX(track), CenterY(track));

        slider.Value.ShouldBe(50, 12.0, theme);
    }

    [Theory]
    [MemberData(nameof(AllThemes))]
    public void ClickTrack_Slider_MovesTowardTheClick(string theme)
    {
        Slider slider = Place<Slider>(LoadTheme(theme), "Slider");
        slider.Minimum = 0;
        slider.Maximum = 100;
        slider.Value = 0;
        Driver.Step(2);
        GraphicalUiElement track = slider.Visual.GetGraphicalUiElementByName("TrackInstance")!;

        Driver.Click((int)(track.AbsoluteLeft + track.AbsoluteWidth * 0.9f), CenterY(track));

        slider.Value.ShouldBeGreaterThan(0, theme + " track click did not move the value");
    }

    [Theory]
    [MemberData(nameof(RepresentativeThemes))]
    public void DragThumb_Slider_RaisesValueChangeCompletedOnlyOnRelease(string theme)
    {
        Slider slider = Place<Slider>(LoadTheme(theme), "Slider");
        slider.Minimum = 0;
        slider.Maximum = 100;
        slider.Value = 0;
        Driver.Step(2);
        GraphicalUiElement track = slider.Visual.GetGraphicalUiElementByName("TrackInstance")!;
        int changedCount = 0;
        int completedCount = 0;
        slider.ValueChanged += (_, _) => changedCount++;
        slider.ValueChangeCompleted += (_, _) => completedCount++;

        DragThumb(slider, 0, CenterX(track), CenterY(track));

        changedCount.ShouldBeGreaterThan(1, theme);
        completedCount.ShouldBe(1, theme);
    }

    [Theory]
    [MemberData(nameof(RepresentativeThemes))]
    public void Disabled_Slider_IgnoresThumbDrag(string theme)
    {
        Slider slider = Place<Slider>(LoadTheme(theme), "Slider");
        slider.Value = 0;
        slider.IsEnabled = false;
        Driver.Step(2);
        GraphicalUiElement track = slider.Visual.GetGraphicalUiElementByName("TrackInstance")!;

        DragThumb(slider, 0, CenterX(track), CenterY(track));

        slider.Value.ShouldBe(0, theme);
    }

    private ScrollBar PlaceVerticalScrollBar(string theme)
    {
        ScrollBar bar = Place<ScrollBar>(LoadTheme(theme), "ScrollBar");
        bar.Orientation = Orientation.Horizontal;
        bar.Orientation = Orientation.Vertical;
        bar.Height = 200;
        bar.Minimum = 0;
        bar.Maximum = 100;
        bar.ViewportSize = 20;
        bar.LargeChange = 20;
        bar.Value = 0;
        Driver.Step(3);
        return bar;
    }

    [Theory]
    [MemberData(nameof(RepresentativeThemes))]
    public void ClickTrackBelowThumb_VerticalScrollBar_PagesByLargeChange(string theme)
    {
        ScrollBar bar = PlaceVerticalScrollBar(theme);
        GraphicalUiElement track = bar.Visual.GetGraphicalUiElementByName("TrackInstance")!;
        GraphicalUiElement thumb = bar.Visual.GetGraphicalUiElementByName("ThumbInstance")!;

        Driver.Click(CenterX(track), (int)(thumb.AbsoluteTop + thumb.AbsoluteHeight + 20));

        bar.Value.ShouldBeGreaterThan(0, $"{theme} page click did not scroll; hit {Describe(Driver.Cursor.VisualOver)}");
    }

    private Slider PlaceMoveToPointSlider(string theme, out GraphicalUiElement track)
    {
        Slider slider = Place<Slider>(LoadTheme(theme), "Slider");
        slider.Minimum = 0;
        slider.Maximum = 20;
        slider.Value = 0;
        slider.IsMoveToPointEnabled = true;
        Driver.Step(2);
        track = slider.Visual.GetGraphicalUiElementByName("TrackInstance")!;
        return slider;
    }

    private static int XAt(GraphicalUiElement track, float ratio) =>
        (int)System.MathF.Round(track.AbsoluteLeft + track.AbsoluteWidth * ratio);

    [Theory]
    [MemberData(nameof(RepresentativeThemes))]
    public void ClickTrackMiddle_MoveToPointSlider_SetsThePointedValueAndRaisesValueChangedByUiOnce(string theme)
    {
        Slider slider = PlaceMoveToPointSlider(theme, out GraphicalUiElement track);
        int byUiCount = 0;
        slider.ValueChangedByUi += (_, _) => byUiCount++;

        Driver.Click(XAt(track, 0.3f), CenterY(track));

        double valuePerPixel = 20 / track.AbsoluteWidth;
        slider.Value.ShouldBe(6, valuePerPixel, theme);
        byUiCount.ShouldBe(1, theme);

        Driver.Click(XAt(track, 0.3f), CenterY(track));

        byUiCount.ShouldBe(1, theme + " clicking the value it already has");
    }

    [Theory]
    [MemberData(nameof(RepresentativeThemes))]
    public void ClickTrack_MoveToPointSliderSnappingToTicks_LandsOnATick(string theme)
    {
        Slider slider = PlaceMoveToPointSlider(theme, out GraphicalUiElement track);
        slider.IsSnapToTickEnabled = true;
        // Every reported value, because the frame after the push snaps the value again.
        List<double> seen = new List<double>();
        slider.ValueChangedByUi += (_, _) => seen.Add(slider.Value);

        foreach ((float ratio, double expected) in new[] { (0.33f, 7.0), (0.5f, 10.0), (0.71f, 14.0) })
        {
            // Back to the start, so the thumb does not cover the clicked point.
            slider.Value = 0;
            Driver.Step();
            seen.Clear();

            Driver.Click(XAt(track, ratio), CenterY(track));

            seen.ShouldBe(new[] { expected });
        }
    }

    [Theory]
    [MemberData(nameof(RepresentativeThemes))]
    public void DragAlongTrack_MoveToPointSlider_FollowsTheCursorAndRaisesValueChangedByUi(string theme)
    {
        Slider slider = PlaceMoveToPointSlider(theme, out GraphicalUiElement track);
        int byUiCount = 0;
        slider.ValueChangedByUi += (_, _) => byUiCount++;

        DragFrom(XAt(track, 0.2f), CenterY(track), XAt(track, 0.8f), CenterY(track));

        slider.Value.ShouldBe(16, 1.0, theme);
        byUiCount.ShouldBeGreaterThanOrEqualTo(2, theme);
    }
}
