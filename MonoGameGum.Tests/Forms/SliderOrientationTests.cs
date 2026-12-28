using Gum.Automation;
using Gum.Converters;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.Input;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using Xunit;
using Keys = Gum.Forms.Input.Keys;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Issue #10024: a Slider follows its Orientation. A vertical one has the Minimum at the bottom and the Maximum at
/// the top, and Up and Down change its Value.
/// </summary>
public class SliderOrientationTests : BeginnerDriverTestBase
{
    private readonly GamePad _gamepad = new GamePad();
    private double _time;

    public SliderOrientationTests()
    {
        FrameworkElement.KeyboardsForUiControl.Add(Driver.Keyboard);
    }

    public override void Dispose()
    {
        FrameworkElement.KeyboardsForUiControl.Remove(Driver.Keyboard);
        FrameworkElement.GamePadsForUiControl.Remove(_gamepad);
        base.Dispose();
    }

    private static InteractiveGue Box(string name, float width, float height) =>
        new InteractiveGue(new InvisibleRenderable()) { Name = name, Width = width, Height = height, HasEvents = true };

    // The visual from the issue: no states at all, a tall track and a thumb as wide as the track.
    private static InteractiveGue CreateVisualWithoutStates()
    {
        InteractiveGue root = Box("Root", 20, 200);
        InteractiveGue track = Box("TrackInstance", 20, 200);
        InteractiveGue thumb = Box("ThumbInstance", 20, 10);
        root.Children.Add(track);
        track.Children.Add(thumb);
        return root;
    }

    private static GraphicalUiElement Thumb(Slider slider) =>
        slider.Visual.GetGraphicalUiElementByName("ThumbInstance")!;

    private static float CenterX(GraphicalUiElement element) => element.AbsoluteLeft + element.AbsoluteWidth / 2;

    private static float CenterY(GraphicalUiElement element) => element.AbsoluteTop + element.AbsoluteHeight / 2;

    private Slider AddVerticalSlider(double value)
    {
        Slider slider = new Slider { Orientation = Orientation.Vertical };
        slider.X = 40;
        slider.Y = 40;
        slider.Height = 232;
        slider.Value = value;
        return AddToRoot(slider, "Slider");
    }

    private static int YAt(Slider slider, float ratioFromTop) =>
        (int)MathF.Round(slider.Track!.AbsoluteTop + slider.Track.AbsoluteHeight * ratioFromTop);

    private void Drag(Slider slider, float toX, float toY)
    {
        GraphicalUiElement thumb = Thumb(slider);
        int fromX = (int)CenterX(thumb);
        int fromY = (int)CenterY(thumb);
        Driver.MoveTo(fromX, fromY);
        Driver.SetButton(MouseButton.Primary, held: true);
        for (int i = 1; i <= 4; i++)
        {
            Driver.MoveTo((int)(fromX + (toX - fromX) * i / 4), (int)(fromY + (toY - fromY) * i / 4));
        }
        Driver.SetButton(MouseButton.Primary, held: false);
    }

    #region Thumb position

    [Fact]
    public void Value_VerticalWithoutStates_MovesTheThumbUpAndKeepsItsLeft()
    {
        Slider slider = new Slider(CreateVisualWithoutStates()) { Minimum = 0, Maximum = 100, Orientation = Orientation.Vertical };
        List<(float Left, float Top)> positions = new List<(float Left, float Top)>();

        foreach (double value in new double[] { 0, 50, 100 })
        {
            slider.Value = value;
            positions.Add((Thumb(slider).AbsoluteLeft, Thumb(slider).AbsoluteTop));
        }

        positions.ShouldBe(new (float Left, float Top)[] { (0, 200), (0, 100), (0, 0) });
    }

    [Fact]
    public void Value_HorizontalWithoutStates_MovesTheThumbRightAndKeepsItsTop()
    {
        Slider slider = new Slider(CreateVisualWithoutStates()) { Minimum = 0, Maximum = 100 };
        List<(float Left, float Top)> positions = new List<(float Left, float Top)>();

        foreach (double value in new double[] { 0, 50, 100 })
        {
            slider.Value = value;
            positions.Add((Thumb(slider).AbsoluteLeft, Thumb(slider).AbsoluteTop));
        }

        slider.Orientation.ShouldBe(Orientation.Horizontal);
        positions.ShouldBe(new (float Left, float Top)[] { (0, 0), (10, 0), (20, 0) });
    }

