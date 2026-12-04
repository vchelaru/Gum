using Gum.Wireframe;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using RenderingLibrary;
using System.Collections.ObjectModel;
using System.Reflection;
using Gum.Converters;
using Gum.DataTypes;
using RenderingLibrary.Graphics;
using System.Linq;




#if FRB
using FlatRedBall.Managers;
using FlatRedBall.Input;
using GamepadButton = FlatRedBall.Input.Xbox360GamePad.Button;
using Microsoft.Xna.Framework.Input;
using FlatRedBall.Math.Geometry;
using FlatRedBall.Gui;
using FlatRedBall.Forms.Controls.Primitives;
using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
using Buttons = FlatRedBall.Input.Xbox360GamePad.Button;
using static FlatRedBall.Input.Xbox360GamePad;
namespace FlatRedBall.Forms.Controls;
#else
using Gum.Input;
using GamepadButton = Gum.Input.GamepadButton;
using Keys = Gum.Forms.Input.Keys;
using Gum.GueDeriving;
using Gum.Forms.Controls.Primitives;
#endif

#if !FRB
namespace Gum.Forms.Controls;
#endif

#region SelectionMode Enum
/// <summary>
/// Specifies how items can be selected in a ListBox.
/// </summary>
public enum SelectionMode
{
    /// <summary>
    /// Only one item can be selected at a time. Clicking an item deselects all others.
    /// </summary>
    Single,

    /// <summary>
    /// Multiple items can be selected. Each click toggles the selection state of the clicked item without affecting other selections.
    /// </summary>
    Multiple,

    /// <summary>
    /// Multiple items can be selected using modifier keys. Click selects one item (deselecting others),
    /// Ctrl+Click toggles individual items, and Shift+Click selects a range from the anchor to the clicked item.
    /// </summary>
    Extended
}
#endregion

#region ScrollIntoViewStyle Enums
/// <summary>
/// Specifies the scrolling behavior to use when bringing an item into view within a scrollable container.
/// </summary>
public enum ScrollIntoViewStyle
{
    /// <summary>
    /// Scrolls only if the item is not in view. Scrolls the minimum amount necessary to bring the item into view.
    /// In other words, if the item is above the visible area, then the scrolling brings the item to the top.
    /// If the item is below the visible area, then the scrolling brings the item to the bottom.
    /// If the item is already into view, no scrolling is performed.
    /// </summary>
    BringIntoView,

    /// <summary>
    /// Scrolls the item to the top of the visible area.
    /// </summary>
    Top,
    /// <summary>
    /// Scrolls the item to the center of the visible area.
    /// </summary>
    Center,
    /// <summary>
    /// Scrolls the item to the bottom of the visible area.
    /// </summary>
    Bottom
}
#endregion

/// <summary>
/// Specifies the available modes for drag-and-drop reordering operations.
/// </summary>
public enum DragDropReorderMode
{
    /// <summary>
    /// Drag+drop reordering is disabled.
    /// </summary>
    NoReorder,
    /// <summary>
    /// Indicates that the operation should be performed immediately as dragging is happening.
    /// </summary>
    Immediate
}

#if !FRB

#region RepositionDirections Enum

internal enum RepositionDirections
{
    None = 0,
    Up = 1,
    Down = 2,
    Left = 4,
    Right = 8,
    All = 15,
}

#endregion

#endif

/// <summary>
/// Represents a control that displays a collection of selectable items in a list, allowing users to select one item at
/// a time. Supports keyboard, gamepad, and pointer navigation, as well as item reordering and focus management.
/// </summary>
/// <remarks>The ListBox provides advanced selection and navigation features, including support for focus
/// management between the list as a whole and individual items, drag-and-drop reordering (when enabled), and
/// integration with various input devices. Selection changes raise the SelectionChanged event, and controller input is
/// handled via the ControllerButtonPushed event. The ListBox can be customized to display items using different visual
/// templates and supports both data-bound and manually managed item collections. Thread safety is not guaranteed; all
/// interactions should occur on the UI thread.</remarks>
public class ListBox : ItemsControl, IInputReceiver
{
    #region Fields/Properties

    /// <summary>
    /// Provides internal storage for the collection of list box items.
    /// </summary>
    /// <remarks>This field is intended for internal use and should not be accessed directly from outside the
    /// containing class. Use public members to interact with the list box items when available.
    ///
    /// In normal usage, where view models or primitives are added to the Items collection, this
    /// list is automatically kept up-to-date. However, it is possible for the Items collection to
    /// not be up-to-date with ListBoxItemsInternal. This can happen if a visual is added directly
    /// to the Items collection. In this case, the ListBox assumes that the added visual should be directly
    /// displayed. However, if the visual already has a forms control, such as a Button having been added to
    /// the list box, then the control is used as-is, and it is not even added to the ListBoxItems.
    /// </remarks>
    protected List<ListBoxItem> ListBoxItemsInternal = new List<ListBoxItem>();

    ObservableCollection<object?> selectedItemsCollection = new ObservableCollection<object?>();

    // Source of truth for per-row IsSelected, tracked by row identity so duplicate-valued rows can be
    // selected independently. selectedItemsCollection is kept as a dedup-by-value projection of it for
    // the public API. See issue #3509. Initialized here, not in the constructors, because the base
    // constructor's ReactToVisualChanged reads it.
    private readonly ItemSelection<ListBoxItem> _selection = new ItemSelection<ListBoxItem>();

    bool _suppressSelectionSync = false;
    SelectionMode selectionMode = SelectionMode.Single;

    ReadOnlyCollection<ListBoxItem>? listBoxItemsReadOnly;
    public ReadOnlyCollection<ListBoxItem> ListBoxItems
    {
        get
        {
            if (listBoxItemsReadOnly == null)
            {
                listBoxItemsReadOnly = new ReadOnlyCollection<ListBoxItem>(ListBoxItemsInternal);
            }
            return listBoxItemsReadOnly;
        }
    }

    /// <summary>
    /// Gets the collection of currently selected items. This collection can be modified to change the selection,
    /// and supports INotifyCollectionChanged for data binding. The collection cannot be replaced, only modified.
    /// </summary>
    /// <remarks>
    /// In Single selection mode, this collection will contain at most one item.
    /// In Multiple and Extended modes, this collection can contain multiple items.
    /// Changes to this collection are synchronized with the IsSelected state of ListBoxItems.
    /// Editing this collection never scrolls; call <see cref="ScrollIndexIntoView"/> to bring a row into view.
    /// </remarks>
    public System.Collections.IList SelectedItems
    {
        get => selectedItemsCollection;
    }

    bool _snapScrollToItems;

    /// <summary>
    /// Whether scrolling keeps the top of the view on the top edge of a row, so the first visible row
    /// is never cut off. Applies to the mouse wheel, the scroll bar, keyboard and gamepad input, and
    /// <see cref="ScrollIntoView"/>. Rows of different heights are supported. The last page may leave
    /// empty space below the last row. Defaults to false.
    /// </summary>
    public bool SnapScrollToItems
    {
        get => _snapScrollToItems;
        set
        {
            if (value != _snapScrollToItems)
            {
                _snapScrollToItems = value;
                UpdateVerticalScrollBarValues();
                if (value && verticalScrollBar != null)
                {
                    verticalScrollBar.Value = SnapVerticalScrollValue(
                        verticalScrollBar.Value, verticalScrollBar.Value, roundToNearest: true);
                }
            }
        }
    }

    // Scroll values closer than this to a row top count as on it.
    private const double SnapTolerance = 0.01;

    private protected override double SnapVerticalScrollMaximum(double maximum)
    {
        if (!_snapScrollToItems || maximum <= 0 || InnerPanel is null)
        {
            return maximum;
        }

        // Extend the maximum to the first row top at or past it, so the last page also starts on a row.
        double snapped = double.MaxValue;
        foreach (var child in InnerPanel.Children)
        {
            if (child is GraphicalUiElement { Visible: true } row)
            {
                double top = row.AbsoluteTop - InnerPanel.AbsoluteTop;
                if (top >= maximum - SnapTolerance && top < snapped)
                {
                    snapped = top;
                }
            }
        }
        return snapped == double.MaxValue ? maximum : snapped;
    }

    private protected override double SnapVerticalScrollValue(double value, double previousValue, bool roundToNearest)
    {
        if (!_snapScrollToItems || verticalScrollBar == null || InnerPanel is null)
        {
            return value;
        }

        // The nearest allowed values below and above: the start, row tops, and the maximum.
        double maximum = verticalScrollBar.Maximum;
        double below = 0;
        double above = maximum;
        foreach (var child in InnerPanel.Children)
        {
            if (child is GraphicalUiElement { Visible: true } row)
            {
                double top = row.AbsoluteTop - InnerPanel.AbsoluteTop;
                if (top < 0 || top > maximum)
                {
                    continue;
                }
                if (top <= value + SnapTolerance && top > below)
                {
                    below = top;
                }
                if (top >= value - SnapTolerance && top < above)
                {
                    above = top;
                }
            }
        }

        if (value - below <= SnapTolerance)
        {
            return below;
        }
        if (above - value <= SnapTolerance)
        {
            return above;
        }
        if (roundToNearest || value == previousValue)
        {
            return value - below <= above - value ? below : above;
        }
        // A step (wheel, arrow, page, scroll into view) always lands on the next row in its direction.
        return value > previousValue ? above : below;
    }

    bool doListBoxItemsHaveFocus;
    public bool DoListItemsHaveFocus
    {
        get => doListBoxItemsHaveFocus;
        set
        {
            if (!IsFocused && value)
            {
                IsFocused = true;
            }

            doListBoxItemsHaveFocus = value;

            // Resolve the focused row directly from the row-identity selection set, not by
            // re-deriving it from SelectedObject's value (issue #3509: a value can't disambiguate
            // which of several duplicate-valued rows is actually selected).
            if (_selection.Count > 0)
            {
                _selection.SelectedRows[0].IsFocused = doListBoxItemsHaveFocus;
            }
        }
    }

    bool canListItemsLoseFocus = true;
    /// <summary>
    /// Whether pressing the B button (back/cancel) should result in individual items losing focus and
    /// returning focus to the top level. This should be false if the list box is the only object in the 
    /// screen which can receive focus.
    /// </summary>
    public bool CanListItemsLoseFocus
    {
        get => canListItemsLoseFocus;
        set
        {
            canListItemsLoseFocus = value;
            if (!canListItemsLoseFocus && IsFocused)
            {
                DoListItemsHaveFocus = true;
            }
        }
    }

    /// <summary>
    /// Whether this list is the drop-down of a ComboBox. A drop-down list that has focus always has item-level
    /// focus, so the gamepad and keyboard act on it however focus reached it, and a direction the list does not
    /// use never moves focus out of it (that would close the drop-down).
    /// </summary>
    internal bool IsComboBoxDropDown { get; set; }

    public override bool IsFocused
    {
        get => base.IsFocused;
        set
        {
            base.IsFocused = value;
            if (IsFocused && (canListItemsLoseFocus == false || IsComboBoxDropDown))
            {
                DoListItemsHaveFocus = true;
            }
        }
    }




    [Obsolete("Use VisualTemplate")]
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
    public Type? ListBoxItemGumType
    {
        get => ItemGumType;
        [UnconditionalSuppressMessage("Trimming", "IL2114", Justification = PreservedNotCalledJustification)]
        set => ItemGumType = value;
    }

