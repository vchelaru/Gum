using Gum.Forms.Controls.Primitives;
using Gum.Input;
using Gum.Wireframe;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using GamepadButton = Gum.Input.GamepadButton;

namespace Gum.Forms.Controls;

/// <summary>
/// A control showing a strip of tab headers and the content page of the selected tab. Each entry in
/// <see cref="ItemsControl.Items"/> makes one <see cref="TabItem"/> header in the strip (the visual's
/// InnerPanelInstance) and one <see cref="TabPage"/> in the content panel (the visual's
/// ContentPanelInstance), paired by position.
/// </summary>
/// <remarks>
/// A data item's header comes from <see cref="ItemsControl.VisualTemplate"/> (or the default TabItem
/// visual showing the item's ToString), and its page from <see cref="ContentTemplate"/> with the item as
/// BindingContext. A TabItem added to Items directly uses its <see cref="TabItem.Content"/> for the page.
/// </remarks>
public class TabControl : ItemsControl, IGamepadButtonReceiver, IKeyboardShortcutReceiver
{
    /// <summary>The name of the visual's child that holds the pages.</summary>
    public const string ContentPanelInstanceName = "ContentPanelInstance";

    /// <summary>The visual's category that shows or hides the page area, set from <see cref="IsTabStripOnly"/>.</summary>
    public const string PageAreaCategoryName = "PageArea";

    /// <summary>The PageArea state applied while <see cref="IsTabStripOnly"/> is false.</summary>
    public const string PageAreaShownStateName = "Shown";

    /// <summary>The PageArea state applied while <see cref="IsTabStripOnly"/> is true.</summary>
    public const string PageAreaHiddenStateName = "Hidden";

    // Initialized before the base constructor runs ReactToVisualChanged.
    private readonly ItemSelection<TabItem> _selection = new ItemSelection<TabItem>();
    private readonly List<TabItem> _tabItems = new List<TabItem>();
    private readonly List<TabPage> _authoredPages = new List<TabPage>();
    // Every page adopted from a Visual. The Visual owns these, so a Visual swap leaves them in place.
    private readonly HashSet<TabPage> _visualOwnedPages = new HashSet<TabPage>();
    // Pages this control made for tabs with no page of their own. A page that appears in the content
    // panel replaces one.
    private readonly HashSet<TabPage> _placeholderPages = new HashSet<TabPage>();
    // Placeholders a page replaced while the content panel was raising its change event, which cannot be
    // edited then. They stay hidden until the next flush takes them out of the panel.
    private readonly List<TabPage> _replacedPlaceholders = new List<TabPage>();

    private GraphicalUiElement? _contentPanel;
    // The panel the pages were last in, kept while a hot reload leaves the Visual without one.
    private GraphicalUiElement? _pagesOwner;
    private bool _isSyncingSelection;
    private bool _isReactingToVisual;
    // True while this control edits the content panel itself, so its change event is not read as an outside edit.
    private bool _isEditingContentPanel;
    private bool _isHandlingContentPanelEvent;
    // What a bound view model was last given: the empty control's -1 and null until the first push.
    private int _lastPushedSelectedIndex = -1;
    // The SelectedIndex the references that read it last saw, so a shift with no selection change is reported once.
    private int _lastReportedSelectedIndex = -1;
    // The SelectedIndex a project defines (the behavior's declared 0), waiting for the tabs the owning
    // screen parents into the strip after this control is built. Any other selection change drops it.
    private int? _deferredDefaultSelectedIndex;
    private object? _lastPushedSelectedObject;

    /// <summary>The tab headers, in strip order.</summary>
    public ReadOnlyCollection<TabItem> TabItems { get; }

    /// <summary>The pages, paired with <see cref="TabItems"/> by position. Read-only: add tabs through Items.</summary>
    public IReadOnlyList<TabPage> Pages
    {
        get
        {
            FlushContentPanelEdits();
            List<TabPage> pages = new List<TabPage>(_tabItems.Count);
            foreach (TabItem tab in _tabItems)
            {
                if (tab.Page != null)
                {
                    pages.Add(tab.Page);
                }
            }
            return pages;
        }
    }

    /// <summary>The container that holds the pages, found by the name ContentPanelInstance.</summary>
    public GraphicalUiElement? ContentPanel
    {
        get
        {
            FlushContentPanelEdits();
            return _contentPanel;
        }
    }

    VisualTemplate? _contentTemplate;

