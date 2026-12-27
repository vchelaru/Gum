using Gum.Wireframe;
using System;
using System.Linq;

#if FRB
using FlatRedBall.Gui;
using FlatRedBall.Forms.Controls.Primitives;
using InteractiveGue = global::Gum.Wireframe.GraphicalUiElement;
namespace FlatRedBall.Forms.Controls;
#endif

#if !FRB
using Gum.Forms.Controls.Primitives;
namespace Gum.Forms.Controls;

#endif

public class ListBoxItem :
#if FRB
    FrameworkElement
#else
    Gum.Forms.Controls.FrameworkElement
#endif
    , ISelectableRow
{
    #region Fields/Properties

    bool isSelected;
    public bool IsSelected
    {
        get => isSelected;
        set
        {
            if (value != isSelected)
            {
                isSelected = value;
                UpdateState();
            }
            // Always fire Selected event when set to true, even if already selected
            // This allows ListBox to handle toggle logic in Multiple mode
            if (value)
            {
                Selected?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    GraphicalUiElement? text;
    protected global::RenderingLibrary.Graphics.IText? coreText;

    internal bool IsHighlightSuppressed { get; set; } = false;

    bool isHighlighted;
    public bool IsHighlighted
    {
        get => isHighlighted;
        set
        {
            if (isHighlighted != value)
            {
                isHighlighted = value;
                UpdateState();
            }
        }
    }

    /// <summary>
    /// The object in the owning ListBox's Items collection that this row represents. For a data
    /// item this is the bound data object; for a ListBoxItem added directly it is the item itself.
    /// The ListBox resolves selection by this reference rather than assuming Items and
    /// ListBoxItems share an index, so a non-ListBoxItem visual mixed into the list cannot drift
    /// selection onto the wrong object. See issue #556.
    /// </summary>
    internal object? DataObject { get; set; }

    bool ISelectableRow.IsSelected
    {
        get => IsSelected;
        set => IsSelected = value;
    }

    bool ISelectableRow.IsEnabled => IsEnabled;

    bool ISelectableRow.IsFocused => IsFocused;

    object? ISelectableRow.DataObject => DataObject;

    #endregion

    #region Events

    public event EventHandler? Selected;
    /// <summary>
    /// Event raised when the item is clicked by a cursor or touch (press, then release
    /// over the item). Unlike ButtonBase.Click, this is not raised by keyboard or gamepad
    /// activation.
    /// </summary>
    public event EventHandler? Clicked;
    public event EventHandler? Pushed;

    #endregion

    #region Constructor / Initialize

    public ListBoxItem() : base() { }

    public ListBoxItem(InteractiveGue visual) : base(visual) { }

    protected override void ReactToVisualChanged()
    {
#if FRB
        Visual.Push += _=> this.HandlePush(this, EventArgs.Empty);
        Visual.Click += _ => this.HandleClick(this, EventArgs.Empty);
        Visual.RollOn += _ => this.HandleRollOn(this, EventArgs.Empty);
        Visual.RollOff += _ => this.HandleRollOff(this, EventArgs.Empty);
        Visual.RollOver += _ => this.HandleRollOver(this, EventArgs.Empty);
#else
        Visual.Push += this.HandlePush;
        Visual.Click += this.HandleClick;
        Visual.RollOver += this.HandleRollOver;
#endif
        RefreshInternalVisualReferences();

        // A Visual assigned after the ListBox wired this item needs the drag handler too.
        SubscribeListBoxDragging();

        // Just in case it needs to set the state to "enabled"
        UpdateState();


        base.ReactToVisualChanged();
    }

    /// <inheritdoc/>
    protected override void ReactToVisualRemoved()
    {
        base.ReactToVisualRemoved();

        // FRB1 only: these lambdas cannot be unsubscribed when the Visual is replaced, so the old
        // Visual keeps driving this control after a swap (see #6208). Not fixed until a FRB1 project needs it.
#if !FRB
        Visual.Push -= this.HandlePush;
        Visual.Click -= this.HandleClick;
        Visual.RollOver -= this.HandleRollOver;
        if (_listBoxDraggingHandler != null)
        {
            Visual.Dragging -= _listBoxDraggingHandler;
        }
#endif
    }

    protected override void RefreshInternalVisualReferences() => RefreshNamedChildren();

    internal override void RefreshNamedChildren()
    {
        // optional
        GraphicalUiElement? previous = text;
        text = Visual.GetGraphicalUiElementByName("TextInstance");
        coreText = text?.RenderableComponent as
            global::RenderingLibrary.Graphics.IText;

        if (IsRefreshingAfterReload && text != previous && _hasShownObject)
        {
            UpdateToObject(_shownObject);
        }
    }


    #endregion

    #region Event Handlers

    bool hasHadListBoxEventsAssigned = false;

    // Dragging is raised by the Visual, so it follows the Visual when it is reassigned.
    EventHandler? _listBoxDraggingHandler;

    private void SubscribeListBoxDragging()
    {
        if (_listBoxDraggingHandler != null)
        {
#if FRB
            EventHandler handler = _listBoxDraggingHandler;
            Visual.DragOver += window => handler(this, EventArgs.Empty);
#else
            Visual.Dragging += _listBoxDraggingHandler;
#endif
        }
    }

    internal void AssignListBoxEvents(
        EventHandler handleItemSelected, 
        EventHandler handleItemFocused, 
        EventHandler handleListBoxItemPushed, 
        EventHandler handleListBoxItemClicked,
        EventHandler handleListBoxItemDragging)
    {
        if(!hasHadListBoxEventsAssigned)
        {
            Selected += handleItemSelected;
            GotFocus += handleItemFocused;
            Pushed += handleListBoxItemPushed;
            Clicked += handleListBoxItemClicked;
            _listBoxDraggingHandler = handleListBoxItemDragging;
            SubscribeListBoxDragging();
            hasHadListBoxEventsAssigned = true;
        }
    }

#if FRB
    private void HandleRollOn(object? sender, EventArgs args)
    {
        var cursor = MainCursor;

        if (cursor.XChange != 0 || cursor.YChange != 0)
        {
            UpdateIsHighlightedFromCursor(cursor);
        }

        UpdateState();
    }
#else
    private protected override void OnCursorEntered()
    {
        var cursor = MainCursor;
        bool wasHighlighted = IsHighlighted;

        if (cursor.XChange != 0 || cursor.YChange != 0)
        {
            UpdateIsHighlightedFromCursor(cursor);
        }

        // IsHighlighted applies the state itself when it changes.
        if (IsHighlighted == wasHighlighted)
        {
            UpdateState();
        }
    }
#endif


    private void HandleRollOver(object? sender, EventArgs args)
    {
        var cursor = MainCursor;

        if (cursor.XChange != 0 || cursor.YChange != 0)
        {
            UpdateIsHighlightedFromCursor(cursor);
        }

        UpdateState();
    }

#if FRB
    private void UpdateIsHighlightedFromCursor(Cursor cursor)
#else
    private void UpdateIsHighlightedFromCursor(ICursor cursor)
#endif
    {
        IsHighlighted = cursor.LastInputDevice != InputDevice.TouchScreen &&
            GetIfIsOnThisOrChildVisual(cursor) && IsEnabled;
    }

#if FRB
    private void HandleRollOff(object? sender, EventArgs args)
    {
        IsHighlighted = false;

        UpdateState();
    }
#else
    private protected override void OnCursorLeft()
    {
        bool wasHighlighted = IsHighlighted;
        IsHighlighted = false;

        // IsHighlighted applies the state itself when it changes.
        if (!wasHighlighted)
        {
            UpdateState();
        }
    }
#endif

    private void HandlePush(object? sender, EventArgs args)
    {
        if (MainCursor.LastInputDevice == InputDevice.Mouse)
        {
            SelectFromUi();
        }
        Pushed?.Invoke(this, args);
    }

    private void HandleClick(object? sender, EventArgs args)
    {
        if (MainCursor.LastInputDevice == InputDevice.TouchScreen &&
            MainCursor.PrimaryClickNoSlide)
        {
            SelectFromUi();
        }
        Clicked?.Invoke(this, args);
    }

    /// <summary>
    /// True only while a click or tap is selecting this row. The owning ListBox reads it so that the
    /// selection change raises SelectionChangedByUi.
    /// </summary>
    internal bool IsSelectingFromUi { get; private set; }

    private void SelectFromUi()
    {
        IsSelectingFromUi = true;
        try
        {
            IsSelected = true;
        }
        finally
        {
            IsSelectingFromUi = false;
        }
    }

#endregion

    #region Update To

    /// <summary>
    /// Updates the displayed text from the given object's ToString value. This method is data-driven
    /// and intentionally does not apply localization. To localize list items, translate values
    /// before adding them to the Items collection. A TextInstance whose Text is data bound keeps
    /// its bound value.
    /// </summary>
    public virtual void UpdateToObject(object? o)
    {
        if (IsTextDataBound(text))
        {
            return;
        }
        _shownObject = o;
        _hasShownObject = true;
        if (coreText != null)
        {
            coreText.RawText = o?.ToString();
        }
    }

    // What the row shows, for a refresh, and for a text component a hot reload adds or replaces.
    object? _shownObject;
    bool _hasShownObject;

    /// <inheritdoc/>
    public override void ApplyRuntimeProperties()
    {
        if (_hasShownObject)
        {
            UpdateToObject(_shownObject);
        }
        base.ApplyRuntimeProperties();
    }

    public override void UpdateState()
    {
        var cursor = MainCursor;

        // SetProperty takes the category name plus "State"; Categories is keyed by the bare name.
        const string categoryName = "ListBoxItemCategory";
        const string category = categoryName + "State";

        if (this.Visual.IsEnabledRecursively == false)
        {
            Visual.SetProperty(category, DisabledStateName);
        }
        else if (IsFocused)
        {
            Visual.SetProperty(category, FocusedStateName);
        }
        else if (IsSelected)
        {
            // April 3, 2026
            // We want to support SelectedHighlighted together
            // but fall back to Selected if SelectedHighlighted
            // doesn't exist
            var stateToSet = SelectedStateName;
            if (IsHighlighted && Visual.Categories.TryGetValue(categoryName, out var stateCategory))
            {
                var selectedHighlighted = stateCategory.States.FirstOrDefault(
                    item => item.Name == SelectedHighlightedStateName);
                if(selectedHighlighted != null)
                {
                    stateToSet = SelectedHighlightedStateName;
                }
            }
            Visual.SetProperty(category, stateToSet);
        }
        else if (IsHighlighted && (cursor.WindowPushed == null))
        {
            // If the cursor has moved, highlight. This prevents highlighting from
            // happening when the cursor is not moving, and the user is moving the focus
            // with the gamepad. 
            // Vic says - I'm not sure if this is the solution that I like, but let's start with it...
            if (cursor.XChange != 0 || cursor.YChange != 0)
            {
                Visual.SetProperty(category, HighlightedStateName);
            }
            // otherwise - do nothing?
        }
        else
        {
            Visual.SetProperty(category, EnabledStateName);
        }
    }

    #endregion

    #region Utilities

    public override string ToString()
    {
        return coreText?.RawText ?? "ListBoxItem";
    }

    #endregion

}
