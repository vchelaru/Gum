using Avalonia;
using Avalonia.Controls;
using Gum.Undo;

namespace Gum.Avalonia.Services;

/// <summary>
/// Gives a view its own undo history: while focus is inside a control with a <see cref="TargetProperty"/>, the main
/// window's undo and redo hotkeys step that target instead of the selected element's history. The property inherits,
/// so setting it on a tab's root covers every control in the tab. Built like <see cref="CameraZoomScope"/>.
/// </summary>
public static class UndoScope
{
    /// <summary>The attached property.</summary>
    public static readonly AttachedProperty<IUndoTarget?> TargetProperty =
        AvaloniaProperty.RegisterAttached<Control, IUndoTarget?>("Target", typeof(UndoScope), defaultValue: null, inherits: true);

    /// <summary>Sets the history undo and redo step while focus is inside <paramref name="element"/>.</summary>
    public static void SetTarget(Control element, IUndoTarget? value) => element.SetValue(TargetProperty, value);

    /// <summary>Gets the history undo and redo step while focus is inside <paramref name="element"/>.</summary>
    public static IUndoTarget? GetTarget(Control element) => element.GetValue(TargetProperty);

    /// <summary>The target for a key event from <paramref name="source"/>; null (the element history) outside every scope.</summary>
    public static IUndoTarget? TargetFor(object? source) => source is Control element ? GetTarget(element) : null;
}
