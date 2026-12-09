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

    /// <summary>
    /// Marks a text box whose typing is not committed yet: undo and redo are then its own (reverting the typing), not the
    /// scope's. Not inherited; the key event's source is the focused box.
    /// </summary>
    public static readonly AttachedProperty<bool> HasUncommittedTextProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("HasUncommittedText", typeof(UndoScope), defaultValue: false);

    /// <summary>Sets whether <paramref name="element"/> holds typing that is not committed.</summary>
    public static void SetHasUncommittedText(Control element, bool value) => element.SetValue(HasUncommittedTextProperty, value);

    /// <summary>Whether a key event from <paramref name="source"/> comes from a box with uncommitted typing.</summary>
    public static bool IsTextEditUncommitted(object? source) => source is Control element && element.GetValue(HasUncommittedTextProperty);
}
