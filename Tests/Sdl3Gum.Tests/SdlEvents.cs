using SDL3;
using System.Runtime.InteropServices;

namespace Sdl3Gum.Tests;

/// <summary>Builds the SDL events an app's SDL_PollEvent loop would hand to GumService.HandleEvent.</summary>
internal static class SdlEvents
{
    public static SDL.Event Motion(float x, float y)
    {
        SDL.Event e = default;
        e.Motion.Type = SDL.EventType.MouseMotion;
        e.Motion.X = x;
        e.Motion.Y = y;
        return e;
    }

    public static SDL.Event Button(byte button, bool down, float x = 0, float y = 0)
    {
        SDL.Event e = default;
        e.Button.Type = down ? SDL.EventType.MouseButtonDown : SDL.EventType.MouseButtonUp;
        e.Button.Button = button;
        e.Button.Down = down;
        e.Button.X = x;
        e.Button.Y = y;
        return e;
    }

    public static SDL.Event Wheel(float notches, SDL.MouseWheelDirection direction = SDL.MouseWheelDirection.Normal)
    {
        SDL.Event e = default;
        e.Wheel.Type = SDL.EventType.MouseWheel;
        e.Wheel.Y = notches;
        e.Wheel.Direction = direction;
        return e;
    }

    public static SDL.Event Key(SDL.Scancode scancode, bool down)
    {
        SDL.Event e = default;
        e.Key.Type = down ? SDL.EventType.KeyDown : SDL.EventType.KeyUp;
        e.Key.Scancode = scancode;
        e.Key.Down = down;
        return e;
    }

    public static SDL.Event FocusLost()
    {
        SDL.Event e = default;
        e.Type = (uint)SDL.EventType.WindowFocusLost;
        return e;
    }

    /// <summary>Runs <paramref name="use"/> with a text-input event whose UTF-8 buffer lives for the call.</summary>
    public static void WithText(string text, Action<SDL.Event> use)
    {
        IntPtr utf8 = Marshal.StringToCoTaskMemUTF8(text);
        try
        {
            SDL.Event e = default;
            e.Text.Type = SDL.EventType.TextInput;
            e.Text.Text = utf8;
            use(e);
        }
        finally
        {
            Marshal.FreeCoTaskMem(utf8);
        }
    }
}
