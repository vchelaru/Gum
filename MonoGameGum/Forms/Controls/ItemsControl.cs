using Gum.Wireframe;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

#if FRB
using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
namespace FlatRedBall.Forms.Controls;
#endif

#if !FRB
namespace Gum.Forms.Controls;

#endif

public class ItemsControl : ScrollViewer
{
    #region Fields/Properties

    // Shared with ComboBox and ListBox, which expose the same reflective member by name.
    internal const string DisplayMemberPathTrimMessage =
        "DisplayMemberPath resolves the named property by reflection on each item's own type, so that " +
        "property may be removed under PublishTrimmed if nothing else in the app references it. Assign " +
        "a VisualTemplate whose content reads the property directly to avoid reflection entirely.";

    // Preserving a member for reflection does not call it, so its own trim requirement is still
    // enforced wherever it is actually used.
    internal const string PreservedNotCalledJustification =
        "The DynamicallyAccessedMembers annotation on FrameworkElement preserves this member without " +
        "calling it. The trim requirement is still enforced at real call sites.";

    [Obsolete("Use VisualTemplate")]
    [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
    protected Type? ItemGumType { get; set; }

    /// <summary>
    /// The name of a property to read off each item for display, instead of the item's ToString.
    /// </summary>
    public virtual string DisplayMemberPath
    {
        get;
        [RequiresUnreferencedCode(DisplayMemberPathTrimMessage)]
        [UnconditionalSuppressMessage("Trimming", "IL2112", Justification = PreservedNotCalledJustification)]
        set;
    } = string.Empty;

    IList items = new ObservableCollection<object>();

    // Set once Items is assigned, so the collection is the caller's rather than the control's own
    // default. Never cleared: the default is not reachable again by assignment.
    private bool _isItemsAssigned;
    /// <summary>
    /// The items contained by this ItemsControl. This can contain regular
    /// data such as strings, instances of ViewModels, or FrameworkElement instances
    /// such as ListBoxItem instances.
    /// 
    /// Typically the Items is assigned or bound to an ObservableCollection. In this case
    /// the ItemsControl automatically creates FrameworkElements (such as ListBoxItem instances)
    /// in response to items being added or removed from the Items list.
    /// </summary>
    /// <remarks>
    /// The Items list is not guaranteed to reflect the items contained in the ItemsControl
    /// if Visual elements have been added directly to the InnerPanel. This can happen if the
    /// Visual's InnerPanel's Children are directly added to, or if an instance of an ItemsControl,
    /// such as a ListBox, is loaded from the Gum tool pre-filled with ListBoxItems. 
    /// 
    /// If items are not added directly to the InnerPanel, then the Items list and the internal InnerPanel
    /// Children will remain in sync since the ItemsControl automatically creates FrameworkElement instances
    /// in response to the Items.
    ///
    /// Items is the assigned collection itself, not a copy, so changes made through Items also change
    /// the view model's collection whatever the binding mode. Moving a child directly within the
    /// InnerPanel's Children never reorders an item that is backed by other data (such as a view model);
    /// the caller owns that collection, and code that bypasses the ItemsControl does not write back to it.
    ///
    /// Items is never null. Assigning null (directly or through a binding to a null view model
    /// collection) clears the rows and assigns a new empty collection. A bound Items is assigned null
    /// when the control's BindingContext becomes null (for example when it leaves the root), and is
    /// bound again when a context is assigned. The collection is observed weakly, so it never keeps
    /// this control alive.
    /// </remarks>
    [AllowNull]
    public IList Items
    {
        get => items;
        set
        {
            if (items != value)
            {
                RunWithAllLayoutSuspended(() =>
                {
                    ClearVisualsInternal();
                    // The old collection is going away, so this Reset must not rebuild its rows.
                    _isReplacingItemsCollection = true;
                    try
                    {
                        HandleItemsCollectionChanged(this,
                            new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
                    }
                    finally
                    {
                        _isReplacingItemsCollection = false;
                    }

                    _itemsListener?.Dispose();
                    _itemsListener = null;
                    items = value ?? new ObservableCollection<object>();
                    _isItemsAssigned = true;
                    _visualAuthoredItems.Clear();
                    ForceUpdateToItems();
                }, Visual);
            }
        }
    }

    private bool _isReplacingItemsCollection;

    /// <summary>
    /// Runs a bulk change with every layout deferred, then (unless an outer caller is already deferring)
    /// runs the deferred work under <paramref name="flushRoot"/> and on any other element the change
    /// dirtied, such as a ComboBox's text. A SuspendLayout the user set stays in place, with its work
    /// left for the user's ResumeLayout.
    /// </summary>
    private static void RunWithAllLayoutSuspended(Action change, GraphicalUiElement? flushRoot) =>
        GraphicalUiElement.RunWithAllLayoutSuspended(change, flushRoot);

    // Weak, so a long-lived collection (such as a view model's) never keeps this control alive.
    private WeakCollectionChangedListener<ItemsControl>? _itemsListener;

    private void ForceUpdateToItems()
    {
        if (items is INotifyCollectionChanged newNotifyCollectionChanged)
        {
            _itemsListener = new(newNotifyCollectionChanged, this,
                static (owner, sender, e) => owner.HandleItemsCollectionChanged(sender, e));
        }

        if (items.Count > 0)
        {
            // refresh!
            var args = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add,
                items, startingIndex: 0);
            HandleItemsCollectionChanged(this, args);
        }
    }

    FrameworkElementTemplate? _frameworkElementTemplate;
    public FrameworkElementTemplate? FrameworkElementTemplate 
    {
        get => _frameworkElementTemplate;
        set
        {
            if(value != _frameworkElementTemplate)
            {
                _frameworkElementTemplate = value;
                RunWithAllLayoutSuspended(RebuildRowsForTemplateChange, Visual);
            }
        }
    }

    VisualTemplate? visualTemplate;
    public VisualTemplate? VisualTemplate
    {
        get => visualTemplate;
        set
        {
            if (value != visualTemplate)
            {
                visualTemplate = value;

                RebuildRowsForTemplateChange();
            }
        }
    }

    /// <summary>
    /// Clears the rows and recreates one per item after a template changes. Overridden by selectors
    /// to carry their selection over to the new rows.
    /// </summary>
    internal virtual void RebuildRowsForTemplateChange()
    {
        ClearVisualsInternal();

        if (items.Count > 0)
        {
            // refresh!
            var args = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add,
                items, startingIndex: 0);
            HandleItemsCollectionChanged(this, args);
        }
    }

