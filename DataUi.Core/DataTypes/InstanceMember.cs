
using System;
using System.Collections.Generic;
using System.ComponentModel;
using WpfDataUi.EventArguments;

namespace WpfDataUi.DataTypes
{
    #region SetPropertyArgs
    public enum SetPropertyCommitType
    {
        // A value is being set, but the user is continually editing the value, like sliding a slider
        Intermediate,
        // A value has been fully set, such as finishing sliding a slider, or a text box losing focus
        Full
    }

    public class SetPropertyArgs
    {
        public SetPropertyCommitType CommitType { get; set; }
        public object? Value { get; set; }
        /// <summary>
        /// Can be assigned to mark that assignment was cancelled. This can be used
        /// by views to react to a cancelled assignment, such as by preventing futher 
        /// processing of a value.
        /// </summary>
        public bool IsAssignmentCancelled { get; set; }
    }

    #endregion

    /// <summary>
    /// One row of a data grid: a named, typed value read from and written to an owning instance,
    /// through reflection or custom get/set events. Framework-neutral, so the WPF and Avalonia grids
    /// render the same rows.
    /// </summary>
    public class InstanceMember : INotifyPropertyChanged
    {
        #region Fields

        string? mCustomDisplay;

        public int UniqueId;

        static int mNextUniqueId;

        Type? mPreferredDisplayer;

        double mFirstGridLength;

        #endregion

        #region Properties

        /// <summary>
        /// Right-click menu entries for this row, keyed by header. Each displayer's menu shows them
        /// after the automatic "Make Default" entry.
        /// </summary>
        public Dictionary<string, EventHandler> ContextMenuEvents
        {
            get;
            private set;
        }

        /// <summary>
        /// Icon keys for <see cref="ContextMenuEvents"/> entries, keyed by the same header. An entry with no key
        /// here shows no icon; each head decides what a key draws.
        /// </summary>
        public Dictionary<string, string> ContextMenuIcons { get; } = new Dictionary<string, string>();

        /// <summary>Adds a right-click entry to <see cref="ContextMenuEvents"/>, with an optional icon key.</summary>
        public void AddContextMenuItem(string header, EventHandler handler, string? iconKey = null)
        {
            ContextMenuEvents.Add(header, handler);
            if (iconKey != null)
            {
                ContextMenuIcons[header] = iconKey;
            }
        }

        public Dictionary<string, object> PropertiesToSetOnDisplayer { get; private set; } = new Dictionary<string, object>();

        /// <summary>
        /// Width, in device-independent pixels, of the label column. Displayers bind their first
        /// column to it.
        /// </summary>
        public double FirstGridLength
        {
            get { return mFirstGridLength; }
            set
            {
                mFirstGridLength = value;
                OnPropertyChanged("FirstGridLength");
            }
        }

        public string DisplayName
        {
            get
            {
                if (string.IsNullOrEmpty(mCustomDisplay))
                {
                    return Name;
                }
                else
                {
                    return mCustomDisplay;
                }
            }
            set
            {
                mCustomDisplay = value;
            }
        }

        /// <summary>
        /// The object that owns this member. Null for members that read and write through the custom
        /// get/set events instead of reflection.
        /// </summary>
        public object? Instance
        {
            get;
            set;
        }

        public string Name
        {
            get;
            set;
        }

        /// <summary>
        /// The value Value held immediately before the most recent UI-driven assignment
        /// (see IDataUiExtensionMethods.TrySetValueOnInstance and MenuItemExposedClick.MakeDefault).
        /// Used to populate PropertyChangedArgs.OldValue when DataUiGrid.PropertyChange fires.
        /// </summary>
        public object? OldValue { get; set; }

        /// <summary>
        /// Shows an uncommitted value wherever the member's value is displayed (the canvas) without
        /// setting it. Null when the member has no preview; an editor then shows edits only once applied.
        /// </summary>
        public virtual IValuePreview? ValuePreview { get; set; }

