using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ToolStates;
using StateAnimationPlugin.Managers;
using Gum.StateAnimation.SaveClasses;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using StateAnimationPlugin.Validation;
using Gum.Managers;
using ToolsUtilities;
using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Gum.Mvvm;
using Gum.Services;
using Gum.Wireframe;
using Gum.Services.Dialogs;
using Gum.ViewModels;
using Gum.Undo;

namespace StateAnimationPlugin.ViewModels;

public partial class ElementAnimationsViewModel : ViewModel
{
    #region Fields

    // 50 isn't smooth enough, we want more fps!
    //const int mTimerFrequencyInMs = 50;
    const int mTimerFrequencyInMs = 20;

    private readonly IUiTimer _playTimer;
    private readonly TimeProvider _playbackClock;

    private readonly ISelectedState _selectedState;
    private readonly INameVerifier _nameVerifier;
    private readonly IDialogService _dialogService;
    private readonly NameValidator _nameValidator;
    private readonly IAnimationCollectionViewModelManager _animationCollectionViewModelManager;
    private readonly IRenameManager _renameManager;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly IOutputManager _outputManager;
    private readonly IAnimationFilePathService _animationFilePathService;
    private readonly IKeyframeClipboard _keyframeClipboard;
    private readonly IUndoManager _undoManager;

    private int _batchDepth;
    private bool _batchHasChange;
    private bool _isLoading;
    private readonly HashSet<AnimationViewModel> _hookedAnimations = new HashSet<AnimationViewModel>();

    #endregion

    #region Properties

    /// <summary>
    /// The view model that took this one's place when the tab read the element's animations again, or null while this one is
    /// shown. An edit made in a dialog goes there, since a dialog can be open during the reload.
    /// </summary>
    public ElementAnimationsViewModel? ReplacedBy { get; set; }

    private ElementAnimationsViewModel Shown => ReplacedBy?.Shown ?? this;

    private AnimationViewModel? FindShown(AnimationViewModel opened) =>
        Shown == this ? opened : AnimationTabRefreshLogic.FindAnimation(Animations, Shown.Animations, opened);

    /// <summary>
    /// Makes the edit of a dialog that was opened for <paramref name="animation"/> and <paramref name="keyframe"/>, with
    /// both selected. When the tab reloaded meanwhile and they are gone, says so instead.
    /// </summary>
    private void EditOpened(AnimationViewModel animation, AnimatedKeyframeViewModel? keyframe, Action<ElementAnimationsViewModel> edit)
    {
        ElementAnimationsViewModel shown = Shown;
        if (shown != this)
        {
            AnimationViewModel? shownAnimation = FindShown(animation);
            AnimatedKeyframeViewModel? shownKeyframe = keyframe == null || shownAnimation == null
                ? null
                : AnimationTabRefreshLogic.FindKeyframe(animation.Keyframes, shownAnimation.Keyframes, keyframe);
            if (shownAnimation == null || (keyframe != null && shownKeyframe == null))
            {
                string gone = shownAnimation == null ? $"animation \"{animation.Name}\"" : $"keyframe \"{keyframe!.DisplayString}\"";
                _dialogService.ShowMessage($"Nothing was changed. The {gone} was changed or removed on disk while the dialog was open.");
                return;
            }
            if (shownKeyframe != null)
            {
                shownAnimation.SelectedKeyframe = shownKeyframe;
            }
            shown.SelectedAnimation = shownAnimation;
        }
        edit(shown);
    }

    public bool ClampInterpolationVisuals
    {
        get => Get<bool>();
        set => Set(value);
    }

    public ObservableCollection<AnimationViewModel> Animations { get; private set; }

    public ObservableCollection<ContextMenuItemViewModel> AnimationRightClickItems
    {
        get;
        private set;
    } = new ObservableCollection<ContextMenuItemViewModel>();

    public ObservableCollection<ContextMenuItemViewModel> AnimationStateRightClickItems
    {
        get;
        private set;
    } = new ObservableCollection<ContextMenuItemViewModel>();

    public AnimationViewModel? SelectedAnimation
    {
        get => Get<AnimationViewModel?>();
        set
        {
            if (Set(value))
            {
                if (SelectedAnimation == null)
                {
                    // Nothing is left to play, and the Play button hides with the selection.
                    IsPlaying = false;
                }
                else
                {
                    var selectedElement = _selectedState.SelectedElement;
                    if(selectedElement == null)
                    {
                        return;
                    }
                    SelectedAnimation.RefreshCumulativeStates(selectedElement);

                    if(SelectedAnimation.SelectedKeyframe != null)
                    {
                        SelectedAnimation.TrySelectKeyframeReferencedStateSave();
                    }
                }

                RefreshAnimationsRightClickMenuItems();
                RefreshAnimationStatesRightClickMenuitems();

            }
        }
    }

