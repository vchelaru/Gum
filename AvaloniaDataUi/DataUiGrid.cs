using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using AvaloniaDataUi.Controls;
using WpfDataUi;
using WpfDataUi.DataTypes;
using WpfDataUi.EventArguments;

namespace AvaloniaDataUi;

/// <summary>
/// The Avalonia view of a <see cref="DataUiGridModel"/>: a scrolling list of collapsible categories
/// whose rows are <see cref="SingleDataUiContainer"/>s. All category, filter, and multi-select logic
/// lives in the model; the editors for each row come from <see cref="Displayers"/>.
/// </summary>
public class DataUiGrid : UserControl, IDataUiGrid
{
    private readonly DataUiGridModel _model;
    private readonly HashSet<SingleDataUiContainer> _liveContainers;
    private readonly ObservableCollection<MemberCategory> _shownCategories = new ObservableCollection<MemberCategory>();
    private readonly Dictionary<MemberCategory, List<SingleDataUiContainer>> _keptCategories =
        new Dictionary<MemberCategory, List<SingleDataUiContainer>>(ReferenceEqualityComparer.Instance);
    private bool _keepsReplacedCategories;
    private readonly Style[] _rowStripes;
    private bool _alternatesRowBackgrounds = true;
    private readonly ItemsControl _categories;
    private readonly ScrollViewer _scrollViewer;
    private SingleDataUiContainer? _anchorRow;
    private double _anchorViewportTop;
    private bool _hasUserScrollInput;

    /// <summary>Creates a grid that uses the standard editors.</summary>
    public DataUiGrid() : this(CreateStandardRegistry())
    {
    }

    /// <summary>Creates a grid whose rows resolve displayers through <paramref name="displayers"/>.</summary>
    public DataUiGrid(DisplayerRegistry displayers)
    {
        _model = new DataUiGridModel();
        _liveContainers = new HashSet<SingleDataUiContainer>();
        Displayers = displayers;

        ItemsControl categories = new ItemsControl
        {
            ItemsSource = _model.Categories,
            ItemTemplate = new FuncDataTemplate<MemberCategory>((category, _) => new DataUiCategoryView(this, category)),
        };

        _categories = categories;
        _model.Categories.CollectionChanged += HandleCategoriesChanged;
        _scrollViewer = new ScrollViewer
        {
            Content = categories,
            HorizontalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        };
        _scrollViewer.ScrollChanged += HandleScrollChanged;
        AttachUserScrollInput();
        Content = _scrollViewer;

        // Rows alternate a faint dark stripe, as in the WPF grid: 10% black, then 5%.
        _rowStripes = new[] { RowStripe(offset: 1, opacity: 0.10), RowStripe(offset: 0, opacity: 0.05) };
        Styles.AddRange(_rowStripes);
    }

    /// <summary>Defines the <see cref="CategoryHeaderBackground"/> property.</summary>
    public static readonly StyledProperty<IBrush?> CategoryHeaderBackgroundProperty =
        AvaloniaProperty.Register<DataUiGrid, IBrush?>(nameof(CategoryHeaderBackground));

    /// <summary>Defines the <see cref="CategoryHeaderForeground"/> property.</summary>
    public static readonly StyledProperty<IBrush?> CategoryHeaderForegroundProperty =
        AvaloniaProperty.Register<DataUiGrid, IBrush?>(nameof(CategoryHeaderForeground));

    /// <summary>
    /// The header strip of a category with no <see cref="MemberCategory.HeaderColor"/>; transparent
    /// when unset.
    /// </summary>
    public IBrush? CategoryHeaderBackground
    {
        get => GetValue(CategoryHeaderBackgroundProperty);
        set => SetValue(CategoryHeaderBackgroundProperty, value);
    }

    /// <summary>The category names' text brush; the inherited foreground when unset.</summary>
    public IBrush? CategoryHeaderForeground
    {
        get => GetValue(CategoryHeaderForegroundProperty);
        set => SetValue(CategoryHeaderForegroundProperty, value);
    }

    /// <summary>
    /// Defines the inherited OverridesIsDefaultStyling attached property. When true, fields keep the
    /// theme's look whatever their value state, with no default or indeterminate tint: the WPF grid's
    /// property of the same name, which the Gum tool's grids set.
    /// </summary>
    public static readonly AttachedProperty<bool> OverridesIsDefaultStylingProperty =
        AvaloniaProperty.RegisterAttached<DataUiGrid, Control, bool>("OverridesIsDefaultStyling", inherits: true);

