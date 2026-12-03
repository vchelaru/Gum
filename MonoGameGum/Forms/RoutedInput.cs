using Gum.Input;
using Gum.Wireframe;
using System.Collections.Generic;

namespace Gum.Forms;

/// <summary>
/// The arguments of a gamepad button push routed child-first from the focused control up its
/// <see cref="IInputReceiver.ParentInputReceiver"/> chain. Set <see cref="RoutedEventArgs.Handled"/> to
/// keep the push from reaching the parents. The same instance is reused, so do not keep a reference to it.
/// </summary>
internal class GamepadButtonRoutedEventArgs : RoutedEventArgs
{
    /// <summary>The button pushed this frame.</summary>
    public GamepadButton Button { get; internal set; }

    /// <summary>The gamepad the button was pushed on.</summary>
    public IGamePad? GamePad { get; internal set; }
}

/// <summary>
/// Implemented by an input receiver that reacts to gamepad buttons pushed while it or any control inside
/// it has focus. The focused control is asked first, then each parent input receiver in turn, until one
/// sets Handled. A TabControl uses this for its next and previous tab buttons, so a control inside a page
/// that uses the same button implements this interface and handles the push to keep it.
/// </summary>
internal interface IGamepadButtonReceiver
{
    /// <summary>Called once for each button pushed this frame. Set Handled when the push was used.</summary>
    void OnGamepadButtonPushed(GamepadButtonRoutedEventArgs args);
}

/// <summary>
/// Implemented by an input receiver that reacts to keyboard shortcuts while it or any control inside it
/// has focus. It is asked once per frame, the focused control first and then each parent input receiver,
/// until one sets Handled. A TabControl uses this for Ctrl+Tab and Ctrl+Shift+Tab.
/// </summary>
internal interface IKeyboardShortcutReceiver
{
    /// <summary>
    /// Called once per frame. Check the shortcuts this control uses (for example through
    /// <see cref="Controls.FrameworkElement.KeyboardsForUiControl"/>) and set Handled when one was used.
    /// </summary>
    void OnKeyboardShortcut(RoutedEventArgs args);
}

/// <summary>
/// Routes gamepad button pushes and keyboard shortcuts child-first from the focused control up its
/// parent input receivers. Runs once per frame before the focused control gets its own input; a handled
/// push or shortcut keeps the focused control from also acting on this frame's input.
/// </summary>
internal static class RoutedInput
{
    // Listed rather than Enum.GetValues, which allocates and is not AOT-safe.
    static readonly GamepadButton[] AllButtons =
    {
        GamepadButton.DPadUp, GamepadButton.DPadDown, GamepadButton.DPadLeft, GamepadButton.DPadRight,
        GamepadButton.Start, GamepadButton.Back, GamepadButton.LeftStick, GamepadButton.RightStick,
        GamepadButton.LeftShoulder, GamepadButton.RightShoulder, GamepadButton.A, GamepadButton.B,
        GamepadButton.X, GamepadButton.Y, GamepadButton.LeftTrigger, GamepadButton.RightTrigger,
    };

    // One args object per nesting depth, so a handler that routes again gets its own.
    static readonly List<GamepadButtonRoutedEventArgs> _gamepadArgsByDepth = new List<GamepadButtonRoutedEventArgs>();
    static readonly List<RoutedEventArgs> _keyboardArgsByDepth = new List<RoutedEventArgs>();
    static int _depth;

    /// <summary>
    /// Routes every button pushed this frame on the UI gamepads, then the keyboard shortcuts, starting at
    /// the control that has focus. A handler may move focus; later routes start from the new focus.
    /// </summary>
    /// <returns>True when any receiver handled a push or a shortcut.</returns>
    public static bool Route(IList<IGamePad> gamepads)
    {
        bool wasHandled = false;
        for (int g = 0; g < gamepads.Count; g++)
        {
            IGamePad gamepad = gamepads[g];
            for (int b = 0; b < AllButtons.Length; b++)
            {
                GamepadButton button = AllButtons[b];
                IInputReceiver? focused = InteractiveGue.CurrentInputReceiver;
                if (focused != null && gamepad.ButtonPushed(button))
                {
                    wasHandled |= RouteGamepadButton(focused, gamepad, button);
                }
            }
        }

        IInputReceiver? keyboardFocus = InteractiveGue.CurrentInputReceiver;
        if (keyboardFocus != null)
        {
            wasHandled |= RouteKeyboardShortcuts(keyboardFocus);
        }
        return wasHandled;
    }

    /// <summary>Walks from <paramref name="focused"/> up the parent input receivers until one handles the push.</summary>
    public static bool RouteGamepadButton(IInputReceiver focused, IGamePad? gamepad, GamepadButton button)
    {
        while (_gamepadArgsByDepth.Count <= _depth)
        {
            _gamepadArgsByDepth.Add(new GamepadButtonRoutedEventArgs());
        }
        GamepadButtonRoutedEventArgs args = _gamepadArgsByDepth[_depth];
        args.Handled = false;
        args.Button = button;
        args.GamePad = gamepad;
        _depth++;
        try
        {
            for (IInputReceiver? current = focused; current != null; current = current.ParentInputReceiver)
            {
                if (current is IGamepadButtonReceiver receiver)
                {
                    receiver.OnGamepadButtonPushed(args);
                    if (args.Handled)
                    {
                        return true;
                    }
                }
            }
            return false;
        }
        finally
        {
            _depth--;
            // Not kept alive by the pool.
            args.GamePad = null;
        }
    }

    /// <summary>Walks from <paramref name="focused"/> up the parent input receivers until one handles a shortcut.</summary>
    public static bool RouteKeyboardShortcuts(IInputReceiver focused)
    {
        while (_keyboardArgsByDepth.Count <= _depth)
        {
            _keyboardArgsByDepth.Add(new RoutedEventArgs());
        }
        RoutedEventArgs args = _keyboardArgsByDepth[_depth];
        args.Handled = false;
        _depth++;
        try
        {
            for (IInputReceiver? current = focused; current != null; current = current.ParentInputReceiver)
            {
                if (current is IKeyboardShortcutReceiver receiver)
                {
                    receiver.OnKeyboardShortcut(args);
                    if (args.Handled)
                    {
                        return true;
                    }
                }
            }
            return false;
        }
        finally
        {
            _depth--;
        }
    }
}
