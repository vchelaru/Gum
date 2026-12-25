using FlatRedBall.Glue.StateInterpolation;
using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.Plugins.InternalPlugins.StatePlugin;
using Gum.Mvvm;
using Gum.ToolStates;
using Gum.Wireframe;
using StateAnimationPlugin.Managers;
using Gum.StateAnimation.SaveClasses;
using GumRuntime;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Gum.StateAnimation.Runtime;

namespace StateAnimationPlugin.ViewModels;

public partial class AnimationViewModel : ViewModel
{
    #region Fields

    bool mIsInMiddleOfSort = false;

    private readonly ISelectedState _selectedState;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    AnimationRuntime? _cachedAnimationRuntime;
    bool _isPreviewStale;
    HashSet<AnimatedKeyframeViewModel> _hookedKeyframes = new HashSet<AnimatedKeyframeViewModel>();
    HashSet<string>? _animatedVariableNames;
    bool _animatesUnknownVariables;

    #endregion

    #region Properties

    public string Name
    {
        get => Get<string>();
        set => Set(value);
    }

    public float Length
    {
        get
        {
            if(Keyframes.Count == 0)
            {
                return 0;
            }
            else
            {
                return Keyframes.Max(item => item.Time + item.Length);
            }
        }
    }

    public bool Loops
    {
        get => Get<bool>();
        set
        {
            if (SetWithoutNotifying(value))
            {
                // Before the notification, which redraws a shown preview.
                HandlePlaybackEdited();
                NotifyPropertyChanged();
            }
        }
    }

    /// <summary>
    /// True when any keyframe references a missing state or animation. Drives the animation-list
    /// error icon (issue #3401); mirrors <see cref="AnimatedKeyframeViewModel.IsMissingReference"/>.
    /// </summary>
    public bool HasBrokenKeyframe => Keyframes.Any(keyframe => keyframe.IsMissingReference);

    /// <summary>
    /// The palette name of the category color of the first keyframe that names a state (the animation's
    /// first state), or null. The animation list draws a bar in it.
    /// </summary>
    public string? CategoryColorName => Keyframes.Where(keyframe => !string.IsNullOrEmpty(keyframe.StateName)).OrderBy(keyframe => keyframe.Time).FirstOrDefault()?.CategoryColorName;

    public ObservableCollection<AnimatedKeyframeViewModel> Keyframes { get; private set; }

    public event PropertyChangedEventHandler? FramePropertyChanged;

    /// <summary>
    /// Raised after an edit to this animation that changes what it plays. The tab's
    /// <see cref="ElementAnimationsViewModel"/> passes it on to the animations that play this one.
    /// </summary>
    internal event Action<AnimationViewModel>? PlaybackChanged;

    public AnimatedKeyframeViewModel? SelectedKeyframe
    {
        get => Get<AnimatedKeyframeViewModel?>();
        set
        {
            if (Set(value))
            {
                TrySelectKeyframeReferencedStateSave();
            }
        }
    }

    public void TrySelectKeyframeReferencedStateSave()
    {
        var stateName = SelectedKeyframe?.StateName;
        if (stateName != null)
        {
            string? categoryName = null;
            if (stateName.Contains("/"))
            {
                categoryName = stateName.Substring(0, stateName.IndexOf('/'));
                stateName = stateName.Substring(stateName.IndexOf("/") + 1);
            }

            var element = _selectedState.SelectedElement;
            if (string.IsNullOrEmpty(categoryName))
            {
                _selectedState.SelectedStateSave = element?.GetStateSaveRecursively(stateName);
            }
            else
            {
                var category = element?.GetStateSaveCategoryRecursively(categoryName);

                _selectedState.SelectedStateSave = category?.States.FirstOrDefault(item => item.Name == stateName);
            }
        }
    }

    public InstanceSave? ContainingInstance
    {
        get;
        set;
    }

    #endregion

    #region Methods

    public AnimationViewModel(ISelectedState selectedState, IWireframeObjectManager wireframeObjectManager)
    {
        Keyframes = new ObservableCollection<AnimatedKeyframeViewModel>();
        Keyframes.CollectionChanged += HandleKeyframeCollectionChanged;

        _selectedState = selectedState;
        _wireframeObjectManager = wireframeObjectManager;
    }