    public double DisplayedAnimationTime
    {
        get => Get<double>();
        set
        {
            var valueToSet = value;
            if (SelectedAnimation != null)
            {
                valueToSet = Math.Min(value, SelectedAnimation.Length);
            }



            Set(valueToSet);

        }
    }

    [DependsOn(nameof(SelectedAnimation))]
    public string OverLengthTime
    {
        get
        {
            if(SelectedAnimation == null || SelectedAnimation.Keyframes.Count == 0)
            {
                return string.Empty;
            }
            else
            {
                var maxLength = SelectedAnimation.Keyframes.Max(item => item.Time);
                return "/" + maxLength;

            }
        }
    }

    public ElementSave Element
    {
        get => Get<ElementSave>();
        set => Set(value);
    }

    [DependsOn(nameof(Element))]
    public string AnimationColumnTitle => Element == null ? "No Element Selected" : $"{Element.Name} Animations";

    public ElementAnimationsSave? BackingData { get; private set; }

    public List<string> GameSpeedList { get; set; } =
        new List<string>
        {
            "4000%",
            "2000%",
            "1000%",
            "500%",
            "200%",
            "100%",
            "50%",
            "25%",
            "10%",
            "5%"
        };

    public string CurrentGameSpeed
    {
        get => Get<string>();
        set
        {
            if (Set(value))
            {
                AnimationSpeedMultiplier =
                    int.Parse(CurrentGameSpeed.Substring(0, CurrentGameSpeed.Length - 1)) / 100.0;

            }
        }
    }

    double AnimationSpeedMultiplier = 1.0;

    #endregion

    #region Events


    public event PropertyChangedEventHandler? AnyChange;

    //public event EventHandler SelectedItemPropertyChanged;

    /// <summary>Raised with a "Category/State" (or uncategorized) name when a State menu item is picked.</summary>
    public event Action<string>? AddStateKeyframeRequested;

    #endregion


    public ElementAnimationsViewModel(INameVerifier nameVerifier, IDialogService dialogService,
        IAnimationCollectionViewModelManager animationCollectionViewModelManager, IRenameManager renameManager,
        ISelectedState selectedState, IWireframeObjectManager wireframeObjectManager,
        IOutputManager outputManager, IAnimationFilePathService animationFilePathService, IUndoManager undoManager, IUiTimer playTimer,
        IKeyframeClipboard? keyframeClipboard = null, TimeProvider? playbackClock = null)
    {
        // The plugin shares one clipboard across the view models it creates; on its own (tests) a
        // view model keeps a clipboard of its own.
        _keyframeClipboard = keyframeClipboard ?? new KeyframeClipboard();
        ClampInterpolationVisuals = true;
        CurrentGameSpeed = "100%";

        Animations = new ObservableCollection<AnimationViewModel>();
        Animations.CollectionChanged += HandleListChanged;

        this.PropertyChanged += (sender, args) => OnPropertyChanged(args.PropertyName);

        _playbackClock = playbackClock ?? TimeProvider.System;
        _playTimer = playTimer;
        _playTimer.Tick += HandlePlayTimerTick;

        _selectedState = selectedState;
        _nameVerifier = nameVerifier;
        _nameValidator = new NameValidator(_nameVerifier);
        _dialogService = dialogService;
        _animationCollectionViewModelManager = animationCollectionViewModelManager;
        _renameManager = renameManager;
        _wireframeObjectManager = wireframeObjectManager;
        _outputManager = outputManager;
        _animationFilePathService = animationFilePathService;
        _undoManager = undoManager;

        RefreshAnimationsRightClickMenuItems();
    }

    public void LoadFromSave(ElementAnimationsSave save, Gum.DataTypes.ElementSave element)
    {
        BackingData = save;

        _isLoading = true;
        foreach (var animation in save.Animations)
        {
            var vm = AnimationViewModel.FromSave(animation, element, _animationCollectionViewModelManager, _selectedState, _wireframeObjectManager);
            Animations.Add(vm);
        }
        _isLoading = false;
        LinkPlayedAnimations();
    }

    /// <summary>
    /// Points every keyframe that plays an animation of this element at that animation in
    /// <see cref="Animations"/>. Runs after every change to the animations or their keyframes, so a keyframe
    /// breaks when what it plays goes away and mends when it comes back.
    /// </summary>
    private void LinkPlayedAnimations()
    {
        foreach (AnimationViewModel animation in Animations)
        {
            foreach (AnimatedKeyframeViewModel keyframe in animation.Keyframes)
            {
                LinkPlayedAnimation(keyframe, animation);
            }
        }
    }