    public event EventHandler<NotifyCollectionChangedEventArgs>? ItemsCollectionChanged;

    public Orientation? Orientation
    {
        get
        {
            if(InnerPanel?.ChildrenLayout == global::Gum.Managers.ChildrenLayout.TopToBottomStack)
            {
                return Controls.Orientation.Vertical;
            }
            else if(InnerPanel?.ChildrenLayout == global::Gum.Managers.ChildrenLayout.LeftToRightStack)
            {
                return Controls.Orientation.Horizontal;
            }
            else
            {
                return null;
            }
        }
        set
        {
            if(value.HasValue && InnerPanel != null)
            {
                Orientation? previous = Orientation;
                if(value == Controls.Orientation.Horizontal)
                {
                    InnerPanel.ChildrenLayout =
                        global::Gum.Managers.ChildrenLayout.LeftToRightStack;
                }
                else
                {
                    InnerPanel.ChildrenLayout =
                        global::Gum.Managers.ChildrenLayout.TopToBottomStack;
                }
                if (previous != Orientation)
                {
                    ReportFormsPropertyChanged();
                }
            }
        }
    }

    #endregion

    #region Events

    /// <summary>
    /// Occurs when an item is clicked. A click is defined by the cursor
    /// primary button being pressed last frame, and released this frame.
    /// </summary>
    public event EventHandler? ItemClicked;
    /// <summary>
    /// Occurs when an item is pushed. A push is defined by the cursor
    /// primary button being released last frame, and pressed this frame.
    /// </summary>
    public event EventHandler? ItemPushed;

    #endregion

    #region Constructor/Initialize

    public ItemsControl() : base()
    {
        ForceUpdateToItems();
    }

    public ItemsControl(InteractiveGue visual) : base(visual)
    {
        ForceUpdateToItems();
    }

    protected override void ReactToVisualChanged()
    {
        base.ReactToVisualChanged();

        // RefreshNamedChildren subscribed; until the rows are in place their changes are not item changes.
        UnhookInnerPanelChildren();

        // The row bookkeeping describes the previous Visual's panel (if any).
        HandleCollectionReset();
        _itemsByVisual.Clear();

        if (InnerPanel != null)
        {
            List<(GraphicalUiElement Visual, FrameworkElement Row)> authoredRows = FindAuthoredRows();

            if (_isItemsAssigned)
            {
                // Before subscribing, so the panel handler does not read the removal as an item removal.
                DetachAuthoredRows(authoredRows);
            }

            InnerPanel.Children.CollectionChanged += HandleInnerPanelCollectionChanged;

            // Items added in code are control data, not template, so they follow the control to the
            // new Visual's panel. Items the previous Visual authored were dropped when it was removed.
            List<object>? codeAddedItems = items.Count > 0 ? items.Cast<object>().ToList() : null;

            if (CanAdoptVisualAuthoredItems)
            {
                for (int i = 0; i < authoredRows.Count; i++)
                {
                    AdoptAuthoredRow(authoredRows[i].Row, i);
                }
            }

            if (codeAddedItems != null)
            {
                AddItemsToInnerPanel(codeAddedItems);
            }
        }
    }

    internal override void RefreshNamedChildren()
    {
        // Unsubscribed while the rows move to a panel a hot reload replaced, so they stay the same items.
        UnhookInnerPanelChildren();
        GraphicalUiElement? previousPanel = InnerPanel;
        base.RefreshNamedChildren();
        if (InnerPanel != null)
        {
            InnerPanel.Children.CollectionChanged += HandleInnerPanelCollectionChanged;
        }

        if (IsRefreshingAfterReload && InnerPanel != null && InnerPanel != previousPanel)
        {
            foreach (GraphicalUiElement child in InnerPanel.Children)
            {
                RecordIfItem(child);
            }

            // Items added while the Visual never had a panel have no rows yet.
            List<object>? itemsWithoutRows = previousPanel == null && items.Count > 0 ? items.Cast<object>().ToList() : null;
            TakeAuthoredRowsOfReplacedPanel();
            if (itemsWithoutRows != null)
            {
                AddItemsToInnerPanel(itemsWithoutRows);
            }
        }
    }

    // The reload already put the rows of this control's component and of the screen in the new panel, which the control did not see.
    private void TakeAuthoredRowsOfReplacedPanel()
    {
        List<(GraphicalUiElement Visual, FrameworkElement Row)> authoredRows = new();
        foreach (GraphicalUiElement child in InnerPanel.Children)
        {
            if (child.ElementGueContainingThis != null &&
                (child as InteractiveGue)?.FormsControlAsObject is FrameworkElement control && IsAuthoredRow(control) &&
                !Rows.Contains(control))
            {
                authoredRows.Add((child, control));
            }
        }

        if (_isItemsAssigned)
        {
            _detachedAuthoredRows.Clear();
            InnerPanel.Children.CollectionChanged -= HandleInnerPanelCollectionChanged;
            DetachAuthoredRows(authoredRows);
            InnerPanel.Children.CollectionChanged += HandleInnerPanelCollectionChanged;
            return;
        }

        foreach ((GraphicalUiElement visual, FrameworkElement row) in authoredRows)
        {
            HandleCollectionNewItemCreated(row, InnerPanel.Children.IndexOf(visual));
        }
    }

