using Avalonia.Headless.XUnit;
using Avalonia.Input;
using FlatRedBall.Glue.StateInterpolation;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.DataTypes;
using Gum.Services.Dialogs;
using Shouldly;
using StateAnimationPlugin.ViewModels;

namespace Gum.Avalonia.Tests.Animations;

/// <summary>
/// Every animation edit is exactly one undo step, also when the edit itself moves the shown time or the
/// selection before it is recorded (#9765). Walk has keyframes at 0, 1 and 2, the preview shows 1.8 and
/// the last keyframe is selected, so its state is too.
/// </summary>
public class AnimationEditUndoTests
{
    private const string Category = "AnimationCategory";

    public enum Edit
    {
        DeleteKeyframe,
        TypeTime,
        Squash,
        ChangeState,
        ChangeEasing,
        PasteKeyframe,
        ToggleLoop,
        AddNamedEvent,
        DuplicateAnimation,
        RenameAnimation,
        MoveAnimation,
        DeleteAnimation,
    }

    public static TheoryData<Edit> Edits => new TheoryData<Edit>(Enum.GetValues<Edit>());

    [AvaloniaTheory]
    [MemberData(nameof(Edits))]
    public void AnEdit_IsOneUndoStep_WhichRestoresTheFiles(Edit edit)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        AnimationViewModel walk = ShowWalkNearItsEnd(editor);
        editor.Click(editor.RowFor(editor.KeyframeList, walk.Keyframes[2]));
        editor.SelectedState.SelectedStateSave.ShouldNotBeNull().Name.ShouldBe("C");