    /// <summary>
    /// Links one <paramref name="keyframe"/>, already in <paramref name="owner"/> or about to be added to it,
    /// or flags it when its animation is missing or playing it would loop. A keyframe of a loop written
    /// into the file by hand keeps the copy it was loaded with, which ends where the loop closes.
    /// </summary>
    private void LinkPlayedAnimation(AnimatedKeyframeViewModel keyframe, AnimationViewModel owner)
    {
        // An instance's animation belongs to another element, so its loaded copy stays.
        if (!keyframe.PlaysOwnElementsAnimation)
        {
            return;
        }

        AnimationViewModel? played = FindPlayed(keyframe);
        if (played != null && keyframe.SubAnimationViewModel != played && Reaches(played, owner))
        {
            bool isLoadedCopy = keyframe.SubAnimationViewModel is { } current && !Animations.Contains(current);
            if (isLoadedCopy)
            {
                return;
            }
            played = null;
        }

        keyframe.SubAnimationViewModel = played;
        keyframe.HasValidState = played != null;
    }

    private AnimationViewModel? FindPlayed(AnimatedKeyframeViewModel keyframe) =>
        keyframe.PlaysOwnElementsAnimation ? Animations.FirstOrDefault(animation => animation.Name == keyframe.AnimationName) : null;

    // Whether playing "from" comes to "to". A flagged keyframe plays nothing, so it is not followed; a loaded
    // copy stands for the animation it was loaded from.
    private bool Reaches(AnimationViewModel from, AnimationViewModel to)
    {
        HashSet<AnimationViewModel> visited = new HashSet<AnimationViewModel>();
        return Visit(from);

        bool Visit(AnimationViewModel animation) => animation == to ||
            (visited.Add(animation) && animation.Keyframes.Any(keyframe =>
                keyframe.SubAnimationViewModel != null && FindPlayed(keyframe) is { } played && Visit(played)));
    }

    /// <summary>
    /// The animations of this element that play <paramref name="animation"/>, at any depth, each once and
    /// after the ones it plays.
    /// </summary>
    public IReadOnlyList<AnimationViewModel> GetAnimationsPlaying(AnimationViewModel animation)
    {
        HashSet<AnimationViewModel> visited = new HashSet<AnimationViewModel> { animation };
        List<AnimationViewModel> playersFirst = new List<AnimationViewModel>();
        AddPlayersOf(animation);
        playersFirst.Reverse();
        return playersFirst;

        void AddPlayersOf(AnimationViewModel played)
        {
            foreach (AnimationViewModel candidate in Animations)
            {
                if (candidate.Keyframes.Any(keyframe => keyframe.SubAnimationViewModel == played) && visited.Add(candidate))
                {
                    AddPlayersOf(candidate);
                    playersFirst.Add(candidate);
                }
            }
        }
    }

    private void HandleAnimationPlaybackChanged(AnimationViewModel edited)
    {
        IReadOnlyList<AnimationViewModel> players = GetAnimationsPlaying(edited);
        HashSet<AnimationViewModel> changed = new HashSet<AnimationViewModel>(players) { edited };
        foreach (AnimationViewModel player in players)
        {
            player.HandlePlayedAnimationsEdited(changed);
        }
    }

    public ElementAnimationsSave ToSave()
    {
        ElementAnimationsSave toReturn = new ElementAnimationsSave();

        foreach(var animation in this.Animations)
        {
            toReturn.Animations.Add(animation.ToSave());
        }


        return toReturn;
    }

    private void OnPropertyChanged(string? propertyName)
    {
        OnAnyChange(this, propertyName);
    }

    /// <summary>
    /// Save coalescing only; it has no undo role. Holds every <see cref="AnyChange"/> until the scope
    /// closes, then reports one (for <see cref="Animations"/>) if anything changed. The plugin writes
    /// the .ganx once per reported change, so a gesture that edits several things at once (a rename
    /// and the keyframes that play the renamed animation, a squash of every keyframe) reports, and
    /// so saves, once. Undo grouping is separate: hold <c>IUndoManager.RequestLock()</c> around the
    /// whole gesture, declared before this scope so it is released after the final save.
    /// </summary>
    private IDisposable CoalesceSaves()
    {
        _batchDepth++;
        return new CoalesceToken(this);
    }

