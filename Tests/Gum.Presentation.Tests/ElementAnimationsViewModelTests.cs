using Gum.DataTypes;
using Gum.Managers;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Wireframe;
using Moq;
using Shouldly;
using StateAnimationPlugin;
using StateAnimationPlugin.Managers;
using StateAnimationPlugin.ViewModels;

namespace Gum.Presentation.Tests;

/// <summary>
/// Pins the two seams that used to require WPF (and an STA thread) to construct
/// <see cref="ElementAnimationsViewModel"/>: the right-click menus, now framework-neutral
/// <c>ContextMenuItemViewModel</c> data instead of WPF <c>MenuItem</c> instances, and animation
/// playback, now driven through the injected <see cref="IUiTimer"/> instead of a WPF
/// <c>DispatcherTimer</c> built inside the constructor (ADR-0005, issue #3754).
/// </summary>
public class ElementAnimationsViewModelTests
{
    [Fact]
    public void AnimationRightClickItems_ContainsOnlyAddAnimation_WhenNoAnimationSelected()
    {
        ElementAnimationsViewModel viewModel = CreateViewModel(Mock.Of<IUiTimer>());

        viewModel.AnimationRightClickItems.Select(x => x.Text).ShouldBe(new[] { "Add Animation" });
    }

    [Fact]
    public void AnimationRightClickItems_IncludesAnimationCommands_WhenAnimationSelected()
    {
        ElementAnimationsViewModel viewModel = CreateViewModel(Mock.Of<IUiTimer>());
        AnimationViewModel animation = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Walk" };
        viewModel.Animations.Add(animation);

        viewModel.SelectedAnimation = animation;

        viewModel.AnimationRightClickItems.Select(x => x.Text).ShouldBe(new[]
        {
            "Add Animation", "Rename Animation", "Squash/Stretch Frame Times", "Delete Animation",
            "Duplicate Animation", "Set to Looping"
        });
    }

    [Fact]
    public void AnimationStateRightClickItems_HasAddKeyframeSubmenuOnly_WhenNoKeyframeSelected()
    {
        ElementAnimationsViewModel viewModel = CreateViewModel(Mock.Of<IUiTimer>());
        AnimationViewModel animation = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Walk" };
        viewModel.Animations.Add(animation);

        viewModel.SelectedAnimation = animation;

        viewModel.AnimationStateRightClickItems.Select(x => x.Text).ShouldBe(new[] { "Add Keyframe" });
        viewModel.AnimationStateRightClickItems[0].Children.Select(x => x.Text)
            .ShouldBe(new[] { "State", "Sub-Animation", "Named Event" });
    }

    [Fact]
    public void AnimationStateRightClickItems_IncludesDeleteKeyframe_WhenKeyframeSelected()
    {
        ElementAnimationsViewModel viewModel = CreateViewModel(Mock.Of<IUiTimer>());
        AnimatedKeyframeViewModel keyframe = new() { StateName = "Idle" };
        AnimationViewModel animation = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Walk" };
        animation.Keyframes.Add(keyframe);
        viewModel.Animations.Add(animation);
        viewModel.SelectedAnimation = animation;

        animation.SelectedKeyframe = keyframe;

        viewModel.AnimationStateRightClickItems.Select(x => x.Text).ShouldBe(new[] { "Add Keyframe", "Delete Keyframe" });
    }

    [Fact]
    public void IsPlaying_True_StartsTimerAndResetsDisplayedTime()
    {
        Mock<IUiTimer> uiTimer = new();
        ElementAnimationsViewModel viewModel = CreateViewModel(uiTimer.Object);
        viewModel.DisplayedAnimationTime = 5;

        viewModel.IsPlaying = true;

        uiTimer.Verify(x => x.Start(TimeSpan.FromMilliseconds(20)), Times.Once);
        viewModel.DisplayedAnimationTime.ShouldBe(0);
    }

    [Fact]
    public void IsPlaying_False_StopsTimer()
    {
        Mock<IUiTimer> uiTimer = new();
        ElementAnimationsViewModel viewModel = CreateViewModel(uiTimer.Object);
        viewModel.IsPlaying = true;

        viewModel.IsPlaying = false;

        uiTimer.Verify(x => x.Stop(), Times.Once);
    }

    [Fact]
    public void TimerTick_AdvancesDisplayedAnimationTime_ByOneFrameOnFirstTick()
    {
        Mock<IUiTimer> uiTimer = new();
        ElementAnimationsViewModel viewModel = CreateViewModel(uiTimer.Object);
        viewModel.IsPlaying = true;

        uiTimer.Raise(x => x.Tick += null);

        // First tick after IsPlaying=true has no prior tick timestamp, so it advances by exactly one
        // fixed-frequency frame (20ms) rather than a wall-clock delta.
        viewModel.DisplayedAnimationTime.ShouldBe(0.02, 0.0001);
    }

