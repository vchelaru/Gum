using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Input;
using Shouldly;
using Xunit;
using Keys = Gum.Forms.Input.Keys;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A focused control reads only the devices in KeyboardsForUiControl and GamePadsForUiControl: a device
/// that is installed or connected but not listed does nothing, and listing it brings it back.
/// </summary>
public class UiControlDeviceListsTests : BeginnerDriverTestBase
{
    private Button _first = null!;
    private Button _second = null!;
    private int _firstClicks;
    private double _time;

    private void AddFocusedButtonAndNext()
    {
        StackPanel panel = new StackPanel();
        panel.AddToRoot();
        _first = new Button();
        _second = new Button();
        panel.AddChild(_first);
        panel.AddChild(_second);
        _first.Click += (_, _) => _firstClicks++;
        _first.IsFocused = true;
        Driver.Step();
    }

    private void PressAndRelease(GamePad gamepad, GamepadButton button)
    {
        foreach (bool isDown in new[] { true, false })
        {
            gamepad.SetButtonState(button, isDown);
            gamepad.Activity(++_time);
            Driver.Step();
        }
    }

    [Fact]
    public void OnFocusUpdate_KeyboardNotInKeyboardsForUiControl_EnterDoesNotClick()
    {
        AddFocusedButtonAndNext();
        FormsUtilities.Keyboard.ShouldBeSameAs(Driver.Keyboard);
        FrameworkElement.KeyboardsForUiControl.Clear();

        Driver.PressKey(Keys.Enter);
        _firstClicks.ShouldBe(0);

        FrameworkElement.KeyboardsForUiControl.Add(Driver.Keyboard);
        Driver.PressKey(Keys.Enter);
        _firstClicks.ShouldBe(1);
    }

    [Fact]
    public void HandleKeyboardFocusUpdate_KeyboardNotInKeyboardsForUiControl_TabDoesNotMoveFocus()
    {
        AddFocusedButtonAndNext();
        FrameworkElement.KeyboardsForUiControl.Clear();

        Driver.PressKey(Keys.Tab);
        _first.IsFocused.ShouldBeTrue();
        _second.IsFocused.ShouldBeFalse();

        FrameworkElement.KeyboardsForUiControl.Add(Driver.Keyboard);
        Driver.PressKey(Keys.Tab);
        _first.IsFocused.ShouldBeFalse();
        _second.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void OnFocusUpdate_GamePadNotInGamePadsForUiControl_ADoesNotClickAndDPadDoesNotMove()
    {
        AddFocusedButtonAndNext();
        GamePad gamepad = new GamePad();
        FrameworkElement.GamePadsForUiControl.Add(gamepad);
        Driver.Step();
        FrameworkElement.GamePadsForUiControl.Remove(gamepad);

        PressAndRelease(gamepad, GamepadButton.A);
        PressAndRelease(gamepad, GamepadButton.DPadDown);
        _firstClicks.ShouldBe(0);
        _first.IsFocused.ShouldBeTrue();

        FrameworkElement.GamePadsForUiControl.Add(gamepad);
        PressAndRelease(gamepad, GamepadButton.A);
        _firstClicks.ShouldBe(1);
        PressAndRelease(gamepad, GamepadButton.DPadDown);
        _first.IsFocused.ShouldBeFalse();
        _second.IsFocused.ShouldBeTrue();
    }
}