    [Theory]
    [InlineData(0, 1f)]
    [InlineData(25, 0.75f)]
    [InlineData(100, 0f)]
    public void Value_VerticalDefaultVisual_CentersTheThumbOnTheTrackAtTheValue(double value, float ratioFromTop)
    {
        Slider slider = AddVerticalSlider(value);
        GraphicalUiElement track = slider.Track!;

        track.AbsoluteHeight.ShouldBe(200);
        CenterY(Thumb(slider)).ShouldBe(track.AbsoluteTop + track.AbsoluteHeight * ratioFromTop, 0.01f);
        CenterX(Thumb(slider)).ShouldBe(CenterX(track), 0.01f);
    }

    [Fact]
    public void Value_VerticalAndMaximumEqualsMinimum_PutsTheThumbAtTheBottom()
    {
        Slider slider = new Slider(CreateVisualWithoutStates()) { Orientation = Orientation.Vertical, Value = 50 };

        slider.Maximum = 0;

        Thumb(slider).AbsoluteTop.ShouldBe(200);
    }

    // The packaged themes lay the thumb out in percent across the axis a horizontal slider moves along.
    [Fact]
    public void Orientation_VerticalWithoutStates_CentersAThumbAuthoredForHorizontalMovement()
    {
        InteractiveGue visual = CreateVisualWithoutStates();
        GraphicalUiElement thumb = visual.GetGraphicalUiElementByName("ThumbInstance")!;
        thumb.Width = 10;
        thumb.XUnits = GeneralUnitType.Percentage;
        thumb.XOrigin = HorizontalAlignment.Center;
        Slider slider = new Slider(visual);

        slider.Orientation = Orientation.Vertical;

        CenterX(Thumb(slider)).ShouldBe(CenterX(slider.Track!));
    }

    #endregion

    #region Changing the orientation

    [Fact]
    public void Orientation_ChangedBackAndForthWithoutStates_LeavesNothingOnTheOtherAxis()
    {
        InteractiveGue visual = CreateVisualWithoutStates();
        GraphicalUiElement thumb = visual.GetGraphicalUiElementByName("ThumbInstance")!;
        thumb.X = 3;
        thumb.Y = 4;
        Slider slider = new Slider(visual) { Value = 50 };

        slider.Orientation = Orientation.Vertical;
        (thumb.AbsoluteLeft, thumb.AbsoluteTop).ShouldBe((3f, 100f));

        slider.Orientation = Orientation.Horizontal;
        (thumb.AbsoluteLeft, thumb.AbsoluteTop).ShouldBe((10f, 4f));

        slider.Orientation = Orientation.Vertical;
        (thumb.AbsoluteLeft, thumb.AbsoluteTop).ShouldBe((3f, 100f));
    }

