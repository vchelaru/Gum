#nullable enable

using Godot;
using Gum.Forms.Controls;
using Gum.Wireframe;
using System;

namespace Gum;

/// <summary>
/// The control that shows Gum in a Godot scene and passes it Godot's input. <see cref="GumService"/> creates it.
/// </summary>
/// <remarks>
/// It covers the whole viewport but only counts as hit where Gum has UI (<see cref="_HasPoint"/>), so Godot
/// consumes the mouse events there, and events elsewhere reach the controls behind it and <c>_UnhandledInput</c>.
/// <see cref="_Input"/> sees every event first and consumes none, so Gum also learns of clicks elsewhere, which
/// close its popups and take focus from its text boxes.
/// </remarks>
internal partial class GumNode : TextureRect
{
    private readonly GumService _service;
    private bool _isMouseOnGum;

    // Godot also constructs script classes without arguments when it reloads assemblies in the editor.
    public GumNode() : this(GumService.Default)
    {
    }

    public GumNode(GumService service)
    {
        _service = service;
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.Click;
        ExpandMode = ExpandModeEnum.IgnoreSize;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    public override bool _HasPoint(Vector2 point) => _service.IsGumAt((int)point.X, (int)point.Y);

    public override void _Input(InputEvent inputEvent)
    {
        switch (inputEvent)
        {
            case InputEventMouseButton button:
                HandleMousePosition(button);
                switch (button.ButtonIndex)
                {
                    // Godot reports each scroll step as a press; Factor is 0 on platforms that don't report it.
                    case MouseButton.WheelUp when button.Pressed:
                        _service.HostCursor?.HandleScroll(button.Factor == 0 ? 1 : button.Factor);
                        break;
                    case MouseButton.WheelDown when button.Pressed:
                        _service.HostCursor?.HandleScroll(button.Factor == 0 ? -1 : -button.Factor);
                        break;
                    default:
                        _service.HostCursor?.HandleButton(button.ButtonIndex, button.Pressed);
                        break;
                }
                break;
            case InputEventMouse mouse:
                HandleMousePosition(mouse);
                break;
            case InputEventPanGesture pan:
                // Trackpad scrolling on macOS.
                _service.HostCursor?.HandleScroll(-pan.Delta.Y);
                break;
            case InputEventKey key:
                _service.HostKeyboard?.HandleKey(key.Keycode, key.PhysicalKeycode, key.Location, key.Unicode, key.Pressed);
                break;
        }
    }

    private void HandleMousePosition(InputEventMouse mouse)
    {
        Input.Cursor? cursor = _service.HostCursor;
        if (cursor == null)
        {
            return;
        }

        // Godot updates the hovered control before _Input. A drag stays with the control it started on.
        if (!cursor.IsAnyButtonDown)
        {
            _isMouseOnGum = GetViewport().GuiGetHoveredControl() == this;
        }

        int x = (int)mouse.Position.X;
        int y = (int)mouse.Position.Y;
        cursor.HandleMove(x, y, isCovered: !_isMouseOnGum && _service.IsGumAt(x, y));
    }

    // Called with keys only while this control has Godot's focus, which it has while a Gum control has Gum's.
    public override void _GuiInput(InputEvent inputEvent)
    {
        if (inputEvent is InputEventKey key && InteractiveGue.CurrentInputReceiver is { } receiver
            && Input.Keyboard.IsTakenByFocusedControl(key.Keycode, receiver is TextBoxBase))
        {
            AcceptEvent();
        }
    }

    /// <summary>
    /// Makes Godot's focus follow Gum's, so that only one text box across both has the caret and gets the keys.
    /// The other direction is in <see cref="_Notification"/>.
    /// </summary>
    public void SyncFocus()
    {
        // A scene change from a Gum event takes this control out of the tree before the frame ends.
        if (!IsInsideTree())
        {
            return;
        }

        bool isGumFocused = InteractiveGue.CurrentInputReceiver != null;
        if (isGumFocused && !HasFocus())
        {
            GrabFocus();
        }
        else if (!isGumFocused && HasFocus())
        {
            ReleaseFocus();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationFocusEnter)
        {
            _service.RestoreIme();
        }
        else if (what == NotificationFocusExit && _service.IsShownBy(this))
        {
            // A Godot control took the focus. A second Initialize also ends the old control's focus, which must
            // not clear a focus set since.
            InteractiveGue.CurrentInputReceiver = null;
        }
        else if (what == NotificationWMWindowFocusOut)
        {
            _service.HostCursor?.ReleaseAll();
            _service.HostKeyboard?.ReleaseAll();
        }
        else if (what == NotificationPredelete && _service.IsShownBy(this))
        {
            _service.HandleNodeFreed();
        }
    }
}
