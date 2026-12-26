#nullable enable

using Gum.Wireframe;
using System;

namespace Gum.Input;

// Godot cursor: GumNode passes it Godot's mouse events. Cursor.MouseEvents.cs keeps the state.
public partial class Cursor
{
    /// <summary>Shows a mouse cursor shape while the pointer is over Gum. Null when no Godot node shows Gum.</summary>
    internal Action<Godot.Control.CursorShape>? SetCursorShape { get; set; }

    /// <summary>Whether a Godot control was in front of Gum's UI at the position of the last <c>Activity</c>.</summary>
    internal bool IsCovered => _mouseState.X == OffUiCoordinate;

    internal bool IsAnyButtonDown => _eventButtons != MouseButtonFlags.None;

    /// <summary>
    /// Moves the mouse to a position on Gum's canvas. <paramref name="isCovered"/> is true where a Godot control
    /// is in front of Gum's UI, which then acts as if the mouse is not over it.
    /// </summary>
    internal void HandleMove(int x, int y, bool isCovered) =>
        MoveMouse(isCovered ? OffUiCoordinate : x, isCovered ? OffUiCoordinate : y);

    /// <summary>Applies a press or release of a Godot mouse button. Buttons Gum does not use are ignored.</summary>
    internal void HandleButton(Godot.MouseButton button, bool isDown)
    {
        MouseButtonFlags flag = button switch
        {
            Godot.MouseButton.Left => MouseButtonFlags.Left,
            Godot.MouseButton.Right => MouseButtonFlags.Right,
            Godot.MouseButton.Middle => MouseButtonFlags.Middle,
            _ => MouseButtonFlags.None,
        };
        SetMouseButton(flag, isDown);

        // Queues the change, so a press and release between two frames still click.
        if (isDown)
        {
            RecordMouseButtonsDown(flag, _eventX, _eventY);
        }
        else
        {
            RecordMouseButtonsUp(flag, _eventX, _eventY);
        }
    }

    /// <summary>Scrolls by notches, positive away from the user.</summary>
    internal void HandleScroll(double notches) => AddScrollUnits(notches * ScrollUnitsPerNotch);

    /// <summary>Releases every button, for a window that lost focus.</summary>
    internal void ReleaseAll()
    {
        ReleaseMouseButtons();
        _buttonTransitions.Clear();
    }

    partial void ApplyHostCustomCursor(Cursors? value) => SetCursorShape?.Invoke(value switch
    {
        Cursors.SizeNS => Godot.Control.CursorShape.Vsize,
        Cursors.SizeWE => Godot.Control.CursorShape.Hsize,
        Cursors.SizeNWSE => Godot.Control.CursorShape.Fdiagsize,
        Cursors.SizeNESW => Godot.Control.CursorShape.Bdiagsize,
        _ => Godot.Control.CursorShape.Arrow,
    });
}