    public AnimationViewModel Clone()
    {
        var clone = base.Clone<AnimationViewModel>();

        clone.Keyframes = new ObservableCollection<AnimatedKeyframeViewModel>();

        clone.FramePropertyChanged = null;
        clone.PlaybackChanged = null;
        clone.ContainingInstance = this.ContainingInstance;

        foreach(var item in this.Keyframes)
        {
            clone.Keyframes.Add(item.Clone());
        }
        // After the copies are in, so making the clone is not reported as an edit.
        clone.Keyframes.CollectionChanged += clone.HandleKeyframeCollectionChanged;
        clone._hookedKeyframes = new HashSet<AnimatedKeyframeViewModel>();
        clone.HookKeyframes();
        clone.RefreshTransitionTargets();

        return clone;
    }

    public static AnimationViewModel FromSave(AnimationSave save, ElementSave element, IAnimationSaveRepository animationCollectionViewModelManager, ISelectedState selectedState, IWireframeObjectManager wireframeObjectManager, ElementAnimationsSave? allAnimationSaves = null)
    {
        return FromSave(save, element, animationCollectionViewModelManager, selectedState, wireframeObjectManager, allAnimationSaves, new HashSet<(ElementSave, string)>());
    }

    /// <summary>
    /// Loads <paramref name="save"/> and, recursively, the animations its keyframes play.
    /// <paramref name="loading"/> holds the (element, animation) pairs above this one in that
    /// recursion: a keyframe that plays one of them again would recurse forever (two animations
    /// that each play the other, say), so it is left unresolved and flagged instead.
    /// </summary>
    private static AnimationViewModel FromSave(AnimationSave save, ElementSave element, IAnimationSaveRepository animationCollectionViewModelManager, ISelectedState selectedState, IWireframeObjectManager wireframeObjectManager, ElementAnimationsSave? allAnimationSaves, HashSet<(ElementSave Element, string Animation)> loading)
    {
        loading.Add((element, save.Name));
        AnimationViewModel toReturn = new AnimationViewModel(selectedState, wireframeObjectManager);
        toReturn.Name = save.Name;
        toReturn.Loops = save.Loops;

        foreach(var eventSave in save.Events)
        {
            var newViewModel = AnimatedKeyframeViewModel.FromSave(eventSave, element);

            toReturn.Keyframes.Add(newViewModel);
        }

        foreach(var stateSave in save.States)
        {
            var foundState = string.IsNullOrEmpty(stateSave.StateName) ? null : GetStateFromCategorizedName(stateSave.StateName, element);

            var newAnimatedStateViewModel = AnimatedKeyframeViewModel.FromSave(stateSave, element);

            newAnimatedStateViewModel.HasValidState = foundState != null;

            toReturn.Keyframes.Add(newAnimatedStateViewModel);
        }

        foreach(var animationReference in save.Animations)
        {
            AnimationSave? animationSave = null;
            ElementSave? subAnimationElement= null;
            ElementAnimationsSave? subAnimationSiblings = null;

            if (string.IsNullOrEmpty(animationReference.Name))
            {
                // Nothing to play; GUM0057 reports it.
            }
            else if (string.IsNullOrEmpty(animationReference.SourceObject))
            {
                if(allAnimationSaves == null)
                {
                    allAnimationSaves = animationCollectionViewModelManager.GetElementAnimationsSave(element);
                }

                animationSave = allAnimationSaves?.Animations.FirstOrDefault(item => item.Name == animationReference.RootName);
                subAnimationElement = element;
                subAnimationSiblings = allAnimationSaves;
            }
            else
            {
                var instance =  element.Instances.FirstOrDefault(item => item.Name == animationReference.SourceObject);

                if(instance != null)
                {
                    ElementSave? instanceElement = Gum.Managers.ObjectFinder.Self.GetElementSave(instance);
                    subAnimationElement = instanceElement;

                    if(instanceElement != null)
                    {
                        var allAnimations = animationCollectionViewModelManager.GetElementAnimationsSave(instanceElement);

                        animationSave = allAnimations?.Animations.FirstOrDefault(item => item.Name == animationReference.RootName);
                        subAnimationElement = instanceElement;
                        subAnimationSiblings = allAnimations;
                    }
                }
            }
            var newVm = AnimatedKeyframeViewModel.FromSave(animationReference, element);

            if(animationSave != null && subAnimationElement != null && !loading.Contains((subAnimationElement, animationSave.Name)))
            {
                newVm.SubAnimationViewModel = AnimationViewModel.FromSave(animationSave, subAnimationElement, animationCollectionViewModelManager, selectedState, wireframeObjectManager, subAnimationSiblings, loading);
            }


            // Mirror RefreshErrors: a sub-animation keyframe is valid only when its referenced
            // animation actually resolved (animationReference is the loop variable and never null).
            newVm.HasValidState = newVm.SubAnimationViewModel != null;

            toReturn.Keyframes.Add(newVm);

        }

        toReturn.SortList();
        loading.Remove((element, save.Name));

        return toReturn;
    }

