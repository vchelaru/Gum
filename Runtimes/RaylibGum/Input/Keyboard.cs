using Gum.Wireframe;
using System.Collections.Generic;
using System.Linq;
using GumKeys = Gum.Forms.Input.Keys;

namespace Gum.Input;

/// <summary>
/// Keyboard implementation for Raylib.
/// </summary>
public class Keyboard : IInputReceiverKeyboard
{
    /// <summary>
    /// Constructs a <see cref="Keyboard"/> for the current (Raylib) platform. Raylib's parameterless
    /// <see cref="Keyboard()"/> ctor needs no game reference. Mirrors the MonoGame platform's
    /// <c>Keyboard.CreateForCurrentPlatform(Game?)</c> and the Sokol platform's
    /// <c>Keyboard.CreateForCurrentPlatform()</c>.
    /// </summary>
    internal static Keyboard CreateForCurrentPlatform() => new Keyboard();

    private readonly KeyRepeatTimer _repeatTimer = new();

    /// <summary>
    /// Delay after the initial key press before repeat typing begins.
    /// </summary>
    public System.TimeSpan RepeatDelay { get; set; } = KeyRepeatTimer.DefaultDelay;

    /// <summary>
    /// Interval between repeated key-typed events while a key is held down, once
    /// <see cref="RepeatDelay"/> has elapsed.
    /// </summary>
    public System.TimeSpan RepeatRate { get; set; } = KeyRepeatTimer.DefaultRate;

    double _lastGameTime;
    double _lastGetStringTypedCall = -999;
    string _lastStringTyped = "";

    #region Key translation tables

    /// <summary>
    /// Maps <see cref="GumKeys"/> (Gum/XNA key space) to <see cref="KeyboardKey"/> (Raylib key space).
    /// Keys present in Gum but not in Raylib (e.g. Attn, Crsel, Exsel, Pa1, OemClear, ChatPad keys,
    /// Kana/Kanji/IME keys, media-launch keys, browser keys, F13-F24, Separator, Help, Sleep, Select,
    /// Print, Execute) are intentionally omitted — queries for those keys return <c>false</c>.
    /// </summary>
    private static readonly Dictionary<GumKeys, KeyboardKey> _gumToRaylib =
        new(GlfwKeyCodes.CreateTable(code => (KeyboardKey)code))
        {
            // raylib's own Android codes, which GLFW does not have.
            { GumKeys.VolumeDown, KeyboardKey.VolumeDown },
            { GumKeys.VolumeUp, KeyboardKey.VolumeUp },
        };

    #endregion

    /// <summary>
    /// The raylib key Gum reads for <paramref name="key"/>, or null when raylib has none. A subclass that
    /// overrides the raylib key queries (for automation and tests) uses it to answer them from Gum keys.
    /// </summary>
    protected static KeyboardKey? ToRaylibKey(GumKeys key) =>
        _gumToRaylib.TryGetValue(key, out KeyboardKey raylibKey) ? raylibKey : null;

    /// <summary>
    /// Returns true if either the left or right shift key is currently pressed down.
    /// </summary>
    public bool IsShiftDown => KeyDown(GumKeys.LeftShift) || KeyDown(GumKeys.RightShift);

    /// <summary>
    /// Returns true if either the left or right control key is currently pressed down.
    /// </summary>
    public bool IsCtrlDown => KeyDown(GumKeys.LeftControl) || KeyDown(GumKeys.RightControl);

    /// <summary>
    /// Returns true if either Command key is held on macOS, where it is reported as a Windows key. Always false
    /// elsewhere, so the Windows key never triggers text shortcuts.
    /// </summary>
    public bool IsCommandDown => System.OperatingSystem.IsMacOS() && (KeyDown(GumKeys.LeftWindows) || KeyDown(GumKeys.RightWindows));

    /// <summary>
    /// Returns true if either the left or right alt key is currently pressed down.
    /// </summary>
    public bool IsAltDown => KeyDown(GumKeys.LeftAlt) || KeyDown(GumKeys.RightAlt);

    /// <inheritdoc/>
    IEnumerable<GumKeys> IInputReceiverKeyboard.KeysTyped =>
        _gumToRaylib.Keys.Where(KeyTyped);

    /// <inheritdoc/>
    public bool KeyDown(GumKeys key)
    {
        if (_gumToRaylib.TryGetValue(key, out KeyboardKey raylibKey))
        {
            return IsKeyDown(raylibKey);
        }
        return false;
    }

    /// <inheritdoc/>
    public bool KeyPushed(GumKeys key)
    {
        if (_gumToRaylib.TryGetValue(key, out KeyboardKey raylibKey))
        {
            return IsKeyPressed(raylibKey);
        }
        return false;
    }