    [Fact]
    public void Orientation_ChangedBackAndForth_RestoresTheDefaultVisual()
    {
        Slider slider = AddToRoot(new Slider { Value = 30 }, "Slider");
        List<string> before = DescribeLayout(slider.Visual);

        slider.Orientation = Orientation.Vertical;
        DescribeLayout(slider.Visual).ShouldNotBe(before);
        slider.Orientation = Orientation.Horizontal;

        DescribeLayout(slider.Visual).ShouldBe(before);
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

    [Fact]
    public void Orientation_WithNoVisual_IsAppliedWhenAVisualIsAssigned()
    {
        Slider slider = new Slider();
        slider.Visual = null;

        slider.Orientation = Orientation.Vertical;
        slider.Visual = new SliderVisual(tryCreateFormsObject: false);

        slider.Visual.AbsoluteHeight.ShouldBeGreaterThan(slider.Visual.AbsoluteWidth);
    }

    [Fact]
    public void Visual_ReplacedWhileVertical_StaysVertical()
    {
        Slider slider = AddVerticalSlider(50);

        slider.Visual = new SliderVisual(tryCreateFormsObject: false);
        slider.Value = 100;

        slider.Orientation.ShouldBe(Orientation.Vertical);
        slider.Visual.AbsoluteHeight.ShouldBeGreaterThan(slider.Visual.AbsoluteWidth);
        CenterY(Thumb(slider)).ShouldBe(slider.Track!.AbsoluteTop, 0.01f);
        CenterX(Thumb(slider)).ShouldBe(CenterX(slider.Track), 0.01f);
    }

    [Fact]
    public void RefreshStyles_WhileVertical_KeepsTheLayout()
    {
        Slider slider = AddVerticalSlider(30);
        List<string> before = DescribeLayout(slider.Visual);

        slider.Visual.RefreshStyles();

        DescribeLayout(slider.Visual).ShouldBe(before);
    }

    #endregion

    #region Cursor

    [Fact]
    public void DragThumb_Vertical_FollowsTheCursorAndStopsAtBothEnds()
    {
        Slider slider = AddVerticalSlider(50);

        Drag(slider, CenterX(Thumb(slider)), YAt(slider, 0.25f));
        slider.Value.ShouldBe(75, 0.6);
        CenterY(Thumb(slider)).ShouldBe(YAt(slider, 0.25f), 1.1f);

        Drag(slider, CenterX(Thumb(slider)), YAt(slider, 0f) - 30);
        slider.Value.ShouldBe(100);
        CenterY(Thumb(slider)).ShouldBe(slider.Track!.AbsoluteTop, 0.01f);

        Drag(slider, CenterX(Thumb(slider)), YAt(slider, 1f) + 60);
        slider.Value.ShouldBe(0);
        CenterY(Thumb(slider)).ShouldBe(slider.Track.AbsoluteTop + slider.Track.AbsoluteHeight, 0.01f);
    }

    [Fact]
    public void PushThumb_VerticalAwayFromItsCenter_DoesNotMoveIt()
    {
        Slider slider = AddVerticalSlider(50);

        Driver.MoveTo((int)CenterX(Thumb(slider)), (int)Thumb(slider).AbsoluteTop + 3);
        Driver.SetButton(MouseButton.Primary, held: true);
        Driver.Step(2);
        Driver.SetButton(MouseButton.Primary, held: false);

        slider.Value.ShouldBe(50);
    }

    [Fact]
    public void DragThumb_VerticalSnappingToTicks_LandsOnATick()
    {
        Slider slider = AddVerticalSlider(50);
        slider.TicksFrequency = 10;
        slider.IsSnapToTickEnabled = true;

        Drag(slider, CenterX(Thumb(slider)), YAt(slider, 0.28f));

        slider.Value.ShouldBe(70);
        CenterY(Thumb(slider)).ShouldBe(slider.Track!.AbsoluteTop + slider.Track.AbsoluteHeight * 0.3f, 0.01f);
    }

    [Theory]
    [InlineData(0.05f, 60)]
    [InlineData(0.95f, 40)]
    public void ClickTrack_Vertical_StepsTowardTheCursorByLargeChange(float ratioFromTop, double expected)
    {
        Slider slider = AddVerticalSlider(50);
        slider.LargeChange = 10;

        Driver.Click((int)CenterX(slider.Track!), YAt(slider, ratioFromTop));

        slider.Value.ShouldBe(expected);
    }

    [Fact]
    public void HoldTrack_Vertical_RepeatsUntilTheThumbReachesTheCursor()
    {
        Slider slider = AddVerticalSlider(0);
        slider.LargeChange = 10;

        Driver.MoveTo((int)CenterX(slider.Track!), YAt(slider, 0.35f));
        Driver.SetButton(MouseButton.Primary, held: true);
        Driver.Step(240);
        Driver.SetButton(MouseButton.Primary, held: false);

        // The cursor is at 65, which the thumb covers from 60 on.
        slider.Value.ShouldBe(60);
    }

    [Theory]
    [InlineData(0.2f, 80)]
    [InlineData(0.9f, 10)]
    public void ClickTrack_VerticalMoveToPoint_SetsTheValueUnderTheCursor(float ratioFromTop, double expected)
    {
        Slider slider = AddVerticalSlider(50);
        slider.IsMoveToPointEnabled = true;

        Driver.Click((int)CenterX(slider.Track!), YAt(slider, ratioFromTop));

        slider.Value.ShouldBe(expected, 0.6);
    }

    [Fact]
    public void DragAlongTrack_VerticalMoveToPoint_FollowsTheCursor()
    {
        Slider slider = AddVerticalSlider(50);
        slider.IsMoveToPointEnabled = true;

        int x = (int)CenterX(slider.Track!);
        Driver.MoveTo(x, YAt(slider, 0.9f));
        Driver.SetButton(MouseButton.Primary, held: true);
        Driver.MoveTo(x, YAt(slider, 0.4f));
        Driver.MoveTo(x, YAt(slider, 0.1f));
        Driver.SetButton(MouseButton.Primary, held: false);

        slider.Value.ShouldBe(90, 0.6);
    }

    #endregion

    #region Keyboard and gamepad

    private (Slider Slider, Button Before, Button After) AddBetweenButtons(Orientation orientation, GamepadNavigationMode mode)
    {
        Panel panel = new Panel();
        panel.AddToRoot();
        panel.GamepadNavigationMode = mode;
        Button before = new Button();
        Slider slider = new Slider { Orientation = orientation, SmallChange = 5, Value = 50 };
        Button after = new Button();
        // One neighbor on each axis side: Before is up and left, After is down and right.
        panel.AddChild(before);
        panel.AddChild(slider);
        panel.AddChild(after);
        slider.X = 300;
        slider.Y = 300;
        if (orientation == Orientation.Vertical)
        {
            before.Y = after.Y = 340;
            after.X = 600;
        }
        else
        {
            before.X = after.X = 300;
            after.Y = 500;
        }
        FrameworkElement.GamePadsForUiControl.Add(_gamepad);
        slider.IsFocused = true;
        return (slider, before, after);
    }

    private void GamepadFrame(params FrameworkElement[] controls)
    {
        _time += 1.0 / 60.0;
        _gamepad.Activity(_time);
        foreach (FrameworkElement control in controls)
        {
            if (control.IsFocused)
            {
                ((IInputReceiver)control).OnFocusUpdate();
                break;
            }
        }
    }

    private void Tap(GamepadButton button, params FrameworkElement[] controls)
    {
        _gamepad.SetButtonState(button, true);
        GamepadFrame(controls);
        _gamepad.SetButtonState(button, false);
        GamepadFrame(controls);
    }

    [Theory]
    [InlineData(Orientation.Vertical, Keys.Up, 55)]
    [InlineData(Orientation.Vertical, Keys.Down, 45)]
    [InlineData(Orientation.Vertical, Keys.Left, 50)]
    [InlineData(Orientation.Vertical, Keys.Right, 50)]
    [InlineData(Orientation.Horizontal, Keys.Right, 55)]
    [InlineData(Orientation.Horizontal, Keys.Left, 45)]
    [InlineData(Orientation.Horizontal, Keys.Up, 50)]
    [InlineData(Orientation.Horizontal, Keys.Down, 50)]
    public void ArrowKey_ChangesTheValueAlongTheOrientation(Orientation orientation, Keys key, double expected)
    {
        Slider slider = AddToRoot(new Slider { Orientation = orientation, SmallChange = 5, Value = 50 }, "Slider");
        slider.IsFocused = true;
        Driver.Step();

        Driver.PressKey(key);

        slider.Value.ShouldBe(expected);
    }

    [Theory]
    [InlineData(GamepadNavigationMode.TabOrder)]
    [InlineData(GamepadNavigationMode.Spatial)]
    public void DPad_Vertical_UpAndDownChangeTheValueAndKeepFocus(GamepadNavigationMode mode)
    {
        (Slider slider, Button before, Button after) = AddBetweenButtons(Orientation.Vertical, mode);

        Tap(GamepadButton.DPadUp, before, slider, after);
        slider.Value.ShouldBe(55);
        Tap(GamepadButton.DPadDown, before, slider, after);
        Tap(GamepadButton.DPadDown, before, slider, after);

        slider.Value.ShouldBe(45);
        slider.IsFocused.ShouldBeTrue();
    }

    [Theory]
    [InlineData(GamepadNavigationMode.TabOrder, 1f, 55)]
    [InlineData(GamepadNavigationMode.TabOrder, -1f, 45)]
    [InlineData(GamepadNavigationMode.Spatial, 1f, 55)]
    [InlineData(GamepadNavigationMode.Spatial, -1f, 45)]
    public void LeftStick_Vertical_UpAndDownChangeTheValueAndKeepFocus(GamepadNavigationMode mode, float y, double expected)
    {
        (Slider slider, Button before, Button after) = AddBetweenButtons(Orientation.Vertical, mode);

        _gamepad.SetLeftStickPosition(0f, y);
        GamepadFrame(before, slider, after);

        slider.Value.ShouldBe(expected);
        slider.IsFocused.ShouldBeTrue();
    }

    [Theory]
    [InlineData(GamepadNavigationMode.TabOrder, GamepadButton.DPadLeft, true)]
    [InlineData(GamepadNavigationMode.TabOrder, GamepadButton.DPadRight, false)]
    [InlineData(GamepadNavigationMode.Spatial, GamepadButton.DPadLeft, true)]
    [InlineData(GamepadNavigationMode.Spatial, GamepadButton.DPadRight, false)]
    public void DPad_Vertical_LeftAndRightLeaveTheSlider(GamepadNavigationMode mode, GamepadButton button, bool isBefore)
    {
        (Slider slider, Button before, Button after) = AddBetweenButtons(Orientation.Vertical, mode);

        Tap(button, before, slider, after);

        (isBefore ? before : after).IsFocused.ShouldBeTrue();
        slider.Value.ShouldBe(50);
    }

    [Theory]
    [InlineData(GamepadNavigationMode.TabOrder)]
    [InlineData(GamepadNavigationMode.Spatial)]
    public void DPad_ChangedBackToHorizontal_LeftChangesTheValueAndUpLeaves(GamepadNavigationMode mode)
    {
        (Slider slider, Button before, Button after) = AddBetweenButtons(Orientation.Horizontal, mode);
        slider.Orientation = Orientation.Vertical;
        slider.Orientation = Orientation.Horizontal;

        Tap(GamepadButton.DPadLeft, before, slider, after);
        slider.Value.ShouldBe(45);
        slider.IsFocused.ShouldBeTrue();

        Tap(GamepadButton.DPadUp, before, slider, after);
        before.IsFocused.ShouldBeTrue();
        slider.Value.ShouldBe(45);
    }

    [Fact]
    public void DPad_VerticalWithUpOverride_MovesFocusAndLeavesTheValue()
    {
        (Slider slider, Button before, Button after) = AddBetweenButtons(Orientation.Vertical, GamepadNavigationMode.Spatial);
        slider.SpatialNavigationUp = after;

        Tap(GamepadButton.DPadUp, before, slider, after);

        after.IsFocused.ShouldBeTrue();
        slider.Value.ShouldBe(50);
    }

    [Fact]
    public void LeftStick_VerticalWithDownOverride_MovesFocusAndLeavesTheValue()
    {
        (Slider slider, Button before, Button after) = AddBetweenButtons(Orientation.Vertical, GamepadNavigationMode.Spatial);
        slider.SpatialNavigationDown = after;

        _gamepad.SetLeftStickPosition(0f, -1f);
        GamepadFrame(before, slider, after);

        after.IsFocused.ShouldBeTrue();
        slider.Value.ShouldBe(50);
    }

    // The arrow keys only navigate in a game that puts them in the key combos.
    [Theory]
    [InlineData(GamepadNavigationMode.TabOrder)]
    [InlineData(GamepadNavigationMode.Spatial)]
    public void ArrowKeyCombos_Vertical_UpChangesTheValueAndRightLeaves(GamepadNavigationMode mode)
    {
        (Slider slider, Button _, Button after) = AddBetweenButtons(Orientation.Vertical, mode);
        FrameworkElement.UpKeyCombos.Add(new KeyCombo { PushedKey = Keys.Up });
        FrameworkElement.RightKeyCombos.Add(new KeyCombo { PushedKey = Keys.Right });
        try
        {
            Driver.Step();
            Driver.PressKey(Keys.Up);
            slider.Value.ShouldBe(55);
            slider.IsFocused.ShouldBeTrue();

            Driver.PressKey(Keys.Right);
            after.IsFocused.ShouldBeTrue();
            slider.Value.ShouldBe(55);
        }
        finally
        {
            FrameworkElement.UpKeyCombos.Clear();
            FrameworkElement.RightKeyCombos.Clear();
        }
    }

    #endregion
}