    /// <summary>Gets whether default-value tinting is turned off where <paramref name="element"/> sits.</summary>
    public static bool GetOverridesIsDefaultStyling(Control element) => element.GetValue(OverridesIsDefaultStylingProperty);

    /// <summary>Turns default-value tinting off (or back on) for <paramref name="element"/> and its descendants.</summary>
    public static void SetOverridesIsDefaultStyling(Control element, bool value) => element.SetValue(OverridesIsDefaultStylingProperty, value);

    /// <summary>
    /// Wraps each row's editor host before it is shown, for a grid that frames its rows (the Gum
    /// Variables tab adds separators and a set-value marker). Null shows the host as it is.
    /// </summary>
    public Func<Control, Control>? RowDecorator { get; set; }

    /// <summary>
    /// Members that share a row. A category holding both members of a pair shows them side by side, at
    /// the first member's place; a pair missing a member (excluded, or filtered away) shows as ordinary
    /// single rows. Set before the categories are shown.
    /// </summary>
    public IReadOnlyList<RowPair> RowPairs { get; set; } = Array.Empty<RowPair>();

    /// <summary>
    /// When true, the categories one <see cref="SetCategories"/> replaces stay built but hidden until the
    /// next one, and a category object shown again in between gets its rows and editors back instead
    /// of building them all again (laying out a row's editors is most of what a selection costs). Set
    /// before the categories are shown.
    /// </summary>
    public bool KeepsReplacedCategories
    {
        get => _keepsReplacedCategories;
        set
        {
            _keepsReplacedCategories = value;
            _shownCategories.Clear();
            _keptCategories.Clear();
            if (value)
            {
                foreach (MemberCategory category in _model.Categories)
                {
                    _shownCategories.Add(category);
                }
            }
            _categories.ItemsSource = value ? _shownCategories : _model.Categories;
        }
    }

    /// <summary>
    /// Raised with a kept category's view as it is hidden (see <see cref="KeepsReplacedCategories"/>).
    /// Its rows stay in the tree, so whatever a row decoration undoes when its row leaves the tree
    /// is undone here.
    /// </summary>
    public event Action<Control>? CategoryHidden;

