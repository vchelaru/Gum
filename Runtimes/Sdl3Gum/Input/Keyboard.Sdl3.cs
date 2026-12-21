#if SDL3
#nullable enable

using SDL3;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using GumKeys = Gum.Forms.Input.Keys;

namespace Gum.Input;

/// <summary>
/// Keyboard for SDL3. The app owns SDL's event loop and forwards events through <c>GumService.HandleEvent</c>;
/// key events update the held-key set this keyboard is polled from, and <c>SDL_EVENT_TEXT_INPUT</c> supplies typed text.
/// <see cref="TablePolledKeyboard{TDeviceKey}"/> derives push/release edges and key repeat from the held set.
/// Not tied to SDL_Renderer: any SDL3 host can feed it.
/// </summary>
public class Keyboard : TablePolledKeyboard<SDL.Scancode>
{
    private readonly HashSet<SDL.Scancode> _held = new HashSet<SDL.Scancode>();

    /// <summary>Creates a keyboard with no key held. Feed it SDL events with <see cref="HandleSdlEvent"/>.</summary>
    public Keyboard() : base(GumToSdl)
    {
    }

    /// <summary>Applies an SDL key, text-input or focus-lost event. Other events are ignored.</summary>
    internal void HandleSdlEvent(in SDL.Event sdlEvent)
    {
        switch ((SDL.EventType)sdlEvent.Type)
        {
            case SDL.EventType.KeyDown:
                _held.Add(sdlEvent.Key.Scancode);
                break;
            case SDL.EventType.KeyUp:
                _held.Remove(sdlEvent.Key.Scancode);
                break;
            case SDL.EventType.TextInput:
                string? text = Marshal.PtrToStringUTF8(sdlEvent.Text.Text);
                if (!string.IsNullOrEmpty(text))
                {
                    AppendTypedText(text);
                }
                break;
            case SDL.EventType.WindowFocusLost:
                // SDL sends no key-up for keys still held when the window loses focus.
                _held.Clear();
                break;
        }
    }

    /// <inheritdoc/>
    protected override bool IsDeviceKeyPressed(SDL.Scancode key) => IsKeyPressed(key);

    /// <summary>Whether the scancode is held. Virtual so a scripted keyboard can answer the poll.</summary>
    protected virtual bool IsKeyPressed(SDL.Scancode key) => _held.Contains(key);