    [Obsolete("Use FrameworkElementTemplate")]
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
    public Type ListBoxItemFormsType
    {
        get { return ItemFormsType; }
        [UnconditionalSuppressMessage("Trimming", "IL2114", Justification = PreservedNotCalledJustification)]
        set { ItemFormsType = value; }
    }


    // There can be a logical conflict when dealing with list items.
    // When creating a Gum list item, the Gum object may specify a Forms
    // type. But the list can also specify a forms type. So which do we use?
    // We'll use the list item forms type unless the list box has its value set
    // explicitly. then we'll go to the list box type. This eventually should get
    // marked as obsolete and we should instead go to a VM solution.
    protected bool isItemTypeSetExplicitly = false;

    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
    Type itemFormsType = typeof(ListBoxItem);

    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
    protected Type ItemFormsType
    {
        get => itemFormsType;
        set
        {
            if (value != itemFormsType)
            {
                isItemTypeSetExplicitly = true;
                itemFormsType = value;
            }
        }
    }

    public object? SelectedObject
    {
        get
        {
            // Return the first item in SelectedItems, or null if empty
            if (selectedItemsCollection.Count > 0)
            {
                return selectedItemsCollection[0];
            }

            return null;
        }
        set
        {
            // SelectedObject carries no positional information, so with a duplicated reference the
            // specific occurrence can't be disambiguated - resolve to a single (first-match) row,
            // same as GetListBoxItemForData's other callers. This still guarantees only ONE row
            // ends up selected, never every row sharing the value (issue #3509).
            SetSelectedObject(value, deferIfNotFound: IsDataBound(nameof(SelectedObject)));
        }
    }

    // Like _deferredSelectedIndex, for a bound SelectedObject that is not in Items yet.
    object? _deferredSelectedObject;

    /// <summary>
    /// Selects the row for <paramref name="value"/>, or clears the selection when it is not in Items.
    /// <paramref name="deferIfNotFound"/> also holds the value until it appears in Items.
    /// </summary>
    internal void SetSelectedObject(object? value, bool deferIfNotFound)
    {
        ClearDeferredSelection();
        ListBoxItem? row = value != null ? GetListBoxItemForData(value) : null;
        SelectSingleRowAndScrollIntoView(row);
        _deferredSelectedObject = deferIfNotFound && value != null && row == null ? value : null;
    }

    public int SelectedIndex
    {
        get
        {
            // Return the Items-space index of the first selected ROW, resolved by position (not by
            // searching Items for a matching value, which always finds the first occurrence even
            // when a later occurrence is the one actually selected - issue #3509).
            if (_selection.Count > 0)
            {
                return GetItemsIndexForRow(_selection.SelectedRows[0]);
            }

            return -1;
        }
        set => SetSelectedIndex(value, deferIfPastEnd: IsDataBound(nameof(SelectedIndex)));
    }

    // A SelectedIndex binding can deliver the view model's index before the view model's items have
    // reached Items (the collection is filled after the context is assigned). The index is held and
    // applied once Items has that many entries; any other selection change drops it.
    int _deferredSelectedIndex = -1;

    /// <summary>
    /// Sets the selection by Items index. An index past the end is ignored, keeping the selection, as
    /// WPF's Selector does (#6737; WPF throws below -1, Gum ignores that too), except that
    /// <paramref name="deferIfPastEnd"/> holds it until Items grows to include it.
    /// </summary>
    internal void SetSelectedIndex(int value, bool deferIfPastEnd)
    {
        int count = Items.Count;
        if (value == -1 || (value > -1 && value < count) || deferIfPastEnd)
        {
            // A real change of the selection, or a newer held value, replaces whatever was held.
            ClearDeferredSelection();
        }

        if (value > -1 && value < count)
        {
            SelectSingleRowAndScrollIntoView(GetRowForItemsIndex(value));
        }
        else if (value == -1)
        {
            // Clear all selections
            SelectSingleRowAndScrollIntoView(null);
        }
        else if (deferIfPastEnd && value >= count)
        {
            _deferredSelectedIndex = value;
        }
    }

    private void ClearDeferredSelection()
    {
        _deferredSelectedIndex = -1;
        _deferredSelectedObject = null;
    }

    private void ApplyDeferredSelectedIndex()
    {
        if (_deferredSelectedObject != null)
        {
            ListBoxItem? row = GetListBoxItemForData(_deferredSelectedObject);
            if (row != null)
            {
                _deferredSelectedObject = null;
                SelectSingleRowAndScrollIntoView(row);
            }
        }

        int deferred = _deferredSelectedIndex;
        if (deferred >= 0 && deferred < Items.Count)
        {
            _deferredSelectedIndex = -1;
            SetSelectedIndex(deferred, deferIfPastEnd: false);
        }
    }

    /// <summary>
    /// Makes <paramref name="row"/> the only selected row (or clears the selection when null) and
    /// scrolls it into view, queuing the scroll if the list box is not visible. Shared by the
    /// SelectedIndex and SelectedObject setters so both scroll and push to the view model identically.
    /// </summary>
    private void SelectSingleRowAndScrollIntoView(ListBoxItem? row)
    {
        List<ListBoxItem> rows = new List<ListBoxItem>();
        if (row != null)
        {
            rows.Add(row);
        }

        ReplaceSelectedRows(rows);

        // Sync the IsSelected state of all ListBoxItems
        SyncIsSelectedFromSelectedItems();

        if (row != null)
        {
            ScrollIndexIntoView(GetItemsIndexForRow(row));
        }
        else
        {
            _pendingScrollRow = null;
        }

        PushSelectionIfChanged();
    }

    // The SelectedObject and SelectedIndex last reported through PropertyChanged. Neither has a backing
    // field: they follow the selected rows, which several paths change (and Items edits shift without
    // any selection change), so every path compares against these instead (#7849).
    object? _lastPushedSelectedObject;
    int _lastPushedSelectedIndex = -1;

    internal override void OnBindingContextRelayed()
    {
        base.OnBindingContextRelayed();
        if (ApplySelectionBindingsAfterRebind())
        {
            // The new view model may hold either value from before, so push both unconditionally.
            _lastPushedSelectedObject = _neverPushed;
            _lastPushedSelectedIndex = int.MinValue;
            PushSelectionIfChanged();
        }
    }

    static readonly object _neverPushed = new object();

    /// <summary>
    /// Raises PropertyChanged for SelectedObject and SelectedIndex when each differs from the last value
    /// raised, so listeners see every change exactly once, whatever caused it.
    /// </summary>
    private void PushSelectionIfChanged()
    {
        if (_isRebuildingRowsForTemplate)
        {
            // The rows are recreated with the same selection; the view model must not see it go
            // away and come back.
            return;
        }

        if (IsRebindingBothSelectionBindings)
        {
            // OnBindingContextChanged resolves and pushes the selection once every binding re-attached.
            return;
        }

        // Each field is assigned before raising, so a handler that changes the selection again pushes
        // its own value.
        object? selectedObject = SelectedObject;
        if (!Equals(selectedObject, _lastPushedSelectedObject))
        {
            _lastPushedSelectedObject = selectedObject;
            ClearDeferredSelection();
            PushValueToViewModel(nameof(SelectedObject));
        }

        int selectedIndex = SelectedIndex;
        if (selectedIndex != _lastPushedSelectedIndex)
        {
            _lastPushedSelectedIndex = selectedIndex;
            ClearDeferredSelection();
            PushValueToViewModel(nameof(SelectedIndex));
        }
    }

    // Under FRB, ScrollViewer declares these members and ListBox inherits them.
#if !FRB
    /// <summary>
    /// A list of keys that should be ignored by this control. Empty by default.
    /// </summary>
    public List<Keys> IgnoredKeys => _ignoredKeys ??= new List<Keys>();
    List<Keys>? _ignoredKeys;

    /// <summary>
    /// Whether this control is currently capable of receiving input. Always true.
    /// </summary>
    public bool TakingInput => true;

    /// <summary>
    /// The next control to receive focus when the user presses the tab key.
    /// </summary>
    public IInputReceiver? NextInTabSequence { get; set; }
#endif

    /// <summary>
    /// Whether the primary input button (usually the A button) results in the highlighted list box item
    /// being selected and in the ListBox focus moving outside of the individual items.
    /// </summary>
    /// <remarks>
    /// This value is true, but can be changed to false if the A button should perform actions on the highlighted
    /// list box item (such as toggling a check box) without focus being moved out of the individual items.
    /// </remarks>
    public bool LoseListItemFocusOnPrimaryInput { get; set; } = true;

    /// <summary>
    /// Gets or sets the selection behavior for the ListBox.
    /// </summary>
    /// <remarks>
    /// Single mode (default): Only one item can be selected at a time.
    /// Multiple mode: Each click toggles selection without modifier keys.
    /// Extended mode: Click selects one, Ctrl+Click toggles, Shift+Click selects range.
    /// Note: Gamepad and keyboard input always use single-selection behavior regardless of this mode.
    /// </remarks>
    public SelectionMode SelectionMode
    {
        get => selectionMode;
        set
        {
            if (selectionMode != value)
            {
                selectionMode = value;

                // If switching to Single mode with multiple selections, keep only the first row
                if (selectionMode == SelectionMode.Single && _selection.Count > 1)
                {
                    _selection.SelectOnly(_selection.SelectedRows[0]);
                    RebuildSelectedItemsCollectionFromRows();
                    SyncIsSelectedFromSelectedItems();
                }
            }
        }
    }

    #region Modifier Key Configuration

    /// <summary>
    /// The primary key used to toggle individual item selection in Extended selection mode.
    /// Default is LeftControl.
    /// </summary>
    public static Keys ToggleSelectionModifierKey { get; set; } = Keys.LeftControl;

    /// <summary>
    /// The alternate key used to toggle individual item selection in Extended selection mode.
    /// Default is RightControl.
    /// </summary>
    public static Keys AlternateToggleSelectionModifierKey { get; set; } = Keys.RightControl;

    /// <summary>
    /// The primary key used to select a range of items in Extended selection mode.
    /// Default is LeftShift.
    /// </summary>
    public static Keys RangeSelectionModifierKey { get; set; } = Keys.LeftShift;

    /// <summary>
    /// The alternate key used to select a range of items in Extended selection mode.
    /// Default is RightShift.
    /// </summary>
    public static Keys AlternateRangeSelectionModifierKey { get; set; } = Keys.RightShift;

    #endregion

