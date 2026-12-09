using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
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
    /// Marks a view that acts on the history in use rather than choosing one, such as the History tab: focus moving into it
    /// leaves <see cref="IUndoContext.ActiveTarget"/> as it was. Inherited, so it covers the view's items.
    /// </summary>
    public static readonly AttachedProperty<bool> KeepsTargetProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("KeepsTarget", typeof(UndoScope), defaultValue: false, inherits: true);

    /// <summary>Sets whether focus moving into <paramref name="element"/> leaves the history in use as it was.</summary>
    public static void SetKeepsTarget(Control element, bool value) => element.SetValue(KeepsTargetProperty, value);

    /// <summary>
    /// Keeps <paramref name="context"/>'s <see cref="IUndoContext.ActiveTarget"/> on the scope that focus or a click last
    /// entered in <paramref name="window"/>, so Edit > Undo and the History tab follow the view in use (#9018). Menus and
    /// views marked <see cref="KeepsTargetProperty"/> leave it as it was.
    /// </summary>
    public static void Track(Window window, IUndoContext context)
    {
        void Follow(object? source)
        {
            if (source is not Control control || control.GetValue(KeepsTargetProperty) ||
                control.FindAncestorOfType<MenuItem>(includeSelf: true) != null || control.FindAncestorOfType<Menu>(includeSelf: true) != null)
            {
                return;
            }
            context.ActiveTarget = GetTarget(control);
        }
        window.AddHandler(InputElement.GotFocusEvent, (_, e) => Follow(e.Source), RoutingStrategies.Bubble, handledEventsToo: true);
        // The canvas takes no focus on a click, so a click also moves the history in use.
        window.AddHandler(InputElement.PointerPressedEvent, (_, e) => Follow(e.Source), RoutingStrategies.Tunnel, handledEventsToo: true);
    }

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