    /// <summary>
    /// Maps Gum keys to SDL scancodes (physical key positions, like XNA's Keys). Keys SDL or Gum do not have in common
    /// (media, browser and IME keys, F13-F24 and the legacy OEM keys) are omitted; queries for those return false.
    /// </summary>
    internal static readonly IReadOnlyDictionary<GumKeys, SDL.Scancode> GumToSdl = new Dictionary<GumKeys, SDL.Scancode>
    {
        { GumKeys.Back, SDL.Scancode.Backspace },
        { GumKeys.Tab, SDL.Scancode.Tab },
        { GumKeys.Enter, SDL.Scancode.Return },
        { GumKeys.Pause, SDL.Scancode.Pause },
        { GumKeys.CapsLock, SDL.Scancode.Capslock },
        { GumKeys.Escape, SDL.Scancode.Escape },
        { GumKeys.Space, SDL.Scancode.Space },
        { GumKeys.PageUp, SDL.Scancode.Pageup },
        { GumKeys.PageDown, SDL.Scancode.Pagedown },
        { GumKeys.End, SDL.Scancode.End },
        { GumKeys.Home, SDL.Scancode.Home },
        { GumKeys.Left, SDL.Scancode.Left },
        { GumKeys.Up, SDL.Scancode.Up },
        { GumKeys.Right, SDL.Scancode.Right },
        { GumKeys.Down, SDL.Scancode.Down },
        { GumKeys.PrintScreen, SDL.Scancode.Printscreen },
        { GumKeys.Insert, SDL.Scancode.Insert },
        { GumKeys.Delete, SDL.Scancode.Delete },

        { GumKeys.D0, SDL.Scancode.Alpha0 },
        { GumKeys.D1, SDL.Scancode.Alpha1 },
        { GumKeys.D2, SDL.Scancode.Alpha2 },
        { GumKeys.D3, SDL.Scancode.Alpha3 },
        { GumKeys.D4, SDL.Scancode.Alpha4 },
        { GumKeys.D5, SDL.Scancode.Alpha5 },
        { GumKeys.D6, SDL.Scancode.Alpha6 },
        { GumKeys.D7, SDL.Scancode.Alpha7 },
        { GumKeys.D8, SDL.Scancode.Alpha8 },
        { GumKeys.D9, SDL.Scancode.Alpha9 },

        { GumKeys.A, SDL.Scancode.A },
        { GumKeys.B, SDL.Scancode.B },
        { GumKeys.C, SDL.Scancode.C },
        { GumKeys.D, SDL.Scancode.D },
        { GumKeys.E, SDL.Scancode.E },
        { GumKeys.F, SDL.Scancode.F },
        { GumKeys.G, SDL.Scancode.G },
        { GumKeys.H, SDL.Scancode.H },
        { GumKeys.I, SDL.Scancode.I },
        { GumKeys.J, SDL.Scancode.J },
        { GumKeys.K, SDL.Scancode.K },
        { GumKeys.L, SDL.Scancode.L },
        { GumKeys.M, SDL.Scancode.M },
        { GumKeys.N, SDL.Scancode.N },
        { GumKeys.O, SDL.Scancode.O },
        { GumKeys.P, SDL.Scancode.P },
        { GumKeys.Q, SDL.Scancode.Q },
        { GumKeys.R, SDL.Scancode.R },
        { GumKeys.S, SDL.Scancode.S },
        { GumKeys.T, SDL.Scancode.T },
        { GumKeys.U, SDL.Scancode.U },
        { GumKeys.V, SDL.Scancode.V },
        { GumKeys.W, SDL.Scancode.W },
        { GumKeys.X, SDL.Scancode.X },
        { GumKeys.Y, SDL.Scancode.Y },
        { GumKeys.Z, SDL.Scancode.Z },

        { GumKeys.LeftWindows, SDL.Scancode.LGUI },
        { GumKeys.RightWindows, SDL.Scancode.RGUI },
        { GumKeys.Apps, SDL.Scancode.Application },

        { GumKeys.NumPad0, SDL.Scancode.Kp0 },
        { GumKeys.NumPad1, SDL.Scancode.Kp1 },
        { GumKeys.NumPad2, SDL.Scancode.Kp2 },
        { GumKeys.NumPad3, SDL.Scancode.Kp3 },
        { GumKeys.NumPad4, SDL.Scancode.Kp4 },
        { GumKeys.NumPad5, SDL.Scancode.Kp5 },
        { GumKeys.NumPad6, SDL.Scancode.Kp6 },
        { GumKeys.NumPad7, SDL.Scancode.Kp7 },
        { GumKeys.NumPad8, SDL.Scancode.Kp8 },
        { GumKeys.NumPad9, SDL.Scancode.Kp9 },
        { GumKeys.Multiply, SDL.Scancode.KpMultiply },
        { GumKeys.Add, SDL.Scancode.KpPlus },
        { GumKeys.Subtract, SDL.Scancode.KpMinus },
        { GumKeys.Decimal, SDL.Scancode.KpPeriod },
        { GumKeys.Divide, SDL.Scancode.KpDivide },

        { GumKeys.F1, SDL.Scancode.F1 },
        { GumKeys.F2, SDL.Scancode.F2 },
        { GumKeys.F3, SDL.Scancode.F3 },
        { GumKeys.F4, SDL.Scancode.F4 },
        { GumKeys.F5, SDL.Scancode.F5 },
        { GumKeys.F6, SDL.Scancode.F6 },
        { GumKeys.F7, SDL.Scancode.F7 },
        { GumKeys.F8, SDL.Scancode.F8 },
        { GumKeys.F9, SDL.Scancode.F9 },
        { GumKeys.F10, SDL.Scancode.F10 },
        { GumKeys.F11, SDL.Scancode.F11 },
        { GumKeys.F12, SDL.Scancode.F12 },

        { GumKeys.NumLock, SDL.Scancode.NumLockClear },
        { GumKeys.Scroll, SDL.Scancode.Scrolllock },

        { GumKeys.LeftShift, SDL.Scancode.LShift },
        { GumKeys.RightShift, SDL.Scancode.RShift },
        { GumKeys.LeftControl, SDL.Scancode.LCtrl },
        { GumKeys.RightControl, SDL.Scancode.RCtrl },
        { GumKeys.LeftAlt, SDL.Scancode.LAlt },
        { GumKeys.RightAlt, SDL.Scancode.RAlt },

        { GumKeys.OemSemicolon, SDL.Scancode.Semicolon },
        { GumKeys.OemPlus, SDL.Scancode.Equals },
        { GumKeys.OemComma, SDL.Scancode.Comma },
        { GumKeys.OemMinus, SDL.Scancode.Minus },
        { GumKeys.OemPeriod, SDL.Scancode.Period },
        { GumKeys.OemQuestion, SDL.Scancode.Slash },
        { GumKeys.OemTilde, SDL.Scancode.Grave },
        { GumKeys.OemOpenBrackets, SDL.Scancode.Leftbracket },
        { GumKeys.OemPipe, SDL.Scancode.Backslash },
        { GumKeys.OemCloseBrackets, SDL.Scancode.Rightbracket },
        { GumKeys.OemQuotes, SDL.Scancode.Apostrophe },
        { GumKeys.OemBackslash, SDL.Scancode.NonUsBackSlash },
    };
}
#endif