    /// <summary>
    /// Gives <see cref="Items"/> the authored rows a hot reload left in the control, in the order the reload put them.
    /// Items added in code keep their places. Runs after every reload and changes nothing when nothing differs.
    /// </summary>
    internal void SyncAuthoredItemsAfterReload()
    {
        List<FrameworkElement> rows = GetAuthoredRowsAfterReload();
        if (_isItemsAssigned)
        {
            // The caller's collection is not the reload's to edit, so a new authored row leaves, as when Items was assigned.
            _detachedAuthoredRows.RemoveAll(detached =>
                detached.Row.ElementGueContainingThis == null || rows.Any(row => row.Visual == detached.Row));
            DetachAuthoredRows(rows.Where(row => row.Visual.Parent == InnerPanel && !items.Contains(row))
                .Select(row => ((GraphicalUiElement)row.Visual, row)).ToList());
            return;
        }

        // Found first: an open submenu shows the remaining items again as each one is removed.
        List<object> removed = items.OfType<FrameworkElement>()
            .Where(item => item.Visual is { } visual && IsRemovedByReload(visual)).ToList<object>();
        foreach (object item in removed)
        {
            _isSyncingVisualAuthoredItems = true;
            try
            {
                items.Remove(item);
            }
            finally
            {
                _isSyncingVisualAuthoredItems = false;
            }
        }

        rows.RemoveAll(row => row.Visual.ElementGueContainingThis != Visual && !items.Contains(row) && !AdoptsRowsOfOtherElements);
        for (int i = 0; i < rows.Count; i++)
        {
            if (!items.Contains(rows[i]))
            {
                int next = i == 0 ? rows.FindIndex(items.Contains) : -1;
                AdoptVisualAuthoredItem(rows[i], i > 0 ? items.IndexOf(rows[i - 1]) + 1 : next > -1 ? items.IndexOf(rows[next]) : 0);
                if (rows[i].Visual.ElementGueContainingThis != Visual)
                {
                    // A screen's row stays when this control's Visual is replaced.
                    _visualAuthoredItems.Remove(rows[i]);
                }
            }
            else if (rows[i].Visual.ElementGueContainingThis == Visual && !IsVisualAuthoredItem(rows[i]))
            {
                _visualAuthoredItems.Add(rows[i]);
            }
        }

        List<object?> ordered = GetItemsInPanelOrder();
        if (ordered.Count != items.Count)
        {
            // A MenuItem's rows are in no panel, so the authored ones fill the places they have in Items.
            ordered = items.Cast<object?>().ToList();
            List<int> places = rows.Select(row => ordered.IndexOf(row)).OrderBy(place => place).ToList();
            for (int i = 0; i < rows.Count; i++)
            {
                ordered[places[i]] = rows[i];
            }
        }
        _isSyncingVisualAuthoredItems = true;
        try
        {
            for (int i = 0; i < ordered.Count; i++)
            {
                // Not by value: Items can hold equal objects more than once.
                if (!ReferenceEquals(items[i], ordered[i]) && items is ObservableCollection<object> collection)
                {
                    int from = i;
                    while (!ReferenceEquals(collection[from], ordered[i]))
                    {
                        from++;
                    }
                    collection.Move(from, i);
                }
            }
        }
        finally
        {
            _isSyncingVisualAuthoredItems = false;
        }
        OnAuthoredItemsSynced();
    }

    /// <summary>The rows made from instances of the project that are still in it, in the order a restart shows them.</summary>
    private protected virtual List<FrameworkElement> GetAuthoredRowsAfterReload()
    {
        List<FrameworkElement> rows = new List<FrameworkElement>();
        if (InnerPanel != null)
        {
            foreach (GraphicalUiElement child in InnerPanel.Children)
            {
                if (child.Tag is global::Gum.DataTypes.InstanceSave && child.ElementGueContainingThis != null &&
                    (child as InteractiveGue)?.FormsControlAsObject is FrameworkElement row && IsAuthoredRow(row))
                {
                    rows.Add(row);
                }
            }
        }
        return rows;
    }

    /// <summary>Called when <see cref="Items"/> matches the reloaded project.</summary>
    private protected virtual void OnAuthoredItemsSynced() { }

    /// <summary>Whether a row that a screen, not this control's own component, puts in the control becomes one of <see cref="Items"/>.</summary>
    internal virtual bool AdoptsRowsOfOtherElements => false;

    private static bool IsRemovedByReload(GraphicalUiElement visual) =>
        visual.Tag is global::Gum.DataTypes.InstanceSave && visual.ElementGueContainingThis == null && visual.Parent == null;

    private void UnhookInnerPanelChildren()
    {
        if (InnerPanel != null)
        {
            InnerPanel.Children.CollectionChanged -= HandleInnerPanelCollectionChanged;
        }
    }

    /// <summary>
    /// Whether the control is the kind of row a derived control brings over from content a Visual
    /// authored (such as a ListBoxItem in a ListBox). Rows that are not already in
    /// <see cref="Items"/> are adopted with <see cref="AdoptAuthoredRow"/>.
    /// </summary>
    protected virtual bool IsAuthoredRow(FrameworkElement control) => false;

    /// <summary>The rows a derived control lists, in panel order. Empty for a control that lists none.</summary>
    private protected virtual IEnumerable<FrameworkElement> Rows => Array.Empty<FrameworkElement>();

    /// <summary>
    /// Brings a row the Visual authored into <see cref="Items"/> and the derived control's row list.
    /// Implementations record the item with <see cref="AdoptVisualAuthoredItem"/> so it is dropped
    /// again if the Visual is replaced. Only called when <see cref="CanAdoptVisualAuthoredItems"/> is true.
    /// </summary>
    /// <param name="row">The authored row, whose visual is already in the panel.</param>
    /// <param name="rowIndex">The position among the rows being adopted, which is also their index at the front of Items.</param>
    protected virtual void AdoptAuthoredRow(FrameworkElement row, int rowIndex) { }

    /// <summary>
    /// Whether content the Visual authored may be inserted into <see cref="Items"/>. False when Items
    /// is a collection the caller assigned (such as a bound view model collection): the control does
    /// not write its template content into data it does not own, and a typed collection could not
    /// hold the authored controls at all.
    /// </summary>
    protected bool CanAdoptVisualAuthoredItems => !_isItemsAssigned;

    private List<(GraphicalUiElement Visual, FrameworkElement Row)> FindAuthoredRows()
    {
        List<(GraphicalUiElement Visual, FrameworkElement Row)> rows = new();
        if (InnerPanel == null)
        {
            return rows;
        }

        foreach (GraphicalUiElement child in InnerPanel.Children)
        {
            if (child is InteractiveGue interactiveGue &&
                interactiveGue.FormsControlAsObject is FrameworkElement control &&
                IsAuthoredRow(control) &&
                !items.Contains(control))
            {
                rows.Add((child, control));
            }
        }
        return rows;
    }

    // Authored rows removed from a panel because Items is user-assigned; they go back when the Visual is removed.
    private readonly List<(GraphicalUiElement Panel, GraphicalUiElement Row, int Index)> _detachedAuthoredRows = new();

    private void DetachAuthoredRows(List<(GraphicalUiElement Visual, FrameworkElement Row)> authoredRows)
    {
        foreach ((GraphicalUiElement visual, _) in authoredRows)
        {
            int index = InnerPanel.Children.IndexOf(visual);
            InnerPanel.Children.RemoveAt(index);
            _detachedAuthoredRows.Add((InnerPanel, visual, index));
        }
    }

