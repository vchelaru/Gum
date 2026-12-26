#nullable enable

using Godot;
using System.Collections.Generic;
using System.Text;
using GumKeys = Gum.Forms.Input.Keys;

namespace Gum.Input;

/// <summary>
/// Keyboard for Godot. <c>GumNode</c> passes it every Godot key event: the key updates the held keys, and the
/// event's own character, already resolved for the keyboard layout, dead keys and IME, is the typed text.
/// </summary>
public class Keyboard : EventKeyboard<(Key Key, KeyLocation Location)>
{
    // What each physical key was reported as when pressed, so its release matches even if Num Lock or the
    // keyboard layout changed in between.
    private readonly Dictionary<(Key, KeyLocation), (Key, KeyLocation)> _pressedAs = new();

    // A key pressed and released between two frames still reads as down for one.
    private readonly HashSet<(Key, KeyLocation)> _pressedSincePoll = new();
    private readonly HashSet<(Key, KeyLocation)> _pressedBeforePoll = new();

    /// <summary>Creates a keyboard with no key held.</summary>
    public Keyboard() : base(GumToGodot)
    {
    }

    /// <summary>Applies one key event, given the values of Godot's <see cref="InputEventKey"/>.</summary>
    internal void HandleKey(Key keycode, Key physicalKeycode, KeyLocation location, long unicode, bool isPressed)
    {
        (Key, KeyLocation) physical = (physicalKeycode != Key.None ? physicalKeycode : keycode, location);
        if (isPressed)
        {
            // The layout's key, as Godot's own shortcuts use, so Ctrl+A is the key labeled A.
            (Key, KeyLocation) key = ToTableKey(keycode != Key.None ? keycode : physicalKeycode, location);
            if (_pressedAs.TryAdd(physical, key))
            {
                SetKey(key, true);
                _pressedSincePoll.Add(key);
            }

            if (unicode != 0 && Rune.IsValid((int)unicode))
            {
                AppendTypedText(new Rune((int)unicode).ToString());
            }
        }
        else if (_pressedAs.Remove(physical, out (Key, KeyLocation) pressed))
        {
            SetKey(pressed, false);
        }
    }

    /// <summary>Releases every key, for a window that lost focus.</summary>
    internal void ReleaseAll()
    {
        _pressedAs.Clear();
        _pressedSincePoll.Clear();
        ReleaseKeys();
    }

    /// <inheritdoc/>
    protected override void BeginPoll()
    {
        _pressedBeforePoll.Clear();
        _pressedBeforePoll.UnionWith(_pressedSincePoll);
        _pressedSincePoll.Clear();
    }

    /// <inheritdoc/>
    protected override bool IsDeviceKeyPressed((Key Key, KeyLocation Location) deviceKey) =>
        base.IsDeviceKeyPressed(deviceKey) || _pressedBeforePoll.Contains(deviceKey);

    /// <summary>
    /// Whether a focused Gum control keeps a key from the game. A text box takes everything but the function keys.
    /// Any other control takes only the keys that move focus or use it, so the game's keys still work after a
    /// click on a button.
    /// </summary>
    internal static bool IsTakenByFocusedControl(Key keycode, bool isTextControl) => isTextControl
        ? keycode is < Key.F1 or > Key.F35
        : keycode is Key.Tab or Key.Backtab or Key.Enter or Key.KpEnter or Key.Space
            or Key.Left or Key.Right or Key.Up or Key.Down
            or Key.Home or Key.End or Key.Pageup or Key.Pagedown;

    private static (Key, KeyLocation) ToTableKey(Key key, KeyLocation location) => key switch
    {
        // Godot has one key for the left and right modifiers, told apart by location.
        Key.Shift or Key.Ctrl or Key.Alt or Key.Meta =>
            (key, location == KeyLocation.Right ? KeyLocation.Right : KeyLocation.Left),
        Key.KpEnter => (Key.Enter, KeyLocation.Unspecified),
        Key.Backtab => (Key.Tab, KeyLocation.Unspecified),
        _ => (key, KeyLocation.Unspecified),
    };

