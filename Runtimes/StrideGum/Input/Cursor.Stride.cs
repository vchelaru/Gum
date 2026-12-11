using Stride.Input;

namespace Gum.Input;

/// <summary>
/// Stride half of the shared <see cref="Cursor"/> partial. Supplies the platform-specific mouse
/// reads the shared <c>Cursor</c> logic calls into (<see cref="GetMouseState"/> etc.), backed by an
/// <see cref="IMouseDevice"/> resolved once by the caller (<c>GumService.CreateCursor</c>) from the
/// Stride <see cref="InputManager"/>. Stored as the device interface, not the whole
/// <see cref="InputManager"/>, so it can be driven by a mock in tests -- <c>InputManager</c> itself
/// is a concrete class whose device lists only populate through real platform input sources, so it
/// can't stand in for a live mouse in a unit test. Mirrors Gum's
/// <c>Runtimes/SilkNetGum/Input/Cursor.Silk.cs</c>.
/// </summary>
public partial class Cursor : IInputEventListener<MouseWheelEvent>
{
    private IMouseDevice? _mouse;

    /// <summary>
    /// Attaches this cursor to the supplied mouse device (<c>inputManager.Mouse</c>, or
    /// <see langword="null"/> in the degenerate no-mouse case). Called by
    /// <c>GumService.CreateCursor</c> after constructing the cursor. When
    /// <paramref name="inputManager"/> is supplied, the cursor also registers as its listener so
    /// <see cref="MouseWheelEvent"/>s reach <see cref="IInputEventListener{MouseWheelEvent}.ProcessEvent"/>,
    /// and <see cref="Dispose"/> unregisters it. It is optional so a test can attach a mocked
    /// <see cref="IMouseDevice"/> alone.
    /// </summary>
    internal void AttachStrideInput(IMouseDevice? mouse, InputManager? inputManager = null)
    {
        _mouse = mouse;

        if (inputManager != null)
        {
            inputManager.AddListener(this);
            OnDispose(() => inputManager.RemoveListener(this));
        }
    }

    void IInputEventListener<MouseWheelEvent>.ProcessEvent(MouseWheelEvent inputEvent) =>
        AddScrollUnits((int)(inputEvent.WheelDelta * ScrollUnitsPerNotch));

    /// <summary>
    /// Reads the mouse for this frame. <see cref="Activity(double)"/> calls it; a subclass overrides it to
    /// replace the input source, for automation and tests, without reading the host mouse.
    /// </summary>
    protected virtual MouseState GetMouseState()
    {
        var state = new MouseState();

        if (_mouse != null)
        {
            // Mouse.Position is normalized (0..1) to the surface; scale to pixels to match the
            // pixel-space X/Y the shared Cursor.cs logic expects.
            var pixelPosition = _mouse.Position * _mouse.SurfaceSize;
            state.X = (int)pixelPosition.X;
            state.Y = (int)pixelPosition.Y;
            state.LeftButton = _mouse.DownButtons.Contains(MouseButton.Left) ? ButtonState.Pressed : ButtonState.Released;
            state.MiddleButton = _mouse.DownButtons.Contains(MouseButton.Middle) ? ButtonState.Pressed : ButtonState.Released;
            state.RightButton = _mouse.DownButtons.Contains(MouseButton.Right) ? ButtonState.Pressed : ButtonState.Released;
            state.ScrollWheelValue = ScrollWheelValue;
        }

        return state;
    }
}