    /// <summary>
    /// Creates the content of each data item's page. The created visual is placed in a TabPage, with
    /// the item as its BindingContext. Changing it rebuilds every tab.
    /// </summary>
    public VisualTemplate? ContentTemplate
    {
        get => _contentTemplate;
        set
        {
            if (value != _contentTemplate)
            {
                _contentTemplate = value;
                if (Items.Count > 0)
                {
                    HandleItemsCollectionChanged(this,
                        new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
                }
            }
        }
    }

    /// <summary>
    /// The index of the selected tab, or -1 when none is selected. As with ListBox, adding tabs does
    /// not select one, removing or replacing the selected tab leaves none selected, and an index out
    /// of range is ignored.
    /// </summary>
    public int SelectedIndex
    {
        get => _selection.Count > 0 ? _tabItems.IndexOf(_selection.SelectedRows[0]) : -1;
        set
        {
            if (value > -1 && value < _tabItems.Count)
            {
                SelectTab(_tabItems[value]);
            }
            else if (value == -1)
            {
                SelectTab(null);
            }
        }
    }

    /// <summary>
    /// The item in Items whose tab is selected (the TabItem itself for a tab added directly), or null.
    /// </summary>
    public object? SelectedObject
    {
        get => _selection.Count > 0 ? _selection.SelectedRows[0].DataObject : null;
        set
        {
            int index = value == null ? -1 : ItemSelection<TabItem>.IndexOfData(_tabItems, value);
            SelectTab(index > -1 ? _tabItems[index] : null);
        }
    }

    /// <summary>
    /// Allows deselecting the selected tab by clicking it again (or pressing confirm on it). Setting
    /// <see cref="SelectedIndex"/> to -1 in code works either way.
    /// </summary>
    public bool SelectedTabTogglesOff { get; set; }

    /// <summary>
    /// Raised whenever the selected tab changes. AddedItems and RemovedItems hold the data objects.
    /// </summary>
    public event Action<object, SelectionChangedEventArgs>? SelectionChanged;

    /// <summary>
    /// Raised when the selected tab changes because of user input: pushing a tab, the keyboard
    /// (Left/Right, Ctrl+Tab), or the next and previous tab gamepad buttons. Not raised when the
    /// selection is changed in code, such as by assigning <see cref="SelectedIndex"/>. It is raised
    /// right after <see cref="SelectionChanged"/>, with the same arguments.
    /// </summary>
    public event Action<object, SelectionChangedEventArgs>? SelectionChangedByUi;

    // Initialized here rather than in the constructor, which runs after ReactToVisualChanged and would
    // overwrite a value generated code set there.
    private bool _isTabStripFocusable = true;

    /// <summary>
    /// The gamepad button that selects the next tab while this control or any control in its pages has
    /// focus. RightShoulder (RB) by default; null turns it off.
    /// </summary>
    public GamepadButton? NextTabGamepadButton { get; set; } = GamepadButton.RightShoulder;

    /// <summary>
    /// The gamepad button that selects the previous tab while this control or any control in its pages has
    /// focus. LeftShoulder (LB) by default; null turns it off.
    /// </summary>
    public GamepadButton? PreviousTabGamepadButton { get; set; } = GamepadButton.LeftShoulder;

    /// <summary>
    /// Whether the tab strip takes focus during gamepad and keyboard navigation. True by default: the strip
    /// is a stop where Left/Right switch tabs and Down or A moves into the selected page; Up from the top of
    /// the page comes back to it. When false, navigation never stops on the strip, and the tab buttons
    /// (<see cref="NextTabGamepadButton"/>, Ctrl+Tab) switch tabs and move focus into the new page.
    /// </summary>
    public bool IsTabStripFocusable
    {
        get => _isTabStripFocusable;
        set
        {
            _isTabStripFocusable = value;
            UpdateTabFocusStates();
        }
    }

    /// <summary>
    /// Whether stepping past the last tab selects the first and stepping before the first selects the
    /// last. False by default, so selection stops at either end.
    /// </summary>
    public bool WrapsSelection { get; set; }

    // Initialized here rather than in the constructor, for the same reason as _isTabStripFocusable.
    private bool _isTabStripOnly;

    /// <summary>
    /// Whether the control shows only its tab strip, for an app that shows its own content for the selected
    /// tab. When true, no <see cref="TabPage"/>s are made, the visual hides its page area and takes only the
    /// strip's height, and navigation never enters a page. Selection, <see cref="SelectionChanged"/> and tab
    /// stepping work as usual. Turning it off makes the pages again from each tab's content.
    /// </summary>
    /// <remarks>
    /// The visual is told through its PageArea category (states Shown and Hidden). A visual without that
    /// category still gets no pages, but keeps drawing its page area.
    /// </remarks>
    public bool IsTabStripOnly
    {
        get => _isTabStripOnly;
        set
        {
            if (value == _isTabStripOnly)
            {
                return;
            }
            _isTabStripOnly = value;
            if (value)
            {
                RemoveAllPages();
            }
            else
            {
                RestoreAllPages();
            }
            UpdatePageAreaState();
        }
    }

    public TabControl() : base()
    {
        TabItems = new ReadOnlyCollection<TabItem>(_tabItems);
        // Left/Right switch tabs, so they do not also move focus.
        IsUsingLeftAndRightGamepadDirectionsForNavigation = false;
    }

    public TabControl(InteractiveGue visual) : base(visual)
    {
        TabItems = new ReadOnlyCollection<TabItem>(_tabItems);
        IsUsingLeftAndRightGamepadDirectionsForNavigation = false;
    }

    /// <summary>
    /// Adds a tab showing <paramref name="header"/> with <paramref name="content"/> (a FrameworkElement,
    /// a GraphicalUiElement or a TabPage) in its page. The header is built from
    /// <see cref="ItemsControl.FrameworkElementTemplate"/> or <see cref="ItemsControl.VisualTemplate"/> when
    /// one is set; a VisualTemplate receives <paramref name="header"/> as its item.
    /// </summary>
    /// <returns>The added tab.</returns>
    public TabItem AddTab(string? header, object? content = null)
    {
        TabItem tab = CreateTemplatedTab(header);
        tab.Header = header;
        tab.Content = content;
        Items.Add(tab);
        return tab;
    }

    private TabItem CreateTemplatedTab(string? header)
    {
        if (FrameworkElementTemplate != null)
        {
            return CreateTabFromFrameworkElementTemplate();
        }
        if (VisualTemplate != null)
        {
            InteractiveGue visual = VisualTemplate.CreateContent(header, createFormsInternally: false) as InteractiveGue
                ?? throw new InvalidOperationException("A TabControl's VisualTemplate must create an InteractiveGue.");
            return visual.FormsControlAsObject as TabItem ?? new TabItem(visual);
        }
        return new TabItem();
    }

    private TabItem CreateTabFromFrameworkElementTemplate() =>
        FrameworkElementTemplate!.CreateContent() as TabItem
            ?? throw new InvalidOperationException("A TabControl's FrameworkElementTemplate must create a TabItem.");

    #region Visual

    protected override void ReactToVisualChanged()
    {
        object? selectedData = _selection.Count > 0 ? _selection.SelectedRows[0].DataObject : null;
        bool hadSelection = _selection.Count > 0;

        FindContentPanel();
        _authoredPages.Clear();
        if (_contentPanel != null)
        {
            foreach (GraphicalUiElement child in _contentPanel.Children)
            {
                if (child is InteractiveGue { FormsControlAsObject: TabPage page })
                {
                    _authoredPages.Add(page);
                }
            }
        }

        _isReactingToVisual = true;
        try
        {
            base.ReactToVisualChanged();
        }
        finally
        {
            _isReactingToVisual = false;
        }

        if (!CanAdoptVisualAuthoredItems)
        {
            // Items belongs to the caller, so the Visual's authored tabs were taken out; their pages go too.
            foreach (TabPage page in _authoredPages)
            {
                if (!IsPageInUse(page))
                {
                    RunContentPanelEdit(() => page.Visual.Parent = null);
                }
            }
        }

        // Tabs added in code above may take pages the Visual authored.
        PairPagesFromContentPanel();

        if (hadSelection)
        {
            // Rows were rebuilt for the new Visual, so the selection is restored by data object, as
            // ListBox does; one with no row in the new Visual is dropped.
            int index = ItemSelection<TabItem>.IndexOfData(_tabItems, selectedData);
            if (index > -1)
            {
                SelectTab(_tabItems[index]);
            }
            else
            {
                SelectionChangedEventArgs args = new SelectionChangedEventArgs();
                args.RemovedItems.Add(selectedData);
                RaiseSelectionChanged(args, byUi: false);
            }
        }
        PushSelectionIfChanged();
        UpdatePageAreaState();
    }

    internal override void RefreshNamedChildren()
    {
        base.RefreshNamedChildren();
        GraphicalUiElement? previous = _contentPanel;
        FindContentPanel();
        if (IsRefreshingAfterReload && _contentPanel != previous)
        {
            PairPagesFromContentPanel();
        }
    }

    private void FindContentPanel()
    {
        UnsubscribeFromContentPanel();
        _contentPanel = Visual.GetGraphicalUiElementByName(ContentPanelInstanceName);
        MoveContent(_pagesOwner, _contentPanel);
        _pagesOwner = _contentPanel ?? _pagesOwner;
        if (_contentPanel != null)
        {
            _contentPanel.Children.CollectionChanged += HandleContentPanelCollectionChanged;
        }
    }

    private void UpdatePageAreaState()
    {
        // A visual without the category (a project component made before it existed) is left as it is.
        if (Visual.Categories.ContainsKey(PageAreaCategoryName))
        {
            Visual.SetProperty(PageAreaCategoryName + "State",
                _isTabStripOnly ? PageAreaHiddenStateName : PageAreaShownStateName);
        }
    }

    /// <inheritdoc/>
    protected override void ReactToVisualRemoved()
    {
        base.ReactToVisualRemoved();
        UnsubscribeFromContentPanel();
        _pagesOwner = null;
    }

    private void UnsubscribeFromContentPanel()
    {
        if (_contentPanel != null)
        {
            _contentPanel.Children.CollectionChanged -= HandleContentPanelCollectionChanged;
        }
    }

    private bool IsPageInUse(TabPage page)
    {
        foreach (TabItem tab in _tabItems)
        {
            if (tab.Page == page)
            {
                return true;
            }
        }
        return false;
    }

    /// <inheritdoc/>
    protected override bool IsAuthoredRow(FrameworkElement control) => control is TabItem;

    /// <inheritdoc/>
    protected override void AdoptAuthoredRow(FrameworkElement row, int rowIndex)
    {
        TabItem tab = (TabItem)row;
        tab.DataObject = tab;
        AdoptVisualAuthoredItem(tab, rowIndex);

        if (!_isTabStripOnly && tab.Page == null && rowIndex < _authoredPages.Count)
        {
            tab.Page = _authoredPages[rowIndex];
            _visualOwnedPages.Add(tab.Page);
        }
        InsertTab(tab, rowIndex);
    }

    #endregion

    #region Item creation

    private const string PerItemBindingContextJustification =
        "Automatic per-item BindingContext assignment when populating from a bound collection, as " +
        "ListBox does. Any by-name VM member resolution happens in the templates' own bindings, which " +
        "already carry this warning at the SetBinding call that created them.";

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = PerItemBindingContextJustification)]
    protected override FrameworkElement CreateNewItemFrameworkElement(object o)
    {
        if (o is TabItem directTab)
        {
            directTab.DataObject = directTab;
            return directTab;
        }

        TabItem tab;
        if (FrameworkElementTemplate != null)
        {
            tab = CreateTabFromFrameworkElementTemplate();
        }
        else
        {
            InteractiveGue visual = CreateHeaderVisual(o);
            tab = visual.FormsControlAsObject as TabItem ?? new TabItem(visual);
        }

        tab.DataObject = o;
        tab.BindingContext = o;
        tab.ShowDataItemHeader(o);
        return tab;
    }

    private static InteractiveGue CreateHeaderVisual(object o)
    {
        if (!DefaultFormsTemplates.TryGetValue(typeof(TabItem), out VisualTemplate? template))
        {
            throw new InvalidOperationException(
                "No default visual is registered for TabItem. Set the TabControl's VisualTemplate, or " +
                "register FrameworkElement.DefaultFormsTemplates[typeof(TabItem)].");
        }
        return template.CreateContent(o, createFormsInternally: true) as InteractiveGue
            ?? throw new InvalidOperationException("The TabItem visual template must create an InteractiveGue.");
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = PerItemBindingContextJustification)]
    protected override void HandleCreatedItemVisual(GraphicalUiElement newVisual, object item)
    {
        // The VisualTemplate path creates the header visual without a Forms control.
        if (newVisual is InteractiveGue interactiveGue)
        {
            TabItem tab = interactiveGue.FormsControlAsObject as TabItem ?? new TabItem(interactiveGue);
            tab.DataObject = item;
            tab.BindingContext = item;
            // As on the default path, the header shows the item's text unless the template binds it.
            tab.ShowDataItemHeader(item);
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = PerItemBindingContextJustification)]
    private TabPage CreatePage(TabItem tab)
    {
        object? data = tab.DataObject;
        if (data != null && !ReferenceEquals(data, tab))
        {
            TabPage dataPage = new TabPage();
            if (ContentTemplate != null)
            {
                GraphicalUiElement content = ContentTemplate.CreateContent(data, createFormsInternally: true);
                if (content is InteractiveGue { FormsControlAsObject: TabPage templatePage })
                {
                    dataPage = templatePage;
                }
                else
                {
                    dataPage.ContentContainer.Children.Add(content);
                }
            }
            dataPage.BindingContext = data;
            return dataPage;
        }

        switch (tab.Content)
        {
            case TabPage contentPage:
                return contentPage;
            case FrameworkElement element:
                {
                    TabPage page = new TabPage();
                    page.ContentContainer.Children.Add(element.Visual);
                    return page;
                }
            case GraphicalUiElement visual:
                {
                    TabPage page = new TabPage();
                    page.ContentContainer.Children.Add(visual);
                    return page;
                }
            default:
                {
                    TabPage placeholder = new TabPage();
                    _placeholderPages.Add(placeholder);
                    return placeholder;
                }
        }
    }

    #endregion

    #region Collection changes

    protected override void HandleCollectionNewItemCreated(FrameworkElement newItem, int newItemIndex)
    {
        if (newItem is TabItem tab)
        {
            // A tab put straight into the strip (not through Items) is the Visual owner's, who parents its
            // pages into the content panel too, so it gets no placeholder until the control is read.
            bool isParentedByVisualOwner = tab.DataObject == null && !Items.Contains(tab);
            tab.DataObject ??= tab;
            InsertTab(tab, CountTabItemsInPanelBefore(newItemIndex), createPage: !isParentedByVisualOwner);
            // A tab with no page of its own takes a page the content panel already holds.
            PairPagesFromContentPanel();
        }
    }

    protected override void HandleItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        base.HandleItemsCollectionChanged(sender, e);
        // An insert, removal or move before the selected tab shifts SelectedIndex without changing
        // the selection, so it is pushed and reported here too.
        ReportSelectedIndexIfShifted();
        PushSelectionIfChanged();
    }

    /// <inheritdoc/>
    internal override bool TryDeferDesignDefault(string propertyName, object value)
    {
        if (propertyName != nameof(SelectedIndex) || value is not int index || index < _tabItems.Count)
        {
            return false;
        }

        _deferredDefaultSelectedIndex = index;
        return true;
    }

    private void InsertTab(TabItem tab, int tabIndex, bool createPage = true)
    {
        _tabItems.Insert(tabIndex, tab);
        tab.IsSelectedChangedInternal += HandleTabIsSelectedChanged;
        tab.Owner = this;

        if (createPage && !_isTabStripOnly)
        {
            tab.Page ??= CreatePage(tab);
        }
        if (tab.Page != null)
        {
            tab.Page.IsSelected = tab.IsSelected;
            PlacePage(tab.Page, tabIndex);
        }

        if (_deferredDefaultSelectedIndex is int deferred && deferred < _tabItems.Count)
        {
            SelectTab(_tabItems[deferred]);
        }
    }

    /// <summary>Puts the page in the content panel before the page of the next tab that has one there.</summary>
    private void PlacePage(TabPage page, int tabIndex)
    {
        if (_contentPanel == null || page.Visual.Parent == _contentPanel)
        {
            return;
        }

        int insertAt = _contentPanel.Children.Count;
        for (int i = tabIndex + 1; i < _tabItems.Count; i++)
        {
            GraphicalUiElement? nextPageVisual = _tabItems[i].Page?.Visual;
            if (nextPageVisual != null && nextPageVisual.Parent == _contentPanel)
            {
                insertAt = _contentPanel.Children.IndexOf(nextPageVisual);
                break;
            }
        }
        GraphicalUiElement contentPanel = _contentPanel;
        RunContentPanelEdit(() =>
        {
            contentPanel.Children.Insert(insertAt, page.Visual);
            page.Visual.Parent = contentPanel;
        });
    }

    private void RunContentPanelEdit(Action edit)
    {
        bool wasEditing = _isEditingContentPanel;
        _isEditingContentPanel = true;
        try
        {
            edit();
        }
        finally
        {
            _isEditingContentPanel = wasEditing;
        }
    }

    private int CountTabItemsInPanelBefore(int panelIndex)
    {
        int count = 0;
        if (InnerPanel == null)
        {
            return count;
        }
        for (int i = 0; i < panelIndex && i < InnerPanel.Children.Count; i++)
        {
            if (InnerPanel.Children[i] is InteractiveGue { FormsControlAsObject: TabItem })
            {
                count++;
            }
        }
        return count;
    }

    protected override void HandleCollectionItemRemoved(int indexToRemoveFrom, FrameworkElement removedItem)
    {
        if (removedItem is TabItem tab)
        {
            RemoveTab(tab, detachVisualOwnedPage: true);
            _selection.HandleRowRemoved(tab);
        }
    }

    private void RemoveTab(TabItem tab, bool detachVisualOwnedPage)
    {
        _tabItems.Remove(tab);
        tab.IsSelectedChangedInternal -= HandleTabIsSelectedChanged;
        tab.Owner = null;
        tab.ShowsStripFocus = false;
        TabPage? page = tab.Page;
        if (page != null && (detachVisualOwnedPage || !_visualOwnedPages.Contains(page)) &&
            page.Visual.Parent == _contentPanel && _contentPanel != null)
        {
            RunContentPanelEdit(() => page.Visual.Parent = null);
        }
        if (page != null)
        {
            _placeholderPages.Remove(page);
        }
        if (page != null && _visualOwnedPages.Contains(page))
        {
            // A Visual-owned page is only ever paired while its Visual is current.
            tab.Page = null;
        }
    }

    protected override void HandleCollectionItemsRemoved()
    {
        if (!_selection.HasRemovedSelection)
        {
            return;
        }

        // As with ListBox, removing the selected tab leaves nothing selected.
        SelectionChangedEventArgs args = new SelectionChangedEventArgs();
        _selection.TakeRemovedSelection(args.RemovedItems);
        SyncSelection(args);
        RaiseSelectionChanged(args, byUi: false);
    }

    protected override void HandleCollectionReset()
    {
        bool hadSelection = _selection.Count > 0;
        SelectionChangedEventArgs args = new SelectionChangedEventArgs();
        if (hadSelection)
        {
            args.RemovedItems.Add(_selection.SelectedRows[0].DataObject);
        }

        foreach (TabItem tab in _tabItems.ToArray())
        {
            // A Visual swap leaves the old Visual's own pages where they are.
            RemoveTab(tab, detachVisualOwnedPage: !_isReactingToVisual);
            tab.IsSelected = false;
        }
        _selection.Clear();

        if (hadSelection && !_isReactingToVisual)
        {
            RaiseSelectionChanged(args, byUi: false);
        }
    }

    protected override void HandleCollectionItemMoved(int oldIndex, int newIndex)
    {
        // Rebuild the tab order from the strip, then put the pages in the same order.
        _tabItems.Clear();
        if (InnerPanel != null)
        {
            foreach (GraphicalUiElement child in InnerPanel.Children)
            {
                if (child is InteractiveGue { FormsControlAsObject: TabItem tab })
                {
                    _tabItems.Add(tab);
                }
            }
        }
        ReorderPages();
    }

    private void ReorderPages()
    {
        GraphicalUiElement? contentPanel = _contentPanel;
        if (contentPanel == null)
        {
            return;
        }

        // The slots the pages occupy now, in panel order; the pages fill them in tab order so other
        // children of the content panel keep their places.
        List<int> slots = new List<int>();
        List<GraphicalUiElement> pagesInTabOrder = new List<GraphicalUiElement>();
        foreach (TabItem tab in _tabItems)
        {
            GraphicalUiElement? pageVisual = tab.Page?.Visual;
            if (pageVisual != null && pageVisual.Parent == contentPanel)
            {
                slots.Add(contentPanel.Children.IndexOf(pageVisual));
                pagesInTabOrder.Add(pageVisual);
            }
        }
        slots.Sort();

        for (int i = 0; i < pagesInTabOrder.Count; i++)
        {
            int currentIndex = contentPanel.Children.IndexOf(pagesInTabOrder[i]);
            int targetIndex = slots[i];
            if (currentIndex != targetIndex)
            {
                RunContentPanelEdit(() => contentPanel.Children.Move(currentIndex, targetIndex));
            }
        }
    }

    #endregion

    #region Pages in the content panel

    // A screen parents its pages into the content panel at any time, so the pages the Visual authored
    // are re-paired by position whenever the panel or the tabs change.

    private void HandleContentPanelCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_isEditingContentPanel || _isReactingToVisual)
        {
            return;
        }

        _isHandlingContentPanelEvent = true;
        try
        {
            PairPagesFromContentPanel();
        }
        finally
        {
            _isHandlingContentPanelEvent = false;
        }
    }

    /// <summary>
    /// Pairs the tabs that have no page of their own (a placeholder, or a page the Visual authored) with
    /// the TabPages in the content panel, in panel order. A tab whose page left the panel has none until
    /// <see cref="FlushContentPanelEdits"/> makes it a placeholder, and a page with no tab to take it stays in the panel unpaired. Pages a data
    /// item or a tab's Content made are never touched.
    /// </summary>
    private void PairPagesFromContentPanel()
    {
        GraphicalUiElement? contentPanel = _contentPanel;
        if (contentPanel == null || _isEditingContentPanel || _isReactingToVisual || _isTabStripOnly)
        {
            return;
        }

        List<TabItem> pagelessTabs = new List<TabItem>();
        HashSet<TabPage> explicitPages = new HashSet<TabPage>();
        foreach (TabItem tab in _tabItems)
        {
            bool isDataBacked = !ReferenceEquals(tab.DataObject, tab);
            if (tab.Page == null || (!isDataBacked &&
                (_placeholderPages.Contains(tab.Page) || _visualOwnedPages.Contains(tab.Page))))
            {
                pagelessTabs.Add(tab);
            }
            else
            {
                explicitPages.Add(tab.Page);
            }
        }

        List<TabPage> panelPages = new List<TabPage>();
        foreach (GraphicalUiElement child in contentPanel.Children)
        {
            if (child is InteractiveGue { FormsControlAsObject: TabPage page } &&
                !explicitPages.Contains(page) && !_placeholderPages.Contains(page) &&
                !_replacedPlaceholders.Contains(page))
            {
                panelPages.Add(page);
            }
        }

        RunContentPanelEdit(() =>
        {
            for (int i = 0; i < pagelessTabs.Count; i++)
            {
                TabItem tab = pagelessTabs[i];
                TabPage? wanted = i < panelPages.Count ? panelPages[i] : null;
                if (wanted == tab.Page && wanted != null)
                {
                    continue;
                }

                if (wanted != null)
                {
                    if (tab.Page != null && _placeholderPages.Remove(tab.Page))
                    {
                        tab.Page.IsSelected = false;
                        _replacedPlaceholders.Add(tab.Page);
                    }
                    tab.Page = wanted;
                    _visualOwnedPages.Add(wanted);
                    wanted.IsSelected = tab.IsSelected;
                }
                else if (tab.Page == null || !_placeholderPages.Contains(tab.Page))
                {
                    // Its page left the panel: it has none until the flush makes a placeholder.
                    tab.Page = null;
                }
            }
        });

        _visualOwnedPages.RemoveWhere(page => !contentPanel.Children.Contains(page.Visual) || !IsPageInUse(page));
        // A page no tab took (or lost its tab) has no selection to show.
        foreach (TabPage page in panelPages)
        {
            if (!IsPageInUse(page))
            {
                page.IsSelected = false;
            }
        }
    }

    /// <summary>
    /// Takes the placeholders a page replaced out of the content panel, makes a placeholder for every tab
    /// still without a page and puts the placeholders into the panel. A change event of the panel cannot
    /// edit the panel, and a screen parents its pages after its tabs, so those edits wait here until the
    /// control is next read or changed.
    /// </summary>
    private void FlushContentPanelEdits()
    {
        GraphicalUiElement? contentPanel = _contentPanel;
        if (contentPanel == null || _isEditingContentPanel || _isHandlingContentPanelEvent || _isReactingToVisual ||
            _isTabStripOnly)
        {
            return;
        }

        foreach (TabPage replaced in _replacedPlaceholders)
        {
            if (replaced.Visual.Parent == contentPanel)
            {
                RunContentPanelEdit(() => replaced.Visual.Parent = null);
            }
        }
        _replacedPlaceholders.Clear();

        for (int i = 0; i < _tabItems.Count; i++)
        {
            TabItem tab = _tabItems[i];
            if (tab.Page == null)
            {
                tab.Page = CreatePage(tab);
                tab.Page.IsSelected = tab.IsSelected;
            }
            if (_placeholderPages.Contains(tab.Page))
            {
                PlacePage(tab.Page, i);
            }
        }
    }

    /// <summary>
    /// Takes every page this control placed out of the content panel and unpairs every page, for
    /// <see cref="IsTabStripOnly"/>. Pages the Visual owns stay in the panel, hidden with it.
    /// </summary>
    private void RemoveAllPages()
    {
        GraphicalUiElement? contentPanel = _contentPanel;
        foreach (TabItem tab in _tabItems)
        {
            TabPage? page = tab.Page;
            if (page == null)
            {
                continue;
            }
            if (contentPanel != null && page.Visual.Parent == contentPanel && !_visualOwnedPages.Contains(page))
            {
                RunContentPanelEdit(() => page.Visual.Parent = null);
            }
            page.IsSelected = false;
            tab.Page = null;
        }
        foreach (TabPage replaced in _replacedPlaceholders)
        {
            if (contentPanel != null && replaced.Visual.Parent == contentPanel)
            {
                RunContentPanelEdit(() => replaced.Visual.Parent = null);
            }
        }
        _replacedPlaceholders.Clear();
        _placeholderPages.Clear();
        _visualOwnedPages.Clear();
    }

    /// <summary>
    /// Makes the pages again when <see cref="IsTabStripOnly"/> is turned off: from each tab's data item or
    /// content, then the Visual's own pages by position, then placeholders for the rest.
    /// </summary>
    private void RestoreAllPages()
    {
        for (int i = 0; i < _tabItems.Count; i++)
        {
            TabItem tab = _tabItems[i];
            if (tab.Page == null && (!ReferenceEquals(tab.DataObject, tab) || tab.Content != null))
            {
                tab.Page = CreatePage(tab);
                tab.Page.IsSelected = tab.IsSelected;
                PlacePage(tab.Page, i);
            }
        }
        PairPagesFromContentPanel();
        FlushContentPanelEdits();
    }

    #endregion

    #region Selection

    private void SelectTab(TabItem? tab)
    {
        _deferredDefaultSelectedIndex = null;
        FlushContentPanelEdits();
        bool isAlreadyTheSelection = tab == null
            ? _selection.Count == 0
            : _selection.Count == 1 && _selection.Contains(tab);
        if (isAlreadyTheSelection)
        {
            return;
        }

        SelectionChangedEventArgs args = new SelectionChangedEventArgs();
        if (tab == null)
        {
            _selection.Clear();
        }
        else
        {
            _selection.SelectOnly(tab);
        }
        SyncSelection(args);
        RaiseSelectionChanged(args, byUi: _isUiSelectionChange);
    }

    private void HandleTabIsSelectedChanged(TabItem tab)
    {
        if (_isSyncingSelection)
        {
            return;
        }

        // The tab already flipped its own IsSelected, so it is reported here rather than by the sync.
        _deferredDefaultSelectedIndex = null;
        SelectionChangedEventArgs args = new SelectionChangedEventArgs();
        if (tab.IsSelected && !_selection.Contains(tab))
        {
            args.AddedItems.Add(tab.DataObject);
            _selection.SelectOnly(tab);
        }
        else if (!tab.IsSelected && _selection.Contains(tab))
        {
            args.RemovedItems.Add(tab.DataObject);
            _selection.Remove(tab);
        }
        else
        {
            return;
        }
        SyncSelection(args);
        RaiseSelectionChanged(args, byUi: _isUiSelectionChange || tab.IsSelectingFromUi);
    }

    private void SyncSelection(SelectionChangedEventArgs args)
    {
        _isSyncingSelection = true;
        try
        {
            _selection.SyncIsSelected(_tabItems, args.AddedItems, args.RemovedItems);
        }
        finally
        {
            _isSyncingSelection = false;
        }

        foreach (TabItem tab in _tabItems)
        {
            if (tab.Page != null)
            {
                tab.Page.IsSelected = tab.IsSelected;
            }
        }
        UpdateTabFocusStates();
    }

    // True from keyboard or gamepad input until its selection change is raised. A push is marked on the
    // tab instead (TabItem.IsSelectingFromUi).
    private bool _isUiSelectionChange;

    private void RaiseSelectionChanged(SelectionChangedEventArgs args, bool byUi)
    {
        // The input made only this change; one a handler makes in code is not UI-driven.
        _isUiSelectionChange = false;
        if (args.AddedItems.Count > 0 || args.RemovedItems.Count > 0)
        {
            // Every selection change lands here, the setter, a tab pushed by the user, and the default selection
            // a first tab brings, so SelectedIndex is reported from here and not from its setter.
            _lastReportedSelectedIndex = SelectedIndex;
            ReportFormsPropertyChanged(nameof(SelectedIndex));
            SelectionChanged?.Invoke(this, args);
            if (byUi)
            {
                SelectionChangedByUi?.Invoke(this, args);
            }
        }
        PushSelectionIfChanged();
    }

    /// <summary>
    /// An insert, removal or move before the selected tab shifts SelectedIndex without a selection change, so the
    /// references that read it hear about the shift here.
    /// </summary>
    private void ReportSelectedIndexIfShifted()
    {
        int index = SelectedIndex;
        if (index != _lastReportedSelectedIndex)
        {
            _lastReportedSelectedIndex = index;
            ReportFormsPropertyChanged(nameof(SelectedIndex));
        }
    }

    /// <summary>
    /// Pushes SelectedIndex and SelectedObject to a bound view model when either differs from what was
    /// last pushed, whatever changed it, so each change is pushed once.
    /// </summary>
    private void PushSelectionIfChanged()
    {
        int index = SelectedIndex;
        object? selectedObject = SelectedObject;
        bool objectChanged = !ReferenceEquals(selectedObject, _lastPushedSelectedObject);
        bool indexChanged = index != _lastPushedSelectedIndex;
        // Both are recorded before either push, since a push can re-enter through the view model.
        _lastPushedSelectedObject = selectedObject;
        _lastPushedSelectedIndex = index;
        if (objectChanged)
        {
            PushValueToViewModel(nameof(SelectedObject));
        }
        if (indexChanged)
        {
            PushValueToViewModel(nameof(SelectedIndex));
        }
    }

    #endregion

    #region Input

    /// <inheritdoc/>
    internal override bool IsTabStopBeforeItsContent => _isTabStripFocusable;

    /// <inheritdoc/>
    internal override bool IsNavigationStop => _isTabStripFocusable;

    /// <inheritdoc/>
    internal override FrameworkElement? SpatialNavigationStandIn =>
        _isTabStripFocusable && _selection.Count > 0 ? _selection.SelectedRows[0] : null;

    /// <inheritdoc/>
    public override void UpdateState()
    {
        base.UpdateState();
        UpdateTabFocusStates();
    }

    // While the strip has focus, the selected tab shows it.
    private void UpdateTabFocusStates()
    {
        bool showsFocus = IsFocused && _isTabStripFocusable;
        foreach (TabItem tab in _tabItems)
        {
            tab.ShowsStripFocus = showsFocus && tab.IsSelected;
        }
    }

    public override void OnFocusUpdate()
    {
        foreach (var gamepad in FrameworkElement.GamePadsForUiControl)
        {
            bool isOverridePressed = IsSpatialNavigationOverridePressed(gamepad);
            // A moves into the selected page, like Down; with nothing focusable there it confirms.
            if (IsEnabled && !isOverridePressed && gamepad.ButtonPushed(GamepadButton.A))
            {
                if (!TryFocusSelectedPage())
                {
                    HandleConfirm();
                }
                continue;
            }

            HandleGamepadNavigation(gamepad);

            if (IsEnabled && !isOverridePressed)
            {
                if (gamepad.ButtonRepeatRate(GamepadButton.DPadLeft) ||
                    gamepad.LeftStick.AsDPadPushedRepeatRate(DPadDirection.Left))
                {
                    SwitchTab(forward: false);
                }
                else if (gamepad.ButtonRepeatRate(GamepadButton.DPadRight) ||
                    gamepad.LeftStick.AsDPadPushedRepeatRate(DPadDirection.Right))
                {
                    SwitchTab(forward: true);
                }
            }
        }

        bool isKeyboardOverridePressed = IsSpatialNavigationOverridePressedByKeyboard();
#if !FRB
        if (IsEnabled && !isKeyboardOverridePressed)
        {
            foreach (var combo in FrameworkElement.ClickCombos)
            {
                if (combo.IsComboPushed())
                {
                    HandleConfirm();
                    break;
                }
            }
        }
#endif
        foreach (var keyboard in KeyboardsForUiControl)
        {
            if (!IsEnabled || isKeyboardOverridePressed)
            {
                continue;
            }
            if (keyboard.KeyTyped(Gum.Forms.Input.Keys.Right) == true)
            {
                SwitchTab(forward: true);
            }
            if (keyboard.KeyTyped(Gum.Forms.Input.Keys.Left) == true)
            {
                SwitchTab(forward: false);
            }
        }

        base.HandleKeyboardFocusUpdate();
        RaiseFocusUpdate();
    }

    void IGamepadButtonReceiver.OnGamepadButtonPushed(GamepadButtonRoutedEventArgs args)
    {
        bool forward;
        if (NextTabGamepadButton != null && args.Button == NextTabGamepadButton.Value)
        {
            forward = true;
        }
        else if (PreviousTabGamepadButton != null && args.Button == PreviousTabGamepadButton.Value)
        {
            forward = false;
        }
        else
        {
            return;
        }

        if (!IsEnabled)
        {
            return;
        }
        args.Handled = true;
        SwitchTab(forward);
    }

    void IKeyboardShortcutReceiver.OnKeyboardShortcut(RoutedEventArgs args)
    {
        if (!IsEnabled)
        {
            return;
        }
        foreach (var keyboard in KeyboardsForUiControl)
        {
            // Ctrl+Tab selects the next tab and Ctrl+Shift+Tab the previous one.
            if (keyboard.IsCtrlDown && keyboard.KeyTyped(Gum.Forms.Input.Keys.Tab))
            {
                args.Handled = true;
                SwitchTab(forward: !keyboard.IsShiftDown);
                return;
            }
        }
    }

    private void HandleConfirm()
    {
        if (SelectedTabTogglesOff)
        {
            SelectTabFromUi(null);
        }
    }

    /// <summary>
    /// Steps the selection. Focus in a page follows into the new page, since the old one is hidden; focus on
    /// the strip stays there unless the strip is not focusable.
    /// </summary>
    private void SwitchTab(bool forward)
    {
        bool wasFocusInPage = InteractiveGue.CurrentInputReceiver != this;
        int before = SelectedIndex;
        StepSelection(forward);
        if (SelectedIndex != before && (wasFocusInPage || !_isTabStripFocusable))
        {
            if (!TryFocusSelectedPage())
            {
                // Nothing to focus in the new page: the control keeps focus so the tab buttons still work.
                IsFocused = true;
            }
        }
    }

    // Focuses the first focusable control in the selected page.
    private bool TryFocusSelectedPage()
    {
        TabPage? page = _selection.Count > 0 ? _selection.SelectedRows[0].Page : null;
        return page != null && page.TryFocusFirstFocusableDescendant();
    }

    /// <summary>Selects the next or previous enabled tab, stopping at either end unless <see cref="WrapsSelection"/> is set.</summary>
    private void StepSelection(bool forward)
    {
        int current = _selection.GetNavigationRow(_tabItems);
        int target = _selection.GetStepTarget(_tabItems, forward);
        if (WrapsSelection && current > -1 && (target == current || target < 0))
        {
            int wrapped = ItemSelection<TabItem>.FindEnabledRow(_tabItems, forward ? 0 : _tabItems.Count - 1, forward ? 1 : -1);
            if (wrapped > -1)
            {
                target = wrapped;
            }
        }
        if (target > -1)
        {
            SelectTabFromUi(_tabItems[target]);
        }
    }

    /// <summary>Selects the tab as keyboard or gamepad input does, raising SelectionChangedByUi.</summary>
    private void SelectTabFromUi(TabItem? tab)
    {
        _isUiSelectionChange = true;
        try
        {
            SelectTab(tab);
        }
        finally
        {
            _isUiSelectionChange = false;
        }
    }

    #endregion
}
