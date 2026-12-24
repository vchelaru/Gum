using FlatRedBall.Glue.StateInterpolation;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Mvvm;
using Gum.Plugins.InternalPlugins.StatePlugin;
using StateAnimationPlugin.Managers;
using Gum.StateAnimation.SaveClasses;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Gum.StateAnimation.Runtime;

namespace StateAnimationPlugin.ViewModels;

public class AnimatedKeyframeViewModel : ViewModel, IComparable
{
    #region Fields

    AnimationViewModel? mSubAnimationViewModel;

    #endregion

    #region Properties

    public string StateName
    {
        get => Get<string>();
        set => Set(value);
    }

    /// <summary>
    /// The palette name of the color of the category of <see cref="StateName"/>, or null when the state is
    /// uncategorized, missing or in an uncolored category. The keyframe list draws a dot in it.
    /// </summary>
    public string? CategoryColorName
    {
        get => Get<string?>();
        set => Set(value);
    }

    public string AnimationName
    {
        get => Get<string>();
        set => Set(value);
    }

    /// <summary>
    /// True when this keyframe plays an animation of the element that owns it, rather than an instance's
    /// ("Instance.Animation").
    /// </summary>
    internal bool PlaysOwnElementsAnimation => !string.IsNullOrEmpty(AnimationName) && !AnimationName.Contains('.');

    public ObservableCollection<string>? AvailableStates
    {
        get => Get<ObservableCollection<string>?>();
        set => Set(value);
    }

    public string? EventName
    {
        get => Get<string?>();
        set => Set(value);
    }

    public bool IsTimelineVisualHovered
    {
        get => Get<bool>();
        set => Set(value);
    }

    /// <summary>
    /// The animation this keyframe plays, or null. For an animation of the same element this is the one
    /// in the tab's list, so an edit to it reaches every keyframe that plays it. A change notification
    /// means it was replaced or that something it plays was edited; the reference itself is saved
    /// through <see cref="AnimationName"/>.
    /// </summary>
    public AnimationViewModel? SubAnimationViewModel
    {
        get { return mSubAnimationViewModel; }
        set
        {
            if (mSubAnimationViewModel == value)
            {
                return;
            }
            if (mSubAnimationViewModel != null)
            {
                mSubAnimationViewModel.PlaybackChanged -= HandleSubAnimationPlaybackChanged;
            }
            mSubAnimationViewModel = value;
            if (mSubAnimationViewModel != null)
            {
                mSubAnimationViewModel.PlaybackChanged += HandleSubAnimationPlaybackChanged;
            }
            NotifyPropertyChanged();
        }
    }

    private void HandleSubAnimationPlaybackChanged() => NotifyPropertyChanged(nameof(SubAnimationViewModel));


    public float Time
    {
        get { return Get<float>(); }
        set { Set(value); }
    }

    /// <summary>
    /// Reads a time typed into the keyframe's Time box. A negative time is raised to 0 (an animation
    /// starts at 0); text that is not a finite number is refused.
    /// </summary>
    public static bool TryParseTypedTime(string? text, IFormatProvider? culture, out float time)
    {
        if (float.TryParse(text, System.Globalization.NumberStyles.Float | System.Globalization.NumberStyles.AllowThousands, culture, out time) && float.IsFinite(time))
        {
            time = Math.Max(0, time);
            return true;
        }
        time = 0;
        return false;
    }

    [DependsOn(nameof(SubAnimationViewModel))]
    public float Length
    {
        get
        {
            if(mSubAnimationViewModel == null)
            {
                return 0;
            }
            else
            {
                return mSubAnimationViewModel.Length;
            }
        }
    }

    public InterpolationType InterpolationType
    {
        get => Get<InterpolationType>();
        set => Set(value);
    }

    public Easing Easing
    {
        get => Get<Easing>();
        set => Set(value);
    }

    /// <summary>True while <see cref="InterpolationType"/> uses <see cref="Easing"/> (Linear and Instant do not).</summary>
    [DependsOn(nameof(InterpolationType))]
    public bool IsDirectionEnabled => EasingOptions.HasDirection(InterpolationType);

    /// <summary>The keyframe this keyframe's easing runs toward. Kept by the owning <see cref="AnimationViewModel"/>.</summary>
    public AnimatedKeyframeViewModel? TransitionTarget
    {
        get => Get<AnimatedKeyframeViewModel?>();
        set => Set(value);
    }

    /// <summary>True while this keyframe eases toward a next keyframe, so the Easing row does something.</summary>
    [DependsOn(nameof(TransitionTarget))]
    public bool HasTransition => TransitionTarget != null;

    /// <summary>True while this state keyframe has nothing to ease toward, so the panel says why instead of linking.</summary>
    [DependsOn(nameof(TransitionTarget))]
    [DependsOn(nameof(StateName))]
    public bool HasNoTransition => TransitionTarget == null && !string.IsNullOrEmpty(StateName);

