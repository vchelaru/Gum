using Gum.Forms.Controls.Primitives;
using Gum.Wireframe;
using System;
using System.Linq;

namespace Gum.Forms.Controls;

/// <summary>
/// The header of one tab in a <see cref="TabControl"/>. The tab's content is a separate
/// <see cref="TabPage"/> that the TabControl pairs with this header by position.
/// </summary>
public class TabItem : FrameworkElement, ISelectableRow
{
    /// <summary>
    /// The state category this control sets. A visual whose category has the interaction states
    /// (EnabledOn, HighlightedOff, ...) gets those; otherwise it gets Selected or Unselected.
    /// </summary>
    internal const string TabItemCategoryName = "TabItemCategory";

    /// <summary>The state name used when the tab is not the selected one.</summary>
    internal const string UnselectedStateName = "Unselected";

    GraphicalUiElement? _text;

    bool _isSelected;

    /// <summary>
    /// Whether this tab is the TabControl's selected tab. Setting it to true selects this tab.
    /// </summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (value != _isSelected)
            {
                _isSelected = value;
                UpdateState();
                IsSelectedChangedInternal?.Invoke(this);
                if (value)
                {
                    Selected?.Invoke(this, EventArgs.Empty);
                }
            }
        }
    }

    /// <summary>
    /// The text shown in the tab's header. Setting it applies localization if a
    /// <see cref="Gum.Localization.LocalizationService"/> is registered. To bypass localization,
    /// use <see cref="SetHeaderNoTranslate"/>.
    /// </summary>
    public string? Header
    {
        get => _codeText.Read(_text);
        set
        {
            _codeText.Record(value, translate: true);
            // go through the component instead of the core text object to apply localization and force a layout refresh
            _text?.SetProperty("Text", value);
        }
    }

    /// <summary>
    /// Sets the tab's header text without applying localization/translation.
    /// </summary>
    /// <remarks>
    /// This is a method rather than a property because the "no translate" state is not preserved on
    /// the underlying text renderable, only the final string is stored.
    /// </remarks>
    public void SetHeaderNoTranslate(string? value)
    {
        _codeText.Record(value, translate: false);
        _text?.SetProperty("TextNoTranslate", value);
    }

    /// <summary>Shows a data item's text as the header unless the header text is data bound.</summary>
    internal void ShowDataItemHeader(object item)
    {
        if (!IsDataBound(nameof(Header)) && !IsTextDataBound(_text))
        {
            // A data item's text is not a localization key.
            SetHeaderNoTranslate(item.ToString());
        }
    }

    // Manual restore rather than RegisterRuntimeProperty because ReactToVisualChanged can fire
    // multiple times (visual reassignment). Only text assigned through the property or the
    // no-translate method is restored; text the Visual authored is re-applied from the Visual's state.
    private CodeAssignedText _codeText;

    private protected override LocalizedTextProperty? GetLocalizedTextProperty(string propertyName) =>
        propertyName == nameof(Header) ? new LocalizedTextProperty(_codeText, _text, SetHeaderNoTranslate) : null;

    /// <inheritdoc/>
    public override void ApplyRuntimeProperties()
    {
        _codeText.Restore(_text);
        base.ApplyRuntimeProperties();
    }

    /// <summary>
    /// The content shown in this tab's page when the tab is added to a TabControl directly. A
    /// FrameworkElement or GraphicalUiElement is placed inside the tab's page; a TabPage is used as
    /// the page itself. Set it before adding the tab to <see cref="ItemsControl.Items"/>.
    /// </summary>
    public object? Content { get; set; }

    /// <summary>The page paired with this tab, or null until the tab is in a TabControl.</summary>
    internal TabPage? Page { get; set; }

    /// <summary>
    /// The object in the owning TabControl's Items that this tab represents: the data item, or the
    /// tab itself when the tab was added directly.
    /// </summary>
    internal object? DataObject { get; set; }

    /// <summary>The TabControl this tab is in, or null.</summary>
    internal TabControl? Owner { get; set; }

    bool _showsStripFocus;

    /// <summary>
    /// Whether this tab shows the focused states for its TabControl's strip. The TabControl sets it on its
    /// selected tab while the strip has focus; the tab itself never takes focus.
    /// </summary>
    internal bool ShowsStripFocus
    {
        get => _showsStripFocus;
        set
        {
            if (value != _showsStripFocus)
            {
                _showsStripFocus = value;
                UpdateState();
            }
        }
    }

    bool ISelectableRow.IsSelected
    {
        get => IsSelected;
        set => IsSelected = value;
    }

    bool ISelectableRow.IsEnabled => IsEnabled;

    bool ISelectableRow.IsFocused => IsFocused;

    object? ISelectableRow.DataObject => DataObject;

    // Lets the owning TabControl follow a tab selected by click or by code.
    internal event Action<TabItem>? IsSelectedChangedInternal;

    /// <summary>Raised when the tab becomes the selected tab.</summary>
    public event EventHandler? Selected;

    /// <summary>Raised when the tab is pushed by the cursor.</summary>
    public event EventHandler? Pushed;

    public TabItem() : base() { }

    public TabItem(InteractiveGue visual) : base(visual) { }

    protected override void ReactToVisualChanged()
    {
        Visual.Push += HandlePush;
        Visual.Click += HandleClick;
        Visual.LosePush += HandleInteractionChanged;
        Visual.RemovedAsPushed += HandleInteractionChanged;
        RefreshInternalVisualReferences();
        _codeText.Restore(_text);
        UpdateState();
        base.ReactToVisualChanged();
    }

    /// <inheritdoc/>
    protected override void ReactToVisualRemoved()
    {
        base.ReactToVisualRemoved();
        Visual.Push -= HandlePush;
        Visual.Click -= HandleClick;
        Visual.LosePush -= HandleInteractionChanged;
        Visual.RemovedAsPushed -= HandleInteractionChanged;
    }

    protected override void RefreshInternalVisualReferences() => RefreshNamedChildren();

    internal override void RefreshNamedChildren() =>
        _codeText.MoveTo(ref _text, Visual.GetGraphicalUiElementByName("TextInstance"));

    // Set by a touch push that may start a scroll, so the tab is selected only if a click follows.
    private bool _selectsOnClick;

    private void HandlePush(object? sender, EventArgs args)
    {
        _selectsOnClick = ScrollViewer.IsPossibleScrollStart(Visual, args);
        if (!_selectsOnClick)
        {
            SelectFromUi();
        }
        UpdateState();
        Pushed?.Invoke(this, args);
    }

    private void HandleClick(object? sender, EventArgs args)
    {
        // A click raised from code does not end the touch push that set the flag.
        if (_selectsOnClick && args is InputEventArgs { InputDevice: ICursor })
        {
            _selectsOnClick = false;
            SelectFromUi();
        }
    }

    private void SelectFromUi()
    {
        if (!IsEnabled)
        {
            return;
        }
        IsSelectingFromUi = true;
        try
        {
            IsSelected = !IsSelected || Owner?.SelectedTabTogglesOff != true;
        }
        finally
        {
            IsSelectingFromUi = false;
        }
    }

    /// <summary>
    /// True only while a push or tap is changing <see cref="IsSelected"/>. The owning TabControl reads it so
    /// that the selection change raises SelectionChangedByUi.
    /// </summary>
    internal bool IsSelectingFromUi { get; private set; }

    private void HandleInteractionChanged(object? sender, EventArgs args) => UpdateState();

    public override void UpdateState()
    {
        if (Visual == null)
        {
            return;
        }
        // Visuals made before the interaction states only have Selected and Unselected, so a state
        // the category lacks falls back to those.
        string interaction = GetDesiredState();
        if (_showsStripFocus)
        {
            interaction = interaction switch
            {
                EnabledStateName => FocusedStateName,
                HighlightedStateName => HighlightedFocusedStateName,
                DisabledStateName => DisabledFocusedStateName,
                _ => interaction,
            };
        }
        string stateName = interaction + (IsSelected ? "On" : "Off");
        if (Visual.Categories.TryGetValue(TabItemCategoryName, out var category) == false ||
            category.States.Any(item => item.Name == stateName) == false)
        {
            stateName = IsSelected ? SelectedStateName : UnselectedStateName;
        }
        Visual.SetProperty(TabItemCategoryName + "State", stateName);
    }

    public override string ToString() => Header ?? nameof(TabItem);
}
