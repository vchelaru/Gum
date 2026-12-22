using System;
using Gum.Input;
using Gum.Plugins.VariableGrid;
using WpfDataUi;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// The Variables tab's view as <see cref="Gum.Managers.PropertyGridManager"/> drives it. Each head
/// builds one over its own grid controls; the filter box, add-variable button, and behavior-variable
/// list bind to the <see cref="MainControlViewModel"/> it is created with.
/// </summary>
public interface IVariablesTabView
{
    /// <summary>The control to put in the Variables tab.</summary>
    object Control { get; }

    /// <summary>The grid of the selected object's variables.</summary>
    IDataUiGrid VariablesGrid { get; }

    /// <summary>The grid of a selected behavior's own properties.</summary>
    IDataUiGrid BehaviorGrid { get; }

    /// <summary>Raised when the user clicks Add Variable.</summary>
    event EventHandler? AddVariableClicked;

    /// <summary>Raised when the user picks a different behavior variable in the list.</summary>
    event EventHandler? SelectedBehaviorVariableChanged;

    /// <summary>Puts the caret in the filter box with its text selected (the Ctrl+E hotkey).</summary>
    void FocusVariableFilter();

    /// <summary>
    /// Once the grid has been laid out, scrolls to the row <paramref name="findMember"/> returns and focuses it,
    /// so the row and its variable on the canvas are highlighted. Does nothing when it returns null.
    /// </summary>
    void FocusVariableRow(Func<WpfDataUi.DataTypes.InstanceMember?> findMember);

    /// <summary>
    /// Raised when the user scrolls the variables grid (wheel or scroll bar); never
    /// for a scroll made in code. A head that does not track scrolling never raises it.
    /// </summary>
    event EventHandler? UserScrolled
    {
        add { }
        remove { }
    }

    /// <summary>
    /// The variables grid's topmost visible row and how far it is scrolled past; null at the top. A
    /// head that does not track scrolling returns null.
    /// </summary>
    VariableGridScrollPosition? CaptureScrollPosition() => null;

    /// <summary>Scrolls the grid to its top, whether or not it is showing.</summary>
    void ScrollToTop()
    {
    }

    /// <summary>
    /// Once the grid has been laid out, scrolls so <paramref name="position"/>'s row sits where it was
    /// captured; leaves the scroll alone when the grid does not show that row.
    /// </summary>
    void RestoreScrollPosition(VariableGridScrollPosition position)
    {
    }
}

/// <summary>
/// What the Variables tab needs from a head: its view, the controls it uses for the Gum-specific
/// displayer keys (<see cref="GumDisplayers"/>), and key events from the variable-reference editor.
/// Registered by each head; listed in <c>GumCoreServiceCollectionExtensions.HeadProvidedContracts</c>.
/// </summary>
public interface IVariableGridHead
{
    /// <summary>
    /// Creates the Variables tab view bound to <paramref name="viewModel"/>. Called once, by
    /// <see cref="Gum.Managers.PropertyGridManager.InitializeEarly"/>; the head also registers its
    /// controls for <see cref="GumDisplayers"/> here, before any row is shown.
    /// </summary>
    IVariablesTabView CreateVariablesTabView(MainControlViewModel viewModel);

    /// <summary>
    /// Forwards key presses in a variable-reference editor to <paramref name="handleKeyDown"/> with
    /// the text of the line under the caret, when <paramref name="displayer"/> is this head's
    /// string-list editor. Other displayers are ignored.
    /// </summary>
    void AttachReferenceTextEditor(object displayer, Action<GumKeyEventArgs, string> handleKeyDown);

    /// <summary>
    /// Offers name suggestions while typing in a variable-reference editor, when <paramref name="displayer"/>
    /// is this head's string-list editor. The owner is read when suggestions are asked for, so a re-bound
    /// row keeps working. A head with no suggestion list ignores the call.
    /// </summary>
    /// <param name="displayer">The row's editor.</param>
    /// <param name="getOwner">The element that holds the row.</param>
    /// <param name="getOwningInstanceName">The instance that owns the row, or null on an element row.</param>
    void AttachReferenceSuggestions(object displayer, Func<Gum.DataTypes.ElementSave?> getOwner, Func<string?> getOwningInstanceName)
    {
    }
}