        public object? Value
        {
            get
            {
                // I think we want to do the CustomGetEvent even if it's null...
                //if (Instance == null)
                //{
                //    return null;
                //}
                //else if (CustomGetEvent != null)
                //{
                //    return CustomGetEvent(Instance);
                //}

                if (CustomGetEvent != null)
                {
                    return CustomGetEvent(Instance);
                }
                else if (Instance != null)
                {
                    return LateBinder.GetInstance(Instance.GetType()).GetValue(Instance, Name);
                }
                else
                {
                    return null;
                }
            }
            set
            {
                SetValue(value, SetPropertyCommitType.Full);
            }

        }

        public ApplyValueResult SetValue(object? value, SetPropertyCommitType commitType)
        {
            ApplyValueResult result = ApplyValueResult.Success;

            if (CustomSetPropertyEvent != null)
            {
                var args = new SetPropertyArgs
                {
                    CommitType = commitType,
                    Value = value
                };
                CustomSetPropertyEvent(Instance, args);

                if(args.IsAssignmentCancelled)
                {
                    result = ApplyValueResult.UnknownError;
                }
            }
            else if (CustomSetEvent != null)
            {
                CustomSetEvent(Instance, value);
            }
            else if (Instance != null)
            {
                LateBinder.GetInstance(Instance.GetType()).SetValue(Instance, Name, value);
            }
            OnPropertyChanged("Value");
            OnPropertyChanged(nameof(IsDefault));
            return result;
        }

        public bool IsDefined 
        {
            get
            {

                return (Instance != null && string.IsNullOrEmpty(Name) == false) ||
                    (CustomGetTypeEvent != null && CustomGetEvent != null)
                    
                    ;
            }
        }

        bool _supportsMakeDefault = true;
        /// <summary>
        /// Controls whether this InstanceMember automatically adds a 
        /// "Make Default" menu item. This defaults to true. Set this to
        /// false if you do not want "Make Default" added automatically to
        /// the right-click menu.
        /// </summary>
        public bool SupportsMakeDefault 
        {
            get => _supportsMakeDefault;
            set
            {
                if(value != _supportsMakeDefault)
                {
                    _supportsMakeDefault = value;
                    OnPropertyChanged(nameof(SupportsMakeDefault));
                }
            }
        } 

        public bool IsWriteOnly 
        {
            get
            {
                // A defined member without a custom getter reads through reflection, so it has an Instance.
                if (!IsDefined || CustomGetEvent != null || Instance == null)
                {
                    return false;
                }
                else
                {
                    return LateBinder.GetInstance(Instance.GetType()).IsWriteOnly(Name);
                }
            }

        }


        bool forcedReadOnly;
        /// <summary>
        /// Whether the member is read-only. If not explicitly set, this is true if the member is undefined, 
        /// if the property is readonly on the member (obtained through reflection), or if the 
        /// CustomSetEvent is null
        /// </summary>
        public virtual bool IsReadOnly 
        {
            set
            {
                forcedReadOnly = value;
            }
            get
            {
                if(forcedReadOnly)
                {
                    return true;
                }
                else if (!IsDefined)
                {
                    return false;
                }
                else if (Instance != null && (CustomGetEvent == null && CustomSetPropertyEvent == null))
                {
                    return LateBinder.GetInstance(Instance.GetType()).IsReadOnly(Name);
                }
                else
                {
                    return CustomSetEvent == null && CustomSetPropertyEvent == null;                
                }
            }
        }

        public virtual Type? PreferredDisplayer
        {
            get => mPreferredDisplayer; 
            set
            {
                mPreferredDisplayer = value;
                OnPropertyChanged(nameof(PreferredDisplayer));
            }

        }

        public virtual Type? PropertyType
        {
            get
            {
                if (CustomGetTypeEvent != null)
                {
                    return CustomGetTypeEvent(Instance);
                }
                else
                {
                    if(Instance == null)
                    {
                        throw new NullReferenceException($"The member {this.Name} needs to have its Instance assigned, or needs to have its CustomGetTypeEvent assgned so that the type can be determined when deciding which UI control to create.");
                    }
                    return IDataUiExtensionMethods.GetPropertyType(Name, Instance.GetType());
                }
            }

        }

        public MemberCategory? Category
        {
            get;
            set;
        }