    /// <summary>
    /// True when this animation plays <paramref name="animationName"/>, one of its own element's
    /// animations, directly or through the animations its keyframes play. Used to keep an animation
    /// from being offered as a sub-animation of one it already plays, which would loop.
    /// </summary>
    public bool PlaysOwnAnimation(string animationName)
    {
        foreach (var keyframe in Keyframes)
        {
            if (!keyframe.PlaysOwnElementsAnimation)
            {
                continue;
            }
            if (keyframe.AnimationName == animationName || keyframe.SubAnimationViewModel?.PlaysOwnAnimation(animationName) == true)
            {
                return true;
            }
        }
        return false;
    }

    public AnimationSave ToSave()
    {
        AnimationSave toReturn = new AnimationSave();
        toReturn.Name = this.Name;
        toReturn.Loops = this.Loops;

        foreach(var state in this.Keyframes)
        {
            // An empty name still says which kind of keyframe it is, so a file with one is saved back as it was.
            if (state.StateName != null)
            {
                toReturn.States.Add(state.ToAnimatedStateSave());
            }
            else if(state.AnimationName != null)
            {
                toReturn.Animations.Add(state.ToAnimationReferenceSave());
            }
            else
            {
                toReturn.Events.Add(state.ToEventSave());
            }
        }

        return toReturn;
    }

    private void HandleKeyframeCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        // A sort moves keyframes one remove and insert at a time; SortList reports once at the end.
        if (mIsInMiddleOfSort)
        {
            return;
        }