    private void HandleCategoriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_keepsReplacedCategories)
        {
            SyncShownCategories(isReplacement: e.Action == NotifyCollectionChangedAction.Reset);
        }
        UpdateHeaderState();
    }

    // Brings the shown categories to the model's, in its order. A replacement hides the categories it
    // drops rather than removing them, and removes the ones an earlier replacement hid.
    private void SyncShownCategories(bool isReplacement)
    {
        HashSet<MemberCategory> wanted = new HashSet<MemberCategory>(_model.Categories, ReferenceEqualityComparer.Instance);
        // A replacement that hides nothing (one that empties an already empty grid on the way to the
        // next view) leaves the earlier kept categories alone.
        bool hidesShown = isReplacement && _shownCategories.Any(category =>
            !wanted.Contains(category) && !_keptCategories.ContainsKey(category));
        for (int i = _shownCategories.Count - 1; i >= 0; i--)
        {
            MemberCategory category = _shownCategories[i];
            if (wanted.Contains(category))
            {
                continue;
            }
            bool remove = _keptCategories.ContainsKey(category)
                ? hidesShown
                : !(isReplacement && TryKeep(category));
            if (remove)
            {
                _keptCategories.Remove(category);
                _shownCategories.RemoveAt(i);
            }
        }

        int next = 0;
        foreach (MemberCategory category in _model.Categories)
        {
            int index = _shownCategories.IndexOf(category);
            if (index >= next)
            {
                if (_keptCategories.Remove(category, out List<SingleDataUiContainer>? rows))
                {
                    if (_categories.ContainerFromItem(category) is Control container)
                    {
                        container.IsVisible = true;
                    }
                    foreach (SingleDataUiContainer row in rows)
                    {
                        _liveContainers.Add(row);
                    }
                }
                next = index + 1;
                continue;
            }
            if (index >= 0)
            {
                // Out of order: rebuilt where it belongs.
                _keptCategories.Remove(category);
                _shownCategories.RemoveAt(index);
                next--;
            }
            _shownCategories.Insert(next, category);
            next++;
        }
    }

    private bool TryKeep(MemberCategory category)
    {
        if (_categories.ContainerFromItem(category) is not Control container)
        {
            return false;
        }
        // Hidden rows stay attached, so they end what they have in progress (a drag, a picked color)
        // here, as removed rows do when they leave the tree.
        foreach (DataUiDisplayBase display in container.GetVisualDescendants().OfType<DataUiDisplayBase>())
        {
            display.EndEditing();
        }
        CategoryHidden?.Invoke(container);
        container.IsVisible = false;
        List<SingleDataUiContainer> rows = _liveContainers
            .Where(row => row.FindAncestorOfType<DataUiCategoryView>()?.Category == category)
            .ToList();
        foreach (SingleDataUiContainer row in rows)
        {
            _liveContainers.Remove(row);
        }
        _keptCategories[category] = rows;
        return true;
    }

    /// <summary>Whether rows alternate a faint dark stripe; on by default, as in the WPF grid.</summary>
    public bool AlternatesRowBackgrounds
    {
        get => _alternatesRowBackgrounds;
        set
        {
            if (_alternatesRowBackgrounds == value)
            {
                return;
            }
            _alternatesRowBackgrounds = value;
            foreach (Style stripe in _rowStripes)
            {
                if (value)
                {
                    Styles.Add(stripe);
                }
                else
                {
                    Styles.Remove(stripe);
                }
            }
        }
    }

    private static Style RowStripe(int offset, double opacity) =>
        new Style(selector => selector.OfType<ItemsControl>().Class(DataUiCategoryView.RowsClass)
            .Child().OfType<ContentPresenter>().NthChild(2, offset))
        {
            Setters = { new Setter(ContentPresenter.BackgroundProperty, new SolidColorBrush(Colors.Black, opacity)) },
        };

    /// <summary>Defines the <see cref="HideLoneCategoryHeader"/> property.</summary>
    public static readonly StyledProperty<bool> HideLoneCategoryHeaderProperty =
        AvaloniaProperty.Register<DataUiGrid, bool>(nameof(HideLoneCategoryHeader));

    /// <summary>
    /// When true and the grid has a single category, that category shows only its rows: a header over
    /// the only group of rows labels nothing, and could collapse everything with no other group to show.
    /// </summary>
    public bool HideLoneCategoryHeader
    {
        get => GetValue(HideLoneCategoryHeaderProperty);
        set => SetValue(HideLoneCategoryHeaderProperty, value);
    }

    /// <summary>What the category views bind to for whether their header shows.</summary>
    internal CategoryHeaderState HeaderState { get; } = new CategoryHeaderState();

    private void UpdateHeaderState() =>
        HeaderState.AreHidden = HideLoneCategoryHeader && _model.Categories.Count <= 1;

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == HideLoneCategoryHeaderProperty)
        {
            UpdateHeaderState();
        }
    }

    /// <summary>Maps displayer keys to controls for this grid's rows.</summary>
    public DisplayerRegistry Displayers { get; set; }

    /// <summary>The model this grid renders.</summary>
    public DataUiGridModel Model => _model;

    /// <inheritdoc/>
    public object? Instance
    {
        get => _model.Instance;
        set => _model.Instance = value;
    }

    /// <inheritdoc/>
    public BulkObservableCollection<MemberCategory> Categories => _model.Categories;

    /// <inheritdoc cref="DataUiGridModel.TypesToIgnore"/>
    public ObservableCollection<Type> TypesToIgnore => _model.TypesToIgnore;

    /// <inheritdoc cref="DataUiGridModel.MembersToIgnore"/>
    public ObservableCollection<string> MembersToIgnore => _model.MembersToIgnore;

    /// <inheritdoc/>
    public event Action<string, PropertyChangedArgs>? PropertyChange
    {
        add => _model.PropertyChange += value;
        remove => _model.PropertyChange -= value;
    }

    /// <summary>Raised before a member is set by the UI.</summary>
    public event Action<string, BeforePropertyChangedArgs>? BeforePropertyChange
    {
        add => _model.BeforePropertyChange += value;
        remove => _model.BeforePropertyChange -= value;
    }

    /// <summary>A registry with every standard editor registered.</summary>
    public static DisplayerRegistry CreateStandardRegistry()
    {
        DisplayerRegistry registry = new DisplayerRegistry();
        registry.Register(typeof(StandardDisplayers.TextBox), typeof(TextBoxDisplay));
        registry.Register(typeof(StandardDisplayers.MultiLineTextBox), typeof(MultiLineTextBoxDisplay));
        registry.Register(typeof(StandardDisplayers.CodeFilePaths), typeof(CodeFilePathsDisplay));
        registry.Register(typeof(StandardDisplayers.ReadOnlyValueWithChip), typeof(ReadOnlyValueWithChipDisplay));
        registry.Register(typeof(StandardDisplayers.KeyChip), typeof(KeyChipDisplay));
        registry.Register(typeof(StandardDisplayers.CheckBox), typeof(CheckBoxDisplay));
        registry.Register(typeof(StandardDisplayers.NullableBool), typeof(NullableBoolDisplay));
        registry.Register(typeof(StandardDisplayers.ComboBox), typeof(ComboBoxDisplay));
        registry.Register(typeof(StandardDisplayers.ListBox), typeof(ListBoxDisplay));
        registry.Register(typeof(StandardDisplayers.Slider), typeof(SliderDisplay));
        registry.Register(typeof(StandardDisplayers.AngleSelector), typeof(AngleSelectorDisplay));
        registry.Register(typeof(StandardDisplayers.FileSelection), typeof(FileSelectionDisplay));
        registry.Register(typeof(StandardDisplayers.MultiFile), typeof(MultiFileDisplay));
        registry.Register(typeof(StandardDisplayers.StringList), typeof(StringListTextBoxDisplay));
        return registry;
    }

    /// <inheritdoc/>
    public void SetCategories(IList<MemberCategory> newCategories) => _model.SetCategories(newCategories);

    /// <inheritdoc/>
    public void SetMultipleCategoryLists(List<List<MemberCategory>> listOfCategoryLists) =>
        _model.SetMultipleCategoryLists(listOfCategoryLists);

    /// <inheritdoc/>
    public void ApplyMemberFilter(Func<InstanceMember, bool>? isMatch) => _model.ApplyMemberFilter(isMatch);

    /// <inheritdoc/>
    public InstanceMember? GetInstanceMember(string memberName) => _model.GetInstanceMember(memberName);

    /// <inheritdoc/>
    public void InsertSpacesInCamelCaseMemberNames() => _model.InsertSpacesInCamelCaseMemberNames();

    /// <inheritdoc/>
    public void Refresh()
    {
        HashSet<InstanceMember> refreshed = new HashSet<InstanceMember>();
        foreach (SingleDataUiContainer container in _liveContainers.ToList())
        {
            // A row whose options come from another variable can need another editor now; a new
            // editor reads its value as it is created.
            if (container.RefreshDisplayerType())
            {
                container.Member!.NotifyIsDefaultChanged();
                refreshed.Add(container.Member);
            }
            else if (container.Displayer is IDataUi dataUi && container.Member != null)
            {
                dataUi.Refresh();
                // The displayer's own Refresh() already re-read the value, but a row-frame decoration
                // bound directly to the member (e.g. the "not default" marker icon) isn't part of the
                // displayer and needs its own notification.
                container.Member.NotifyIsDefaultChanged();
                refreshed.Add(container.Member);
            }
        }

        // Rows without a live editor still raise a change so they read the value when shown.
        foreach (MemberCategory category in _model.Categories)
        {
            foreach (InstanceMember member in category.Members)
            {
                if (!refreshed.Contains(member))
                {
                    member.SimulateValueChanged();
                }
            }
        }
    }

    // Wrapping rows change height when the grid's width changes, which would push the content under
    // the viewport around. The first visible row is remembered while the user scrolls, and when the
    // extent changes without a scroll the offset is shifted so that row stays where it was.
    private void HandleScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (e.OffsetDelta.Y != 0 && _hasUserScrollInput)
        {
            CaptureAnchor();
            UserScrolled?.Invoke(this, EventArgs.Empty);
            return;
        }

        bool extentChangedWithoutScroll = e.ExtentDelta.Y != 0 && e.OffsetDelta.Y == 0;
        if (extentChangedWithoutScroll
            && _anchorRow != null
            && _anchorRow.IsVisible
            && TopLevel.GetTopLevel(_anchorRow) != null
            && _anchorRow.TranslatePoint(new Point(0, 0), _categories) is Point anchorTop)
        {
            double desiredOffset = anchorTop.Y - _anchorViewportTop;
            double maxOffset = Math.Max(0, _scrollViewer.Extent.Height - _scrollViewer.Viewport.Height);
            double clamped = Math.Clamp(desiredOffset, 0, maxOffset);
            if (Math.Abs(clamped - _scrollViewer.Offset.Y) > 0.5)
            {
                _scrollViewer.Offset = new Vector(_scrollViewer.Offset.X, clamped);
                return;
            }
        }

        CaptureAnchor();
    }

    private void CaptureAnchor()
    {
        double offsetY = _scrollViewer.Offset.Y;
        SingleDataUiContainer? best = null;
        double bestTop = double.MaxValue;
        foreach (SingleDataUiContainer container in _liveContainers)
        {
            if (!container.IsVisible || TopLevel.GetTopLevel(container) == null)
            {
                continue;
            }
            Point? top = container.TranslatePoint(new Point(0, 0), _categories);
            if (top is Point point && point.Y + container.Bounds.Height > offsetY && point.Y < bestTop)
            {
                best = container;
                bestTop = point.Y;
            }
        }
        _anchorRow = best;
        _anchorViewportTop = bestTop - offsetY;
    }

    /// <summary>
    /// Raised when the user moves the scroll offset: the wheel or the scroll bar.
    /// Scrolls made in code (a restore, a row brought into view, content changing size) do not raise it.
    /// </summary>
    public event EventHandler? UserScrolled;

    private void AttachUserScrollInput()
    {
        _scrollViewer.AddHandler(PointerWheelChangedEvent, (_, _) => NoteUserScrollInput(),
            global::Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        // A scroll bar raises Scroll only for the user's thumb drags, track clicks and arrow presses.
        _scrollViewer.TemplateApplied += (_, e) =>
        {
            if (e.NameScope.Find<global::Avalonia.Controls.Primitives.ScrollBar>("PART_VerticalScrollBar") is { } bar)
            {
                bar.Scroll += (_, _) => NoteUserScrollInput();
            }
        };
    }

    // The wheel or scroll bar scrolls in the layout pass that follows it, which runs before
    // background work; input at the end of the range scrolls nothing and must not make a later
    // scroll from code look like the user's.
    private void NoteUserScrollInput()
    {
        _hasUserScrollInput = true;
        global::Avalonia.Threading.Dispatcher.UIThread.Post(() => _hasUserScrollInput = false,
            global::Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>
    /// The topmost row at least partly in view and how far the viewport's top sits below that row's top;
    /// null when the grid is scrolled to the top or shows no row.
    /// </summary>
    public (InstanceMember Member, double OffsetWithinRow)? GetTopVisibleRow()
    {
        if (_scrollViewer.Offset.Y < 0.5)
        {
            return null;
        }
        CaptureAnchor();
        if (_anchorRow?.Member is not InstanceMember member)
        {
            return null;
        }
        return (member, -_anchorViewportTop);
    }

    /// <summary>
    /// Scrolls so the viewport's top sits <paramref name="offsetWithinRow"/> below the top of
    /// <paramref name="member"/>'s row; does nothing when it has no live row (a collapsed category).
    /// </summary>
    public void ScrollToRow(InstanceMember member, double offsetWithinRow)
    {
        SingleDataUiContainer? row = _liveContainers.FirstOrDefault(container => container.Member == member && container.IsVisible);
        if (row?.TranslatePoint(new Point(0, 0), _categories) is not Point rowTop)
        {
            return;
        }
        double maxOffset = Math.Max(0, _scrollViewer.Extent.Height - _scrollViewer.Viewport.Height);
        _scrollViewer.Offset = new Vector(_scrollViewer.Offset.X, Math.Clamp(rowTop.Y + offsetWithinRow, 0, maxOffset));
    }

    /// <summary>
    /// Scrolls <paramref name="member"/>'s row into view and focuses its first enabled field, or the row's
    /// editor itself when every field is disabled (a read-only row). Returns false when the row has no live
    /// editor, such as a row in a collapsed category.
    /// </summary>
    public bool FocusMember(InstanceMember member)
    {
        SingleDataUiContainer? row = _liveContainers.FirstOrDefault(container => container.Member == member);
        if (row == null)
        {
            return false;
        }

        row.BringIntoView();
        InputElement? field = row.GetVisualDescendants().OfType<InputElement>()
            .FirstOrDefault(element => element.Focusable && element.IsEffectivelyEnabled && element.IsEffectivelyVisible);
        if (field == null && row.Displayer is InputElement displayer && !displayer.Focusable)
        {
            // A read-only row disables its fields but not the editor that hosts them. The editor takes
            // focus only for this navigation, so tabbing never stops on it later.
            displayer.Focusable = true;
            void Restore(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
            {
                displayer.LostFocus -= Restore;
                displayer.Focusable = false;
            }
            if (displayer.Focus())
            {
                displayer.LostFocus += Restore;
                return true;
            }
            displayer.Focusable = false;
            return false;
        }
        return field?.Focus() == true;
    }

    internal void RegisterContainer(SingleDataUiContainer container) => _liveContainers.Add(container);

    internal void UnregisterContainer(SingleDataUiContainer container) => _liveContainers.Remove(container);

    /// <summary>The live row hosts, for tests.</summary>
    internal IReadOnlyCollection<SingleDataUiContainer> LiveContainers => _liveContainers;
}