        public virtual bool IsDefault
        {
            get
            {
                return false;
            }
            set
            {
                // do nothing?
                // Update August 1, 2022
                // Why not set the value to
                // null?
                var propertyType = PropertyType;
                if(propertyType != null)
                {
                    if (propertyType.IsValueType)
                    {
                        Value = Activator.CreateInstance(propertyType);
                    }
                    else
                    {
                        Value = null;
                    }
                }

            }
        }

        public virtual bool IsIndeterminate { get; } = false;

        /// <summary>
        /// The value "Make Default" would restore this member to, shown in its menu label (#4893).
        /// Null means no preview is available (the base <see cref="InstanceMember"/> never has one -
        /// only <c>StateReferencingInstanceMember</c> overrides this) or, for a real row, that the
        /// resolved default genuinely is null - either way the label falls back to plain "Make Default".
        /// Evaluated only when a right-click menu is actually built, not on every grid refresh, since it
        /// requires a recursive inheritance walk.
        /// </summary>
        public virtual object? MakeDefaultPreviewValue => null;

        /// <summary>
        /// Whether the shown value is the default, differs across a multi-selection, or is set
        /// explicitly. Displayers tint their field from this.
        /// </summary>
        public DataUiValueState ValueState =>
            IsDefault ? DataUiValueState.Default
            : IsIndeterminate ? DataUiValueState.Indeterminate
            : DataUiValueState.Custom;

        // Used to "new" this up, but doing so makes combo boxes
        // have no options. If this is null, combo box displayers
        // use the default full enum list.
        //List<object> backingList = new List<object>();
        IList<object>? backingList;
        public virtual IList<object>? CustomOptions
        {
            get
            {
                return backingList;
            }
            set
            {
                backingList = value;
            }
        }


        string? detailText;
        public string? DetailText
        {
            get => detailText;
            set
            {
                if(detailText != value)
                {
                    detailText = value;
                    OnPropertyChanged(nameof(DetailText));
                }
            }
        }

        int indentLevel;
        /// <summary>
        /// How many steps a spacious row is indented, for a row that belongs to the one above it (the
        /// fields a toggle reveals). Zero for every other row and grid.
        /// </summary>
        public int IndentLevel
        {
            get => indentLevel;
            set
            {
                if (indentLevel != value)
                {
                    indentLevel = value;
                    OnPropertyChanged(nameof(IndentLevel));
                }
            }
        }

        bool isSpaciousRow;
        /// <summary>
        /// Opts the row into the roomier Settings look: padding and a divider around the row, taller fields,
        /// a larger hint aligned with the field, and a callout for a warning. Off for every other grid.
        /// </summary>
        public bool IsSpaciousRow
        {
            get => isSpaciousRow;
            set
            {
                if (isSpaciousRow != value)
                {
                    isSpaciousRow = value;
                    OnPropertyChanged(nameof(IsSpaciousRow));
                }
            }
        }

        bool isSearchMatch;
        /// <summary>
        /// True while the row is marked as a match of a search (the Settings window's search box). A spacious
        /// row draws the mark; nothing is hidden.
        /// </summary>
        public bool IsSearchMatch
        {
            get => isSearchMatch;
            set
            {
                if (isSearchMatch != value)
                {
                    isSearchMatch = value;
                    OnPropertyChanged(nameof(IsSearchMatch));
                }
            }
        }

        string? warningText;
        /// <summary>
        /// A caveat the user could get wrong by ignoring (a file move, an experimental mode), which a spacious
        /// row draws as a callout under its hint instead of a muted line. Null or empty shows none.
        /// </summary>
        public string? WarningText
        {
            get => warningText;
            set
            {
                if (warningText != value)
                {
                    warningText = value;
                    OnPropertyChanged(nameof(WarningText));
                }
            }
        }

        /// <summary>
        /// Puts this row back to its default. A displayer that supports it shows a reset button on the row
        /// while <see cref="CanReset"/> is true and runs this when it is pressed. Null means the row has no reset.
        /// </summary>
        public Action? ResetAction { get; set; }

        /// <summary>Says whether the row differs from its default; null means it always can be reset.</summary>
        public Func<bool>? CanResetCheck { get; set; }