    [Fact]
    public void TimerTick_AfterTheFirst_AdvancesByTheClockTimeSinceTheLastTick_ScaledBySpeed()
    {
        Mock<IUiTimer> uiTimer = new();
        ManualTimeProvider clock = new ManualTimeProvider();
        ElementAnimationsViewModel viewModel = CreateViewModel(uiTimer.Object, playbackClock: clock);
        viewModel.CurrentGameSpeed = "200%";
        viewModel.IsPlaying = true;
        uiTimer.Raise(x => x.Tick += null);

        clock.Advance(TimeSpan.FromMilliseconds(100));
        uiTimer.Raise(x => x.Tick += null);

        // 0.04 from the fixed first frame at 2x, plus 0.1 s of clock time at 2x.
        viewModel.DisplayedAnimationTime.ShouldBe(0.04 + 0.2, 0.0001);
    }

    [Fact]
    public void MoveSelectedAnimationUp_KeepsTheMovedAnimationSelected_WhenTheListDropsTheSelectionDuringTheMove()
    {
        ElementAnimationsViewModel viewModel = CreateViewModel(Mock.Of<IUiTimer>());
        AnimationViewModel blink = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Blink" };
        AnimationViewModel walk = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Walk" };
        viewModel.Animations.Add(blink);
        viewModel.Animations.Add(walk);
        viewModel.SelectedAnimation = walk;
        // A bound list clears its selection when the selected item moves, as the Avalonia ListBox does.
        viewModel.Animations.CollectionChanged += (_, _) => viewModel.SelectedAnimation = null;

        bool moved = viewModel.MoveSelectedAnimationUp();

        moved.ShouldBeTrue();
        viewModel.Animations.Select(animation => animation.Name).ShouldBe(new[] { "Walk", "Blink" });
        viewModel.SelectedAnimation.ShouldBeSameAs(walk);
    }

    [Fact]
    public void LosingTheSelectedAnimation_StopsPlayback_AndItsTimer()
    {
        // Deleting the playing animation hides the Play button, so nothing else could stop the timer.
        Mock<IUiTimer> timer = new Mock<IUiTimer>();
        ElementAnimationsViewModel viewModel = CreateViewModel(timer.Object);
        AnimationViewModel walk = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Walk" };
        viewModel.Animations.Add(walk);
        viewModel.SelectedAnimation = walk;
        viewModel.IsPlaying = true;

        viewModel.SelectedAnimation = null;

        viewModel.IsPlaying.ShouldBeFalse();
        timer.Verify(t => t.Stop(), Times.Once);
    }

    [Fact]
    public void AKeyframeCopiedInOneElementsViewModel_PastesInAnothers_ThroughTheSharedClipboard()
    {
        // Selecting another element replaces the view model, and the copied keyframe must survive that.
        KeyframeClipboard clipboard = new KeyframeClipboard();
        ElementAnimationsViewModel first = CreateViewModel(Mock.Of<IUiTimer>(), clipboard);
        AnimationViewModel walk = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Walk" };
        AnimatedKeyframeViewModel released = new AnimatedKeyframeViewModel { StateName = "Cat/Released", Time = 2, HasValidState = true };
        walk.Keyframes.Add(released);
        first.Animations.Add(walk);
        first.SelectedAnimation = walk;
        walk.SelectedKeyframe = released;
        first.CopySelectedKeyframe();
        ElementAnimationsViewModel second = CreateViewModel(Mock.Of<IUiTimer>(), clipboard);
        AnimationViewModel grow = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Grow" };
        second.Animations.Add(grow);
        second.SelectedAnimation = grow;

        AnimatedKeyframeViewModel? pastedFrom = second.PasteKeyframe();

        pastedFrom.ShouldNotBeNull();
        grow.Keyframes.Single().StateName.ShouldBe("Cat/Released");
        grow.Keyframes.Single().Time.ShouldBe(2.1f);
    }