    private void RestoreDetachedAuthoredRows()
    {
        // Each index was recorded after the earlier rows were removed, so undo the removals last to first.
        for (int i = _detachedAuthoredRows.Count - 1; i > -1; i--)
        {
            (GraphicalUiElement panel, GraphicalUiElement row, int index) = _detachedAuthoredRows[i];
            panel.Children.Insert(global::System.Math.Min(index, panel.Children.Count), row);
        }
        _detachedAuthoredRows.Clear();
    }

    // Items that came from the Visual's authored content rather than from code. Compared by reference.
    private readonly List<object> _visualAuthoredItems = new List<object>();
    private bool _isSyncingVisualAuthoredItems;

    /// <summary>
    /// Inserts an item the Visual authored into <see cref="Items"/> without creating a visual for it
    /// (it already has one in the Visual), and remembers it so it is dropped with the Visual.
    /// </summary>
    /// <param name="item">The item authored on the Visual.</param>
    /// <param name="itemsIndex">The index in Items to insert at, or -1 to append.</param>
    protected void AdoptVisualAuthoredItem(object item, int itemsIndex = -1)
    {
        _visualAuthoredItems.Add(item);
        if (item is FrameworkElement { Visual: { } visual } && InnerPanel != null && visual.Parent == InnerPanel)
        {
            _itemsByVisual[visual] = item;
        }
        _isSyncingVisualAuthoredItems = true;
        try
        {
            if (itemsIndex < 0 || itemsIndex > items.Count)
            {
                items.Add(item);
            }
            else
            {
                items.Insert(itemsIndex, item);
            }
        }
        finally
        {
            _isSyncingVisualAuthoredItems = false;
        }
    }

    /// <summary>
    /// Whether the item came from content authored on the current Visual.
    /// </summary>
    protected bool IsVisualAuthoredItem(object item)
    {
        for (int i = 0; i < _visualAuthoredItems.Count; i++)
        {
            if (ReferenceEquals(_visualAuthoredItems[i], item))
            {
                return true;
            }
        }
        return false;
    }

    private void DropVisualAuthoredItems()
    {
        if (_visualAuthoredItems.Count == 0)
        {
            return;
        }

        List<object> authored = _visualAuthoredItems.ToList();
        _visualAuthoredItems.Clear();

        // The panel is no longer observed, so only the Items entries are removed; the old Visual
        // keeps its own content.
        _isSyncingVisualAuthoredItems = true;
        try
        {
            foreach (object item in authored)
            {
                for (int i = items.Count - 1; i > -1; i--)
                {
                    if (ReferenceEquals(items[i], item))
                    {
                        items.RemoveAt(i);
                        break;
                    }
                }
            }
        }
        finally
        {
            _isSyncingVisualAuthoredItems = false;
        }
    }