        /// <summary>True when the row has a <see cref="ResetAction"/> and its value is not the default.</summary>
        public bool CanReset => ResetAction != null && (CanResetCheck?.Invoke() ?? true);

        string? toggleText;
        /// <summary>The short caption beside a spacious toggle's box ("Write an .editorconfig"); the label column names the setting and <see cref="DetailText"/> goes under it. Null shows the box alone.</summary>
        public string? ToggleText
        {
            get => toggleText;
            set
            {
                if (toggleText != value)
                {
                    toggleText = value;
                    OnPropertyChanged(nameof(ToggleText));
                }
            }
        }

        string? chipText;
        /// <summary>A short note drawn as a small chip beside a read-only value, such as where it was detected from.</summary>
        public string? ChipText
        {
            get => chipText;
            set
            {
                if (chipText != value)
                {
                    chipText = value;
                    OnPropertyChanged(nameof(ChipText));
                }
            }
        }

        DetailTextLink? detailLink;
        /// <summary>The part of <see cref="DetailText"/> shown as a clickable link, or null.</summary>
        public DetailTextLink? DetailLink
        {
            get => detailLink;
            set
            {
                if (detailLink != value)
                {
                    detailLink = value;
                    OnPropertyChanged(nameof(DetailLink));
                }
            }
        }

        IReadOnlyList<DetailTextLink>? moreDetailLinks;
        /// <summary>
        /// Further parts of <see cref="DetailText"/> shown as links, such as each category in a "Set by A, B" line.
        /// Each is drawn at its <see cref="DetailTextLink.Start"/>, or its text's first occurrence when that is null.
        /// </summary>
        public IReadOnlyList<DetailTextLink>? MoreDetailLinks
        {
            get => moreDetailLinks;
            set
            {
                if (moreDetailLinks != value)
                {
                    moreDetailLinks = value;
                    OnPropertyChanged(nameof(MoreDetailLinks));
                }
            }
        }

        DetailTextLink? detailAction;
        /// <summary>
        /// An action shown as a link at the end of the first line of <see cref="DetailText"/> (for example
        /// "Unlink"), or null. Its <see cref="DetailTextLink.Text"/> is added to the text by the view.
        /// </summary>
        public DetailTextLink? DetailAction
        {
            get => detailAction;
            set
            {
                if (detailAction != value)
                {
                    detailAction = value;
                    OnPropertyChanged(nameof(DetailAction));
                }
            }
        }

        /// <summary>
        /// The name of a palette color the row marks itself with (a bar at its left edge), or null for none.
        /// The grid knows only the name; the head maps it to its theme's color.
        /// </summary>
        public string? MarkerColorName
        {
            get => markerColorName;
            set
            {
                if (markerColorName != value)
                {
                    markerColorName = value;
                    OnPropertyChanged(nameof(MarkerColorName));
                }
            }
        }
        string? markerColorName;

        string? toolTipText;
        public string? ToolTipText
        {
            get => toolTipText;
            set
            {
                var normalizedValue = string.IsNullOrEmpty(value) ? null : value;
                if (toolTipText != normalizedValue)
                {
                    toolTipText = normalizedValue;
                    OnPropertyChanged(nameof(ToolTipText));
                }
            }
        }

        // see TypeMemberDisplayProperties
        //public bool IsVisible
        //{
        //    get;
        //    set;
        //} = true;

        #endregion

        #region Events
        public EventHandler? BeforeSetByUi;
        public EventHandler? AfterSetByUi;

        /// <summary>Raised with the displayer control each time a row host creates or reuses one for this member.</summary>
        public event Action<object>? UiCreated;

        /// <summary>
        /// Action which is called whenever an error occurs when the user enters a value.
        /// Parameter contains the newly-set value. 
        /// </summary>
        /// <example>
        /// This can occur if the user attemts to set a non-numerical value for a numerical variable, such as
        /// "a" for a float.
        /// </example>
        public Action<object>? SetValueError;

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>
        /// Provides a custom set event. This is required if the instance member is not part of the
        /// Instance class as a field or property. The parameters are (owner, value)
        /// </summary>
        [Obsolete("Use CustomSetPropertyEvent to differentiate between Intermediate and Full property assignments")]
        public event Action<object?, object?>? CustomSetEvent;