    private void EndCoalesce()
    {
        _batchDepth--;
        if (_batchDepth == 0 && _batchHasChange)
        {
            _batchHasChange = false;
            AnyChange?.Invoke(this, new PropertyChangedEventArgs(nameof(Animations)));
        }
    }

    private sealed class CoalesceToken : IDisposable
    {
        private ElementAnimationsViewModel? _owner;

        public CoalesceToken(ElementAnimationsViewModel owner)
        {
            _owner = owner;
        }

        public void Dispose()
        {
            _owner?.EndCoalesce();
            _owner = null;
        }
    }

    private void RefreshAnimationsRightClickMenuItems()
    {
        AnimationRightClickItems.Clear();

        AnimationRightClickItems.Add(new ContextMenuItemViewModel
        {
            Text = "Add Animation",
            IconKey = ContextMenuIconKeys.Add,
            Action = AddAnimation
        });

        if(SelectedAnimation != null)
        {
            AnimationRightClickItems.Add(new ContextMenuItemViewModel
            {
                Text = "Rename Animation",
                IconKey = ContextMenuIconKeys.Rename,
                Action = HandleRenameAnimation
            });

            AnimationRightClickItems.Add(new ContextMenuItemViewModel
            {
                Text = "Squash/Stretch Frame Times",
                IconKey = ContextMenuIconKeys.FrameTimes,
                Action = HandleSquashStretchTimes
            });

            AnimationRightClickItems.Add(new ContextMenuItemViewModel
            {
                Text = "Delete Animation",
                IconKey = ContextMenuIconKeys.Delete,
                Action = DeleteSelectedAnimation
            });

            AnimationRightClickItems.Add(new ContextMenuItemViewModel
            {
                Text = "Duplicate Animation",
                IconKey = ContextMenuIconKeys.Duplicate,
                Action = HandleDuplicateAnimation
            });

            AnimationRightClickItems.Add(new ContextMenuItemViewModel
            {
                Text = SelectedAnimation.Loops ? "Set to Single Play" : "Set to Looping",
                IconKey = SelectedAnimation.Loops ? ContextMenuIconKeys.PlayOnce : ContextMenuIconKeys.Loop,
                Action = () =>
                {
                    SelectedAnimation.ToggleLoop();
                    RefreshAnimationsRightClickMenuItems();
                }
            });
        }
    }

    /// <summary>
    /// The State submenu of the add-keyframe menus: the element's uncategorized states (Default), then
    /// one submenu per category listing its states, each in the element's order. Picking a state raises
    /// <see cref="AddStateKeyframeRequested"/>.
    /// </summary>
    public ContextMenuItemViewModel CreateStateKeyframeMenuItem()
    {
        ContextMenuItemViewModel stateItem = new ContextMenuItemViewModel { Text = "State", IconKey = ContextMenuIconKeys.State };
        if (Element == null)
        {
            return stateItem;
        }
        foreach (StateSave state in Element.States)
        {
            stateItem.Children.Add(CreateStateItem(state.Name, state.Name));
        }
        foreach (StateSaveCategory category in Element.Categories)
        {
            ContextMenuItemViewModel categoryItem = new ContextMenuItemViewModel { Text = category.Name, IconKey = ContextMenuIconKeys.Category };
            foreach (StateSave state in category.States)
            {
                categoryItem.Children.Add(CreateStateItem(state.Name, $"{category.Name}/{state.Name}"));
            }
            stateItem.Children.Add(categoryItem);
        }
        return stateItem;

        ContextMenuItemViewModel CreateStateItem(string text, string stateName) => new ContextMenuItemViewModel
        {
            Text = text,
            IconKey = ContextMenuIconKeys.State,
            Action = () => AddStateKeyframeRequested?.Invoke(stateName),
        };
    }

    /// <summary>Rebuilds <see cref="AnimationStateRightClickItems"/>, so the State submenu shows the element's current states.</summary>
    public void RefreshAnimationStatesRightClickMenuitems()
    {
        AnimationStateRightClickItems.Clear();

        if (SelectedAnimation != null)
        {
            var addKeyframe = new ContextMenuItemViewModel { Text = "Add Keyframe", IconKey = ContextMenuIconKeys.Add };

            addKeyframe.Children.Add(CreateStateKeyframeMenuItem());

            addKeyframe.Children.Add(new ContextMenuItemViewModel
            {
                Text = "Sub-Animation",
                IconKey = ContextMenuIconKeys.Animations,
                Action = AddSubAnimation
            });

            addKeyframe.Children.Add(new ContextMenuItemViewModel
            {
                Text = "Named Event",
                IconKey = ContextMenuIconKeys.NamedEvent,
                Action = AddNamedEvent
            });

            AnimationStateRightClickItems.Add(addKeyframe);
        }

        if(this.SelectedAnimation?.SelectedKeyframe != null)
        {
            AnimationStateRightClickItems.Add(new ContextMenuItemViewModel
            {
                Text = "Delete Keyframe",
                IconKey = ContextMenuIconKeys.Delete,
                // Routes through the same method as the Delete hotkey so both get the confirmation
                // prompt and clear the selection identically.
                Action = DeleteSelectedKeyframe
            });
        }
    }