        AssertOneStep(editor, () => Perform(editor, walk, edit));
    }

    [AvaloniaTheory]
    [InlineData(Edit.ToggleLoop)]
    [InlineData(Edit.Squash)]
    [InlineData(Edit.DeleteAnimation)]
    public void AnEdit_WhileThePreviewIsShown_IsOneUndoStep(Edit edit)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        AnimationViewModel walk = ShowWalkNearItsEnd(editor);
        editor.SelectedState.CustomCurrentStateSave.ShouldNotBeNull();

        AssertOneStep(editor, () => Perform(editor, walk, edit));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeletingTheLastKeyframe_DuringOrAfterPlayback_IsOneUndoStep(bool isPlaying)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        AnimationViewModel walk = ShowWalkNearItsEnd(editor);
        editor.Click(editor.PlayButton);
        editor.PlayUntil(() => editor.ViewModel.DisplayedAnimationTime > 1.3, TimeSpan.FromSeconds(5)).ShouldBeTrue();
        if (!isPlaying)
        {
            editor.Click(editor.PlayButton);
        }
        editor.Click(editor.RowFor(editor.KeyframeList, walk.Keyframes[2]));

        AssertOneStep(editor, () => Perform(editor, walk, Edit.DeleteKeyframe));
    }

    [AvaloniaFact]
    public void TwoShorteningEdits_AreUndoneOneAtATime()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        AnimationViewModel walk = ShowWalkNearItsEnd(editor);
        ProjectFileSnapshot start = editor.SnapshotFiles();
        editor.Click(editor.RowFor(editor.KeyframeList, walk.Keyframes[2]));
        editor.TypeAndEnter(editor.DetailTimeBox, "1.2");
        ProjectFileSnapshot moved = editor.SnapshotFiles();
        // Out of the time box, where Delete would edit the text.
        editor.Click(editor.RowFor(editor.KeyframeList, walk.Keyframes[0]));
        editor.TypeAndEnter(editor.TimelineTimeBox, "1.1");
        editor.Click(editor.RowFor(editor.KeyframeList, walk.Keyframes[2]));
        Perform(editor, walk, Edit.DeleteKeyframe);

        editor.Undo();
        editor.SnapshotFiles().ShouldMatch(moved, "the first undo takes back only the delete");
        editor.Undo();
        editor.SnapshotFiles().ShouldMatch(start, "the second undo takes back the move");
    }

    [AvaloniaFact]
    public void ScrubbingAndSelecting_AreNotUndoSteps()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        AnimationViewModel walk = ShowWalkNearItsEnd(editor);
        int steps = StepCount(editor);
        ProjectFileSnapshot start = editor.SnapshotFiles();

        editor.Click(editor.RowFor(editor.KeyframeList, walk.Keyframes[2]));
        editor.TypeAndEnter(editor.TimelineTimeBox, "0.5");
        editor.Click(editor.RowFor(editor.AnimationList, editor.ViewModel.Animations[0]));
        editor.Click(editor.RowFor(editor.AnimationList, walk));
        editor.Click(editor.RowFor(editor.KeyframeList, walk.Keyframes[0]));

        StepCount(editor).ShouldBe(steps);
        editor.SnapshotFiles().ShouldMatch(start, "nothing was edited");
    }

    private static void AssertOneStep(AnimationEditorHarness editor, Action edit)
    {
        int steps = StepCount(editor);
        ProjectFileSnapshot before = editor.SnapshotFiles();

        edit();
        editor.Layout();

        StepCount(editor).ShouldBe(steps + 1);
        ProjectFileSnapshot after = editor.SnapshotFiles();
        editor.Undo();
        editor.SnapshotFiles().ShouldMatch(before, "undo restores the files");
        editor.Redo();
        editor.SnapshotFiles().ShouldMatch(after, "redo repeats the edit");
        editor.Undo();
        editor.SnapshotFiles().ShouldMatch(before, "a second undo restores the files again");
        StepCount(editor).ShouldBe(steps + 1);
    }

    private static int StepCount(AnimationEditorHarness editor) => editor.UndoManager.History.Actions.Count();

    /// <summary>Leaves Walk selected, second in the list after Blink, with the preview at 1.8 of 2 seconds.</summary>
    private static AnimationViewModel ShowWalkNearItsEnd(AnimationEditorHarness editor)
    {
        ComponentSave button = editor.AddComponent("Button", Category, "A", "B", "C");
        editor.Select(button);
        editor.AddAnimation("Blink");
        editor.AddStateKeyframe($"{Category}/A");
        AnimationViewModel walk = editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/A");
        editor.AddStateKeyframe($"{Category}/B");
        editor.AddStateKeyframe($"{Category}/C");
        // So a click on the last keyframe is a new selection, which selects its state.
        editor.Click(editor.RowFor(editor.KeyframeList, walk.Keyframes[0]));
        editor.StartScenario();
        editor.TypeAndEnter(editor.TimelineTimeBox, "1.8");
        editor.ViewModel.DisplayedAnimationTime.ShouldBe(1.8);
        return walk;
    }

    private static void Perform(AnimationEditorHarness editor, AnimationViewModel walk, Edit edit)
    {
        switch (edit)
        {
            case Edit.DeleteKeyframe:
                editor.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
                editor.Press(Key.Delete, PhysicalKey.Delete);
                break;
            case Edit.TypeTime:
                editor.TypeAndEnter(editor.DetailTimeBox, "1.2");
                break;
            case Edit.Squash:
                editor.Dialogs.AnswerNextUserString("1");
                PickAnimationMenuItem(editor, "Squash/Stretch Frame Times");
                break;
            case Edit.ChangeState:
                editor.PickState($"{Category}/B");
                break;
            case Edit.ChangeEasing:
                editor.Click(editor.RowFor(editor.KeyframeList, walk.Keyframes[1]));
                editor.PickInterpolationType(InterpolationType.Instant);
                break;
            case Edit.PasteKeyframe:
                editor.ViewModel.CopySelectedKeyframe();
                editor.ViewModel.PasteKeyframe();
                break;
            case Edit.ToggleLoop:
                walk.ToggleLoop();
                break;
            case Edit.AddNamedEvent:
                editor.Dialogs.AnswerNextUserString("Footstep");
                editor.PickAddKeyframe("Named Event");
                break;
            case Edit.DuplicateAnimation:
                PickAnimationMenuItem(editor, "Duplicate Animation");
                break;
            case Edit.RenameAnimation:
                editor.Dialogs.AnswerNextUserString("Run");
                PickAnimationMenuItem(editor, "Rename Animation");
                break;
            case Edit.MoveAnimation:
                editor.ViewModel.MoveSelectedAnimationUp();
                break;
            case Edit.DeleteAnimation:
                editor.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
                editor.ViewModel.DeleteSelectedAnimation();
                break;
        }
    }

    private static void PickAnimationMenuItem(AnimationEditorHarness editor, string text) =>
        editor.ViewModel.AnimationRightClickItems.Single(item => item.Text == text).Action!();
}