    /// <summary>
    /// The Transition to text: the target's name, or why there is none. Playback builds one track per
    /// category and skips uncategorized states (<c>AnimationRuntime</c>), so those never ease.
    /// </summary>
    [DependsOn(nameof(TransitionTarget))]
    [DependsOn(nameof(StateName))]
    public string TransitionText
    {
        get
        {
            if (TransitionTarget != null)
            {
                return TransitionTarget.DisplayName;
            }
            return !string.IsNullOrEmpty(StateName) && !StateName.Contains('/')
                ? "None (uncategorized states are not animated)"
                : "None (last keyframe)";
        }
    }

    /// <summary>Raises <see cref="TransitionText"/> after the target's name may have changed.</summary>
    internal void NotifyTransitionTextChanged() => NotifyPropertyChanged(nameof(TransitionText));

    /// <summary>
    /// True while the state rows (State, Transition to) should be shown: this keyframe references a state.
    /// </summary>
    [DependsOn(nameof(StateName))]
    public bool IsStateComboBoxVisible => !string.IsNullOrEmpty(StateName);

    /// <summary>
    /// True while this keyframe references an existing uncategorized state. Categorized states are
    /// always written "Category/State", so a state name with no slash is uncategorized, whether the
    /// keyframe was loaded or just added in the tab; a missing state gets the missing-reference
    /// warning instead.
    /// The view turns this into <c>Visibility</c> via a stock bool-to-visibility converter (ADR-0004).
    /// </summary>
    [DependsOn(nameof(StateName))]
    [DependsOn(nameof(HasValidState))]
    public bool IsUncategorized => HasValidState && !string.IsNullOrEmpty(StateName) && !StateName.Contains('/');