    private void HandleRenameAnimation()
    {
        /////////////////Early Out/////////////////
        if(SelectedAnimation == null)
        {
            return;
        }
        ///////////////End Early Out///////////////
        string message = "Enter new animation name:";
        AnimationViewModel animation = SelectedAnimation;

        GetUserStringOptions options = new()
        {
            InitialValue = animation.Name,
            Validator = v =>
                _nameValidator.IsAnimationNameValid(v, Shown.Element, Shown.Animations, out string? whyInvalid, FindShown(animation)) ? null : whyInvalid,
        };

        if (_dialogService.GetUserString(message, null, options) is { } result)
        {
            EditOpened(animation, null, shown => shown.RenameSelectedAnimation(result));
        }
    }

    private void RenameSelectedAnimation(string result)
    {
        if (SelectedAnimation != null && result != SelectedAnimation.Name)
        {
            using UndoLock undoLock = _undoManager.RequestLock();
            using (CoalesceSaves())
            {
                var oldAnimationName = SelectedAnimation.Name;
                // Of two animations with one name, keyframes play the first, so they don't follow the other's rename.
                bool isPlayedByName = !Animations.TakeWhile(animation => animation != SelectedAnimation)
                    .Any(animation => animation.Name == oldAnimationName);
                SelectedAnimation.Name = result;

                if (isPlayedByName)
                {
                    _renameManager.HandleRename(SelectedAnimation, oldAnimationName, Animations);
                    // The other elements follow only a rename that reached the file. The save at the end of this scope tells
                    // the user about one that did not.
                    if (_animationCollectionViewModelManager.Save(this) == AnimationSaveResult.Saved)
                    {
                        _renameManager.RenameAnimationReferencesInOtherElements(Element, oldAnimationName, result);
                        _undoManager.RecordAnimationRename(oldAnimationName, result);
                    }
                }

                // A keyframe left broken may name the animation's new name.
                LinkPlayedAnimations();
            }
        }
    }

    private void HandleSquashStretchTimes()
    {
        if(SelectedAnimation == null)
        {
            return;
        }

        AnimationViewModel animation = SelectedAnimation;
        string message = "Set desired animation length (in seconds):";
        GetUserStringOptions options = new()
        {
            InitialValue = animation.Length.ToString(CultureInfo.InvariantCulture),
            Validator = v =>
                float.TryParse(v, out float value) && value > 0
                    ? null
                    : "Please enter a valid number greater than 0"
        };

        if (_dialogService.GetUserString(message, null, options) is { } result)
        {
            EditOpened(animation, null, shown => shown.SetSelectedAnimationLength(result));
        }
    }

    private void SetSelectedAnimationLength(string result)
    {
        if (SelectedAnimation != null)
        {
            // We should use decimals until the very last operation to avoid floating point errors:
            var value = decimal.Parse(result);
            var animationLengthBeforeChange = (decimal)SelectedAnimation.Length;

            if (animationLengthBeforeChange > 0)
            {
                var multiplier = value / animationLengthBeforeChange;

                using UndoLock undoLock = _undoManager.RequestLock();
                using (CoalesceSaves())
                {
                    foreach(var frame in this.SelectedAnimation.Keyframes.ToArray())
                    {
                        var frameTime = (decimal)frame.Time;

                        var newTime = frameTime * multiplier;

                        frame.Time = (float)newTime;
                    }
                }
            }

        }
    }

    private void HandleDuplicateAnimation()
    {
        if(SelectedAnimation == null)
        {
            return;
        }

        var copyOfAnimation = SelectedAnimation.Clone();

        // The copy is a new animation; the keyframes that play the original keep playing it, here
        // and in the elements whose instances play it, so this is not a rename.
        AddCopy(copyOfAnimation, $"Copy of {copyOfAnimation.Name}");
    }

