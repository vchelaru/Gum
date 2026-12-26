#nullable enable

using Gum.Wireframe;
using System;

namespace Gum.Input;

// Godot cursor: GumNode passes it Godot's mouse events. Cursor.MouseEvents.cs keeps the state.
public partial class Cursor
{
    /// <summary>Shows a mouse cursor shape while the pointer is over Gum. Null when no Godot node shows Gum.</summary>
    internal Action<Godot.Control.CursorShape>? SetCursorShape { get; set; }

    internal bool IsAnyButtonDown => IsAnyMouseButtonDown;

    /// <summary>
    /// Moves the mouse to a position on Gum's canvas. <paramref name="isCovered"/> is true where a Godot control
    /// is in front of Gum's UI, which then acts as if the mouse is not over it.
    /// </summary>
    internal void HandleMove(int x, int y, bool isCovered) =>
        MoveMouse(isCovered ? OffUiCoordinate : x, isCovered ? OffUiCoordinate : y);

    /// <summary>Applies a press or release of a Godot mouse button. Buttons Gum does not use are ignored.</summary>
    internal void HandleButton(Godot.MouseButton button, bool isDown)
    {
        switch (button)
        {
            case Godot.MouseButton.Left: SetMouseButton(MouseButtonFlags.Left, isDown); break;
            case Godot.MouseButton.Right: SetMouseButton(MouseButtonFlags.Right, isDown); break;
            case Godot.MouseButton.Middle: SetMouseButton(MouseButtonFlags.Middle, isDown); break;
        }
    }

    /// <summary>Scrolls by notches, positive away from the user.</summary>
    internal void HandleScroll(double notches) => AddScrollUnits(notches * ScrollUnitsPerNotch);

    /// <summary>Releases every button, for a window that lost focus.</summary>
    internal void ReleaseAll() => ReleaseMouseButtons();

    partial void ApplyHostCustomCursor(Cursors? value) => SetCursorShape?.Invoke(value switch
    {
        Cursors.SizeNS => Godot.Control.CursorShape.Vsize,
        Cursors.SizeWE => Godot.Control.CursorShape.Hsize,
        Cursors.SizeNWSE => Godot.Control.CursorShape.Fdiagsize,
        Cursors.SizeNESW => Godot.Control.CursorShape.Bdiagsize,
        _ => Godot.Control.CursorShape.Arrow,
    });
}
