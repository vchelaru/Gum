using Silk.NET.Input;
using System.Collections.Generic;
using GumKeys = Gum.Forms.Input.Keys;

namespace Gum.Input;

/// <summary>
/// Keyboard implementation for Silk.NET.Input. Down-state is polled from an <see cref="IKeyboard"/>;
/// <see cref="TablePolledKeyboard{TDeviceKey}"/> derives push/release edges and key repeat from it (Silk has no
/// "pressed this frame" query). Typed text comes from the <see cref="IKeyboard.KeyChar"/> event.
/// </summary>
public class Keyboard : TablePolledKeyboard<Key>
{
    private readonly IKeyboard? _keyboard;

    /// <summary>
    /// Constructs a keyboard backed by the supplied Silk device (from
    /// <see cref="IInputContext.Keyboards"/>). Subscribes to <see cref="IKeyboard.KeyChar"/> for
    /// typed-text capture.
    /// </summary>
    public Keyboard(IKeyboard keyboard) : base(GumToSilk)
    {
        _keyboard = keyboard;
        _keyboard.KeyChar += HandleKeyChar;
        OnDispose(() => keyboard.KeyChar -= HandleKeyChar);
    }

    private void HandleKeyChar(IKeyboard keyboard, char character) => AppendTypedText(character);

    /// <summary>
    /// Device-less constructor. Used by <c>GumService.CreateKeyboard</c> for the degenerate case
    /// where the input context exposes no keyboard (headless), so the Forms input pump still has a
    /// non-null keyboard to tick (all queries return false / empty text) rather than crashing on a
    /// null. Also used by unit tests to drive the translation table and edge detection through the
    /// <see cref="IsKeyPressed"/> seam without a live Silk device.
    /// </summary>
    protected internal Keyboard() : base(GumToSilk)
    {
    }

    #region Key translation table

    /// <summary>
    /// Maps <see cref="GumKeys"/> (Gum/XNA key space) to <see cref="Key"/> (Silk key space). Keys
    /// present in Gum but not in Silk (media/browser keys, IME keys, Attn/Crsel/Exsel/Pa1,
    /// OemClear, VolumeUp/Down, F13-F24, etc.) are intentionally omitted -- queries for those
    /// return <c>false</c>.
    /// </summary>
    internal static readonly IReadOnlyDictionary<GumKeys, Key> GumToSilk =
        GlfwKeyCodes.CreateTable(code => (Key)code);

    #endregion

    /// <inheritdoc/>
    protected override bool IsDeviceKeyPressed(Key key) => IsKeyPressed(key);

    /// <summary>
    /// Returns whether the given Silk key is currently held down. Virtual so unit tests can drive
    /// the translation table and edge detection without a live Silk device.
    /// </summary>
    protected virtual bool IsKeyPressed(Key key) => _keyboard?.IsKeyPressed(key) == true;
}
