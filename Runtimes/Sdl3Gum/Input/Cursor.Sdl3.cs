#if SDL3
#nullable enable

using Gum.Wireframe;
using SDL3;
using System;
using System.Collections.Generic;

namespace Gum.Input;

// SDL3 cursor: mouse state comes from the SDL events the app forwards through GumService.HandleEvent, in the
// coordinates the host converted them to (render pixels for SDL_Renderer). Not tied to SDL_Renderer.
public partial class Cursor
{
    private int _sdlX;
    private int _sdlY;
    private bool _sdlLeft;
    private bool _sdlMiddle;
    private bool _sdlRight;

    // Set by a host with a real SDL window, so the resize cursors call into SDL. Off in unit tests.
    internal bool UsesSdlSystemCursors { get; set; }

    private Dictionary<SDL.SystemCursor, IntPtr>? _sdlSystemCursors;

    /// <summary>Applies an SDL mouse motion, button or wheel event. Other events are ignored.</summary>
    internal void HandleSdlEvent(in SDL.Event sdlEvent)
    {
        switch ((SDL.EventType)sdlEvent.Type)
        {
            case SDL.EventType.MouseMotion:
                _sdlX = (int)sdlEvent.Motion.X;
                _sdlY = (int)sdlEvent.Motion.Y;
                break;
            case SDL.EventType.MouseButtonDown:
            case SDL.EventType.MouseButtonUp:
                bool isDown = (SDL.EventType)sdlEvent.Type == SDL.EventType.MouseButtonDown;
                _sdlX = (int)sdlEvent.Button.X;
                _sdlY = (int)sdlEvent.Button.Y;
                switch (sdlEvent.Button.Button)
                {
                    case 1: _sdlLeft = isDown; break;
                    case 2: _sdlMiddle = isDown; break;
                    case 3: _sdlRight = isDown; break;
                }
                break;
            case SDL.EventType.MouseWheel:
                float notches = sdlEvent.Wheel.Direction == SDL.MouseWheelDirection.Flipped
                    ? -sdlEvent.Wheel.Y
                    : sdlEvent.Wheel.Y;
                AddScrollUnits((int)(notches * ScrollUnitsPerNotch));
                break;
            case SDL.EventType.WindowFocusLost:
                // SDL may not send a button-up for a button released outside the window.
                _sdlLeft = _sdlMiddle = _sdlRight = false;
                break;
        }
    }

    protected virtual MouseState GetMouseState() => new MouseState
    {
        X = _sdlX,
        Y = _sdlY,
        LeftButton = _sdlLeft ? ButtonState.Pressed : ButtonState.Released,
        MiddleButton = _sdlMiddle ? ButtonState.Pressed : ButtonState.Released,
        RightButton = _sdlRight ? ButtonState.Pressed : ButtonState.Released,
        ScrollWheelValue = ScrollWheelValue,
    };

    partial void ApplyHostCustomCursor(Cursors? value)
    {
        if (!UsesSdlSystemCursors)
        {
            return;
        }

        SDL.SystemCursor systemCursor = value switch
        {
            Cursors.SizeNS => SDL.SystemCursor.NSResize,
            Cursors.SizeWE => SDL.SystemCursor.EWResize,
            Cursors.SizeNWSE => SDL.SystemCursor.NWSEResize,
            Cursors.SizeNESW => SDL.SystemCursor.NESWResize,
            _ => SDL.SystemCursor.Default,
        };

        _sdlSystemCursors ??= new Dictionary<SDL.SystemCursor, IntPtr>();
        if (!_sdlSystemCursors.TryGetValue(systemCursor, out IntPtr handle))
        {
            handle = SDL.CreateSystemCursor(systemCursor);
            _sdlSystemCursors[systemCursor] = handle;
            OnDispose(() => SDL.DestroyCursor(handle));
        }
        if (handle != IntPtr.Zero)
        {
            SDL.SetCursor(handle);
        }
    }
}
#endif
