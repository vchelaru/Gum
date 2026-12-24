using Avalonia.Headless.XUnit;
using Avalonia.Input;
using FlatRedBall.Glue.StateInterpolation;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Services.Dialogs;
using Gum.StateAnimation.SaveClasses;
using Shouldly;
using StateAnimationPlugin.ViewModels;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.Animations;

/// <summary>
/// The preview of an animation that plays another one (Walk plays Blink) follows edits to the played
/// animation without a reload (#9755). Blink moves X from 0 (state A) to 100 (state B) over a second.
/// </summary>
public class SubAnimationFollowsEditsTests
{
    private const string Category = "AnimationCategory";

    [AvaloniaFact]
    public void MovingAKeyframe_ChangesThePreviewAndTheLength()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (_, AnimationViewModel blink, AnimationViewModel walk) = WalkPlaysBlink(editor);

        MoveLastKeyframe(editor, blink, "0.5");

        PreviewX(editor, walk, 0.25).ShouldBe(50f);
        walk.Length.ShouldBe(0.5f);
        editor.Scrubber.Maximum.ShouldBe(0.5);
    }

    [AvaloniaFact]
    public void ChangingAState_ChangesThePreview()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (_, AnimationViewModel blink, AnimationViewModel walk) = WalkPlaysBlink(editor);
        SelectKeyframe(editor, blink, blink.Keyframes[1]);

        editor.PickState($"{Category}/C");

        PreviewX(editor, walk, 1).ShouldBe(200f);
    }

    [AvaloniaFact]
    public void ChangingTheEasing_ChangesThePreview()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (_, AnimationViewModel blink, AnimationViewModel walk) = WalkPlaysBlink(editor);
        PreviewX(editor, walk, 0.5).ShouldBe(50f);
        SelectKeyframe(editor, blink, blink.Keyframes[0]);

        editor.PickEasing(InterpolationType.Quadratic, Easing.In);

        PreviewX(editor, walk, 0.5).ShouldBe(25f);
    }

    [AvaloniaFact]
    public void AddingAndRemovingAKeyframe_ChangesThePreviewAndTheLength()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (_, AnimationViewModel blink, AnimationViewModel walk) = WalkPlaysBlink(editor);
        SelectKeyframe(editor, blink, blink.Keyframes[1]);

        AnimatedKeyframeViewModel added = editor.AddStateKeyframe($"{Category}/C");

        PreviewX(editor, walk, 2).ShouldBe(200f);
        walk.Length.ShouldBe(2f);

        DeleteKeyframe(editor, blink, added);

        PreviewX(editor, walk, 1).ShouldBe(100f);
        walk.Length.ShouldBe(1f);
    }

    [AvaloniaFact]
    public void AddingANamedEvent_ChangesTheLength()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (_, AnimationViewModel blink, AnimationViewModel walk) = WalkPlaysBlink(editor);
        SelectKeyframe(editor, blink, blink.Keyframes[1]);

        editor.Dialogs.AnswerNextUserString("Footstep");
        editor.PickAddKeyframe("Named Event");

        walk.Length.ShouldBe(2f);
    }

    [AvaloniaFact]
    public void TogglingLoop_RedrawsTheShownPreview_InOneUndoStep_AndKeepsWalksSave()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, AnimationViewModel blink, AnimationViewModel walk) = WalkPlaysBlink(editor);
        blink.ToggleLoop();
        PreviewX(editor, walk, 1).ShouldBe(0f);
        ProjectFileSnapshot looping = editor.StartScenario();

        blink.ToggleLoop();
        editor.Layout();

        ShownX(editor).ShouldBe(100f);
        AnimationSave saved = editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Single(animation => animation.Name == "Walk");
        saved.Loops.ShouldBeFalse();
        saved.States.ShouldBeEmpty();
        saved.Animations.Select(animation => (animation.Name, animation.Time)).ShouldBe(new[] { ("Blink", 0f) });
        editor.Undo();
        editor.SnapshotFiles().ShouldMatch(looping, "the toggle is one undo step");
    }

    [AvaloniaFact]
    public void UndoAndRedo_AreFollowed()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (_, AnimationViewModel blink, _) = WalkPlaysBlink(editor);
        ProjectFileSnapshot start = editor.StartScenario();
        MoveLastKeyframe(editor, blink, "0.5");

        editor.Undo();
        editor.SnapshotFiles().ShouldMatch(start, "the move is one undo step");
        PreviewX(editor, Named(editor, "Walk"), 0.5).ShouldBe(50f);

        editor.Redo();
        PreviewX(editor, Named(editor, "Walk"), 0.25).ShouldBe(50f);

        // The view models an undo reloads are linked the same way.
        MoveLastKeyframe(editor, Named(editor, "Blink"), "0.25");
        PreviewX(editor, Named(editor, "Walk"), 0.125).ShouldBe(50f);
    }

    [AvaloniaFact]
    public void AfterARename_EditsAreStillFollowed()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (_, AnimationViewModel blink, AnimationViewModel walk) = WalkPlaysBlink(editor);
        editor.Click(editor.RowFor(editor.AnimationList, blink));
        editor.Dialogs.AnswerNextUserString("Wink");
        editor.ViewModel.AnimationRightClickItems.Single(item => item.Text == "Rename Animation").Action!();
        editor.Layout();

        MoveLastKeyframe(editor, blink, "0.5");

        walk.Keyframes.Single().DisplayString.ShouldBe("Wink (0.00)");
        PreviewX(editor, walk, 0.25).ShouldBe(50f);
    }

    [AvaloniaFact]
    public void DeletingThePlayedAnimation_ThenAddingOneWithItsName_BreaksAndRestoresTheKeyframe()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (_, AnimationViewModel blink, AnimationViewModel walk) = WalkPlaysBlink(editor);
        editor.Click(editor.RowFor(editor.AnimationList, blink));
        editor.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        editor.Press(Key.Delete, PhysicalKey.Delete);

        walk.HasBrokenKeyframe.ShouldBeTrue();
        walk.Length.ShouldBe(0f);

        editor.AddAnimation("Blink");
        editor.AddStateKeyframe($"{Category}/C");

        walk.HasBrokenKeyframe.ShouldBeFalse();
        PreviewX(editor, walk, 0).ShouldBe(200f);
    }

    [AvaloniaFact]
    public void TwoLevelsDeep_IsFollowed()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (_, AnimationViewModel blink, _) = WalkPlaysBlink(editor);
        AnimationViewModel run = editor.AddAnimation("Run");
        AddOwnSubAnimation(editor, "Walk");

        MoveLastKeyframe(editor, blink, "0.5");

        PreviewX(editor, run, 0.25).ShouldBe(50f);
        run.Length.ShouldBe(0.5f);
    }

    [AvaloniaFact]
    public void PlayedTwice_BothFollow()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (_, AnimationViewModel blink, AnimationViewModel walk) = WalkPlaysBlink(editor);
        AddOwnSubAnimation(editor, "Blink");
        walk.Keyframes.Select(keyframe => keyframe.Time).ShouldBe(new[] { 0f, 1f });

        MoveLastKeyframe(editor, blink, "0.5");

        PreviewX(editor, walk, 0.25).ShouldBe(50f);
        PreviewX(editor, walk, 1.25).ShouldBe(50f);
        walk.Length.ShouldBe(1.5f);
    }

    [AvaloniaFact]
    public void EditingTheValueOfAStateThePlayedAnimationUses_ChangesThePreview()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, _, AnimationViewModel walk) = WalkPlaysBlink(editor);
        PreviewX(editor, walk, 1).ShouldBe(100f);
        StateSave state = button.Categories.Single().States[1];
        editor.SelectedState.SelectedStateSave = state;

        state.SetValue("X", 80f, "float");
        editor.PluginManager.VariableSet(button, null, "X", 100f, true);

        PreviewX(editor, walk, 1).ShouldBe(80f);
    }

    [AvaloniaFact]
    public void EditingADuplicate_IsSaved_AndFollowed()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, AnimationViewModel blink, _) = WalkPlaysBlink(editor);
        editor.Click(editor.RowFor(editor.AnimationList, blink));
        editor.ViewModel.AnimationRightClickItems.Single(item => item.Text == "Duplicate Animation").Action!();
        editor.Layout();
        AnimationViewModel copy = Named(editor, "Copy of Blink");
        AnimationViewModel run = editor.AddAnimation("Run");
        AddOwnSubAnimation(editor, "Copy of Blink");

        MoveLastKeyframe(editor, copy, "0.5");

        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Single(animation => animation.Name == "Copy of Blink").States.Select(state => state.Time).ShouldBe(new[] { 0f, 0.5f });
        blink.Length.ShouldBe(1f);
        PreviewX(editor, run, 0.25).ShouldBe(50f);
    }

    [AvaloniaFact]
    public void PastingAKeyframeThatWouldLoop_IsFlagged()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (_, AnimationViewModel blink, AnimationViewModel walk) = WalkPlaysBlink(editor);
        SelectKeyframe(editor, walk, walk.Keyframes[0]);
        editor.ViewModel.CopySelectedKeyframe();
        editor.Click(editor.RowFor(editor.AnimationList, blink));

        AnimatedKeyframeViewModel pasted = editor.ViewModel.PasteKeyframe().ShouldNotBeNull();

        pasted.AnimationName.ShouldBe("Blink");
        pasted.IsMissingReference.ShouldBeTrue();
        PreviewX(editor, walk, 1).ShouldBe(100f);
    }

    [AvaloniaFact]
    public void DeletingTheKeyframe_ThenPlayingTheOtherWayAround_Works()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (_, AnimationViewModel blink, AnimationViewModel walk) = WalkPlaysBlink(editor);
        DeleteKeyframe(editor, walk, walk.Keyframes[0]);
        SelectKeyframe(editor, blink, blink.Keyframes[1]);

        AddOwnSubAnimation(editor, "Walk");
        editor.Click(editor.RowFor(editor.AnimationList, walk));
        editor.AddStateKeyframe($"{Category}/A");
        editor.AddStateKeyframe($"{Category}/C");

        blink.HasBrokenKeyframe.ShouldBeFalse();
        blink.Length.ShouldBe(3f);
        PreviewX(editor, blink, 3).ShouldBe(200f);
    }

    [AvaloniaFact]
    public void ALoopingPaste_ThenAddingAnAnimation_LeavesTheOtherKeyframesPlaying()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (_, AnimationViewModel blink, AnimationViewModel walk) = WalkPlaysBlink(editor);
        AnimationViewModel run = editor.AddAnimation("Run");
        AddOwnSubAnimation(editor, "Walk");
        editor.ViewModel.CopySelectedKeyframe();
        editor.Click(editor.RowFor(editor.AnimationList, blink));
        AnimatedKeyframeViewModel pasted = editor.ViewModel.PasteKeyframe().ShouldNotBeNull();
        pasted.IsMissingReference.ShouldBeTrue();

        editor.AddAnimation("Other");

        pasted.IsMissingReference.ShouldBeTrue();
        walk.HasBrokenKeyframe.ShouldBeFalse();
        run.HasBrokenKeyframe.ShouldBeFalse();
        PreviewX(editor, walk, 1).ShouldBe(100f);
        PreviewX(editor, run, 1).ShouldBe(100f);

        // Nothing loops any more once Walk stops playing Blink.
        DeleteKeyframe(editor, walk, walk.Keyframes[0]);
        pasted.IsMissingReference.ShouldBeFalse();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALoopingPaste_OfAKeyframeCopiedBeforeAReload_IsFlagged(bool undo)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, _, AnimationViewModel walk) = WalkPlaysBlink(editor);
        ComponentSave other = editor.AddComponent("Other", Category, "A");
        editor.StartScenario();
        SelectKeyframe(editor, walk, walk.Keyframes[0]);
        if (undo)
        {
            walk.ToggleLoop();
            editor.ViewModel.CopySelectedKeyframe();
            editor.Undo();
        }
        else
        {
            editor.ViewModel.CopySelectedKeyframe();
            editor.Select(other);
            editor.Select(button);
        }
        Named(editor, "Walk").ShouldNotBeSameAs(walk);
        editor.Click(editor.RowFor(editor.AnimationList, Named(editor, "Blink")));

        editor.ViewModel.PasteKeyframe().ShouldNotBeNull().IsMissingReference.ShouldBeTrue();

        editor.Click(editor.RowFor(editor.AnimationList, Named(editor, "Walk")));
        editor.ViewModel.PasteKeyframe().ShouldNotBeNull().SubAnimationViewModel.ShouldBeSameAs(Named(editor, "Blink"));
    }

    [AvaloniaFact]
    public void RenamingAnAnimation_InALoopWrittenIntoTheSidecar_KeepsTheLengthsAReloadShows()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "A", "B");
        ComponentSave other = editor.AddComponent("Other", Category, "A");
        editor.Select(button);
        editor.AddAnimation("One");
        editor.AddAnimation("Two");
        editor.AddAnimation("Three");
        string path = editor.AnimationFilePath(button);
        ElementAnimationsSave onDisk = ElementAnimationsSave.Load(path);
        onDisk.Animations[0].Animations.Add(new AnimationReferenceSave { Name = "Two", Time = 1.5f });
        onDisk.Animations[1].Animations.Add(new AnimationReferenceSave { Name = "Three", Time = 1.5f });
        onDisk.Animations[2].Animations.Add(new AnimationReferenceSave { Name = "One", Time = 1.5f });
        onDisk.Save(path);
        editor.Select(other);
        editor.Select(button);
        editor.ViewModel.Animations.Select(animation => animation.Length).ShouldBe(new[] { 4.5f, 4.5f, 4.5f });

        editor.Click(editor.RowFor(editor.AnimationList, Named(editor, "Two")));
        editor.Dialogs.AnswerNextUserString("Deux");
        editor.ViewModel.AnimationRightClickItems.Single(item => item.Text == "Rename Animation").Action!();
        editor.Layout();

        editor.ViewModel.Animations.Select(animation => animation.Length).ShouldBe(new[] { 4.5f, 4.5f, 4.5f });
        editor.ViewModel.Animations.ShouldAllBe(animation => !animation.HasBrokenKeyframe);
    }

    [AvaloniaFact]
    public void DeletedKeyframesAndAnimations_NoLongerListen()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (_, AnimationViewModel blink, AnimationViewModel walk) = WalkPlaysBlink(editor);
        SelectKeyframe(editor, walk, walk.Keyframes[0]);
        editor.ViewModel.CopySelectedKeyframe();
        int listenersBefore = blink.GetPropertyChangeCount();
        int staleNotices = 0;
        AnimatedKeyframeViewModel deleted = null!;
        for (int i = 0; i < 10; i++)
        {
            deleted = editor.ViewModel.PasteKeyframe().ShouldNotBeNull();
            walk.Keyframes.Remove(deleted);
            deleted.PropertyChanged += (_, _) => staleNotices++;
        }

        blink.GetPropertyChangeCount().ShouldBe(listenersBefore);
        walk.Keyframes.Clear();

        MoveLastKeyframe(editor, blink, "0.5");

        staleNotices.ShouldBe(0);

        // An edit to what is no longer in the tab is not an edit of the tab.
        int changes = 0;
        editor.ViewModel.AnyChange += (_, _) => changes++;
        deleted.Time = 7;
        changes.ShouldBe(0);
        editor.ViewModel.Animations.Remove(blink);
        changes = 0;
        blink.ToggleLoop();
        changes.ShouldBe(0);
    }

    [AvaloniaFact]
    public void AnEditIsPassedUpOnce_HoweverManyWaysItIsPlayed()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (_, AnimationViewModel blink, _) = WalkPlaysBlink(editor);
        string played = "Walk";
        foreach (string name in new[] { "Second", "Third", "Fourth" })
        {
            editor.AddAnimation(name);
            AddOwnSubAnimation(editor, played);
            AddOwnSubAnimation(editor, played);
            played = name;
        }
        int refreshes = 0;
        editor.ViewModel.Animations.Last().PropertyChanged += (_, args) => refreshes += args.PropertyName == nameof(AnimationViewModel.Length) ? 1 : 0;

        blink.Keyframes[1].Time = 0.5f;

        refreshes.ShouldBe(1);
    }

    [AvaloniaFact]
    public void TogglingLoopWhilePlaying_KeepsPlayingFromTheSameTime()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (_, AnimationViewModel blink, AnimationViewModel walk) = WalkPlaysBlink(editor);
        editor.Click(editor.RowFor(editor.AnimationList, walk));
        editor.Click(editor.PlayButton);
        editor.Wait(TimeSpan.FromMilliseconds(300));
        double time = editor.ViewModel.DisplayedAnimationTime;
        time.ShouldBeGreaterThan(0);

        blink.ToggleLoop();

        editor.ViewModel.IsPlaying.ShouldBeTrue();
        editor.ViewModel.DisplayedAnimationTime.ShouldBe(time);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnInstancesAnimation_EditedInItsElementOrOnDisk_IsFollowed(bool onDisk)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, InstanceSave icon) = InstanceSubAnimationTests.ButtonWithAnimatedIcon(editor);
        InstanceSubAnimationTests.AddIconBlink(editor, icon);
        ComponentSave iconType = editor.Project.Components.Single(component => component.Name == "Icon");
        editor.ViewModel.Animations.Single().Length.ShouldBe(2f);

        if (onDisk)
        {
            string path = editor.AnimationFilePath(iconType);
            ElementAnimationsSave animations = ElementAnimationsSave.Load(path);
            animations.Animations.Single().States[1].Time = 0.5f;
            animations.Save(path);
            editor.Plugin.CallReactToFileChanged(new FilePath(path));
            editor.Layout();
        }
        else
        {
            editor.Select(iconType);
            MoveLastKeyframe(editor, editor.ViewModel.Animations.Single(), "0.5");
            editor.Select(button);
        }

        AnimationViewModel walk = editor.ViewModel.Animations.Single();
        walk.Length.ShouldBe(1.5f);
        editor.Click(editor.RowFor(editor.AnimationList, walk));
        editor.TypeAndEnter(editor.TimelineTimeBox, "1.25");
        editor.SelectedState.CustomCurrentStateSave.ShouldNotBeNull().GetValue("IconInstance.X").ShouldBe(50f);
    }

    /// <summary>Leaves Walk selected, playing Blink from 0.</summary>
    private static (ComponentSave Button, AnimationViewModel Blink, AnimationViewModel Walk) WalkPlaysBlink(AnimationEditorHarness editor)
    {
        ComponentSave button = editor.AddComponent("Button", Category, "A", "B", "C");
        editor.Select(button);
        AnimationViewModel blink = editor.AddAnimation("Blink");
        editor.AddStateKeyframe($"{Category}/A");
        editor.AddStateKeyframe($"{Category}/B");
        AnimationViewModel walk = editor.AddAnimation("Walk");
        AddOwnSubAnimation(editor, "Blink");
        return (button, blink, walk);
    }

    private static void AddOwnSubAnimation(AnimationEditorHarness editor, string name)
    {
        editor.Dialogs.AnswerNext<SubAnimationSelectionDialogViewModel>(dialog =>
        {
            dialog.SelectedContainer = dialog.AnimationContainers!.Single();
            dialog.SelectedAnimation = dialog.Animations.Single(animation => animation.Name == name);
            return true;
        });
        editor.PickAddKeyframe("Sub-Animation");
    }

    private static AnimationViewModel Named(AnimationEditorHarness editor, string name) =>
        editor.ViewModel.Animations.Single(animation => animation.Name == name);

    private static void SelectKeyframe(AnimationEditorHarness editor, AnimationViewModel animation, AnimatedKeyframeViewModel keyframe)
    {
        editor.Click(editor.RowFor(editor.AnimationList, animation));
        editor.Click(editor.RowFor(editor.KeyframeList, keyframe));
    }

    private static void DeleteKeyframe(AnimationEditorHarness editor, AnimationViewModel animation, AnimatedKeyframeViewModel keyframe)
    {
        SelectKeyframe(editor, animation, keyframe);
        editor.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        editor.Press(Key.Delete, PhysicalKey.Delete);
    }

    private static void MoveLastKeyframe(AnimationEditorHarness editor, AnimationViewModel animation, string time)
    {
        SelectKeyframe(editor, animation, animation.Keyframes.Last());
        editor.TypeAndEnter(editor.DetailTimeBox, time);
    }

    /// <summary>Selects <paramref name="animation"/>, scrubs it to <paramref name="time"/> and reads the previewed X.</summary>
    private static float PreviewX(AnimationEditorHarness editor, AnimationViewModel animation, double time)
    {
        editor.Click(editor.RowFor(editor.AnimationList, animation));
        // Away and back, since typing the time already shown changes nothing.
        editor.ViewModel.DisplayedAnimationTime = -1;
        editor.TypeAndEnter(editor.TimelineTimeBox, time.ToString(System.Globalization.CultureInfo.InvariantCulture));
        editor.ThrowIfPluginFailed();
        return ShownX(editor);
    }

    private static float ShownX(AnimationEditorHarness editor) =>
        (float)editor.SelectedState.CustomCurrentStateSave.ShouldNotBeNull().GetValue("X")!;
}