    [Fact]
    public void RemovingAnAnimation_BreaksTheKeyframesThatPlayIt()
    {
        // The referencing keyframe holds its own copy of the removed animation (the picker loads
        // one from disk), so it is matched by name; it must show as broken now rather than after
        // the element is reselected.
        ElementAnimationsViewModel viewModel = CreateViewModel(Mock.Of<IUiTimer>());
        AnimationViewModel blink = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Blink" };
        AnimationViewModel walk = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Walk" };
        AnimatedKeyframeViewModel reference = new AnimatedKeyframeViewModel { AnimationName = "Blink", SubAnimationViewModel = blink.Clone(), HasValidState = true };
        walk.Keyframes.Add(reference);
        viewModel.Animations.Add(blink);
        viewModel.Animations.Add(walk);

        viewModel.Animations.Remove(blink);

        reference.IsMissingReference.ShouldBeTrue();
        reference.SubAnimationViewModel.ShouldBeNull();
        walk.HasBrokenKeyframe.ShouldBeTrue();
    }

    [Fact]
    public void RenamingAnAnimation_ReportsOneChange_OnceTheNameAndTheReferencesToItAgree()
    {
        // The plugin saves and records an undo per reported change, so the name and the keyframes
        // that play the animation must land in one record, or an undo leaves them disagreeing.
        Mock<IDialogService> dialogs = new Mock<IDialogService>();
        dialogs.Setup(d => d.GetUserString(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<GetUserStringOptions?>())).Returns("Wink");
        Mock<IRenameManager> renameManager = new Mock<IRenameManager>();
        ElementAnimationsViewModel viewModel = CreateViewModel(Mock.Of<IUiTimer>(), dialogs: dialogs.Object, renameManager: renameManager.Object);
        AnimationViewModel blink = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Blink" };
        AnimationViewModel walk = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Walk" };
        AnimatedKeyframeViewModel playsBlink = new AnimatedKeyframeViewModel { AnimationName = "Blink", HasValidState = true };
        walk.Keyframes.Add(playsBlink);
        viewModel.Animations.Add(blink);
        viewModel.Animations.Add(walk);
        viewModel.SelectedAnimation = blink;
        renameManager.Setup(r => r.HandleRename(blink, "Blink", It.IsAny<IEnumerable<AnimationViewModel>>()))
            .Callback(() => playsBlink.AnimationName = "Wink");
        List<(string Name, string Reference)> reported = new List<(string, string)>();
        viewModel.AnyChange += (_, _) => reported.Add((blink.Name, playsBlink.AnimationName));

        viewModel.AnimationRightClickItems.Single(item => item.Text == "Rename Animation").Action!();

        reported.ShouldBe(new[] { ("Wink", "Wink") });
    }