    /// <summary>
    /// Maps Gum keys to Godot keys. Keys Godot or Gum do not have in common (media, browser and IME keys and the
    /// legacy OEM keys) are omitted; queries for those return false.
    /// </summary>
    internal static readonly IReadOnlyDictionary<GumKeys, (Key Key, KeyLocation Location)> GumToGodot = new Dictionary<GumKeys, (Key Key, KeyLocation Location)>
    {
        { GumKeys.Back, (Key.Backspace, KeyLocation.Unspecified) },
        { GumKeys.Tab, (Key.Tab, KeyLocation.Unspecified) },
        { GumKeys.Enter, (Key.Enter, KeyLocation.Unspecified) },
        { GumKeys.Pause, (Key.Pause, KeyLocation.Unspecified) },
        { GumKeys.CapsLock, (Key.Capslock, KeyLocation.Unspecified) },
        { GumKeys.Escape, (Key.Escape, KeyLocation.Unspecified) },
        { GumKeys.Space, (Key.Space, KeyLocation.Unspecified) },
        { GumKeys.PageUp, (Key.Pageup, KeyLocation.Unspecified) },
        { GumKeys.PageDown, (Key.Pagedown, KeyLocation.Unspecified) },
        { GumKeys.End, (Key.End, KeyLocation.Unspecified) },
        { GumKeys.Home, (Key.Home, KeyLocation.Unspecified) },
        { GumKeys.Left, (Key.Left, KeyLocation.Unspecified) },
        { GumKeys.Up, (Key.Up, KeyLocation.Unspecified) },
        { GumKeys.Right, (Key.Right, KeyLocation.Unspecified) },
        { GumKeys.Down, (Key.Down, KeyLocation.Unspecified) },
        { GumKeys.PrintScreen, (Key.Print, KeyLocation.Unspecified) },
        { GumKeys.Insert, (Key.Insert, KeyLocation.Unspecified) },
        { GumKeys.Delete, (Key.Delete, KeyLocation.Unspecified) },

        { GumKeys.D0, (Key.Key0, KeyLocation.Unspecified) },
        { GumKeys.D1, (Key.Key1, KeyLocation.Unspecified) },
        { GumKeys.D2, (Key.Key2, KeyLocation.Unspecified) },
        { GumKeys.D3, (Key.Key3, KeyLocation.Unspecified) },
        { GumKeys.D4, (Key.Key4, KeyLocation.Unspecified) },
        { GumKeys.D5, (Key.Key5, KeyLocation.Unspecified) },
        { GumKeys.D6, (Key.Key6, KeyLocation.Unspecified) },
        { GumKeys.D7, (Key.Key7, KeyLocation.Unspecified) },
        { GumKeys.D8, (Key.Key8, KeyLocation.Unspecified) },
        { GumKeys.D9, (Key.Key9, KeyLocation.Unspecified) },

        { GumKeys.A, (Key.A, KeyLocation.Unspecified) },
        { GumKeys.B, (Key.B, KeyLocation.Unspecified) },
        { GumKeys.C, (Key.C, KeyLocation.Unspecified) },
        { GumKeys.D, (Key.D, KeyLocation.Unspecified) },
        { GumKeys.E, (Key.E, KeyLocation.Unspecified) },
        { GumKeys.F, (Key.F, KeyLocation.Unspecified) },
        { GumKeys.G, (Key.G, KeyLocation.Unspecified) },
        { GumKeys.H, (Key.H, KeyLocation.Unspecified) },
        { GumKeys.I, (Key.I, KeyLocation.Unspecified) },
        { GumKeys.J, (Key.J, KeyLocation.Unspecified) },
        { GumKeys.K, (Key.K, KeyLocation.Unspecified) },
        { GumKeys.L, (Key.L, KeyLocation.Unspecified) },
        { GumKeys.M, (Key.M, KeyLocation.Unspecified) },
        { GumKeys.N, (Key.N, KeyLocation.Unspecified) },
        { GumKeys.O, (Key.O, KeyLocation.Unspecified) },
        { GumKeys.P, (Key.P, KeyLocation.Unspecified) },
        { GumKeys.Q, (Key.Q, KeyLocation.Unspecified) },
        { GumKeys.R, (Key.R, KeyLocation.Unspecified) },
        { GumKeys.S, (Key.S, KeyLocation.Unspecified) },
        { GumKeys.T, (Key.T, KeyLocation.Unspecified) },
        { GumKeys.U, (Key.U, KeyLocation.Unspecified) },
        { GumKeys.V, (Key.V, KeyLocation.Unspecified) },
        { GumKeys.W, (Key.W, KeyLocation.Unspecified) },
        { GumKeys.X, (Key.X, KeyLocation.Unspecified) },
        { GumKeys.Y, (Key.Y, KeyLocation.Unspecified) },
        { GumKeys.Z, (Key.Z, KeyLocation.Unspecified) },

        { GumKeys.LeftWindows, (Key.Meta, KeyLocation.Left) },
        { GumKeys.RightWindows, (Key.Meta, KeyLocation.Right) },
        { GumKeys.Apps, (Key.Menu, KeyLocation.Unspecified) },

        { GumKeys.NumPad0, (Key.Kp0, KeyLocation.Unspecified) },
        { GumKeys.NumPad1, (Key.Kp1, KeyLocation.Unspecified) },
        { GumKeys.NumPad2, (Key.Kp2, KeyLocation.Unspecified) },
        { GumKeys.NumPad3, (Key.Kp3, KeyLocation.Unspecified) },
        { GumKeys.NumPad4, (Key.Kp4, KeyLocation.Unspecified) },
        { GumKeys.NumPad5, (Key.Kp5, KeyLocation.Unspecified) },
        { GumKeys.NumPad6, (Key.Kp6, KeyLocation.Unspecified) },
        { GumKeys.NumPad7, (Key.Kp7, KeyLocation.Unspecified) },
        { GumKeys.NumPad8, (Key.Kp8, KeyLocation.Unspecified) },
        { GumKeys.NumPad9, (Key.Kp9, KeyLocation.Unspecified) },
        { GumKeys.Multiply, (Key.KpMultiply, KeyLocation.Unspecified) },
        { GumKeys.Add, (Key.KpAdd, KeyLocation.Unspecified) },
        { GumKeys.Subtract, (Key.KpSubtract, KeyLocation.Unspecified) },
        { GumKeys.Decimal, (Key.KpPeriod, KeyLocation.Unspecified) },
        { GumKeys.Divide, (Key.KpDivide, KeyLocation.Unspecified) },

        { GumKeys.F1, (Key.F1, KeyLocation.Unspecified) },
        { GumKeys.F2, (Key.F2, KeyLocation.Unspecified) },
        { GumKeys.F3, (Key.F3, KeyLocation.Unspecified) },
        { GumKeys.F4, (Key.F4, KeyLocation.Unspecified) },
        { GumKeys.F5, (Key.F5, KeyLocation.Unspecified) },
        { GumKeys.F6, (Key.F6, KeyLocation.Unspecified) },
        { GumKeys.F7, (Key.F7, KeyLocation.Unspecified) },
        { GumKeys.F8, (Key.F8, KeyLocation.Unspecified) },
        { GumKeys.F9, (Key.F9, KeyLocation.Unspecified) },
        { GumKeys.F10, (Key.F10, KeyLocation.Unspecified) },
        { GumKeys.F11, (Key.F11, KeyLocation.Unspecified) },
        { GumKeys.F12, (Key.F12, KeyLocation.Unspecified) },
        { GumKeys.F13, (Key.F13, KeyLocation.Unspecified) },
        { GumKeys.F14, (Key.F14, KeyLocation.Unspecified) },
        { GumKeys.F15, (Key.F15, KeyLocation.Unspecified) },
        { GumKeys.F16, (Key.F16, KeyLocation.Unspecified) },
        { GumKeys.F17, (Key.F17, KeyLocation.Unspecified) },
        { GumKeys.F18, (Key.F18, KeyLocation.Unspecified) },
        { GumKeys.F19, (Key.F19, KeyLocation.Unspecified) },
        { GumKeys.F20, (Key.F20, KeyLocation.Unspecified) },
        { GumKeys.F21, (Key.F21, KeyLocation.Unspecified) },
        { GumKeys.F22, (Key.F22, KeyLocation.Unspecified) },
        { GumKeys.F23, (Key.F23, KeyLocation.Unspecified) },
        { GumKeys.F24, (Key.F24, KeyLocation.Unspecified) },

        { GumKeys.NumLock, (Key.Numlock, KeyLocation.Unspecified) },
        { GumKeys.Scroll, (Key.Scrolllock, KeyLocation.Unspecified) },

        { GumKeys.LeftShift, (Key.Shift, KeyLocation.Left) },
        { GumKeys.RightShift, (Key.Shift, KeyLocation.Right) },
        { GumKeys.LeftControl, (Key.Ctrl, KeyLocation.Left) },
        { GumKeys.RightControl, (Key.Ctrl, KeyLocation.Right) },
        { GumKeys.LeftAlt, (Key.Alt, KeyLocation.Left) },
        { GumKeys.RightAlt, (Key.Alt, KeyLocation.Right) },

        { GumKeys.OemSemicolon, (Key.Semicolon, KeyLocation.Unspecified) },
        { GumKeys.OemPlus, (Key.Equal, KeyLocation.Unspecified) },
        { GumKeys.OemComma, (Key.Comma, KeyLocation.Unspecified) },
        { GumKeys.OemMinus, (Key.Minus, KeyLocation.Unspecified) },
        { GumKeys.OemPeriod, (Key.Period, KeyLocation.Unspecified) },
        { GumKeys.OemQuestion, (Key.Slash, KeyLocation.Unspecified) },
        { GumKeys.OemTilde, (Key.Quoteleft, KeyLocation.Unspecified) },
        { GumKeys.OemOpenBrackets, (Key.Bracketleft, KeyLocation.Unspecified) },
        { GumKeys.OemPipe, (Key.Backslash, KeyLocation.Unspecified) },
        { GumKeys.OemCloseBrackets, (Key.Bracketright, KeyLocation.Unspecified) },
        { GumKeys.OemQuotes, (Key.Apostrophe, KeyLocation.Unspecified) },
        { GumKeys.OemBackslash, (Key.Backslash, KeyLocation.Unspecified) },
    };
}