    /// <inheritdoc/>
    public override string DisplayMemberPath
    {
        get => base.DisplayMemberPath;
        [RequiresUnreferencedCode(DisplayMemberPathTrimMessage)]
        [UnconditionalSuppressMessage("Trimming", "IL2112", Justification = PreservedNotCalledJustification)]
        set
        {
            if(value != base.DisplayMemberPath)
            {
                base.DisplayMemberPath = value;

                foreach (var listBoxItem in ListBoxItemsInternal)
                {
                    // Resolve each row's data object by reference, not Items[i] (issue #556).
                    var item = listBoxItem.DataObject;

                    if(value == string.Empty)
                    {
                        listBoxItem.UpdateToObject(item);
                    }
                    else
                    {
                        var display = item?.GetType()
                            .GetProperty(DisplayMemberPath)
                            ?.GetValue(item, null) as string;
                        listBoxItem.UpdateToObject(display);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Controls the ListBox's drag+drop behavior for reordering ListBoxItems. If true,
    /// items can be reordered by pushing on an item and dragging it to the position of 
    /// another item. By default this is set to NoReorder.
    /// </summary>
    public DragDropReorderMode DragDropReorderMode
    {
        get; set;
    }

    public override bool IsEnabled
    {
        get =>base.IsEnabled;
        set
        {
            base.IsEnabled = value;
            foreach(var item in this.ListBoxItems)
            {
                item.UpdateState();
            }
        }
    }

    #endregion

    #region Events

    /// <summary>
    /// Event raised whenever the selection changes. The object parameter is the sender (list box) and the SelectionChangedeventArgs
    /// contains information about the changed selected items.
    /// </summary>
    public event Action<object, SelectionChangedEventArgs>? SelectionChanged;

    /// <summary>
    /// Event raised when the user presses a button, whether at the top level or internally on
    /// an item.
    /// </summary>
    /// <remarks>
    /// Until July 2024 this was only firing at the top level. July 2024 version also raises
    /// this event when a button is pushed on an item.
    /// </remarks>
    public event Action<GamepadButton>? ControllerButtonPushed;

#if FRB
    public event Action<int>? GenericGamepadButtonPushed;
#endif

#endregion

    #region Initialize Methods

    public ListBox() : base()
    {
        selectedItemsCollection.CollectionChanged += HandleSelectedItemsCollectionChanged;
    }

    public ListBox(InteractiveGue visual) : base(visual)
    {
        selectedItemsCollection.CollectionChanged += HandleSelectedItemsCollectionChanged;
    }

    protected override void ReactToVisualChanged()
    {
        // Rows are rebuilt for the new Visual, so remember what was selected by data object.
        List<object?>? selectedData = _selection.Count > 0
            ? _selection.SelectedRows.Select(row => row.DataObject).ToList()
            : null;

        // do base first, so InnerPanel can get assigned by the base
        base.ReactToVisualChanged();

        if (_layoutResumedVisual != null)
        {
            _layoutResumedVisual.LayoutResumed -= HandleVisualLayoutResumed;
            _layoutResumedVisual.ParentChanged -= HandleVisualParentChanged;
        }
        _layoutResumedVisual = Visual;
        if (_layoutResumedVisual != null)
        {
            _layoutResumedVisual.LayoutResumed += HandleVisualLayoutResumed;
            _layoutResumedVisual.ParentChanged += HandleVisualParentChanged;
        }

        if (selectedData != null)
        {
            RestoreSelectionAfterVisualChanged(selectedData);
        }
    }

    /// <inheritdoc/>
    internal override void RebuildRowsForTemplateChange()
    {
        // Rows are recreated for the new template, so remember what was selected by data object.
        List<object?>? selectedData = _selection.Count > 0
            ? _selection.SelectedRows.Select(row => row.DataObject).ToList()
            : null;

        _isRebuildingRowsForTemplate = true;
        try
        {
            base.RebuildRowsForTemplateChange();

            if (selectedData != null)
            {
                RestoreSelectionAfterVisualChanged(selectedData, raiseSelectionChanged: true);
            }
        }
        finally
        {
            _isRebuildingRowsForTemplate = false;
        }

        // Reports a real difference only, such as a selected row that no longer exists.
        PushSelectionIfChanged();
    }

    bool _isRebuildingRowsForTemplate;

    /// <inheritdoc/>
    protected override bool IsAuthoredRow(FrameworkElement control) => control is ListBoxItem;

    /// <inheritdoc/>
    protected override void AdoptAuthoredRow(FrameworkElement row, int rowIndex)
    {
        ListBoxItem listBoxItem = (ListBoxItem)row;

        // A directly-added ListBoxItem is its own backing object in Items (issue #556).
        listBoxItem.DataObject = listBoxItem;

        // The row already has its visual in the panel, so Items must not create another.
        _suppressCollectionChangedToBase = true;
        try
        {
            AdoptVisualAuthoredItem(listBoxItem, rowIndex);
        }
        finally
        {
            _suppressCollectionChangedToBase = false;
        }

        ListBoxItemsInternal.Insert(rowIndex, listBoxItem);
        listBoxItem.AssignListBoxEvents(
            HandleItemSelected,
            HandleItemFocused,
            HandleListBoxItemPushed,
            HandleListBoxItemClicked,
            HandleListBoxItemDragging);
    }

    private void RestoreSelectionAfterVisualChanged(List<object?> selectedData, bool raiseSelectionChanged = false)
    {
        _selection.Clear();
        SelectionChangedEventArgs droppedArgs = new SelectionChangedEventArgs();
        foreach (object? data in selectedData)
        {
            ListBoxItem? row = GetListBoxItemForData(data);
            if (row != null)
            {
                _selection.Add(row);
            }
            else
            {
                droppedArgs.RemovedItems.Add(data);
            }
        }

        RebuildSelectedItemsCollectionFromRows();
        SyncIsSelectedFromSelectedItems(raiseSelectionChanged);

        if (droppedArgs.RemovedItems.Count > 0)
        {
            SelectionChanged?.Invoke(this, droppedArgs);
        }

        PushSelectionIfChanged();
    }


    #endregion

    #region Item Creation

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Automatic per-item BindingContext assignment when populating from a bound " +
            "collection. Any by-name VM member resolution happens in the item template's own bindings, " +
            "which already carry this warning at the SetBinding call that created them.")]
    protected override FrameworkElement CreateNewItemFrameworkElement(object o)
    {
        ListBoxItem? item = null;
        if (o is ListBoxItem)
        {
            // the user provided a list box item, so just use that directly instead of creating a new one
            item = (ListBoxItem)o;
            // The item IS its own backing object in the Items collection (issue #556).
            item.DataObject = o;
        }
        else
        {
            var visual = CreateNewVisual(o);

            if (visual is InteractiveGue interactiveGue && interactiveGue.FormsControlAsObject != null)
            {
                item = interactiveGue.FormsControlAsObject as ListBoxItem;
            }

            if(item == null)
            {
                item = CreateNewListBoxItem(visual);
            }

            CallUpdateToObject(o, item);

            item.BindingContext = o;
            item.DataObject = o;
        }

        return item;
    }

    protected override void HandleCreatedItemVisual(GraphicalUiElement newVisual, object item)
    {
        var listBoxItem = (newVisual as InteractiveGue)?.FormsControlAsObject as ListBoxItem;

        if(listBoxItem != null)
        {
            // Selection resolves rows by DataObject, so a templated row needs it just like a row
            // made by CreateNewItemFrameworkElement (issue #6138).
            listBoxItem.DataObject = item;
            CallUpdateToObject(item, listBoxItem);
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "Only reflects when DisplayMemberPath is set, and its setter carries the " +
            "RequiresUnreferencedCode warning that surfaces the risk at the caller.")]
    private void CallUpdateToObject(object objectToUpdateTo, ListBoxItem listBoxItem)
    {
        if (!string.IsNullOrEmpty(DisplayMemberPath))
        {
            var display = objectToUpdateTo.GetType()
                .GetProperty(DisplayMemberPath)
                ?.GetValue(objectToUpdateTo, null) as string;

            listBoxItem.UpdateToObject(display);

        }
        else
        {
            listBoxItem.UpdateToObject(objectToUpdateTo);
        }
    }

    private ListBoxItem CreateNewListBoxItem(InteractiveGue visual)
    {
        if (FrameworkElementTemplate != null)
        {
            var item = FrameworkElementTemplate.CreateContent();
            if (item != null && item is ListBoxItem == false)
            {
                throw new InvalidOperationException($"Could not create an item of type {item.GetType()} because it must inherit from ListBoxItem.");
            }
            return (ListBoxItem)item!;
        }
        else
        {
#if FULL_DIAGNOSTICS
            if (ItemFormsType == null)
            {
                throw new Exception($"This {GetType().Name} named {this.Name} does not have a ItemFormsType specified. " +
                    "This property must be set before adding any items");
            }
#endif

            ListBoxItem item;
            if (visual.FormsControlAsObject is ListBoxItem asListBoxItem && !isItemTypeSetExplicitly)
            {
                item = asListBoxItem;
            }
            else
            {
                var listBoxFormsConstructor = ItemFormsType.GetConstructor(new Type[] { typeof(InteractiveGue) });

                if (listBoxFormsConstructor == null)
                {
#if FRB
                    const string TypeName = "GraphicalUiElement";
#else
                    const string TypeName = "InteractiveGue";
#endif
                    string message =
                        $"Could not find a constructor for {ItemFormsType} which takes a single {TypeName} argument. " +
                        $"If you defined {ItemFormsType} without specifying a constructor, you need to add a constructor which takes a GraphicalUiElement and calls the base constructor.";
                    throw new Exception(message);
                }
                item = listBoxFormsConstructor.Invoke(new object[] { visual }) as ListBoxItem
                    ?? throw new InvalidOperationException($"{ItemFormsType} must inherit from ListBoxItem.");

            }

            return item;
        }
    }

    #endregion

    #region Item Event Handlers

    private void HandleItemSelected(object? sender, EventArgs e)
    {
        if (_suppressSelectionSync)
        {
            return;
        }

        var listBoxItem = sender as ListBoxItem;
        if (listBoxItem == null || !listBoxItem.IsEnabled)
        {
            return;
        }

        // Resolve the clicked data object by reference, not by assuming ListBoxItemsInternal and
        // Items share an index (issue #556). clickedRowIndex is in ListBoxItem-row space and is used
        // only for Extended-mode range selection, which also operates in row space.
        var clickedRowIndex = ListBoxItemsInternal.IndexOf(listBoxItem);
        if (clickedRowIndex < 0)
        {
            return;
        }

        var clickedItem = listBoxItem.DataObject;
        ListBoxItem clickedRow = listBoxItem;

        // Check if modifier keys are pressed (only for mouse/pointer input)
        bool isCtrlDown = false;
        bool isShiftDown = false;

#if !FRB
        // Use the same pattern as KeyCombo and TextBox - check KeyboardsForUiControl.
        // If the list is empty, no modifiers are detected (consistent with the rest of Gum's keyboard input handling).
        // KeyboardsForUiControl is typed List<IInputReceiverKeyboard>; outside FRB the modifier-key
        // properties below are Gum.Forms.Input.Keys, so the shared interface overloads apply.
        var keyboards = FrameworkElement.KeyboardsForUiControl;
        foreach (var keyboard in keyboards)
        {
            if (keyboard.KeyDown(ToggleSelectionModifierKey) || keyboard.KeyDown(AlternateToggleSelectionModifierKey))
            {
                isCtrlDown = true;
            }
            if (keyboard.KeyDown(RangeSelectionModifierKey) || keyboard.KeyDown(AlternateRangeSelectionModifierKey))
            {
                isShiftDown = true;
            }
        }
#endif

        var args = new SelectionChangedEventArgs();

        // Mutate the row-identity selection set directly - it has no change notification, so no
        // suppression is needed around it (unlike selectedItemsCollection below). Operating on the
        // clicked ROW rather than its DataObject value means two rows sharing a value can be
        // selected/toggled independently (issue #3509).
        switch (SelectionMode)
        {
            case SelectionMode.Single:
                SelectOnlyClickedRow();
                break;

            case SelectionMode.Multiple:
                ToggleClickedRow();
                break;

            case SelectionMode.Extended:
                if (isCtrlDown)
                {
                    ToggleClickedRow();
                }
                else if (isShiftDown)
                {
                    // Shift+Click: Select range from anchor to clicked row
                    if (_selection.Count > 0)
                    {
                        var anchorRow = _selection.SelectedRows[0];
                        // Range is computed in ListBoxItem-row space so non-ListBoxItem visuals
                        // don't shift or corrupt it (issue #556). Resolving the anchor's row index
                        // by row reference (not by its data value) keeps this correct even when the
                        // anchor's value is duplicated elsewhere in Items (issue #3509).
                        var anchorRowIndex = ListBoxItemsInternal.IndexOf(anchorRow);

                        if (anchorRowIndex >= 0)
                        {
                            var minIndex = System.Math.Min(anchorRowIndex, clickedRowIndex);
                            var maxIndex = System.Math.Max(anchorRowIndex, clickedRowIndex);

                            // Select all enabled rows in range
                            for (int i = minIndex; i <= maxIndex; i++)
                            {
                                if (i < ListBoxItemsInternal.Count && ListBoxItemsInternal[i].IsEnabled)
                                {
                                    var rowInRange = ListBoxItemsInternal[i];
                                    if (_selection.Add(rowInRange))
                                    {
                                        args.AddedItems.Add(rowInRange.DataObject);
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        // No anchor, just select the clicked row
                        _selection.Add(listBoxItem);
                        args.AddedItems.Add(clickedItem);
                    }
                }
                else
                {
                    SelectOnlyClickedRow();
                }
                break;
        }

        void SelectOnlyClickedRow()
        {
            foreach (var row in _selection.SelectedRows)
            {
                if (row != clickedRow)
                {
                    args.RemovedItems.Add(row.DataObject);
                }
            }
            _selection.SelectOnly(clickedRow);
            args.AddedItems.Add(clickedItem);
        }

        void ToggleClickedRow()
        {
            if (_selection.Toggle(clickedRow))
            {
                args.AddedItems.Add(clickedItem);
            }
            else
            {
                args.RemovedItems.Add(clickedItem);
            }
        }

        RebuildSelectedItemsCollectionFromRows();

        // Sync IsSelected state for all ListBoxItems. Skip raising SelectionChanged
        // from inside the sync — this handler already raises it below with the same
        // added/removed items, so letting Sync raise too would double-fire the event
        // on every click that changes the selection (issue #2942).
        SyncIsSelectedFromSelectedItems(raiseSelectionChanged: false);

        // Fire SelectionChanged event
        if (args.AddedItems.Count > 0 || args.RemovedItems.Count > 0)
        {
            SelectionChanged?.Invoke(this, args);
        }

        PushSelectionIfChanged();
    }

    private void HandleItemFocused(object? sender, EventArgs e)
    {
        OnItemFocused(sender, EventArgs.Empty);
    }

    private void HandleListBoxItemClicked(object? sender, EventArgs e)
    {
        OnItemClicked(sender, EventArgs.Empty);
    }

    private void HandleListBoxItemPushed(object? sender, EventArgs e)
    {
        OnItemPushed(sender, EventArgs.Empty);
    }

    private void HandleListBoxItemDragging(object? sender, EventArgs e)
    {
        if (sender == null || DragDropReorderMode == DragDropReorderMode.NoReorder) return;

        var visual = (InteractiveGue)sender;

        var index = visual.Parent!.Children.IndexOf(visual);

        var cursor = FrameworkElement.MainCursor;

        // are we still over the same item?
        var isOverSameItem = visual.HasCursorOver(cursor);

        if(!isOverSameItem && this.Visual.HasCursorOver(cursor))
        {
            // see if we're over any of the other children. If so, we should drop the item there:
            // we want to start at the current index and go "out" to increase the chances of finding it soon

            var childrenCount = visual.Parent.Children.Count;

            // The bounds check here is just for sanity's sake, but it should early-out sooner
            for (int i = 1; i < childrenCount; i++)
            {
                var isAboveTop = index - i < 0;
                var isBelowBottom = index + i >= childrenCount;

                if(isAboveTop && isBelowBottom)
                {
                    break;
                }
                if(!isAboveTop)
                {
                    var itemAbove = visual.Parent.Children[index - i] as InteractiveGue;
                    var isOver = itemAbove != null && itemAbove.HasCursorOver(cursor);
                    if(isOver)
                    {
                        // swap the items:
                        MoveItem(index, index - i);
                        // do we also need to change Items and ListBoxItems?

                        break;
                    }
                }

                if(!isBelowBottom)
                {
                    var itemBelow = visual.Parent.Children[index + i] as InteractiveGue;
                    var isOver = itemBelow != null && itemBelow.HasCursorOver(cursor);
                    if (isOver)
                    {
                        // swap the items:
                        MoveItem(index, index + i);

                        break;
                    }
                }

                void MoveItem(int oldIndex, int newIndex)
                {
                    // oldIndex/newIndex are InnerPanel.Children indices. A decoration occupies a
                    // panel slot but is in neither Items nor ListBoxItemsInternal, so translate to
                    // each space rather than assuming the three align. See issue #3305.
                    var draggedListBoxItem = visual.FormsControlAsObject as ListBoxItem;
                    var targetListBoxItem =
                        (visual.Parent.Children[newIndex] as InteractiveGue)?.FormsControlAsObject as ListBoxItem;

                    // Dropping onto a decoration (or any non-row visual) is not a reorder; ignore it.
                    if (draggedListBoxItem == null || targetListBoxItem == null)
                    {
                        return;
                    }

                    int itemsOld = Items.IndexOf(draggedListBoxItem.DataObject);
                    int itemsNew = Items.IndexOf(targetListBoxItem.DataObject);
                    if (itemsOld < 0 || itemsNew < 0)
                    {
                        return;
                    }

                    var item = Items[itemsOld];

                    _suppressCollectionChangedToBase = true;
                    try
                    {
                        Items.RemoveAt(itemsOld);
                        Items.Insert(itemsNew, item);
                    }
                    finally
                    {
                        _suppressCollectionChangedToBase = false;
                    }

                    var isBound = this.PropertyRegistry.GetBindingExpression(nameof(Items)) != null;
                    if (Items is not INotifyCollectionChanged || !isBound)
                    {
                        // Row-space positions for ListBoxItemsInternal, computed against the
                        // pre-move panel (decorations excluded). See issue #3305.
                        int rowOld = CountListBoxItemsInPanelBefore(oldIndex);
                        int rowNew = CountListBoxItemsInPanelBefore(newIndex);

                        // The panel move stays in panel space - both indices are panel indices.
                        IsMovingInnerPanelChildInternally = true;
                        try
                        {
                            visual.Parent.Children.Move(oldIndex, newIndex);
                        }
                        finally
                        {
                            IsMovingInnerPanelChildInternally = false;
                        }
                        var itemToMove = ListBoxItemsInternal[rowOld];

                        var listBoxItemReplaced = ListBoxItemsInternal[rowNew];
                        // This probably got highlighted by the cursor when dragging over it, so let's
                        // unhighlight it so it doesn't flicker:
                        listBoxItemReplaced.IsHighlighted = false;

                        ListBoxItemsInternal.RemoveAt(rowOld);
                        ListBoxItemsInternal.Insert(rowNew, itemToMove);

                        // The moved item visual carried its anchor; reposition any decorations so
                        // they stay adjacent to their anchor items. See issue #3305.
                        ReconcileDecorations();
                    }

                }
            }
        }
    }

    #endregion

    #region Reference resolution helpers (issue #556)

    // Items, ListBoxItemsInternal, and InnerPanel.Children are three different index spaces that
    // only line up when every Items entry maps 1:1 to a ListBoxItem. A non-ListBoxItem visual mixed
    // into the list breaks that alignment, so selection/sync/nav resolve by reference through these
    // helpers instead of cross-indexing the collections.

    /// <summary>
    /// Returns the index in ListBoxItemsInternal (row space) of the row whose backing data object
    /// matches <paramref name="data"/>, or -1. SelectedIndex is an Items-space index and must not be
    /// used to index ListBoxItemsInternal when non-ListBoxItem visuals are present.
    /// </summary>
    private int GetRowIndexForData(object? data) =>
        ItemSelection<ListBoxItem>.IndexOfData(ListBoxItemsInternal, data);

    /// <summary>
    /// Returns the ListBoxItem whose backing data object matches <paramref name="data"/>, or null.
    /// </summary>
    private ListBoxItem? GetListBoxItemForData(object? data)
    {
        var row = GetRowIndexForData(data);
        return row >= 0 ? ListBoxItemsInternal[row] : null;
    }

    /// <summary>
    /// Counts the ListBoxItems among InnerPanel.Children before <paramref name="panelIndex"/>.
    /// Translates an InnerPanel index (which may include non-ListBoxItem visuals) into the matching
    /// ListBoxItemsInternal insert position.
    /// </summary>
    private int CountListBoxItemsInPanelBefore(int panelIndex)
    {
        var children = InnerPanel?.Children;
        if (children == null)
        {
            return 0;
        }
        int limit = System.Math.Min(panelIndex, children.Count);
        int count = 0;
        for (int i = 0; i < limit; i++)
        {
            if ((children[i] as InteractiveGue)?.FormsControlAsObject is ListBoxItem)
            {
                count++;
            }
        }
        return count;
    }

    #endregion

    #region Row-identity selection helpers (issue #3509)

    // GetRowIndexForData/GetListBoxItemForData (above) resolve a row by data-object equality, which
    // collapses every row sharing a value into one match. These helpers instead resolve by pure
    // position - counting panel slots via GetPanelIndexForItemIndex/GetItemIndexForPanelIndex - so a
    // specific row/index round-trips exactly even when its data value is duplicated elsewhere in
    // Items.

    /// <summary>
    /// Returns the ListBoxItem row at the given Items-space index, or null if there is no row there
    /// (for example the index refers to a non-ListBoxItem visual, issue #556).
    /// </summary>
    private ListBoxItem? GetRowForItemsIndex(int itemsIndex)
    {
        if (itemsIndex < 0 || InnerPanel == null)
        {
            return null;
        }
        int panelIndex = GetPanelIndexForItemIndex(itemsIndex);
        var children = InnerPanel.Children;
        if (panelIndex < 0 || panelIndex >= children.Count)
        {
            return null;
        }
        return (children[panelIndex] as InteractiveGue)?.FormsControlAsObject as ListBoxItem;
    }

    /// <summary>
    /// Returns the Items-space index of the given row, resolved by the row's own Visual position
    /// rather than by searching Items for a matching data value.
    /// </summary>
    private int GetItemsIndexForRow(ListBoxItem row)
    {
        if (InnerPanel == null)
        {
            return -1;
        }
        int panelIndex = InnerPanel.Children.IndexOf(row.Visual);
        if (panelIndex < 0)
        {
            return -1;
        }
        return GetItemIndexForPanelIndex(panelIndex);
    }

    /// <summary>
    /// Replaces the row-identity selection set and re-projects selectedItemsCollection from it.
    /// </summary>
    private void ReplaceSelectedRows(List<ListBoxItem> rows)
    {
        _selection.Replace(rows);
        RebuildSelectedItemsCollectionFromRows();
    }

    /// <summary>
    /// Rebuilds selectedItemsCollection as a dedup-by-value projection of the current row-identity
    /// selection set (_selection), preserving first-appearance order. Two rows sharing a
    /// value contribute a single entry - selectedItemsCollection is a set of data objects, so a true
    /// duplicate entry would just reintroduce the same by-value ambiguity one layer up (issue
    /// #3509). Call this after mutating _selection directly.
    /// </summary>
    private void RebuildSelectedItemsCollectionFromRows()
    {
        bool wasSuppressed = _suppressSelectionSync;
        _suppressSelectionSync = true;
        try
        {
            _selection.ProjectSelectedData(selectedItemsCollection);
        }
        finally
        {
            _suppressSelectionSync = wasSuppressed;
        }
    }

    #endregion

    #region Selection Synchronization

    /// <summary>
    /// Synchronizes the IsSelected state of all ListBoxItems based on the SelectedItems collection.
    /// </summary>
    private void SyncIsSelectedFromSelectedItems(bool raiseSelectionChanged = true)
    {
        if (_suppressSelectionSync)
        {
            return;
        }

        _suppressSelectionSync = true;

        var selectionChangedArgs = new SelectionChangedEventArgs();
        try
        {
            // Resolve selected-ness by row identity, not by data-object equality (issue #3509) -
            // two rows can share a value without both showing as selected together.
            _selection.SyncIsSelected(ListBoxItemsInternal, selectionChangedArgs.AddedItems, selectionChangedArgs.RemovedItems);
        }
        finally
        {
            _suppressSelectionSync = false;
        }

        // Fire SelectionChanged event if there were changes
        if (raiseSelectionChanged &&
            (selectionChangedArgs.AddedItems.Count > 0 || selectionChangedArgs.RemovedItems.Count > 0))
        {
            SelectionChanged?.Invoke(this, selectionChangedArgs);
        }
    }

    /// <summary>
    /// Handles changes to the SelectedItems collection and synchronizes the IsSelected state of ListBoxItems.
    /// </summary>
    private void HandleSelectedItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_suppressSelectionSync)
        {
            return;
        }

        _suppressSelectionSync = true;

        var selectionChangedArgs = new SelectionChangedEventArgs();
        try
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    if (e.NewItems != null)
                    {
                        foreach (var item in e.NewItems)
                        {
                            // A bare value can't disambiguate which of several duplicate-valued rows to
                            // affect - resolve to a single (first-match) row, same inherent limitation as
                            // SelectedObject (issue #3509).
                            var listBoxItem = GetListBoxItemForData(item);
                            if (listBoxItem != null && _selection.Add(listBoxItem))
                            {
                                listBoxItem.IsSelected = true;
                                selectionChangedArgs.AddedItems.Add(item);
                            }
                        }
                    }
                    break;

                case NotifyCollectionChangedAction.Remove:
                    if (e.OldItems != null)
                    {
                        foreach (var item in e.OldItems)
                        {
                            var listBoxItem = GetListBoxItemForData(item);
                            if (listBoxItem != null && _selection.Remove(listBoxItem))
                            {
                                listBoxItem.IsSelected = false;
                                selectionChangedArgs.RemovedItems.Add(item);
                            }
                        }
                    }
                    break;

                case NotifyCollectionChangedAction.Reset:
                    // Deselect all items
                    _selection.Clear();
                    for (int i = 0; i < ListBoxItemsInternal.Count; i++)
                    {
                        var listBoxItem = ListBoxItemsInternal[i];
                        if (listBoxItem.IsSelected)
                        {
                            listBoxItem.IsSelected = false;
                            selectionChangedArgs.RemovedItems.Add(listBoxItem.DataObject);
                        }
                    }
                    break;

                case NotifyCollectionChangedAction.Replace:
                    if (e.OldItems != null)
                    {
                        foreach (var item in e.OldItems)
                        {
                            var listBoxItem = GetListBoxItemForData(item);
                            if (listBoxItem != null && _selection.Remove(listBoxItem))
                            {
                                listBoxItem.IsSelected = false;
                                selectionChangedArgs.RemovedItems.Add(item);
                            }
                        }
                    }
                    if (e.NewItems != null)
                    {
                        foreach (var item in e.NewItems)
                        {
                            var listBoxItem = GetListBoxItemForData(item);
                            if (listBoxItem != null && _selection.Add(listBoxItem))
                            {
                                listBoxItem.IsSelected = true;
                                selectionChangedArgs.AddedItems.Add(item);
                            }
                        }
                    }
                    break;
            }
        }
        finally
        {
            _suppressSelectionSync = false;
        }

        // Fire SelectionChanged event if there were changes
        if (selectionChangedArgs.AddedItems.Count > 0 || selectionChangedArgs.RemovedItems.Count > 0)
        {
            SelectionChanged?.Invoke(this, selectionChangedArgs);
            PushSelectionIfChanged();
        }
    }

    #endregion

    #region Collection Changed

    bool _suppressCollectionChangedToBase = false;
    bool _isAddingFromItemsCollection = false;
    protected override void HandleItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if(_suppressCollectionChangedToBase == false)
        {
            // Every row the panel gains while Items changes (Add, Replace, Reset rebuild) was made for an
            // item already in Items, so none of them is added back to Items as a self-backed row.
            _isAddingFromItemsCollection = true;
            try
            {
                base.HandleItemsCollectionChanged(sender, e);
            }
            finally
            {
                _isAddingFromItemsCollection = false;
            }
        }

        // Handle removal of selected items from the Items collection. HandleCollectionItemRemoved
        // (row-exact, no value ambiguity) already dropped the removed row from _selection
        // during base.HandleItemsCollectionChanged above if it was selected - re-project
        // selectedItemsCollection from the now-correct row set rather than removing by the removed
        // VALUE, which could drop the wrong occurrence's entry when a value is duplicated (issue
        // #3509).
        if (e.Action == NotifyCollectionChangedAction.Remove && e.OldItems != null)
        {
            RebuildSelectedItemsCollectionFromRows();
        }
        else if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            // Clear all selections when Items is reset
            _selection.Clear();
            bool wasSuppressed = _suppressSelectionSync;
            _suppressSelectionSync = true;
            try
            {
                selectedItemsCollection.Clear();
            }
            finally
            {
                _suppressSelectionSync = wasSuppressed;
            }
        }

        ApplyDeferredSelectedIndex();

        // Any Items edit can move the selected row (an Insert or Move above it shifts it without a
        // selection change), so check the selection after every action (#7849).
        PushSelectionIfChanged();
    }

    protected override void HandleCollectionItemMoved(int oldIndex, int newIndex)
    {
        var itemToMove = ListBoxItemsInternal[oldIndex];

        ListBoxItemsInternal.RemoveAt(oldIndex);
        ListBoxItemsInternal.Insert(newIndex, itemToMove);

        // Selection is tracked by row reference (_selection), not by index, so a row
        // being moved never needs its selected-ness reassigned here - it's still the same row
        // object regardless of where it now sits (issue #3509; this used to compare against the
        // SelectedIndex getter, which itself resolved the wrong occurrence when values repeated).
    }

    protected override void HandleInnerPanelChildMovedExternally(int newPanelIndex)
    {
        // Only a row that is its own backing object (issue #556) is synced: it exists in Items
        // only to mirror the panel. A row backed by other data follows Items, which the caller
        // owns, so a direct panel move leaves both collections as they were.
        if ((InnerPanel?.Children[newPanelIndex] as InteractiveGue)?.FormsControlAsObject
                is not ListBoxItem moved
            || !ReferenceEquals(moved.DataObject, moved)
            || !Items.Contains(moved))
        {
            return;
        }

        ListBoxItemsInternal.Remove(moved);
        int newRow = CountListBoxItemsInPanelBefore(newPanelIndex);
        ListBoxItemsInternal.Insert(newRow, moved);

        _suppressCollectionChangedToBase = true;
        try
        {
            int oldItemsIndex = Items.IndexOf(moved);
            Items.RemoveAt(oldItemsIndex);
            int newItemsIndex = oldItemsIndex;
            if (newRow > 0)
            {
                newItemsIndex = Items.IndexOf(ListBoxItemsInternal[newRow - 1].DataObject) + 1;
            }
            else if (ListBoxItemsInternal.Count > 1)
            {
                newItemsIndex = System.Math.Max(0, Items.IndexOf(ListBoxItemsInternal[1].DataObject));
            }
            Items.Insert(newItemsIndex, moved);
        }
        finally
        {
            _suppressCollectionChangedToBase = false;
        }
    }

    protected override void HandleCollectionNewItemCreated(FrameworkElement newItem, int newItemIndex)
    {
        if (newItem is ListBoxItem listBoxItem)
        {
            // newItemIndex is the InnerPanel.Children index, which may include non-ListBoxItem
            // visuals (issue #556). Translate it to the matching ListBoxItemsInternal position so a
            // ListBoxItem added after a non-ListBoxItem doesn't insert at an out-of-range index.
            var internalIndex = CountListBoxItemsInPanelBefore(newItemIndex);
            ListBoxItemsInternal.Insert(internalIndex, listBoxItem);
            listBoxItem.AssignListBoxEvents(
                HandleItemSelected,
                HandleItemFocused,
                HandleListBoxItemPushed,
                HandleListBoxItemClicked,
                HandleListBoxItemDragging);
            if(this.IsEnabled == false)
            {
                // so this appears disabled:
                newItem.UpdateState();
            }

            if (!_isAddingFromItemsCollection && !Items.Contains(listBoxItem))
            {
                // Directly-added ListBoxItem is its own backing object in Items (issue #556).
                listBoxItem.DataObject = listBoxItem;
                Items.Insert(newItemIndex, listBoxItem);
            }
        }
    }


    /// <summary>
    /// Removes the ListBoxItem corresponding to a removed visual from ListBoxItemsInternal.
    /// </summary>
    /// <param name="indexToRemoveFrom">The InnerPanel.Children index the visual was removed from. Unused; kept for the base contract.</param>
    /// <param name="removedItem">The FrameworkElement whose visual was removed.</param>
    protected override void HandleCollectionItemRemoved(int indexToRemoveFrom, FrameworkElement removedItem)
    {
        // Remove by reference, not by index (issue #556). The InnerPanel index can include
        // non-ListBoxItem visuals, and removedItem may itself be a non-ListBoxItem (e.g. a Button)
        // that was never in ListBoxItemsInternal — in which case there is nothing to remove. This
        // supersedes the bounds-check band-aid from #1380, which could remove the wrong row.
        if (removedItem is ListBoxItem listBoxItem)
        {
            ListBoxItemsInternal.Remove(listBoxItem);

            // Row-exact - always the correct occurrence even when the row's value is duplicated
            // elsewhere in Items (issue #3509).
            _selection.HandleRowRemoved(listBoxItem);
        }
    }

    /// <inheritdoc/>
    protected override void HandleCollectionItemsRemoved()
    {
        if (!_selection.HasRemovedSelection)
        {
            return;
        }

        // A removed row that was selected is a selection change: this covers an item removed from
        // Items, Items cleared or replaced, and rows discarded by a template change. Reporting it
        // lets listeners (such as a ComboBox showing the selected item's text) react, and keeps
        // SelectedItems from describing rows that no longer exist.
        var args = new SelectionChangedEventArgs();
        _selection.TakeRemovedSelection(args.RemovedItems);

        RebuildSelectedItemsCollectionFromRows();

        SelectionChanged?.Invoke(this, args);

        PushSelectionIfChanged();
    }

    protected override void HandleCollectionReset()
    {
        ListBoxItemsInternal.Clear();
    }

    protected override void HandleCollectionReplace(int index)
    {
        // index is an InnerPanel.Children index that may include non-ListBoxItem visuals (issue
        // #556). This path is only reached when InnerPanel.Children is replaced directly; guard the
        // bounds so a mismatch between the collections can't throw.
        if (Items != null && index >= 0 && index < ListBoxItemsInternal.Count && index < Items.Count)
        {
            ListBoxItemsInternal[index].UpdateToObject(Items[index]);
        }
    }


    #endregion

    void OnItemFocused(object? sender, EventArgs args)
    {
        for (int i = 0; i < ListBoxItemsInternal.Count; i++)
        {
            var listBoxItem = ListBoxItemsInternal[i];
            if (listBoxItem != sender && listBoxItem.IsFocused)
            {
                listBoxItem.IsFocused = false;
            }
        }
    }

    #region Scroll Item into view

    /// <summary>
    /// Scrolls the ListBox so that the argument item is in view. The amount of scrolling depends on the scrollIntoViewStyle argument.
    /// </summary>
    /// <param name="item">The item to scroll into view.</param>
    /// <param name="scrollIntoViewStyle">The desired location of the item after scrolling.</param>
    public void ScrollIntoView(object item, ScrollIntoViewStyle scrollIntoViewStyle = ScrollIntoViewStyle.BringIntoView)
    {
        var itemIndex = Items.IndexOf(item);

        ScrollIndexIntoView(itemIndex, scrollIntoViewStyle);
    }

    /// <summary>
    /// Scrolls the ListBox so that the item at the argument index is in view. The amount of scrolling depends on the scrollIntoViewStyle argument.
    /// </summary>
    /// <param name="itemIndex">The index of the item to scroll into view.</param>
    /// <param name="scrollIntoViewStyle">The desired location of the item after scrolling.</param>
    public void ScrollIndexIntoView(int itemIndex, ScrollIntoViewStyle scrollIntoViewStyle = ScrollIntoViewStyle.BringIntoView)
    {
        if (itemIndex != -1)
        {
            // itemIndex is a genuine Items-space index, so it can be resolved directly by position
            // (GetRowForItemsIndex) - no need to round-trip through the item's data value, which
            // would be ambiguous when that value is duplicated elsewhere in Items (issue #3509).
            var visual = GetRowForItemsIndex(itemIndex);
            if (visual == null)
            {
                return;
            }

            // Layout is deferred while a list box is invisible (or inside an invisible parent), so its
            // rows still sit at Y = 0 and every row looks "below the view". Scrolling now would jump to
            // the maximum (#6643). Remember the request (the latest wins) and apply it once shown.
            if (!Visual.AbsoluteVisible)
            {
                _pendingScrollRow = visual;
                _pendingScrollStyle = scrollIntoViewStyle;
                return;
            }

            _pendingScrollRow = null;

            var visualAsIpso = (IPositionedSizedObject)visual.Visual;
            var visualTop = visualAsIpso.Y;
            var visualBottom = visualAsIpso.Y + visualAsIpso.Height;

            var viewTop = -InnerPanel.Y;
            var viewBottom = -InnerPanel.Y + ClipContainer.AbsoluteHeight;

            float amountToScroll = 0;
            switch (scrollIntoViewStyle)
            {
                case ScrollIntoViewStyle.BringIntoView:
                    BringRowIntoView(visual.Visual);
                    break;
                case ScrollIntoViewStyle.Top:
                    amountToScroll = visualTop - viewTop;
                    if (verticalScrollBar != null)
                    {
                        verticalScrollBar.Value += amountToScroll;
                    }
                    break;
                case ScrollIntoViewStyle.Center:

                    var viewHeight = visualAsIpso.Height;

                    var desiredViewTop = viewHeight / 2.0f + visualTop - ClipContainer.AbsoluteHeight / 2;

                    amountToScroll = desiredViewTop - viewTop;
                    if (verticalScrollBar != null)
                    {
                        verticalScrollBar.Value += amountToScroll;
                    }
                    break;
                case ScrollIntoViewStyle.Bottom:
                    amountToScroll = visualBottom - viewBottom;
                    if (verticalScrollBar != null)
                    {
                        double target = verticalScrollBar.Value + amountToScroll;
                        // Rounding down would cut off the row's bottom, so round up whichever way the view moves.
                        verticalScrollBar.Value = SnapVerticalScrollValue(target, double.NegativeInfinity, roundToNearest: false);
                    }
                    break;
            }
        }
    }

    private ListBoxItem? _pendingScrollRow;
    private ScrollIntoViewStyle _pendingScrollStyle;

    /// <summary>
    /// Performs a scroll-into-view that was requested while this list box was not visible. Does nothing
    /// if there is no pending request, the list box is still not visible, or the row was removed.
    /// </summary>
    internal void ApplyPendingScrollIntoView()
    {
        ListBoxItem? row = _pendingScrollRow;
        if (row == null || !Visual.AbsoluteVisible)
        {
            return;
        }

        _pendingScrollRow = null;
        if (ListBoxItemsInternal.Contains(row))
        {
            ScrollIndexIntoView(GetItemsIndexForRow(row), _pendingScrollStyle);
        }
    }

    private InteractiveGue? _layoutResumedVisual;

    private void HandleVisualLayoutResumed(object? sender, EventArgs e) => ApplyPendingScrollIntoView();

    // Reparenting under a visible parent lays the list box out without resuming anything.
    private void HandleVisualParentChanged(object? sender, GraphicalUiElement.ParentChangedEventArgs e) =>
        ApplyPendingScrollIntoView();

    #endregion

    public override void UpdateState()
    {
        var category = "ListBoxCategoryState";
        if (IsEnabled == false)
        {
            if (IsFocused)
            {
                Visual.SetProperty(category, DisabledFocusedStateName);
            }
            else
            {
                Visual.SetProperty(category, DisabledStateName);
            }
        }
        else if (IsFocused)
        {
            Visual.SetProperty(category, FocusedStateName);
        }
        else
        {
            Visual.SetProperty(category, EnabledStateName);
        }

        // The default state may update the visibility of the scroll bar. Whenever setting the state
        // we should forcefully apply the list box visibility:
        base.UpdateVerticalScrollBarValues();
    }

    /// <summary>
    /// Shows the argument popup using the argument listBoxParent to determine its destination layer.
    /// </summary>
    /// <param name="popup">The popup to show, for example a dropdown from a ComboBox or MenuItem</param>
    /// <param name="listBoxParent">The parent visual, which would be something like the ComboBox.Visual</param>
    /// <param name="forceAbsoluteSize">Whether to force the popup to have absolute WidthUnits and HeightUnits.</param>
    public static void ShowPopupListBox(ScrollViewer popup, GraphicalUiElement listBoxParent, bool forceAbsoluteSize = true) =>
        ShowPopupListBox(popup, listBoxParent, forceAbsoluteSize, ownFollowers: null);

    // ownFollowers: popups that belong on top of this one, in draw order (a MenuItem's open nested
    // submenus). When exactly these follow the popup in its root, it is already in place.
    internal static void ShowPopupListBox(ScrollViewer popup, GraphicalUiElement listBoxParent, bool forceAbsoluteSize,
        IReadOnlyList<GraphicalUiElement>? ownFollowers)
    {
        popup.IsVisible = true;
        // this thing is going to be in front of everything:
        popup.Visual.Z = float.PositiveInfinity;



        // and apply the absolutes:
        popup.Visual.XUnits = GeneralUnitType.PixelsFromSmall;
        popup.Visual.YUnits = GeneralUnitType.PixelsFromSmall;
        if(forceAbsoluteSize)
        {
            popup.Visual.WidthUnits = DimensionUnitType.Absolute;
            popup.Visual.HeightUnits = DimensionUnitType.Absolute;
        }

        // let's just make sure it's removed
        // don't remove from managers. Doing so
        // resets the binding on the ListBox which 
        // we don't want!
        //popup.Visual.RemoveFromManagers();
#if FRB
        popup.Visual.Parent = null;
#endif
        var layerToAddListBoxTo = GetLayerToAddTo(listBoxParent);

#if FRB
        // just in case:
        if(popup.Visual.Managers != null)
        {
            // don't do this, it can clear binding:
            //popup.Visual.RemoveFromManagers();
            GraphicalUiElement.RemoveRenderableFromManagers?.Invoke(popup.Visual, popup.Visual.Managers);
            popup.Visual.ClearManagers();
            GuiManager.RemoveWindow(popup.Visual);
        }
        popup.Visual.AddToManagers(listBoxParent.EffectiveManagers,
            layerToAddListBoxTo);

        var rootParent = popup.Visual.GetParentRoot();

        var parent = listBoxParent.Parent as IWindow;
        var isDominant = false;
        while(parent != null)
        {
            if(GuiManager.DominantWindows.Contains(parent))
            {
                isDominant = true;
                break;
            }

            parent = parent.Parent;
        }

        if(isDominant)
        {
            GuiManager.AddDominantWindow(popup.Visual);
        }

#else
        GraphicalUiElement targetRoot = GetPopupTargetRoot(listBoxParent);

        // A popup already drawn over every other one, apart from its own followers, stays where it is:
        // taking it out and adding it back would lay out all of its rows twice (#6757, #6762).
        var targetChildren = targetRoot.Children;
        if (!IsAlreadyOnTop(popup.Visual, targetRoot, ownFollowers))
        {
            // Detaching hides the popup for a moment, which takes its focus away (#6934). The caller only
            // moved it, so give the focus back.
            PopupFocusSnapshot focus = PopupFocusSnapshot.Capture(popup);

            popup.Visual.Parent = null;
            targetChildren.Add(popup.Visual);

            focus.Restore(popup);
        }

        // Reposition after resolving and parenting to the target root, so the clamp reflects
        // that root's bounds (e.g. a per-camera viewport) rather than the global canvas.
        popup.RepositionToKeepInScreen(targetRoot);

#endif


    }

#if !FRB
    /// <summary>
    /// The root a popup opened from <paramref name="listBoxParent"/> is parented under, and clamped to:
    /// the modal root when the parent is in it, otherwise the popup root.
    /// </summary>
    internal static GraphicalUiElement GetPopupTargetRoot(GraphicalUiElement listBoxParent)
    {
        var resolved = GraphicalUiElement.ResolvePopupRoots?.Invoke(listBoxParent);
        if (resolved is { } custom)
        {
            // A custom root shows popups as PopupRoot and ModalRoot do, so bindings under it run (#8585).
            custom.popup.KeepsBindingsOfChildrenLive = true;
            custom.modal.KeepsBindingsOfChildrenLive = true;
        }
        var (popupRoot, modalRoot) = resolved ?? (FrameworkElement.PopupRoot, FrameworkElement.ModalRoot);

        return listBoxParent.GetTopParent() == modalRoot ? modalRoot : popupRoot;
    }

    /// <summary>
    /// The focus and scroll of a popup that a library operation is about to detach and re-attach. Hiding it
    /// for a moment takes its focus away (#6934), so <see cref="Restore"/> gives it back. Focusing a row
    /// scrolls it into view, but a restore is not navigation, so the scroll is put back too.
    /// </summary>
    internal readonly struct PopupFocusSnapshot
    {
        private readonly bool _hadFocus;
        private readonly bool _hadItemFocus;
        private readonly double _scroll;

        private PopupFocusSnapshot(bool hadFocus, bool hadItemFocus, double scroll)
        {
            _hadFocus = hadFocus;
            _hadItemFocus = hadItemFocus;
            _scroll = scroll;
        }

        public static PopupFocusSnapshot Capture(ScrollViewer popup) => new PopupFocusSnapshot(
            popup.IsFocused,
            popup is ListBox listBox ? listBox.DoListItemsHaveFocus : popup.DoItemsHaveFocus,
            popup.VerticalScrollBarValue);

        public void Restore(ScrollViewer popup)
        {
            if (!_hadFocus)
            {
                return;
            }

            if (!popup.IsFocused)
            {
                popup.IsFocused = true;
                if (popup is ListBox listBox)
                {
                    listBox.DoListItemsHaveFocus = _hadItemFocus;
                }
                else
                {
                    popup.DoItemsHaveFocus = _hadItemFocus;
                }
            }

            popup.VerticalScrollBarValue = _scroll;
        }
    }

    private static bool IsAlreadyOnTop(GraphicalUiElement popupVisual, GraphicalUiElement targetRoot,
        IReadOnlyList<GraphicalUiElement>? ownFollowers)
    {
        if (popupVisual.Parent != targetRoot)
        {
            return false;
        }
        var children = targetRoot.Children;
        int followerCount = ownFollowers?.Count ?? 0;
        int popupIndex = children.Count - 1 - followerCount;
        if (popupIndex < 0 || children[popupIndex] != popupVisual)
        {
            return false;
        }
        for (int i = 0; i < followerCount; i++)
        {
            if (children[popupIndex + 1 + i] != ownFollowers![i])
            {
                return false;
            }
        }
        return true;
    }
#endif

    private static Layer GetLayerToAddTo(GraphicalUiElement listBoxParent)
    {
        var managers = listBoxParent.Managers ?? ISystemManagers.Default;

        var layerToAddListBoxTo = managers.Renderer.MainLayer;

        var mainRoot = listBoxParent.ElementGueContainingThis ?? listBoxParent;

        // We need to loop up the parents to see if there is a layer that contains this:
        var parent = listBoxParent;
        while(parent != null)
        {
            foreach (var layer in managers.Renderer.Layers)
            {
                if (layer != layerToAddListBoxTo)
                {
                    if (layer.Renderables.Contains(parent) ||
                        (parent.RenderableComponent is IRenderableIpso parentRenderable && layer.Renderables.Contains(parentRenderable)))
                    {
                        layerToAddListBoxTo = layer;
                        break;
                    }
                }
            }

            parent = parent.Parent as GraphicalUiElement;
        }


        return layerToAddListBoxTo;
    }

    #region IInputReceiver Methods

    public override void OnFocusUpdate()
    {
#if !FRB
        // A disabled control can hold focus (AllowFocusWhenDisabled) or be disabled while its items have focus; it does not act on input.
        if (DoListItemsHaveFocus && !IsEnabled)
        {
            // skip input
        }
        else
#endif
        if (DoListItemsHaveFocus || IsComboBoxDropDown)
        {
            DoListItemFocusUpdate();
        }
        else
        {
            DoTopLevelFocusUpdate();
        }

#if !FRB
        base.HandleKeyboardFocusUpdate();
#endif

        RaiseFocusUpdate();
    }

    private void DoListItemFocusUpdate()
    {
        // NOTE: Gamepad and keyboard input always use single-selection behavior,
        // regardless of the SelectionMode property. Multi-select is only supported
        // via mouse/pointer input with modifier keys in Extended mode or click toggles in Multiple mode.

        var xboxGamepads = FrameworkElement.GamePadsForUiControl;


        for (int i = 0; i < xboxGamepads.Count; i++)
        {
            var gamepad = xboxGamepads[i];

            // A wrapping list and a ComboBox drop-down use every direction to step through the rows.
            Orientation? singleAxis = IsComboBoxDropDown || InnerPanel.WrapsChildren ? null : Orientation;
            RepositionDirections? direction = GetRepeatedGamepadDirection(gamepad, singleAxis, out bool leavesList);

            var pressedButton = (LoseListItemFocusOnPrimaryInput && gamepad.ButtonPushed(GamepadButton.A)) ||
                gamepad.ButtonPushed(GamepadButton.B);

            if (leavesList && !pressedButton)
            {
                // The same navigation the list uses at its top level for this direction.
                HandleGamepadNavigation(gamepad);
                if (!IsFocused)
                {
                    DoListItemsHaveFocus = false;
                }
            }
            else
            {
                DoListItemFocusUpdate(direction, pressedButton);
            }

            void RaiseIfPushedAndEnabled(GamepadButton button)
            {
                if (IsEnabled && gamepad.ButtonPushed(button))
                {
                    ControllerButtonPushed?.Invoke(button);
                }
            }

            RaiseIfPushedAndEnabled(GamepadButton.A);
            RaiseIfPushedAndEnabled(GamepadButton.B);
            RaiseIfPushedAndEnabled(GamepadButton.X);
            RaiseIfPushedAndEnabled(GamepadButton.Y);
            RaiseIfPushedAndEnabled(GamepadButton.Start);
            RaiseIfPushedAndEnabled(GamepadButton.Back);
            RaiseIfPushedAndEnabled(GamepadButton.DPadLeft);
            RaiseIfPushedAndEnabled(GamepadButton.DPadRight);

#if FRB
            RaiseIfPushedAndEnabled(Buttons.LeftStickAsDPadLeft);
            RaiseIfPushedAndEnabled(Buttons.LeftStickAsDPadRight);
#endif
        }
#if FRB

        var genericGamePads = GuiManager.GenericGamePadsForUiControl;

        for (int i = 0; i < genericGamePads.Count; i++)
        {
            var gamepad = genericGamePads[i];

            RepositionDirections? direction = null;

            if(gamepad.DPadRepeatRate(Xbox360GamePad.DPadDirection.Down) ||
                (gamepad.AnalogSticks.Length > 0 && gamepad.AnalogSticks[0].AsDPadPushedRepeatRate(Xbox360GamePad.DPadDirection.Down)))
            {
                direction = RepositionDirections.Down;
            }

            if (gamepad.DPadRepeatRate(Xbox360GamePad.DPadDirection.Right) ||
                (gamepad.AnalogSticks.Length > 0 && gamepad.AnalogSticks[0].AsDPadPushedRepeatRate(Xbox360GamePad.DPadDirection.Right)))
            {
                direction = RepositionDirections.Right;
            }

            if(gamepad.DPadRepeatRate(Xbox360GamePad.DPadDirection.Up) ||
                (gamepad.AnalogSticks.Length > 0 && gamepad.AnalogSticks[0].AsDPadPushedRepeatRate(Xbox360GamePad.DPadDirection.Up)))
            {
                direction = RepositionDirections.Up;
            }
            
            if(gamepad.DPadRepeatRate(Xbox360GamePad.DPadDirection.Left) ||
                (gamepad.AnalogSticks.Length > 0 && gamepad.AnalogSticks[0].AsDPadPushedRepeatRate(Xbox360GamePad.DPadDirection.Left)))
            {
                direction = RepositionDirections.Left;
            }

            var inputDevice = gamepad as IInputDevice;

            var pressedButton = 
                (LoseListItemFocusOnPrimaryInput && inputDevice.DefaultPrimaryActionInput.WasJustPressed) || 
                inputDevice.DefaultBackInput.WasJustPressed;

            DoListItemFocusUpdate(direction, pressedButton);

        }
#endif

#if !FRB

        foreach (var keyboard in KeyboardsForUiControl)
        {
            var pressedButton = false;
            foreach(var item in FrameworkElement.ClickCombos)
            {
                if(item.IsComboPushed())
                {
                    pressedButton = true;
                    break;
                }
            }

            RepositionDirections? direction = null;

            // Up/Down step every list. Left/Right additionally step a list that lays out horizontally or
            // wraps (not a ComboBox drop-down). A key the project configured for moving focus out of the
            // list (Left/RightKeyCombos) keeps that meaning.
            bool stepsOnLeftRight = !IsComboBoxDropDown &&
                (InnerPanel.WrapsChildren || InnerPanel.ChildrenLayout != Gum.Managers.ChildrenLayout.TopToBottomStack);

            // Keys.X references are fully qualified to Gum.Forms.Input.Keys so this block compiles
            // on every platform regardless of what the file-level `using Keys = ...` alias resolves
            // to. KeyTyped (pushed + repeat while held) replaces the old "KeyPushed OR KeysTyped.Contains"
            // two-step - same effective behavior, single call, works on the shared base interface.
            if (keyboard.KeyTyped(Gum.Forms.Input.Keys.Up) == true)
            {
                direction = RepositionDirections.Up;
            }
            if (keyboard.KeyTyped(Gum.Forms.Input.Keys.Down) == true)
            {
                direction = RepositionDirections.Down;
            }

            if (stepsOnLeftRight)
            {
                if (keyboard.KeyTyped(Gum.Forms.Input.Keys.Right) == true &&
                    !IsKeyComboConfigured(RightKeyCombos, Gum.Forms.Input.Keys.Right))
                {
                    direction = RepositionDirections.Right;
                }
                if (keyboard.KeyTyped(Gum.Forms.Input.Keys.Left) == true &&
                    !IsKeyComboConfigured(LeftKeyCombos, Gum.Forms.Input.Keys.Left))
                {
                    direction = RepositionDirections.Left;
                }
            }

            DoListItemFocusUpdate(direction, pressedButton);
        }

        base.HandleKeyboardFocusUpdate();
#endif



    }

#if !FRB
    private static bool IsKeyComboConfigured(List<KeyCombo> combos, Gum.Forms.Input.Keys key)
    {
        foreach (KeyCombo combo in combos)
        {
            if (combo.PushedKey == key)
            {
                return true;
            }
        }
        return false;
    }
#endif

    /// <summary>
    /// Set by a ComboBox for its popup list: called when Escape is pushed, returns whether the owner
    /// handled it (closed its open drop-down), which consumes the key.
    /// </summary>
    internal Func<bool>? EscapeHandler { get; set; }

    /// <inheritdoc/>
    public override void OnFocusUpdatePreview(RoutedEventArgs args)
    {
#if !FRB
        if (EscapeHandler != null)
        {
            foreach (var keyboard in FrameworkElement.KeyboardsForUiControl)
            {
                if (keyboard.KeyPushed(Gum.Forms.Input.Keys.Escape) && EscapeHandler())
                {
                    args.Handled = true;
                    return;
                }
            }
        }
#endif
        base.OnFocusUpdatePreview(args);
    }

    private int? GetListBoxIndexAt(float x, float y)
    {
        for (int i = 0; i < ListBoxItemsInternal.Count; i++)
        {
            ListBoxItem listBoxItem = ListBoxItemsInternal[i];
            var item = listBoxItem.Visual;
            if (item.Visible)
            {
                var widthHalf = item.AbsoluteWidth / 2.0f;
                var heightHalf = item.AbsoluteHeight / 2.0f;

                var absoluteX = item.GetAbsoluteCenterX();
                var absoluteY = item.GetAbsoluteCenterY();

                if (x > absoluteX - widthHalf && x < absoluteX + widthHalf &&
                    y > absoluteY - heightHalf && y < absoluteY + heightHalf)
                {
                    return i;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The additional offset to check when attempting to find a control when performing DPad navigation. This value is added
    /// to the InnerPanel's StackSpacing. Increasing this value is useful if objects in the ListBox are not of uniform size, but
    /// if the value is too large then navigation may skip rows or columns.
    /// </summary>
    public float AdditionalOffsetToCheckForDPadNavigation { get; set; } = 4;

    /// <summary>
    /// Raised when gamepad or keyboard confirm or back is pressed while the items have focus but no
    /// row is focused (nothing is selected). A ComboBox closes its drop-down on this.
    /// </summary>
    internal event EventHandler? ConfirmedWithoutFocusedRow;

    private int FindEnabledRow(int startRow, int step) =>
        ItemSelection<ListBoxItem>.FindEnabledRow(ListBoxItemsInternal, startRow, step);

    /// <summary>
    /// Moves the selection and focus one enabled row forward or backward, as the gamepad or keyboard
    /// does. Stays where it is at either end; with no current row, picks the first enabled row.
    /// </summary>
    internal void StepRowSelection(bool forward)
    {
        if (ListBoxItemsInternal.Count == 0)
        {
            return;
        }

        // Move through rows (ListBoxItem space) so non-ListBoxItem visuals are skipped and
        // ListBoxItemsInternal is never indexed by an Items-space index (issue #556). The
        // current row is resolved by focus, not by SelectedObject's value (issue #3509).
        int targetRow = _selection.GetStepTarget(ListBoxItemsInternal, forward);

        if (targetRow > -1)
        {
            SelectedIndex = GetItemsIndexForRow(ListBoxItemsInternal[targetRow]);
            ListBoxItemsInternal[targetRow].IsFocused = true;
        }
    }

    /// <summary>
    /// The row next to <paramref name="currentRow"/> in the direction (wrapping layouts), skipping
    /// disabled rows, or null when there is no enabled row that way.
    /// </summary>
    private int? GetEnabledListBoxIndexNextTo(int currentRow, RepositionDirections direction)
    {
        var offsetToCheck = InnerPanel.StackSpacing + AdditionalOffsetToCheckForDPadNavigation;
        int? index = currentRow;
        for (int attempts = 0; attempts <= ListBoxItemsInternal.Count; attempts++)
        {
            var from = ListBoxItemsInternal[index!.Value].Visual;

            float x = from.GetAbsoluteX() + from.AbsoluteWidth / 2.0f;
            float y = from.GetAbsoluteY() + from.AbsoluteHeight / 2.0f;
            switch (direction)
            {
                case RepositionDirections.Left:
                    x = from.GetAbsoluteLeft() - offsetToCheck;
                    break;
                case RepositionDirections.Right:
                    x = from.GetAbsoluteRight() + offsetToCheck;
                    break;
                case RepositionDirections.Up:
                    y = from.GetAbsoluteTop() - offsetToCheck;
                    break;
                case RepositionDirections.Down:
                    y = from.GetAbsoluteBottom() + offsetToCheck;
                    break;
            }

            index = GetListBoxIndexAt(x, y);
            if (index == null || ListBoxItemsInternal[index.Value].IsEnabled)
            {
                return index;
            }
        }
        return null;
    }

    private void DoListItemFocusUpdate(RepositionDirections? direction, 
        // Whether a button was pushed to consider this a selection.
        // Currently we don't differentiate between A and B on combo
        // box. Should we in the future?
        bool pressedButton)
    {
        var wraps = InnerPanel.WrapsChildren;
        var handledByWrapping = false;

        if (direction != null)
        {
            LoseHighlight();
        }

        if (wraps && direction != null)
        {

            // Navigate in ListBoxItem-row space (issue #556): SelectedIndex is an Items-space index
            // and GetListBoxIndexAt returns a row index, so the two must not be cross-assigned.
            // The current row is the one carrying keyboard/gamepad focus - resolved by that flag
            // directly (unambiguous, at most one row is ever focused) rather than by re-deriving it
            // from SelectedObject's value, which can't disambiguate a duplicated value (issue #3509).
            var currentRow = ListBoxItemsInternal.FindIndex(r => r.IsFocused);
            if (currentRow > -1 && currentRow < ListBoxItemsInternal.Count)
            {
                var index = GetEnabledListBoxIndexNextTo(currentRow, direction!.Value);

                if (index != null)
                {
                    // index is a row index; resolve its Items index by position (not by searching
                    // Items for a matching value, which always finds the first occurrence - issue
                    // #3509) so selection and scroll-into-view stay correct without cross-indexing.
                    SelectedIndex = GetItemsIndexForRow(ListBoxItemsInternal[index.Value]);
                    this.ListBoxItemsInternal[index.Value].IsFocused = true;
                }
            }
            else
            {
                int firstEnabledRow = FindEnabledRow(0, 1);
                if (firstEnabledRow > -1)
                {
                    SelectedIndex = GetItemsIndexForRow(ListBoxItemsInternal[firstEnabledRow]);
                    this.ListBoxItemsInternal[firstEnabledRow].IsFocused = true;
                }
            }

            // The fallback behavior is kinda confusing, so let's just handle it if it wraps.
            // This could change in the future?
            handledByWrapping = true;

        }


        if (!handledByWrapping)
        {
            if (direction == RepositionDirections.Down || direction == RepositionDirections.Right)
            {
                StepRowSelection(forward: true);
            }
            else if (direction == RepositionDirections.Up || direction == RepositionDirections.Left)
            {
                StepRowSelection(forward: false);
            }
        }

        if (pressedButton)
        {
            var selectedRow = ListBoxItemsInternal.FindIndex(r => r.IsFocused);
            if(selectedRow != -1)
            {
                HandleListBoxItemPushed(this.ListBoxItemsInternal[selectedRow], EventArgs.Empty);
            }
            else
            {
                ConfirmedWithoutFocusedRow?.Invoke(this, EventArgs.Empty);
            }
            if (CanListItemsLoseFocus)
            {
                DoListItemsHaveFocus = false;
            }
        }
    }

    private void LoseHighlight()
    {
        for (int i = 0; i < this.ListBoxItems.Count; i++)
        {
            var item = this.ListBoxItems[i];
            item.IsHighlighted = false;
        }
    }

    private void DoTopLevelFocusUpdate()
    {
        var gamepads = FrameworkElement.GamePadsForUiControl;

        for (int i = 0; i < gamepads.Count; i++)
        {
            var gamepad = gamepads[i];

            HandleGamepadNavigation(gamepad);

            // Shared with ScrollViewer.DoTopLevelFocusUpdate so the right-stick scroll code
            // isn't duplicated between the two copies (issue #3839).
            ApplyGamepadStickScroll(gamepad);

            if (IsEnabled && gamepad.ButtonPushed(GamepadButton.A))
            {
                DoListItemsHaveFocus = true;
            }

            void RaiseIfPushedAndEnabled(GamepadButton button)
            {
                if (IsEnabled && gamepad.ButtonPushed(button))
                {
                    ControllerButtonPushed?.Invoke(button);
                }
            }

            RaiseIfPushedAndEnabled(GamepadButton.B);
            RaiseIfPushedAndEnabled(GamepadButton.X);
            RaiseIfPushedAndEnabled(GamepadButton.Y);
            RaiseIfPushedAndEnabled(GamepadButton.Start);
            RaiseIfPushedAndEnabled(GamepadButton.Back);
            RaiseIfPushedAndEnabled(GamepadButton.DPadLeft);
            RaiseIfPushedAndEnabled(GamepadButton.DPadRight);

#if FRB
            RaiseIfPushedAndEnabled(Buttons.LeftStickAsDPadLeft);
            RaiseIfPushedAndEnabled(Buttons.LeftStickAsDPadRight);
#endif
        }
#if FRB

        var genericGamepads = GuiManager.GenericGamePadsForUiControl;

        for (int i = 0; i < genericGamepads.Count; i++)
        {
            var gamepad = genericGamepads[i];

            HandleGamepadNavigation(gamepad);

            if ((gamepad as IInputDevice).DefaultConfirmInput.WasJustPressed)
            {
                DoListItemsHaveFocus = true;
            }

            if(IsEnabled)
            {
                for(var buttonIndex = 0; buttonIndex < gamepad.NumberOfButtons; i++)
                {
                    if(gamepad.ButtonPushed(buttonIndex))
                    {
                        GenericGamepadButtonPushed?.Invoke(buttonIndex);
                    }
                }
            }
        }
#endif

#if !FRB

        foreach (var keyboard in KeyboardsForUiControl)
        {
            foreach(var keyCombo in FrameworkElement.ClickCombos)
            {
                if(IsEnabled && keyCombo.IsComboPushed())
                {
                    DoListItemsHaveFocus = true;
                    break;
                }
            }
        }
#endif
    }

    public override void OnGainFocus()
    {
        IsFocused = true;
    }

    [Obsolete("use OnLoseFocus instead")]
    public void LoseFocus() => OnLoseFocus();

    /// <summary>
    /// Removes focus from the ListBox, both at the top level and at the individual item level, even if CanListItemsLoseFocus is set to false.
    /// </summary>
    public override void OnLoseFocus()
    {
        IsFocused = false;

        if (DoListItemsHaveFocus)
        {
            DoListItemsHaveFocus = false;
        }
    }

    public void ReceiveInput()
    {
    }

    public void HandleKeyDown(Keys key, bool isShiftDown, bool isAltDown, bool isCtrlDown)
    {
    }

    public void HandleCharEntered(char character)
    {
    }

    public new void DoKeyboardAction(IInputReceiverKeyboard keyboard)
    {
    }


#endregion
}

/// <summary>
/// What an open popup was last placed against: its owner's absolute rectangle and the size of the root
/// it is parented under. A change in either means the popup must be placed again (the owner or an
/// ancestor moved or resized, or the canvas was resized). Shared by ComboBox and MenuItem. Under FRB
/// only the owner is tracked: a root resize does not re-place a popup there.
/// </summary>
internal struct PopupPlacement
{
    float _ownerX;
    float _ownerY;
    float _ownerWidth;
    float _ownerHeight;
#if !FRB
    float _boundsWidth;
    float _boundsHeight;
#endif

    /// <summary>Records the current state; call after the popup has been placed and parented.</summary>
    public void Record(global::Gum.Wireframe.GraphicalUiElement owner, global::Gum.Wireframe.GraphicalUiElement popup)
    {
#if !FRB
        if (popup.Parent is global::Gum.Wireframe.GraphicalUiElement boundsRoot)
        {
            _boundsWidth = boundsRoot.AbsoluteWidth;
            _boundsHeight = boundsRoot.AbsoluteHeight;
        }
#endif
        _ownerX = owner.AbsoluteX;
        _ownerY = owner.AbsoluteY;
        _ownerWidth = owner.AbsoluteWidth;
        _ownerHeight = owner.AbsoluteHeight;
    }

#if !FRB
    /// <summary>Whether the root the popup is parented under changed size since it was placed.</summary>
    public readonly bool DidBoundsChange(global::Gum.Wireframe.GraphicalUiElement popup) =>
        popup.Parent is global::Gum.Wireframe.GraphicalUiElement boundsRoot &&
        (boundsRoot.AbsoluteWidth != _boundsWidth || boundsRoot.AbsoluteHeight != _boundsHeight);
#endif

    /// <summary>Whether the owner's absolute rectangle changed since the popup was placed.</summary>
    public readonly bool DidOwnerChange(global::Gum.Wireframe.GraphicalUiElement owner) =>
        owner.AbsoluteX != _ownerX ||
        owner.AbsoluteY != _ownerY ||
        owner.AbsoluteWidth != _ownerWidth ||
        owner.AbsoluteHeight != _ownerHeight;
}