    /// <inheritdoc/>
    public bool KeyReleased(GumKeys key)
    {
        if (_gumToRaylib.TryGetValue(key, out KeyboardKey raylibKey))
        {
            return IsKeyReleased(raylibKey);
        }
        return false;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Returns true on initial press and again at <see cref="RepeatDelay"/>/<see cref="RepeatRate"/>
    /// intervals while the key is held, matching MonoGame's <c>Keyboard.KeyTyped</c>. Raylib's own
    /// OS-driven repeat is ignored here so the timing is the same on every host. <c>KeysTyped</c> is also
    /// derived from this method, so non-character key repeat (e.g. holding Delete in a TextBox) flows
    /// through here. Characters arrive through <see cref="GetStringTyped"/> and repeat as the OS repeats them.
    /// </remarks>
    public bool KeyTyped(GumKeys key)
    {
        if (_gumToRaylib.TryGetValue(key, out KeyboardKey raylibKey))
        {
            return IsKeyPressed(raylibKey) ||
                _repeatTimer.IsRepeatDue(key, _lastGameTime, RepeatDelay, RepeatRate);
        }
        return false;
    }

    /// <summary>
    /// Performs every-frame activity for the keyboard. This is automatically called by Gum.
    /// </summary>
    /// <param name="gameTime">The number of seconds since the start of the game.</param>
    public void Activity(double gameTime)
    {
        _lastGameTime = gameTime;

        // Raylib reports presses and holds, so Gum tracks which keys are held to time their repeat.
        foreach (KeyValuePair<GumKeys, KeyboardKey> pair in _gumToRaylib)
        {
            if (!IsKeyDown(pair.Value))
            {
                _repeatTimer.OnKeyReleased(pair.Key);
            }
            else if (IsKeyPressed(pair.Value))
            {
                _repeatTimer.OnKeyPushed(pair.Key, gameTime);
            }
            else
            {
                // Held without a seen press (held at startup, or the press frame was skipped).
                _repeatTimer.OnKeyHeld(pair.Key, gameTime);
            }
        }
    }

    /// <summary>
    /// Retrieves a string containing all Unicode characters typed by the user since the last call to this method.
    /// </summary>
    /// <remarks>This method collects all characters entered via keyboard input since the previous invocation.
    /// It is typically used within an input processing loop to capture user text input. The returned string may include
    /// any Unicode characters supported by the input system.</remarks>
    /// <returns>A string representing the sequence of characters typed by the user. Returns an empty string if no characters
    /// have been typed.</returns>
    public string GetStringTyped()
    {
        if(_lastGameTime != _lastGetStringTypedCall)
        {
            _lastGetStringTypedCall = _lastGameTime;
            // todo this needs to be fixed: https://github.com/vchelaru/Gum/issues/1958
            _lastStringTyped = "";
            int codepoint = GetCharPressed();

            while (codepoint > 0)
            {
                // Convert the Unicode codepoint to a string
                _lastStringTyped += char.ConvertFromUtf32(codepoint);
                codepoint = GetCharPressed();
            }

            // Raylib's GetCharPressed only emits printable codepoints, so Enter never arrives
            // as a character. MonoGame's Keyboard.GetStringTyped injects '\n' on Enter (see
            // HandleNumPadEnter), and TextBox.HandleCharEntered relies on that for AcceptsReturn
            // / multi-line input. Mirror the behavior here so multi-line TextBoxes work in raylib.
            if (IsKeyPressed(KeyboardKey.Enter) || IsKeyPressedRepeat(KeyboardKey.Enter)
                || IsKeyPressed(KeyboardKey.KpEnter) || IsKeyPressedRepeat(KeyboardKey.KpEnter))
            {
                _lastStringTyped += '\n';
            }
        }


        return _lastStringTyped;
    }

    /// <summary>
    /// Retrieves the next Unicode character code typed by the user since the last call to this method.
    /// </summary>
    /// <remarks>
    /// This method exists for unit testing purposes.
    /// </remarks>
    /// <returns>The unicode character as an int</returns>
    protected virtual int GetCharPressed() => Raylib.GetCharPressed();

    /// <summary>
    /// Returns true if the given Raylib key was pressed this frame (initial press only).
    /// </summary>
    /// <remarks>
    /// This method exists for unit testing purposes.
    /// </remarks>
    protected virtual bool IsKeyPressed(KeyboardKey key) => Raylib.IsKeyPressed(key);

    /// <summary>
    /// Returns true if the given Raylib key fired an OS-driven repeat this frame.
    /// </summary>
    /// <remarks>
    /// This method exists for unit testing purposes.
    /// </remarks>
    protected virtual bool IsKeyPressedRepeat(KeyboardKey key) => Raylib.IsKeyPressedRepeat(key);

    /// <summary>
    /// Returns true if the given Raylib key is currently held down.
    /// </summary>
    /// <remarks>
    /// This method exists for unit testing purposes.
    /// </remarks>
    protected virtual bool IsKeyDown(KeyboardKey key) => Raylib.IsKeyDown(key);

    /// <summary>
    /// Returns true if the given Raylib key was released this frame.
    /// </summary>
    /// <remarks>
    /// This method exists for unit testing purposes.
    /// </remarks>
    protected virtual bool IsKeyReleased(KeyboardKey key) => Raylib.IsKeyReleased(key);
}