        /// <summary>
        /// Provides a custom set event which supports intermediate and full setting. 
        /// This is required if the instance member is not part of the
        /// Instance class as a field or property. The parameters are (owner, setPropertyArgs)
        /// </summary>
        public event Action<object?, SetPropertyArgs>? CustomSetPropertyEvent;

        /// <summary>
        /// Raised just before the row is re-pointed at another instance in place, while it still
        /// belongs to the old one, so an editor can finish a drag against the member it began on.
        /// </summary>
        public event EventHandler? Retargeting;

        /// <summary>Raises <see cref="Retargeting"/>; called by the code that re-points the row.</summary>
        public void RaiseRetargeting() => Retargeting?.Invoke(this, EventArgs.Empty);

        /// <summary>
        /// Allows the InstanceMenber to define its own custom logic for getting a value.
        /// This requires a CustomSetEvent or CustomSetPropertyEvent to be functional.
        /// </summary>
        /// <remarks>
        /// The object passed in is the container of this member - which usually is the Instance of the DataGrid.
        /// </remarks>
        public event Func<object?, object?>? CustomGetEvent;

        /// <summary>
        /// Allows the InstanceMember to report its type without reflection. The object passed in is the
        /// member's <see cref="Instance"/>. Returning null means the type is unknown.
        /// </summary>
        public event Func<object?, Type?>? CustomGetTypeEvent;

        #endregion

        #region Methods

        public InstanceMember()
        {
            ContextMenuEvents = new Dictionary<string, EventHandler>();
            mFirstGridLength = 100;
            Name = string.Empty;
            UniqueId = mNextUniqueId;
            mNextUniqueId++;
        }

        public InstanceMember(string name, object? instance)
        {
            ContextMenuEvents = new Dictionary<string, EventHandler>();
            mFirstGridLength = 100;
            UniqueId = mNextUniqueId;
            mNextUniqueId++;
            Instance = instance;
            Name = name;
        }

        public void SimulateValueChanged()
        {
            OnPropertyChanged("Value");
            OnPropertyChanged(nameof(IsDefault));
        }

        /// <summary>
        /// Raises a change notification for <see cref="IsDefault"/> alone, without <see cref="SimulateValueChanged"/>'s
        /// "Value" notification, which would redundantly re-trigger a live displayer's own refresh. Needed after a
        /// row's displayer was already refreshed directly (its own read of the current value already covers "Value")
        /// but nothing else has told this member's other listeners - e.g. a row-frame's "not default" marker icon,
        /// bound straight to <see cref="IsDefault"/> - that it changed.
        /// </summary>
        public void NotifyIsDefaultChanged() => OnPropertyChanged(nameof(IsDefault));

        protected virtual void OnPropertyChanged(string propertyName)
        {
            if (PropertyChanged != null)
            {
                PropertyChangedEventArgs args =
                    new PropertyChangedEventArgs(propertyName);
                PropertyChanged(this, args);
            }
        }

        public override string ToString()
        {
            string? name = Name;
            if(string.IsNullOrEmpty(name))
            {
                name = mCustomDisplay;
            }
            return name + " = " + Value;
        }

        public void CallAfterSetByUi()
        {
            if(Category != null)
            {
                Category.HandleValueSetByUi(this);
            }
            AfterSetByUi?.Invoke(this, EventArgs.Empty);
        }

        internal void CallBeforeSetByUi(IDataUi dataUi)
        {
            if (BeforeSetByUi != null)
            {
                BeforePropertyChangedArgs args = new BeforePropertyChangedArgs();
                object? value;
                dataUi.TryGetValueOnUi(out value);

                args.NewValue = value;

                BeforeSetByUi(this, args);

                if (args.WasManuallySet)
                {
                    // The event changed it, so let's force it back on the UI
                    dataUi.TrySetValueOnUi(args.OverridingValue);
                }
            }
        }

        /// <summary>
        /// Raises <see cref="UiCreated"/>. Called by the grid's row host after it assigns a displayer
        /// to this member.
        /// </summary>
        public void CallUiCreated(object control)
        {
            UiCreated?.Invoke(control);
        }

        #endregion
    }
}