    [Theory]
    [InlineData(AnimationSaveResult.Saved, 1)]
    [InlineData(AnimationSaveResult.CannotRead, 0)]
    [InlineData(AnimationSaveResult.CannotOpen, 0)]
    [InlineData(AnimationSaveResult.ReadableSinceLoad, 0)]
    public void RenamingAnAnimation_ReachesTheOtherElements_OnlyWhenItIsSaved(AnimationSaveResult result, int times)
    {
        Mock<IDialogService> dialogs = new Mock<IDialogService>();
        dialogs.Setup(d => d.GetUserString(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<GetUserStringOptions?>())).Returns("Wink");
        Mock<IRenameManager> renameManager = new Mock<IRenameManager>();
        Mock<Gum.Undo.IUndoManager> undoManager = new Mock<Gum.Undo.IUndoManager>();
        Mock<IAnimationCollectionViewModelManager> files = new Mock<IAnimationCollectionViewModelManager>();
        files.Setup(manager => manager.Save(It.IsAny<ElementAnimationsViewModel>())).Returns(result);
        ElementAnimationsViewModel viewModel = CreateViewModel(Mock.Of<IUiTimer>(), dialogs: dialogs.Object,
            renameManager: renameManager.Object, undoManager: undoManager.Object, files: files.Object);
        viewModel.Animations.Add(new AnimationViewModel(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Blink" });
        viewModel.SelectedAnimation = viewModel.Animations[0];

        viewModel.AnimationRightClickItems.Single(item => item.Text == "Rename Animation").Action!();

        renameManager.Verify(manager => manager.RenameAnimationReferencesInOtherElements(It.IsAny<ElementSave>(), "Blink", "Wink"), Times.Exactly(times));
        undoManager.Verify(manager => manager.RecordAnimationRename("Blink", "Wink"), Times.Exactly(times));
    }

    [Fact]
    public void SquashingAnAnimation_ReportsOneChange_OnceEveryKeyframeHasMoved()
    {
        Mock<IDialogService> dialogs = new Mock<IDialogService>();
        dialogs.Setup(d => d.GetUserString(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<GetUserStringOptions?>())).Returns("4");
        ElementAnimationsViewModel viewModel = CreateViewModel(Mock.Of<IUiTimer>(), dialogs: dialogs.Object);
        AnimationViewModel walk = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Walk" };
        walk.Keyframes.Add(new AnimatedKeyframeViewModel { StateName = "Cat/A", Time = 0, HasValidState = true });
        walk.Keyframes.Add(new AnimatedKeyframeViewModel { StateName = "Cat/B", Time = 1, HasValidState = true });
        walk.Keyframes.Add(new AnimatedKeyframeViewModel { StateName = "Cat/C", Time = 2, HasValidState = true });
        viewModel.Animations.Add(walk);
        viewModel.SelectedAnimation = walk;
        List<float[]> reported = new List<float[]>();
        viewModel.AnyChange += (_, _) => reported.Add(walk.Keyframes.Select(keyframe => keyframe.Time).ToArray());

        viewModel.AnimationRightClickItems.Single(item => item.Text == "Squash/Stretch Frame Times").Action!();

        reported.Count.ShouldBe(1);
        reported[0].ShouldBe(new[] { 0f, 2f, 4f });
    }

    [Fact]
    public void SquashingAnAnimation_HoldsOneUndoLock_UntilItsSingleChangeIsReported()
    {
        int held = 0;
        List<int> heldWhenReported = new List<int>();
        Mock<Gum.Undo.IUndoManager> undoManager = new Mock<Gum.Undo.IUndoManager>();
        undoManager.Setup(u => u.RequestLock()).Returns(() =>
        {
            held++;
            return new Gum.Undo.UndoLock(() => held--);
        });
        Mock<IDialogService> dialogs = new Mock<IDialogService>();
        dialogs.Setup(d => d.GetUserString(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<GetUserStringOptions?>())).Returns("4");
        ElementAnimationsViewModel viewModel = CreateViewModel(Mock.Of<IUiTimer>(), dialogs: dialogs.Object, undoManager: undoManager.Object);
        AnimationViewModel walk = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Walk" };
        walk.Keyframes.Add(new AnimatedKeyframeViewModel { StateName = "Cat/A", Time = 0, HasValidState = true });
        walk.Keyframes.Add(new AnimatedKeyframeViewModel { StateName = "Cat/B", Time = 1, HasValidState = true });
        viewModel.Animations.Add(walk);
        viewModel.SelectedAnimation = walk;
        viewModel.AnyChange += (_, _) => heldWhenReported.Add(held);

        viewModel.AnimationRightClickItems.Single(item => item.Text == "Squash/Stretch Frame Times").Action!();

        heldWhenReported.Count.ShouldBe(1, "the change is reported once");
        heldWhenReported[0].ShouldBe(1, "the undo lock is still held when it is reported");
        held.ShouldBe(0);
    }

    [Fact]
    public void PastingAKeyframe_BeforeALaterOne_ReportsOnlyTheSortedList_AndReturnsThePastedKeyframe()
    {
        // Each reported change is saved and recorded as its own undo, so a paste reported mid-sort
        // (a keyframe missing, or out of order) leaves undo steps that restore states that never existed.
        ElementAnimationsViewModel viewModel = CreateViewModel(Mock.Of<IUiTimer>(), new KeyframeClipboard());
        AnimationViewModel walk = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Walk" };
        AnimatedKeyframeViewModel pressed = new AnimatedKeyframeViewModel { StateName = "Cat/Pressed", Time = 0, HasValidState = true };
        walk.Keyframes.Add(pressed);
        walk.Keyframes.Add(new AnimatedKeyframeViewModel { StateName = "Cat/Released", Time = 1, HasValidState = true });
        viewModel.Animations.Add(walk);
        viewModel.SelectedAnimation = walk;
        walk.SelectedKeyframe = pressed;
        viewModel.CopySelectedKeyframe();
        List<string> reported = new List<string>();
        viewModel.AnyChange += (_, _) => reported.Add(string.Join(",", walk.Keyframes.Select(keyframe => $"{keyframe.StateName}@{keyframe.Time}")));

        AnimatedKeyframeViewModel? pasted = viewModel.PasteKeyframe();

        reported.ShouldAllBe(state => state == "Cat/Pressed@0,Cat/Pressed@0.1,Cat/Released@1");
        pasted.ShouldBeSameAs(walk.Keyframes[1]);
    }

    [Fact]
    public void PastingAKeyframeIntoAnElementWithoutItsState_FlagsIt()
    {
        KeyframeClipboard clipboard = new KeyframeClipboard();
        clipboard.Copied = new AnimatedKeyframeViewModel { StateName = "Cat/Released", Time = 0, HasValidState = true };
        ComponentSave label = new ComponentSave { Name = "Label" };
        ISelectedState labelSelected = Mock.Of<ISelectedState>(s => s.SelectedElement == label);
        ElementAnimationsViewModel viewModel = CreateViewModel(Mock.Of<IUiTimer>(), clipboard);
        AnimationViewModel grow = new(labelSelected, Mock.Of<IWireframeObjectManager>()) { Name = "Grow" };
        viewModel.Animations.Add(grow);
        viewModel.SelectedAnimation = grow;

        AnimatedKeyframeViewModel? pasted = viewModel.PasteKeyframe();

        pasted.ShouldNotBeNull().IsMissingReference.ShouldBeTrue();
        grow.HasBrokenKeyframe.ShouldBeTrue();
    }

    [Fact]
    public void MovingAKeyframePastAnother_ReportsOnlyTheSortedList()
    {
        ElementAnimationsViewModel viewModel = CreateViewModel(Mock.Of<IUiTimer>());
        AnimationViewModel walk = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Walk" };
        AnimatedKeyframeViewModel pressed = new AnimatedKeyframeViewModel { StateName = "Cat/Pressed", Time = 0, HasValidState = true };
        walk.Keyframes.Add(pressed);
        walk.Keyframes.Add(new AnimatedKeyframeViewModel { StateName = "Cat/Released", Time = 1, HasValidState = true });
        walk.Keyframes.Add(new AnimatedKeyframeViewModel { StateName = "Cat/Hidden", Time = 2, HasValidState = true });
        viewModel.Animations.Add(walk);
        List<string> reported = new List<string>();
        viewModel.AnyChange += (_, _) => reported.Add(string.Join(",", walk.Keyframes.Select(keyframe => $"{keyframe.StateName}@{keyframe.Time}")));

        pressed.Time = 3;

        reported.ShouldNotBeEmpty();
        reported.ShouldAllBe(state => state == "Cat/Released@1,Cat/Hidden@2,Cat/Pressed@3");
    }

    [Fact]
    public void DuplicatingAnAnimation_LeavesTheKeyframesThatPlayTheOriginal_PlayingTheOriginal()
    {
        Mock<IRenameManager> renameManager = new Mock<IRenameManager>();
        ElementAnimationsViewModel viewModel = CreateViewModel(Mock.Of<IUiTimer>(), renameManager: renameManager.Object);
        AnimationViewModel blink = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Blink" };
        AnimationViewModel walk = new(Mock.Of<ISelectedState>(), Mock.Of<IWireframeObjectManager>()) { Name = "Walk" };
        AnimatedKeyframeViewModel playsBlink = new AnimatedKeyframeViewModel { AnimationName = "Blink", HasValidState = true };
        walk.Keyframes.Add(playsBlink);
        viewModel.Animations.Add(blink);
        viewModel.Animations.Add(walk);
        viewModel.SelectedAnimation = blink;

        viewModel.AnimationRightClickItems.Single(item => item.Text == "Duplicate Animation").Action!();

        viewModel.Animations.Select(animation => animation.Name).ShouldBe(new[] { "Blink", "Walk", "Copy of Blink" });
        playsBlink.AnimationName.ShouldBe("Blink");
        renameManager.Verify(r => r.HandleRename(It.IsAny<AnimationViewModel>(), It.IsAny<string>(), It.IsAny<IEnumerable<AnimationViewModel>>()), Times.Never);
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _timestamp;

        public void Advance(TimeSpan amount) => _timestamp += amount.Ticks;
    }

    private static ElementAnimationsViewModel CreateViewModel(IUiTimer uiTimer, IKeyframeClipboard? clipboard = null, IDialogService? dialogs = null, IRenameManager? renameManager = null, TimeProvider? playbackClock = null, Gum.Undo.IUndoManager? undoManager = null,
        IAnimationCollectionViewModelManager? files = null)
    {
        ComponentSave element = new() { Name = "Foo" };
        ISelectedState selectedState = Mock.Of<ISelectedState>(s => s.SelectedElement == element);

        return new ElementAnimationsViewModel(
            Mock.Of<INameVerifier>(),
            dialogs ?? Mock.Of<IDialogService>(),
            files ?? Mock.Of<IAnimationCollectionViewModelManager>(),
            renameManager ?? Mock.Of<IRenameManager>(),
            selectedState,
            Mock.Of<IWireframeObjectManager>(),
            Mock.Of<IOutputManager>(),
            Mock.Of<IAnimationFilePathService>(),
            undoManager ?? Mock.Of<Gum.Undo.IUndoManager>(),
            uiTimer,
            clipboard,
            playbackClock);
    }
}