    [DependsOn(nameof(StateName))]
    [DependsOn(nameof(AnimationName))]
    [DependsOn(nameof(EventName))]
    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrEmpty(StateName))
            {
                return StateName;
            }
            else if (!string.IsNullOrEmpty(AnimationName))
            {
                return AnimationName;
            }
            else if(EventName != null)
            {
                return EventName;
            }
            else
            {
                return "Unknown Animation";
            }
        }
    }

    [DependsOn("Time")]
    [DependsOn(nameof(StateName))]
    [DependsOn(nameof(AnimationName))]
    [DependsOn(nameof(EventName))]
    public string DisplayString
    {
        get
        {
            var timeAsString = Time.ToString("0.00");

            if (!string.IsNullOrEmpty(StateName))
            {
                return StateName + " (" + timeAsString + ")";
            }
            else if(!string.IsNullOrEmpty(AnimationName))
            {
                return AnimationName + " (" + timeAsString + ")";
            }
            else
            {
                return $"{EventName} ({timeAsString})";
            }
        }
    }

    public bool HasValidState
    {
        get => Get<bool>();
        set => Set(value);
    }

    /// <summary>
    /// True when this keyframe points at a state or animation whose reference is missing
    /// (<see cref="HasValidState"/> is false). Named events are never considered broken. Drives the
    /// broken-keyframe icon in the keyframe list (issue #3386).
    /// </summary>
    [DependsOn(nameof(HasValidState))]
    [DependsOn(nameof(StateName))]
    [DependsOn(nameof(AnimationName))]
    public bool IsMissingReference =>
        !HasValidState && (!string.IsNullOrEmpty(StateName) || !string.IsNullOrEmpty(AnimationName));

    /// <summary>
    /// The message shown when this keyframe's referenced state or animation is missing. Names the
    /// specific reference (and its category, for a categorized state) so the user can find the broken
    /// keyframe without hunting. Shown via <see cref="ShowInvalidStateWarning"/> (issue #3400).
    /// </summary>
    [DependsOn(nameof(StateName))]
    [DependsOn(nameof(AnimationName))]
    public string MissingReferenceMessage
    {
        get
        {
            if (!string.IsNullOrEmpty(StateName))
            {
                int slashIndex = StateName.IndexOf('/');
                if (slashIndex >= 0)
                {
                    string category = StateName.Substring(0, slashIndex);
                    string state = StateName.Substring(slashIndex + 1);
                    return $"Could not find state \"{state}\" in category \"{category}\"";
                }
                return $"Could not find state \"{StateName}\"";
            }
            else if (!string.IsNullOrEmpty(AnimationName))
            {
                return $"Could not find animation \"{AnimationName}\"";
            }
            return "Could not find state or animation";
        }
    }

    /// <summary>
    /// True while a missing-state/animation warning should be shown (this keyframe's reference is
    /// invalid and it isn't a named event, which is never considered broken). The view turns this
    /// into <c>Visibility</c> via a stock bool-to-visibility converter (ADR-0004).
    /// </summary>
    [DependsOn(nameof(HasValidState))]
    public bool ShowInvalidStateWarning => !HasValidState && string.IsNullOrEmpty(EventName);

    /// <summary>
    /// True while the interpolation type/easing editors should be shown (this keyframe references a
    /// state). The view turns this into <c>Visibility</c> via a stock bool-to-visibility converter
    /// (ADR-0004).
    /// </summary>
    public bool IsInterpolationElementVisible => !string.IsNullOrEmpty(StateName);

    #endregion

    #region Methods

    public AnimatedKeyframeViewModel Clone()
    {
        var newInstance = new AnimatedKeyframeViewModel();

        newInstance.StateName = StateName;
        newInstance.CategoryColorName = CategoryColorName;
        newInstance.AnimationName = AnimationName;
        newInstance.EventName = EventName;
        newInstance.Time = Time;
        newInstance.InterpolationType = InterpolationType;
        newInstance.Easing = Easing;

        // Event and sub-animation keyframes are never given the state list.
        newInstance.AvailableStates = AvailableStates == null ? null : new ObservableCollection<string>(AvailableStates);

        newInstance.SubAnimationViewModel = SubAnimationViewModel;

        newInstance.HasValidState = HasValidState;

        return newInstance;
    }

    public static AnimatedKeyframeViewModel FromSave(AnimatedStateSave save, ElementSave elementSave)
    {
        AnimatedKeyframeViewModel toReturn = new AnimatedKeyframeViewModel();

        toReturn.StateName = save.StateName;
        toReturn.Time = save.Time;
        toReturn.CategoryColorName = CategoryColors.GetNameOfState(elementSave, save.StateName);
        toReturn.InterpolationType = save.InterpolationType;
        toReturn.Easing = save.Easing;

        return toReturn;
    }

    public static AnimatedKeyframeViewModel FromSave(AnimationReferenceSave save, ElementSave elementSave)
    {
        AnimatedKeyframeViewModel toReturn = new AnimatedKeyframeViewModel();

        toReturn.AnimationName = save.Name;
        toReturn.Time = save.Time;
        // There's no easing/interpolation supported for animation references

        return toReturn;
    }

    public static AnimatedKeyframeViewModel FromSave(NamedEventSave save, ElementSave elementSave)
    {
        AnimatedKeyframeViewModel toReturn = new AnimatedKeyframeViewModel();
        toReturn.EventName = save.Name;
        toReturn.Time = save.Time;

        return toReturn;
    }

    public AnimatedStateSave ToAnimatedStateSave()
    {
        AnimatedStateSave toReturn = new AnimatedStateSave();

        if(string.IsNullOrEmpty(StateName))
        {
            throw new InvalidOperationException("Could not convert this to a AnimatedStateSave because it doesn't have a valid StateName");
        }

        toReturn.StateName = this.StateName;
        toReturn.Time = this.Time;
        toReturn.InterpolationType = this.InterpolationType;
        toReturn.Easing = this.Easing;

        return toReturn;

    }

    public AnimationReferenceSave ToAnimationReferenceSave()
    {
        AnimationReferenceSave toReturn = new AnimationReferenceSave();

        if(string.IsNullOrEmpty(AnimationName))
        {
            throw new InvalidOperationException("Could not convert this to an AnimationReference because it doesn't have a valid Animation name");
        }

        toReturn.Name = this.AnimationName;
        toReturn.Time = this.Time;

        return toReturn;
    }

    public NamedEventSave ToEventSave()
    {
        NamedEventSave toReturn = new NamedEventSave();

        if(string.IsNullOrEmpty(EventName))
        {
            throw new InvalidOperationException("Could not convert this to a NamedEventSave because it doesn't have a valid EventName");
        }

        toReturn.Name = this.EventName;
        toReturn.Time = this.Time;

        return toReturn;
    }


    public override string ToString()
    {
        return DisplayString;
    }


    public int CompareTo(object? other)
    {
        if (other is AnimatedKeyframeViewModel animatedKeyframeViewModel)
        {
            return this.Time.CompareTo(animatedKeyframeViewModel.Time);
        }
        else
        {
            return 0;
        }
    }

    internal KeyframeRuntime ToKeyframeRuntime()
    {
        KeyframeRuntime runtime = new KeyframeRuntime();
        runtime.StateName = this.StateName;
        runtime.AnimationName = this.AnimationName;
        runtime.EventName = this.EventName;
        runtime.Time = this.Time;
        runtime.InterpolationType = this.InterpolationType;
        runtime.Easing = this.Easing;
        runtime.SubAnimation = this.SubAnimationViewModel?.ToAnimationRuntime();
        return runtime;
    }

    #endregion
}