    private void AddItemsToInnerPanel(List<object> itemsToAdd)
    {
        // Appended after anything the Visual authored.
        RunWithAllLayoutSuspended(() => HandleItemsCollectionChanged(this,
            new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add,
                itemsToAdd, startingIndex: InnerPanel.Children.Count)), Visual);
    }

    #endregion

    #region Create New Item

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Automatic per-item BindingContext assignment when populating from a bound " +
            "collection. Any by-name VM member resolution happens in the item template's own bindings, " +
            "which already carry this warning at the SetBinding call that created them.")]
    protected virtual FrameworkElement CreateNewItemFrameworkElement(object o)
    {
        if(FrameworkElementTemplate != null)
        {
            var frameworkElement = FrameworkElementTemplate.CreateContent();
            frameworkElement.BindingContext = o;
            return frameworkElement;
        }
        else
        {

            var label = new Label();
            label.Text = o?.ToString() ?? string.Empty;
            label.BindingContext = o;
            return label;
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "Only the obsolete DefaultFormsComponents branch reflects, and its value type " +
            "is caller-supplied so Gum cannot preserve it. Assigning VisualTemplate constructs content " +
            "without reflection.")]
    protected virtual InteractiveGue CreateNewVisual(object vm)
    {
        if (VisualTemplate != null || DefaultFormsTemplates.ContainsKey(typeof(ListBoxItem)))
        {
            var template = VisualTemplate ?? DefaultFormsTemplates[typeof(ListBoxItem)];
            var toReturn = template.CreateContent(vm);

            if (toReturn != null && toReturn is not InteractiveGue)
            {
                throw new InvalidOperationException(
                    "The visual template for this ListBox returned an instance which did not inherit from InteractiveGue. This is a requirement.");
            }


            return toReturn as InteractiveGue
                ?? throw new InvalidOperationException("The visual template for this ListBox returned null.");

        }
        else
        {
#pragma warning disable CS0618 // we need this to support old projects
            var listBoxItemGumType = ItemGumType;

            if (listBoxItemGumType == null && DefaultFormsComponents.ContainsKey(typeof(ListBoxItem)))
            {
                listBoxItemGumType = DefaultFormsComponents[typeof(ListBoxItem)];
            }
#pragma warning restore CS0618 // Type or member is obsolete
#if FULL_DIAGNOSTICS
            if (listBoxItemGumType == null)
            {
                throw new Exception($"This {GetType().Name} named {this.Name} does not have a ItemGumType specified, " +
                    $"nor does the DefaultFormsTemplates have an entry for ListBoxItem. " +
                    "This property must be set before adding any items");
            }
#endif
            // vic says - this uses reflection, could be made faster, somehow...

            var gumConstructor = listBoxItemGumType.GetConstructor(new[] { typeof(bool), typeof(bool) });

            if (gumConstructor == null)
            {
                throw new InvalidOperationException(
                    $"The item type {listBoxItemGumType.Name} used by this {GetType().Name} has no " +
                    "(bool fullInstantiation, bool tryCreateFormsObject) constructor, so Gum cannot create items " +
                    "for it. Under a trimmed or Native AOT build that constructor may have been removed even " +
                    "though it exists in source - assigning VisualTemplate instead of the obsolete ItemGumType " +
                    "avoids reflection entirely.");
            }

            return gumConstructor.Invoke(new object[] { true, true }) as InteractiveGue
                ?? throw new InvalidOperationException(
                    $"The item type {listBoxItemGumType.Name} used by this {GetType().Name} does not inherit from InteractiveGue.");

        }
    }

    #endregion

    /// <inheritdoc/>
    protected override void ReactToVisualRemoved()
    {
        base.ReactToVisualRemoved();
        UnhookInnerPanelChildren();

        RestoreDetachedAuthoredRows();
        DropVisualAuthoredItems();
    }

    private void HandleInnerPanelCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add when e.NewItems != null:
                {

                    int absoluteIndex = e.NewStartingIndex;
                    foreach (var item in e.NewItems)
                    {
                        var asGue = item as InteractiveGue;

                        var newFrameworkItem = asGue?.FormsControlAsObject as FrameworkElement;

                        // Code can take an item's visual out of the panel and put it back.
                        RecordIfItem((GraphicalUiElement)item);

                        if (newFrameworkItem != null)
                        {
                            HandleCollectionNewItemCreated(newFrameworkItem, absoluteIndex);
                        }
                        absoluteIndex++;
                    }
                }
                break;
            case NotifyCollectionChangedAction.Move:
                if (!IsMovingInnerPanelChildInternally)
                {
                    HandleInnerPanelChildMovedExternally(e.NewStartingIndex);
                }
                break;
            case NotifyCollectionChangedAction.Remove:
                {
                    if(e.OldItems != null)
                    {
                        foreach (GraphicalUiElement visual in e.OldItems)
                        {
                            _itemsByVisual.Remove(visual);
                        }

                        // Reverse order this so that as we are removing, the internal list count change doesn't
                        // cause an out of bounds exception
                        for(int i = e.OldItems.Count - 1; i > -1; i--)
                        {
                            var indexInItems = e.OldStartingIndex + i;
                            var asGue = e.OldItems[i] as InteractiveGue;
                            var newFrameworkItem = asGue?.FormsControlAsObject as FrameworkElement;
                            if (newFrameworkItem != null)
                            {
                                HandleCollectionItemRemoved(indexInItems, newFrameworkItem);
                            }
                        }

                        HandleCollectionItemsRemoved();
                    }
                }
                break;
            case NotifyCollectionChangedAction.Replace:
                // A child that is not an item's visual has no row to update.
                if (e.OldItems?[0] is GraphicalUiElement replaced && _itemsByVisual.Remove(replaced, out object? shownItem))
                {
                    _itemsByVisual[InnerPanel.Children[e.NewStartingIndex]] = shownItem;
                    HandleCollectionReplace(CountItemVisualsBefore(e.NewStartingIndex));
                }
                break;
            case NotifyCollectionChangedAction.Reset:
                _itemsByVisual.Clear();
                HandleCollectionReset();

                break;
        }
    }

    #region Items and their panel places

    // The item each InnerPanel child shows. A child that is not here has no place in Items: a decoration, or
    // anything a project or code put straight into the panel. The panel and Items share indexes only while every
    // child is here, so an index of one is never used in the other without the methods below.
    private readonly Dictionary<GraphicalUiElement, object?> _itemsByVisual = new Dictionary<GraphicalUiElement, object?>();

    /// <summary>
    /// Returns the InnerPanel.Children index of the visual of the item at the given Items index, or
    /// InnerPanel.Children.Count if there is none (for example when appending).
    /// </summary>
    protected int GetPanelIndexForItemIndex(int itemIndex)
    {
        if (InnerPanel == null)
        {
            return 0;
        }
        var children = InnerPanel.Children;
        if (_itemsByVisual.Count == children.Count)
        {
            return global::System.Math.Min(itemIndex, children.Count);
        }
        int seen = 0;
        for (int p = 0; p < children.Count; p++)
        {
            if (!_itemsByVisual.ContainsKey(children[p]))
            {
                continue;
            }
            if (seen == itemIndex)
            {
                return p;
            }
            seen++;
        }
        // An appended item goes after every child, including the rows a screen puts in a Menu or TabControl.
        return children.Count;
    }

    /// <summary>
    /// Returns the Items index of the item whose visual is at the given InnerPanel.Children index, or -1 if
    /// the index is out of range or the child there shows no item. Inverse of
    /// <see cref="GetPanelIndexForItemIndex"/>. Counting places rather than searching Items for a value finds
    /// the exact item even when the same value appears at more than one index (issue #3509).
    /// </summary>
    protected int GetItemIndexForPanelIndex(int panelIndex)
    {
        if (InnerPanel == null || panelIndex < 0 || panelIndex >= InnerPanel.Children.Count ||
            !_itemsByVisual.ContainsKey(InnerPanel.Children[panelIndex]))
        {
            return -1;
        }
        return CountItemVisualsBefore(panelIndex);
    }

    /// <summary>Counts the items shown before the panel index, which is where an item shown there belongs in Items.</summary>
    private protected int CountItemVisualsBefore(int panelIndex) => _itemsByVisual.Count == InnerPanel.Children.Count
        ? panelIndex
        : InnerPanel.Children.Take(panelIndex).Count(_itemsByVisual.ContainsKey);

    /// <summary>Returns the place in a derived control's row list of a row at the panel index: after the row before it in the panel.</summary>
    private protected int GetRowPlace<T>(List<T> rows, int panelIndex) where T : FrameworkElement
    {
        if (InnerPanel != null)
        {
            for (int i = global::System.Math.Min(panelIndex, InnerPanel.Children.Count) - 1; i > -1; i--)
            {
                // From the end, so a row added last does not search the whole list.
                if ((InnerPanel.Children[i] as InteractiveGue)?.FormsControlAsObject is T row && rows.LastIndexOf(row) is int place and > -1)
                {
                    return place + 1;
                }
            }
        }
        return 0;
    }

    /// <summary>Puts the row of the item now at the <see cref="Items"/> index in its place in a derived control's row list.</summary>
    private protected void MoveRowOfItem<T>(List<T> rows, int itemIndex) where T : FrameworkElement
    {
        int panelIndex = GetPanelIndexForItemIndex(itemIndex);
        if (InnerPanel != null && panelIndex < InnerPanel.Children.Count &&
            (InnerPanel.Children[panelIndex] as InteractiveGue)?.FormsControlAsObject is T row && rows.Remove(row))
        {
            rows.Insert(GetRowPlace(rows, panelIndex), row);
        }
    }

    /// <summary>Whether the panel child shows an item, and which one: the entry in <see cref="Items"/>.</summary>
    private protected bool TryGetItemShownBy(GraphicalUiElement child, out object? item) => _itemsByVisual.TryGetValue(child, out item);

    /// <summary>Adds a row that was put straight into the panel to <see cref="Items"/>, in its place among the other items.</summary>
    private protected void InsertItemOfPanelChild(FrameworkElement row, int panelIndex)
    {
        // Recorded here because an assigned Items may raise no change event.
        _itemsByVisual[row.Visual] = row;
        items.Insert(CountItemVisualsBefore(panelIndex), row);
    }

    /// <summary>Records a panel child whose control, or the child itself, is already in <see cref="Items"/>.</summary>
    private void RecordIfItem(GraphicalUiElement child)
    {
        if (_itemsByVisual.ContainsKey(child))
        {
            return;
        }

        if ((child as InteractiveGue)?.FormsControlAsObject is FrameworkElement control && items.Contains(control))
        {
            _itemsByVisual[child] = control;
        }
        else if (items.Contains(child))
        {
            _itemsByVisual[child] = child;
        }
    }

    private List<object?> GetItemsInPanelOrder()
    {
        List<object?> ordered = new List<object?>();
        if (InnerPanel != null)
        {
            foreach (GraphicalUiElement child in InnerPanel.Children)
            {
                if (_itemsByVisual.TryGetValue(child, out object? item))
                {
                    ordered.Add(item);
                }
            }
        }
        return ordered;
    }

    #endregion

    #region Decorations (issue #3305)

    // Decorations are inert visuals (separators, headers, chrome) that live in InnerPanel.Children
    // so they render between rows, but are in neither Items nor (for ListBox) ListBoxItems. Each is
    // anchored to a data item so it follows that item on reorder and is removed with it.

    private class DecorationInfo
    {
        public GraphicalUiElement Visual = null!;
        public object? Anchor;
        public bool After;
    }

    private readonly List<DecorationInfo> _decorations = new();
    private bool _isReconcilingDecorations;

    /// <summary>
    /// Adds an inert decoration (such as a separator) after the last item currently in Items. If
    /// Items is empty the decoration is placed at the end of the panel. The decoration is never
    /// added to Items and never becomes selectable. See issue #3305.
    /// </summary>
    public void AddDecoration(GraphicalUiElement visual)
    {
        object? anchor = items.Count > 0 ? items[items.Count - 1] : null;
        AddDecorationInternal(visual, anchor, after: true);
    }

    /// <summary>
    /// Adds an inert decoration immediately after the given item's row. The decoration follows the
    /// item if the list is reordered and is removed if the item is removed. See issue #3305.
    /// </summary>
    public void InsertDecorationAfter(object item, GraphicalUiElement visual)
    {
        if (!items.Contains(item))
        {
            throw new ArgumentException("The anchor item is not in the Items collection.", nameof(item));
        }
        AddDecorationInternal(visual, item, after: true);
    }

    /// <summary>
    /// Adds an inert decoration immediately before the given item's row. The decoration follows the
    /// item if the list is reordered and is removed if the item is removed. See issue #3305.
    /// </summary>
    public void InsertDecorationBefore(object item, GraphicalUiElement visual)
    {
        if (!items.Contains(item))
        {
            throw new ArgumentException("The anchor item is not in the Items collection.", nameof(item));
        }
        AddDecorationInternal(visual, item, after: false);
    }

    /// <summary>
    /// Removes a decoration previously added via <see cref="AddDecoration"/> /
    /// <see cref="InsertDecorationAfter"/> / <see cref="InsertDecorationBefore"/>. Returns true if
    /// the visual was a tracked decoration. See issue #3305.
    /// </summary>
    public bool RemoveDecoration(GraphicalUiElement visual)
    {
        var info = _decorations.FirstOrDefault(d => d.Visual == visual);
        if (info == null)
        {
            return false;
        }
        _decorations.Remove(info);
        if (visual.Parent == InnerPanel)
        {
            visual.Parent = null;
        }
        return true;
    }

    private void AddDecorationInternal(GraphicalUiElement visual, object? anchor, bool after)
    {
        var existing = _decorations.FirstOrDefault(d => d.Visual == visual);
        if (existing != null)
        {
            // Re-anchor an already-tracked decoration rather than adding it twice.
            existing.Anchor = anchor;
            existing.After = after;
        }
        else
        {
            _decorations.Add(new DecorationInfo { Visual = visual, Anchor = anchor, After = after });
            if (InnerPanel != null && visual.Parent != InnerPanel)
            {
                // The final position is fixed up by ReconcileDecorations; just attach for now.
                visual.Parent = InnerPanel;
            }
        }

        ReconcileDecorations();
    }

    /// <summary>
    /// Drops decorations whose anchor item was removed and repositions the survivors adjacent to
    /// their anchor. Only decoration visuals are moved; item visuals keep their relative order so
    /// ListBox's ListBoxItems stays aligned. See issue #3305.
    /// </summary>
    protected void ReconcileDecorations()
    {
        if (InnerPanel == null || _decorations.Count == 0 || _isReconcilingDecorations)
        {
            return;
        }

        _isReconcilingDecorations = true;
        try
        {
            var children = InnerPanel.Children;

            // Drop decorations whose anchor item is no longer present.
            for (int i = _decorations.Count - 1; i >= 0; i--)
            {
                var decoration = _decorations[i];
                bool anchorMissing = decoration.Anchor != null &&
                    !items.Contains(decoration.Anchor);
                if (anchorMissing)
                {
                    if (decoration.Visual.Parent == InnerPanel)
                    {
                        decoration.Visual.Parent = null;
                    }
                    _decorations.RemoveAt(i);
                }
            }

            // Detach surviving decorations so the panel holds item visuals only, in Items order
            // (the base maintains that order). Decorations have no forms control, so removing and
            // re-adding them does not touch Items or ListBoxItems.
            foreach (var decoration in _decorations)
            {
                if (decoration.Visual.Parent == InnerPanel)
                {
                    decoration.Visual.Parent = null;
                }
            }

            // Re-insert each decoration adjacent to its anchor.
            foreach (var decoration in _decorations)
            {
                int insertIndex = GetDecorationInsertIndex(decoration);
                if (insertIndex < 0)
                {
                    insertIndex = 0;
                }
                else if (insertIndex > children.Count)
                {
                    insertIndex = children.Count;
                }
                children.Insert(insertIndex, decoration.Visual);
                decoration.Visual.Parent = InnerPanel;
            }
        }
        finally
        {
            _isReconcilingDecorations = false;
        }
    }

    private int GetDecorationInsertIndex(DecorationInfo decoration)
    {
        var children = InnerPanel!.Children;
        if (decoration.Anchor == null)
        {
            return decoration.After ? children.Count : 0;
        }

        int anchorItemIndex = items.IndexOf(decoration.Anchor);
        if (anchorItemIndex < 0)
        {
            return children.Count;
        }

        int anchorPanelIndex = GetPanelIndexForItemIndex(anchorItemIndex);
        return decoration.After ? anchorPanelIndex + 1 : anchorPanelIndex;
    }

    #endregion

    #region Event Handler methods

    protected virtual void HandleItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add when e.NewItems != null:
                InsertItemVisuals(e.NewItems, GetPanelIndexForItemIndex(e.NewStartingIndex));
                break;
            case NotifyCollectionChangedAction.Move when _isSyncingVisualAuthoredItems:
                // The rows are already in this order.
                break;
            case NotifyCollectionChangedAction.Move:
                {
                    var oldIndex = e.OldStartingIndex;
                    var newIndex = e.NewStartingIndex;
                    int count = e.OldItems?.Count ?? 1;

                    // A block move (custom collections only; ObservableCollection moves one item) is the
                    // same as moving its items one at a time, which keeps each row and its selection.
                    if (newIndex > oldIndex)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            MoveItemVisualAndRow(oldIndex, newIndex + count - 1);
                        }
                    }
                    else if (newIndex < oldIndex)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            MoveItemVisualAndRow(oldIndex + i, newIndex + i);
                        }
                    }
                }
                break;
            case NotifyCollectionChangedAction.Remove:
                RemoveItemVisuals(e.OldItems, e.OldStartingIndex);
                break;
            case NotifyCollectionChangedAction.Replace:
                // The old items' rows go and rows for the new items take their place.
                RunWithAllLayoutSuspended(() =>
                {
                    // Read before the removal: afterwards the item's place among children that show no item is lost.
                    int panelIndex = GetPanelIndexForItemIndex(e.OldStartingIndex);
                    RemoveItemVisuals(e.OldItems, e.OldStartingIndex);
                    if (e.NewItems != null)
                    {
                        InsertItemVisuals(e.NewItems, panelIndex);
                    }
                }, InnerPanel);
                break;
            case NotifyCollectionChangedAction.Reset:
                // A Reset can leave items in the collection (a sort, or a bulk replace), so rows are
                // rebuilt from what Items holds now. Clear() resets to an empty collection.
                RunWithAllLayoutSuspended(() =>
                {
                    ClearVisualsInternal();
                    if (!_isReplacingItemsCollection && items.Count > 0)
                    {
                        InsertItemVisuals(items, 0);
                    }
                }, InnerPanel);
                break;
        }

        // Items changed, so reposition decorations relative to their anchor items and drop any
        // whose anchor was removed. See issue #3305.
        if (_decorations.Count > 0)
        {
            ReconcileDecorations();
        }

        ItemsCollectionChanged?.Invoke(sender, e);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Automatic per-item BindingContext assignment when populating from a bound " +
            "collection. Any by-name VM member resolution happens in the item template's own bindings, " +
            "which already carry this warning at the SetBinding call that created them.")]
    private void InsertItemVisuals(IList newItems, int index)
    {
        var shouldSuppressLayout = newItems.Count > 0 && InnerPanel != null;
        var wasSuppressed = GraphicalUiElement.IsAllLayoutSuspended;
        // Items added at the end leave the rows before them as they are (#6702).
        var isCleanAppend = InnerPanel != null && index == InnerPanel.Children.Count && InnerPanel.IsCleanForAppend;
        if (shouldSuppressLayout)
        {
            GraphicalUiElement.IsAllLayoutSuspended = true;
        }

        try
        {
            foreach (var item in newItems)
            {
                GraphicalUiElement? newVisual = null;
                if (item is FrameworkElement existingItemFrameworkElement)
                {
                    newVisual = existingItemFrameworkElement.Visual;
                }
                else if(item is GraphicalUiElement existingItemGue)
                {
                    newVisual = existingItemGue;
                }
                else if(this.VisualTemplate != null)
                {
                    // No Forms control is created here: a ListBox wraps a visual without one in a
                    // ListBoxItem (see ListBox.HandleCreatedItemVisual).
                    newVisual = VisualTemplate.CreateContent(item, createFormsInternally:false);

                    // the visual template should respect the item (BindingContext), but just in case it doesn't:
                    if(newVisual is InteractiveGue interactivegue)
                    {
                        interactivegue.BindingContext = item;
                    }

                    HandleCreatedItemVisual(newVisual, item);
                }
                else
                {
                    newVisual = CreateNewItemFrameworkElement(item).Visual;

                }

                if (InnerPanel != null)
                {
                    _itemsByVisual[newVisual] = item;
                }
                if (newVisual.Parent != InnerPanel)
                {
                    InnerPanel?.Children.Insert(index, newVisual);
                    newVisual.Parent = InnerPanel;
                }
                // handled by the panel being updated:
                //HandleCollectionNewItemCreated(newItem, index);

                index++;
            }
        }
        finally
        {
            if (shouldSuppressLayout)
            {
                GraphicalUiElement.IsAllLayoutSuspended = wasSuppressed;
            }
        }
        if (shouldSuppressLayout)
        {
            if (!wasSuppressed)
            {
                // Resume regardless of IsVisible. ResumeLayout(recursive: true)
                // calls UpdateFontRecursive which is what realizes any
                // IsFontDirty=true TextRuntime children. The dirty flag is set
                // during item creation because IsAllLayoutSuspended above
                // deferred the font load — if we skip the resume when the
                // ItemsControl happens to be invisible, those deferred loads
                // never get processed and the items render with the renderer's
                // fallback font when the control is later shown.
                //
                // Concrete repro: a ComboBox's dropdown ListBox is created with
                // Visible=false. Items added to it before the dropdown is opened
                // would have stale font state until first open, with no path
                // to realize the font even at open time. See
                // ListBoxTests.ItemsAddedWhileInvisible_ShouldHaveFontsResolved.
                InnerPanel?.ResumeDeferredLayoutAfterAppend(index - newItems.Count, isCleanAppend);
            }
        }
    }

    /// <summary>
    /// Detaches the visuals of the <paramref name="oldItems"/> that were removed from Items starting at
    /// <paramref name="itemIndex"/> (Items space; their visuals are still in the panel).
    /// </summary>
    private void RemoveItemVisuals(IList? oldItems, int itemIndex)
    {
        int count = oldItems?.Count ?? 1;

        if (!_isSyncingVisualAuthoredItems && InnerPanel != null && itemIndex >= 0 && count > 0)
        {
            // The removed items are consecutive in Items, so their visuals are the next count item
            // visuals from the first one, skipping other children. They are collected before any
            // is detached, since detaching shifts the panel indices.
            var children = InnerPanel.Children;
            int panelIndex = GetPanelIndexForItemIndex(itemIndex);
            if (count == 1)
            {
                if (panelIndex < children.Count)
                {
                    children[panelIndex].Parent = null;
                }
            }
            else
            {
                var toDetach = new List<GraphicalUiElement>(count);
                for (int p = panelIndex; p < children.Count && toDetach.Count < count; p++)
                {
                    if (_itemsByVisual.ContainsKey(children[p]))
                    {
                        toDetach.Add(children[p]);
                    }
                }

                RunWithAllLayoutSuspended(() =>
                {
                    foreach (var visual in toDetach)
                    {
                        visual.Parent = null;
                    }
                }, InnerPanel);
            }
        }

        if (oldItems != null)
        {
            for (int i = 0; i < oldItems.Count; i++)
            {
                object? removed = oldItems[i];
                _visualAuthoredItems.RemoveAll(authored => ReferenceEquals(authored, removed));
            }
        }
    }

    private void MoveItemVisualAndRow(int oldIndex, int newIndex)
    {
        if (InnerPanel != null)
        {
            IsMovingInnerPanelChildInternally = true;
            try
            {
                // The visual takes the place of the one now at newIndex. Decorations follow their anchor afterwards.
                int from = GetPanelIndexForItemIndex(oldIndex);
                int to = GetPanelIndexForItemIndex(newIndex);
                if (from < InnerPanel.Children.Count)
                {
                    InnerPanel.Children.Move(from, global::System.Math.Min(to, InnerPanel.Children.Count - 1));
                }
            }
            finally
            {
                IsMovingInnerPanelChildInternally = false;
            }
        }

        HandleCollectionItemMoved(oldIndex, newIndex);
    }

    protected virtual void HandleCreatedItemVisual(GraphicalUiElement newVisual, object item)
    {

    }

    protected virtual void HandleCollectionNewItemCreated(FrameworkElement newItem, int newItemIndex) { }
    protected virtual void HandleCollectionItemRemoved(int indexToRemoveFrom, FrameworkElement removedItem) { }

    /// <summary>
    /// Called once after <see cref="HandleCollectionItemRemoved"/> has run for every visual removed
    /// from InnerPanel by a single change, so derived controls can react to the removal as a whole.
    /// </summary>
    protected virtual void HandleCollectionItemsRemoved() { }
    protected virtual void HandleCollectionReset() { }
    protected virtual void HandleCollectionReplace(int index) { }
    protected virtual void HandleCollectionItemMoved(int oldIndex, int newIndex) { }

    /// <summary>
    /// True while this control moves an InnerPanel child itself and syncs its own collections,
    /// so <see cref="HandleInnerPanelChildMovedExternally"/> does not sync them a second time.
    /// </summary>
    protected bool IsMovingInnerPanelChildInternally { get; set; }

    /// <summary>
    /// Called when code outside this control (for example hot reload) moves a child within
    /// InnerPanel.Children directly, so derived controls can bring their own collections in line.
    /// </summary>
    /// <param name="newPanelIndex">The InnerPanel.Children index the child now occupies.</param>
    protected virtual void HandleInnerPanelChildMovedExternally(int newPanelIndex) { }

    /// <summary>
    /// Refills a derived control's row list from InnerPanel, which can also hold children that are not rows.
    /// </summary>
    private protected void RefreshRowsFromPanel<T>(List<T> rows) where T : FrameworkElement
    {
        rows.Clear();
        if (InnerPanel != null)
        {
            rows.AddRange(InnerPanel.Children.Select(child => (child as InteractiveGue)?.FormsControlAsObject).OfType<T>());
        }
    }

    private void ClearVisualsInternal()
    {
        // Decorations are anchored to items; clearing the items invalidates every anchor, so drop
        // the decoration bookkeeping too (their visuals are removed by the Children.Clear below).
        // See issue #3305.
        foreach (var decoration in _decorations)
        {
            if (decoration.Visual.Parent == InnerPanel)
            {
                decoration.Visual.Parent = null;
            }
        }
        _decorations.Clear();

        if (InnerPanel != null)
        {
            InnerPanel.Children!.Clear();
        }
    }


    protected void OnItemClicked(object? sender, EventArgs args)
    {
        ItemClicked?.Invoke(sender, args);
    }

    protected void OnItemPushed(object? sender, EventArgs args)
    {
        ItemPushed?.Invoke(sender, args);
    }

    #endregion

    #region Update To

    // A bound Items whose BindingContext became null (for example by leaving the root) is released, so
    // the control stops following the view model's collection until a context is assigned again.
    internal override void OnBindingContextRelayed()
    {
        base.OnBindingContextRelayed();
        if (BindingContext is null && IsDataBound(nameof(Items)))
        {
            Items = null;
        }
    }

    /// <summary>
    /// Applies the state to ItemsControlCategory, the category the file-based ItemsControl components define,
    /// as well as ScrollViewerCategory, which the code-only <c>ItemsControlVisual</c> inherits. A visual without
    /// one of the two ignores that set.
    /// </summary>
    public override void UpdateState()
    {
        base.UpdateState();
        ApplyInteractionState(ItemsControlCategoryName, ItemsControlCategoryName + "State", GetDesiredState());
    }

    public const string ItemsControlCategoryName = "ItemsControlCategory";
    #endregion
}

/// <summary>
/// Forwards a collection's CollectionChanged to its owner while holding the owner weakly, so the
/// collection never keeps the owner alive. Unsubscribes itself on the first change after the owner is
/// collected.
/// </summary>
internal sealed class WeakCollectionChangedListener<TOwner> where TOwner : class
{
    private readonly INotifyCollectionChanged _source;
    private readonly WeakReference<TOwner> _owner;
    // Must not capture the owner, or the source would keep it alive through this delegate.
    private readonly Action<TOwner, object?, NotifyCollectionChangedEventArgs> _handler;

    public WeakCollectionChangedListener(INotifyCollectionChanged source, TOwner owner,
        Action<TOwner, object?, NotifyCollectionChangedEventArgs> handler)
    {
        _source = source;
        _owner = new WeakReference<TOwner>(owner);
        _handler = handler;
        _source.CollectionChanged += HandleCollectionChanged;
    }

    private void HandleCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_owner.TryGetTarget(out TOwner? owner))
        {
            _handler(owner, sender, e);
        }
        else
        {
            Dispose();
        }
    }

    public void Dispose() => _source.CollectionChanged -= HandleCollectionChanged;
}