        HookKeyframes();
        NotifyKeyframesChanged();
    }

    // Compares against the list rather than reading the change, since a clear does not say what it removed.
    private void HookKeyframes()
    {
        foreach (AnimatedKeyframeViewModel removed in _hookedKeyframes.Except(Keyframes).ToList())
        {
            removed.PropertyChanged -= HandleAnimatedKeyframePropertyChange;
            _hookedKeyframes.Remove(removed);
        }
        foreach (AnimatedKeyframeViewModel keyframe in Keyframes)
        {
            if (_hookedKeyframes.Add(keyframe))
            {
                keyframe.PropertyChanged += HandleAnimatedKeyframePropertyChange;
            }
        }
    }

    /// <summary>
    /// Adds <paramref name="keyframe"/> at its place in time order (after any keyframe at the same
    /// time), as one change. Adding at the end and sorting would report the list mid-sort.
    /// </summary>
    public void AddKeyframe(AnimatedKeyframeViewModel keyframe)
    {
        Keyframes.Insert(AnimationKeyframeOrder.GetInsertIndex(Keyframes, item => item.Time, keyframe.Time), keyframe);
    }

    private void NotifyKeyframesChanged()
    {
        RefreshTransitionTargets();
        NotifyPropertyChanged(nameof(Length));

        NotifyPropertyChanged(nameof(Keyframes));
        NotifyPropertyChanged(nameof(HasBrokenKeyframe));
        NotifyPropertyChanged(nameof(CategoryColorName));

        HandlePlaybackEdited();
    }

    // Any edit that changes playback must call this. The preview is rebuilt when it is next shown.
    private void HandlePlaybackEdited()
    {
        _isPreviewStale = true;
        PlaybackChanged?.Invoke(this);
    }

    /// <summary>Follows an edit to one or more of the animations this one plays, in <paramref name="edited"/>.</summary>
    internal void HandlePlayedAnimationsEdited(IReadOnlySet<AnimationViewModel> edited)
    {
        _isPreviewStale = true;
        foreach (AnimatedKeyframeViewModel keyframe in Keyframes)
        {
            if (keyframe.SubAnimationViewModel is { } played && edited.Contains(played))
            {
                keyframe.NotifyPlayedAnimationEdited();
            }
        }
        NotifyPropertyChanged(nameof(Length));
    }

    /// <summary>
    /// Points each state keyframe at the keyframe its easing runs toward: the next keyframe, in list
    /// (time) order, whose state is in the same category. This is the track <c>AnimationRuntime</c>
    /// builds per category; uncategorized states are in no track, so they get none.
    /// </summary>
    private void RefreshTransitionTargets()
    {
        for (int i = 0; i < Keyframes.Count; i++)
        {
            AnimatedKeyframeViewModel keyframe = Keyframes[i];
            string? category = TrackOf(keyframe);
            AnimatedKeyframeViewModel? target = null;
            if (category != null)
            {
                for (int j = i + 1; j < Keyframes.Count; j++)
                {
                    if (TrackOf(Keyframes[j]) == category)
                    {
                        target = Keyframes[j];
                        break;
                    }
                }
            }
            keyframe.TransitionTarget = target;
            // The target may be the same keyframe under a new name.
            keyframe.NotifyTransitionTextChanged();
        }

        static string? TrackOf(AnimatedKeyframeViewModel keyframe) =>
            keyframe.StateName is { } name && name.IndexOf('/') is var slash and >= 0 ? name.Substring(0, slash) : null;
    }

    private void HandleAnimatedKeyframePropertyChange(object? sender, PropertyChangedEventArgs e)
    {
        switch(e.PropertyName)
        {
            case nameof(AnimatedKeyframeViewModel.Time):

                SortList();

                NotifyPropertyChanged(nameof(Length));

                HandlePlaybackEdited();
                break;
            case nameof(AnimatedKeyframeViewModel.StateName):
                RefreshTransitionTargets();
                if (_selectedState.SelectedElement != null)
                {
                    // A rename or an external edit may name a state that does not exist; flag it now
                    // rather than on the next reload.
                    RefreshErrors(_selectedState.SelectedElement);
                }
                HandlePlaybackEdited();
                break;
            case nameof(AnimatedKeyframeViewModel.InterpolationType):
            case nameof(AnimatedKeyframeViewModel.Easing):
                HandlePlaybackEdited();
                break;
            case nameof(AnimatedKeyframeViewModel.AnimationName):
                // An edit (an instance rename follows into the reference), so it reaches
                // FramePropertyChanged below and is saved; it used to be saved only through the
                // HasBrokenKeyframe notification it also raised.
                HandlePlaybackEdited();
                break;
            case nameof(AnimatedKeyframeViewModel.SubAnimationViewModel):
                // The name is what gets saved, so linking it to an animation is not reported as an edit.
                NotifyPropertyChanged(nameof(Length));
                HandlePlaybackEdited();
                return;
            case nameof(AnimatedKeyframeViewModel.HasValidState):
            case nameof(AnimatedKeyframeViewModel.IsMissingReference):
                NotifyPropertyChanged(nameof(HasBrokenKeyframe));
                return;
            default:
                return;
        }

        if (e.PropertyName is nameof(AnimatedKeyframeViewModel.StateName)
            or nameof(AnimatedKeyframeViewModel.AnimationName))
        {
            NotifyPropertyChanged(nameof(HasBrokenKeyframe));
        }

        FramePropertyChanged?.Invoke(sender, e);
    }

    public override string ToString()
    {
        return Name + " (" + Length.ToString("0.00") + ")";
    }

    void SortList()
    {
        mIsInMiddleOfSort = true;

        var oldSelected = this.SelectedKeyframe;

        bool moved;
        try
        {
            moved = this.Keyframes.BubbleSort();
        }
        finally
        {
            this.SelectedKeyframe = oldSelected;
            mIsInMiddleOfSort = false;
        }

        if (moved)
        {
            NotifyKeyframesChanged();
        }
    }


    static StateSave? GetStateFromCategorizedName(string categorizedName, ElementSave element)
    {
        if(categorizedName.Contains("/"))
        {
            var names = categorizedName.Split('/');

            string category = names[0];
            string stateName = names[1];

            return element
                .Categories.FirstOrDefault(item => item.Name == category)
                ?.States.FirstOrDefault(item => item.Name == stateName);
        }
        else
        {
            return element.States.FirstOrDefault(item => item.Name == categorizedName);
        }
    }

    /// <summary>
    /// Perofrms a sequential, cumulative combination of all states along an animation.
    /// As an animation plays each state (keyframe) combines with the previous
    /// to create a combined state.  As the animation continues, these combined states
    /// accumulate the changes of all states before them.  Therefore, we need to pre-combine
    /// the keyframes so that when animations are played they can properly interpolate.
    ///
    /// </summary>
    public void RefreshCumulativeStates(ElementSave element, bool useDefaultAsStarting = true)
    {
        _isPreviewStale = false;
        _cachedAnimationRuntime = this.ToAnimationRuntime();

        _cachedAnimationRuntime.RefreshCumulativeStates(element, useDefaultAsStarting);

        List<StateSave> keyframeStates = new List<StateSave>();
        _animatesUnknownVariables = false;
        foreach (AnimatedKeyframeViewModel keyframe in this.Keyframes)
        {
            if (!string.IsNullOrEmpty(keyframe.StateName))
            {
                StateSave? keyframeState = GetStateFromCategorizedName(keyframe.StateName, element);
                if (keyframeState != null)
                {
                    keyframeStates.Add(keyframeState);
                }
            }
            else if (!string.IsNullOrEmpty(keyframe.AnimationName))
            {
                _animatesUnknownVariables = true;
            }
        }
        _animatedVariableNames = AnimatedReferenceReevaluator.GetVariableNames(keyframeStates);

        System.Diagnostics.Debug.WriteLine("Updated cumulative states for animation " + this.Name + " at " + DateTime.Now);
    }

    internal AnimationRuntime ToAnimationRuntime()
    {
        AnimationRuntime animationRuntime = new AnimationRuntime();
        animationRuntime.Name = this.Name;
        animationRuntime.Loops = this.Loops;
        foreach(var keyframe in this.Keyframes)
        {
            animationRuntime.Keyframes.Add(keyframe.ToKeyframeRuntime());
        }
        return animationRuntime;
    }

    [RelayCommand]
    public void ToggleLoop()
    {
        Loops = !Loops;
    }

    public void SetStateAtTime(double animationTime, ElementSave element, bool defaultIfNull)
    {
        if (_isPreviewStale)
        {
            RefreshCumulativeStates(element);
        }

        var stateToSet = _cachedAnimationRuntime?.GetStateToSet(animationTime, element, _wireframeObjectManager.RootGue, defaultIfNull);

        if(stateToSet != null)
        {
            if (_animatedVariableNames != null)
            {
                AnimatedReferenceReevaluator.Apply(element, stateToSet, _animatedVariableNames,
                    _animatesUnknownVariables, _wireframeObjectManager.RootGue);
            }

            _selectedState.CustomCurrentStateSave = stateToSet;
            _selectedState.SelectedStateSave = null;
            // The preview already evaluated the references into stateToSet.
            VariableReferenceGraph.RunWithoutReevaluation(() => _wireframeObjectManager.RootGue?.ApplyState(stateToSet));
            _wireframeObjectManager.ResetRestrictedVariables();
        }
    }

    public void RefreshErrors(ElementSave elementSave)
    {
        foreach (var keyframe in this.Keyframes)
        {
            if(!string.IsNullOrEmpty(keyframe.StateName))
            {
                keyframe.HasValidState = GetStateFromCategorizedName(keyframe.StateName, elementSave) != null;
                keyframe.CategoryColorName = CategoryColors.GetNameOfState(elementSave, keyframe.StateName);
            }
            else if(!string.IsNullOrEmpty(keyframe.AnimationName))
            {
                keyframe.HasValidState = keyframe.SubAnimationViewModel != null;
            }
        }

        NotifyPropertyChanged(nameof(HasBrokenKeyframe));
        NotifyPropertyChanged(nameof(CategoryColorName));
    }

    #endregion
}

#region ListExtension methods class

public static class ListExtension
{
    /// <summary>Sorts <paramref name="o"/> in place, keeping equal items in order; true when anything moved.</summary>
    public static bool BubbleSort(this IList o)
    {
        bool moved = false;
        for (int i = o.Count - 1; i >= 0; i--)
        {
            for (int j = 1; j <= i; j++)
            {
                object o1 = o[j - 1]!;
                object o2 = o[j]!;
                if (((IComparable)o1).CompareTo(o2) > 0)
                {
                    o.Remove(o1);
                    o.Insert(j, o1);
                    moved = true;
                }
            }
        }
        return moved;
    }
}

#endregion