    /// <summary>
    /// Adds <paramref name="copy"/>, a duplicated or pasted animation, as <paramref name="name"/>, with a number
    /// at the end when an animation of this element already has that name. Ignores case, as the name validator does.
    /// </summary>
    public void AddCopy(AnimationViewModel copy, string name)
    {
        while (Animations.Any(animation => string.Equals(animation.Name, name, StringComparison.InvariantCultureIgnoreCase)))
        {
            name = StringFunctions.IncrementNumberAtEnd(name);
        }
        copy.Name = name;
        Animations.Add(copy);
    }

    private void OnAnyChange(object? sender, string? propertyName)
    {
        if (_batchDepth > 0)
        {
            _batchHasChange = true;
            return;
        }
        AnyChange?.Invoke(sender, new PropertyChangedEventArgs(propertyName));
    }


    private void HandleListChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs eventArgs)
    {
        HookAnimations();
        if (!_isLoading)
        {
            LinkPlayedAnimations();
        }
        NotifyPropertyChanged(nameof(OverLengthTime));

        OnAnyChange(this, "Animations");
    }

    // Compares against the list rather than reading the change, since a clear does not say what it removed.
    private void HookAnimations()
    {
        foreach (AnimationViewModel removed in _hookedAnimations.Except(Animations).ToList())
        {
            Unhook(removed);
            _hookedAnimations.Remove(removed);
        }
        foreach (AnimationViewModel animation in Animations)
        {
            if (_hookedAnimations.Add(animation))
            {
                // A duplicate starts with the handlers of the animation it was cloned from.
                Unhook(animation);
                animation.PropertyChanged += HandleAnimationItemChange;
                animation.FramePropertyChanged += HandleFrameItemChanged;
                animation.PlaybackChanged += HandleAnimationPlaybackChanged;
            }
        }

        void Unhook(AnimationViewModel animation)
        {
            animation.PropertyChanged -= HandleAnimationItemChange;
            animation.FramePropertyChanged -= HandleFrameItemChanged;
            animation.PlaybackChanged -= HandleAnimationPlaybackChanged;
        }
    }

    private void HandleFrameItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnAnyChange(sender, e.PropertyName);
    }

    private void HandleAnimationItemChange(object? sender, PropertyChangedEventArgs e)
    {
        var shouldNotifyOfTimeChange = false;

        // todo - depending on the sender, raise the event here

        if(shouldNotifyOfTimeChange)
        {
            NotifyPropertyChanged(nameof(OverLengthTime));
        }

        if(e.PropertyName == nameof(AnimationViewModel.SelectedKeyframe))
        {
            RefreshAnimationStatesRightClickMenuitems();
        }
        else if (e.PropertyName == nameof(AnimationViewModel.Keyframes))
        {
            LinkPlayedAnimations();
        }

        OnAnyChange(sender, e.PropertyName);

    }

    private long? _lastPlayTimerTickTimestamp;
    private void HandlePlayTimerTick()
    {
        long currentTimestamp = _playbackClock.GetTimestamp();

        double increaseInValue = AnimationSpeedMultiplier * (mTimerFrequencyInMs / 1000.0);

        if (_lastPlayTimerTickTimestamp != null)
        {
            increaseInValue = AnimationSpeedMultiplier *
                _playbackClock.GetElapsedTime(_lastPlayTimerTickTimestamp.Value, currentTimestamp).TotalSeconds;
        }

        _lastPlayTimerTickTimestamp = currentTimestamp;

        var newValue = DisplayedAnimationTime + increaseInValue;

        if (SelectedAnimation != null)
        {
            bool reachedTheEnd = newValue > this.SelectedAnimation.Length;
            if(reachedTheEnd)
            {
                if (this.SelectedAnimation.Loops)
                {
                    newValue = 0;
                }
                else
                {
                    IsPlaying = !IsPlaying;
                }
            }
        }

        DisplayedAnimationTime = newValue;
    }

    public bool IsPlaying
    {
        get => Get<bool>();
        set
        {
            if (Set(value))
            {
                _lastPlayTimerTickTimestamp = null;
                if (value)
                {
                    _playTimer.Start(TimeSpan.FromMilliseconds(mTimerFrequencyInMs));
                    DisplayedAnimationTime = 0;
                }
                else
                {
                    _playTimer.Stop();
                }
            }
        }
    }

    public void DecreaseGameSpeed()
    {
        var index = GameSpeedList.IndexOf(CurrentGameSpeed);
        if (index < GameSpeedList.Count - 1)
        {
            CurrentGameSpeed = GameSpeedList[index + 1];
        }
    }

    public void IncreaseGameSpeed()
    {
        var index = GameSpeedList.IndexOf(CurrentGameSpeed);
        if (index > 0)
        {
            CurrentGameSpeed = GameSpeedList[index - 1];
        }
    }

    public string? GetWhyAddingAnimationIsInvalid()
    {
        string? whyIsntValid = null;
        if (_selectedState.SelectedScreen == null && _selectedState.SelectedComponent == null)
        {
            whyIsntValid = "You must first select a Screen or Component";
        }

        return whyIsntValid;
    }

    public void AddAnimation()
    {
        string? whyIsntValid = GetWhyAddingAnimationIsInvalid();
        if (!string.IsNullOrEmpty(whyIsntValid))
        {
            _dialogService.ShowMessage(whyIsntValid);
        }
        else
        {
            var dialogViewModel = new AddAnimationDialogViewModel
            {
                Validator = x =>
                    _nameValidator.IsAnimationNameValid(x, Shown.Element, Shown.Animations, out string? whyInvalid)
                        ? null
                        : whyInvalid,
            };

            if (_dialogService.Show(dialogViewModel))
            {
                var newAnimation = new AnimationViewModel(_selectedState, _wireframeObjectManager)
                {
                    Name = dialogViewModel.Name,
                    Loops = dialogViewModel.Loops
                };
                // Adding it replaces what is shown when the animation file cannot be read.
                ElementAnimationsViewModel shown = Shown;
                shown.Animations.Add(newAnimation);
                shown.SelectedAnimation = newAnimation;
            }
        }
    }

    private List<AnimationContainerViewModel> CreateAnimationContainers()
    {
        if (_selectedState.SelectedElement == null)
        {
            throw new NullReferenceException("No selected element to get animation containers from");
        }

        var animationContainers = new List<AnimationContainerViewModel>();

        var acvm = new AnimationContainerViewModel(_selectedState.SelectedElement, null);
        animationContainers.Add(acvm);

        foreach (var instance in _selectedState.SelectedElement.Instances)
        {
            var instanceElement = ObjectFinder.Self.GetElementSave(instance);
            if (instanceElement != null)
            {
                var animationSave = _animationCollectionViewModelManager.GetElementAnimationsSave(instanceElement);
                if (animationSave != null && animationSave.Animations.Count != 0)
                {
                    acvm = new AnimationContainerViewModel(_selectedState.SelectedElement, instance);
                    animationContainers.Add(acvm);
                }
            }
        }

        return animationContainers;
    }

    public void AddSubAnimation()
    {
        if (SelectedAnimation == null)
        {
            _dialogService.ShowMessage("You must first select an animation");
            return;
        }

        AnimationViewModel animation = SelectedAnimation;
        AnimatedKeyframeViewModel? keyframe = animation.SelectedKeyframe;
        SubAnimationSelectionDialogViewModel window = new(
            _animationCollectionViewModelManager, _outputManager, _selectedState, _wireframeObjectManager,
            _animationFilePathService);
        window.AnimationToExclude = animation;
        window.AnimationContainers = CreateAnimationContainers();

        if (_dialogService.Show(window) && window.SelectedAnimation is { } selectedAnimation)
        {
            EditOpened(animation, keyframe, shown => shown.AddKeyframePlaying(selectedAnimation));
        }
    }

    private void AddKeyframePlaying(AnimationViewModel selectedAnimation)
    {
        if (SelectedAnimation != null)
        {
            AnimatedKeyframeViewModel newVm = new AnimatedKeyframeViewModel();
            if (selectedAnimation.ContainingInstance != null)
            {
                newVm.AnimationName = selectedAnimation.ContainingInstance.Name + "." + selectedAnimation.Name;
            }
            else
            {
                newVm.AnimationName = selectedAnimation.Name;
            }

            newVm.HasValidState = true;
            if (selectedAnimation.ContainingInstance != null)
            {
                newVm.SubAnimationViewModel = selectedAnimation;
            }
            LinkPlayedAnimation(newVm, SelectedAnimation);

            if (SelectedAnimation.SelectedKeyframe != null)
            {
                newVm.Time = SelectedAnimation.SelectedKeyframe.Time + 1f;
            }
            else if (SelectedAnimation.Keyframes.Count != 0)
            {
                newVm.Time = SelectedAnimation.Keyframes.Last().Time + 1f;
            }

            SelectedAnimation.AddKeyframe(newVm);
            SelectedAnimation.SelectedKeyframe = newVm;
        }
    }

    public void AddNamedEvent()
    {
        if (SelectedAnimation == null)
        {
            _dialogService.ShowMessage("You must first select an animation");
            return;
        }

        AnimationViewModel animation = SelectedAnimation;
        AnimatedKeyframeViewModel? keyframe = animation.SelectedKeyframe;
        if (_dialogService.GetUserString("Enter new event name", "New event") is { } result)
        {
            EditOpened(animation, keyframe, shown => shown.AddNamedEvent(result));
        }
    }

    private void AddNamedEvent(string result)
    {
        if (SelectedAnimation != null)
        {
            AnimatedKeyframeViewModel newVm = new AnimatedKeyframeViewModel();
            newVm.EventName = result;

            if (SelectedAnimation.SelectedKeyframe != null)
            {
                newVm.Time = SelectedAnimation.SelectedKeyframe.Time + 1f;
            }
            else if (SelectedAnimation.Keyframes.Count != 0)
            {
                newVm.Time = SelectedAnimation.Keyframes.Last().Time + 1f;
            }

            SelectedAnimation.AddKeyframe(newVm);
            SelectedAnimation.SelectedKeyframe = newVm;
        }
    }

    public void CopySelectedKeyframe()
    {
        if (SelectedAnimation?.SelectedKeyframe != null)
        {
            _keyframeClipboard.Copied = SelectedAnimation.SelectedKeyframe.Clone();
        }
    }

    /// <summary>
    /// Pastes the copied keyframe a tenth of a second after it. Returns the keyframe added, or null
    /// if nothing was pasted. The keyframe is not selected: the tab selects it once it has given it
    /// this element's state list, since a state box shown before that clears the keyframe's state.
    /// </summary>
    public AnimatedKeyframeViewModel? PasteKeyframe()
    {
        if (SelectedAnimation != null && _keyframeClipboard.Copied is { } copied)
        {
            using UndoLock undoLock = _undoManager.RequestLock();
            using IDisposable coalesce = CoalesceSaves();
            var copiedKeyframe = copied.Clone();
            copiedKeyframe.Time += .1f;
            if (copiedKeyframe.PlaysOwnElementsAnimation)
            {
                // The copy may still play the animation of a tab that was since reloaded.
                copiedKeyframe.SubAnimationViewModel = null;
                LinkPlayedAnimation(copiedKeyframe, SelectedAnimation);
            }
            SelectedAnimation.AddKeyframe(copiedKeyframe);
            // Copied from another element, the keyframe may name a state this one lacks.
            if (_selectedState.SelectedElement is { } element)
            {
                SelectedAnimation.RefreshErrors(element);
            }
            return copiedKeyframe;
        }
        return null;
    }

    public void DeleteSelectedKeyframe()
    {
        if (SelectedAnimation is { SelectedKeyframe: { } keyframe } animation &&
            _dialogService.ShowYesNoMessage("Delete the selected keyframe?", "Delete?"))
        {
            EditOpened(animation, keyframe, shown => shown.RemoveSelectedKeyframe());
        }
    }

    private void RemoveSelectedKeyframe()
    {
        if (SelectedAnimation is { SelectedKeyframe: { } keyframe } animation)
        {
            animation.Keyframes.Remove(keyframe);
            animation.SelectedKeyframe = null;
        }
    }

    public bool MoveSelectedAnimationUp()
    {
        if (SelectedAnimation == null) return false;
        var index = Animations.IndexOf(SelectedAnimation);
        if (index > 0)
        {
            MoveAnimation(index, index - 1);
            return true;
        }
        return false;
    }

    public bool MoveSelectedAnimationDown()
    {
        if (SelectedAnimation == null) return false;
        var index = Animations.IndexOf(SelectedAnimation);
        if (index < Animations.Count - 1)
        {
            MoveAnimation(index, index + 1);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Moves the selected animation and keeps it selected: a list bound to the collection can drop
    /// its selection while the item moves, which the two-way binding would push back here.
    /// </summary>
    private void MoveAnimation(int oldIndex, int newIndex)
    {
        var moved = Animations[oldIndex];
        Animations.Move(oldIndex, newIndex);
        SelectedAnimation = moved;
    }

    public void DeleteSelectedAnimation()
    {
        if (SelectedAnimation is { } animation && _dialogService.ShowYesNoMessage($"Delete animation \"{animation.Name}\"?", "Delete?"))
        {
            EditOpened(animation, null, shown => shown.RemoveSelectedAnimation());
        }
    }

    private void RemoveSelectedAnimation()
    {
        if (SelectedAnimation != null)
        {
            Animations.Remove(SelectedAnimation);
            SelectedAnimation = null;
        }
    }

    [RelayCommand]
    private void ToggleInterpolationClamping()
    {
        ClampInterpolationVisuals = !ClampInterpolationVisuals;
    }

    public void RefreshErrors(ElementSave element)
    {
        foreach(var animation in Animations)
        {
            animation.RefreshErrors(element);
        }
    }
}
