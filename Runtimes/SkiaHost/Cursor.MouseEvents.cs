#nullable enable

namespace Gum.Input;

// Mouse state for a host whose engine reports the mouse as events rather than a device to poll (SDL3, Godot).
// The host calls these from its event handler, with positions in Gum's canvas pixels.
public partial class Cursor
{
    private int _eventX;
    private int _eventY;
    private MouseButtonFlags _eventButtons;

    private bool IsAnyMouseButtonDown => _eventButtons != MouseButtonFlags.None;

    private void MoveMouse(int x, int y)
    {
        _eventX = x;
        _eventY = y;
    }

    // Also queues the change, so a press and release between two frames still clicks.
    private void SetMouseButton(MouseButtonFlags button, bool isDown)
    {
        if (isDown)
        {
            _eventButtons |= button;
            RecordMouseButtonsDown(button, _eventX, _eventY);
        }
        else
        {
            _eventButtons &= ~button;
            RecordMouseButtonsUp(button, _eventX, _eventY);
        }
    }

    // For a window that lost focus: the engine may not report a release that happens outside it.
    private void ReleaseMouseButtons() => _eventButtons = MouseButtonFlags.None;

    protected virtual MouseState GetMouseState() => new MouseState
    {
        X = _eventX,
        Y = _eventY,
        LeftButton = ToButtonState(MouseButtonFlags.Left),
        MiddleButton = ToButtonState(MouseButtonFlags.Middle),
        RightButton = ToButtonState(MouseButtonFlags.Right),
        ScrollWheelValue = ScrollWheelValue,
    };

    private ButtonState ToButtonState(MouseButtonFlags button) =>
        (_eventButtons & button) != 0 ? ButtonState.Pressed : ButtonState.Released;
}
