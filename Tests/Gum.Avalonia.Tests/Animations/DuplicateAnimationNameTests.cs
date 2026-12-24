using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.DataTypes;
using Gum.ProjectServices.Editing;
using Gum.StateAnimation.SaveClasses;
using Shouldly;
using StateAnimationPlugin.ViewModels;

namespace Gum.Avalonia.Tests.Animations;

/// <summary>
/// A duplicated or pasted animation gets a name nothing else in the element has, and an element that already
/// has two animations with one name can still rename them, undo and redo (#9770).
/// </summary>
public class DuplicateAnimationNameTests
{
    private const string Category = "AnimationCategory";

    [AvaloniaFact]
    public void Duplicating_Repeatedly_NumbersEachCopy()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        AnimationViewModel walk = ShowNewWalk(editor);

        Duplicate(editor, walk);
        Duplicate(editor, walk);
        Duplicate(editor, walk);

        Names(editor).ShouldBe(new[] { "Walk", "Copy of Walk", "Copy of Walk1", "Copy of Walk2" });
    }

    [AvaloniaFact]
    public void Duplicating_WhenTheNameIsTakenInAnotherCase_NumbersTheCopy()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = AddComponentWithAnimations(editor, "Button", "Walk", "copy of walk");
        editor.Select(button);

        Duplicate(editor, editor.ViewModel.Animations[0]);

        Names(editor).ShouldBe(new[] { "Walk", "copy of walk", "Copy of Walk1" });
    }

    [AvaloniaFact]
    public void Duplicating_ANameEndingInALongNumber_GivesTheCopyTheNextNumber()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        editor.Select(AddComponentWithAnimations(editor, "Button", "Walk20261224123456"));

        Duplicate(editor, editor.ViewModel.Animations[0]);
        Duplicate(editor, editor.ViewModel.Animations[0]);

        Names(editor).ShouldBe(new[] { "Walk20261224123456", "Copy of Walk20261224123456", "Copy of Walk20261224123457" });
    }

    [AvaloniaFact]
    public void Pasting_Repeatedly_NumbersEachCopy()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        AnimationViewModel walk = ShowNewWalk(editor);
        Copy(editor, walk);

        Paste(editor);
        Paste(editor);

        Names(editor).ShouldBe(new[] { "Walk", "Walk1", "Walk2" });
    }

    [AvaloniaTheory]
    [InlineData("Walk")]
    [InlineData("walk")]
    public void Pasting_IntoAnotherElementThatHasTheName_NumbersTheCopy(string existing)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave menu = AddComponentWithAnimations(editor, "Menu", existing);
        AnimationViewModel walk = ShowNewWalk(editor);
        Copy(editor, walk);
        editor.Select(menu);
        editor.Click(editor.RowFor(editor.AnimationList, editor.ViewModel.Animations[0]));

        Paste(editor);

        Names(editor).ShouldBe(new[] { existing, "Walk1" });
    }

    [AvaloniaFact]
    public void DuplicatingTwiceAndRenamingACopy_UndoesAndRedoesEveryStep()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        AnimationViewModel walk = ShowNewWalk(editor);
        List<ProjectFileSnapshot> states = new List<ProjectFileSnapshot> { editor.StartScenario() };

        Duplicate(editor, walk);
        states.Add(editor.SnapshotFiles());
        Duplicate(editor, walk);
        states.Add(editor.SnapshotFiles());
        Rename(editor, index: 2, "Run");
        states.Add(editor.SnapshotFiles());

        AssertUndoAndRedoThrough(editor, states);
        editor.Dialogs.Messages.ShouldBeEmpty();
    }

    /// <summary>Intro and Menu play the first Walk, so they follow its rename and stay when the other one is renamed.</summary>
    [AvaloniaTheory]
    [InlineData(0, "Run")]
    [InlineData(1, "Walk")]
    public void RenamingOneOfTwoAnimationsWithOneName_UndoesAndRedoes(int renamed, string playedAfterwards)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, ComponentSave menu) = ShowButtonWithTwoWalks(editor);
        List<ProjectFileSnapshot> states = new List<ProjectFileSnapshot> { editor.StartScenario() };

        Rename(editor, renamed, "Run");
        states.Add(editor.SnapshotFiles());

        Played(editor, button).ShouldBe(playedAfterwards);
        Played(editor, menu).ShouldBe($"ButtonInstance.{playedAfterwards}");
        AssertUndoAndRedoThrough(editor, states);
        editor.Dialogs.Messages.ShouldBeEmpty();
    }

    [AvaloniaFact]
    public void RenamingBothAnimationsWithOneName_UndoesAndRedoesEachRename()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ShowButtonWithTwoWalks(editor);
        List<ProjectFileSnapshot> states = new List<ProjectFileSnapshot> { editor.StartScenario() };

        Rename(editor, index: 0, "Run");
        states.Add(editor.SnapshotFiles());
        Rename(editor, index: 1, "Jump");
        states.Add(editor.SnapshotFiles());

        AssertUndoAndRedoThrough(editor, states);
        editor.Dialogs.Messages.ShouldBeEmpty();
    }

    /// <summary>Undoes from the last of <paramref name="states"/> to the first, redoes back, and undoes once more.</summary>
    private static void AssertUndoAndRedoThrough(AnimationEditorHarness editor, List<ProjectFileSnapshot> states)
    {
        UndoAll("undo");
        for (int i = 1; i < states.Count; i++)
        {
            editor.Redo();
            editor.SnapshotFiles().ShouldMatch(states[i], $"redo to state {i}");
        }
        UndoAll("second undo");

        void UndoAll(string pass)
        {
            for (int i = states.Count - 2; i >= 0; i--)
            {
                editor.Undo();
                editor.SnapshotFiles().ShouldMatch(states[i], $"{pass} to state {i}");
            }
        }
    }

    private static AnimationViewModel ShowNewWalk(AnimationEditorHarness editor)
    {
        ComponentSave button = editor.AddComponent("Button", Category, "A");
        editor.Select(button);
        AnimationViewModel walk = editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/A");
        return walk;
    }

    /// <summary>
    /// Selects Button, whose file has two animations named Walk and an Intro that plays Walk. Menu's Intro plays
    /// it through an instance.
    /// </summary>
    private static (ComponentSave Button, ComponentSave Menu) ShowButtonWithTwoWalks(AnimationEditorHarness editor)
    {
        ComponentSave button = AddComponentWithAnimations(editor, "Button", "Walk", "Walk");
        AddIntroPlaying(editor, button, "Walk");
        ComponentSave menu = editor.AddComponent("Menu", Category, "A");
        editor.AddInstance(menu, "ButtonInstance", button);
        AddIntroPlaying(editor, menu, "ButtonInstance.Walk");
        editor.Select(button);
        return (button, menu);
    }

    /// <summary>Animations with one keyframe each, at different times so that two with one name differ.</summary>
    private static ComponentSave AddComponentWithAnimations(AnimationEditorHarness editor, string name, params string[] animations)
    {
        ComponentSave component = editor.AddComponent(name, Category, "A");
        ElementAnimationsSave save = new ElementAnimationsSave();
        for (int i = 0; i < animations.Length; i++)
        {
            AnimationSave animation = new AnimationSave { Name = animations[i] };
            animation.States.Add(new AnimatedStateSave { StateName = $"{Category}/A", Time = i });
            save.Animations.Add(animation);
        }
        WriteAnimations(editor, component, save);
        return component;
    }

    private static void AddIntroPlaying(AnimationEditorHarness editor, ComponentSave component, string played)
    {
        ElementAnimationsSave save = editor.ReadSavedAnimations(component) ?? new ElementAnimationsSave();
        AnimationSave intro = new AnimationSave { Name = "Intro" };
        intro.Animations.Add(new AnimationReferenceSave { Name = played });
        save.Animations.Add(intro);
        WriteAnimations(editor, component, save);
    }

    /// <summary>Writes the file and lists it in the component, as the tool's own save does.</summary>
    private static void WriteAnimations(AnimationEditorHarness editor, ComponentSave component, ElementAnimationsSave save)
    {
        save.Save(editor.AnimationFilePath(component));
        ElementAnimationFiles.UpdateReference(component, editor.Project, hasAnimations: true);
    }

    private static string Played(AnimationEditorHarness editor, ComponentSave component) =>
        editor.ReadSavedAnimations(component).ShouldNotBeNull().Animations
            .Single(animation => animation.Name == "Intro").Animations.Single().Name;

    private static string[] Names(AnimationEditorHarness editor) =>
        editor.ViewModel.Animations.Select(animation => animation.Name).ToArray();

    private static void Duplicate(AnimationEditorHarness editor, AnimationViewModel animation)
    {
        editor.Click(editor.RowFor(editor.AnimationList, animation));
        PickMenuItem(editor, "Duplicate Animation");
    }

    private static void Rename(AnimationEditorHarness editor, int index, string newName)
    {
        editor.Click(editor.RowFor(editor.AnimationList, editor.ViewModel.Animations[index]));
        editor.Dialogs.AnswerNextUserString(newName);
        PickMenuItem(editor, "Rename Animation");
    }

    private static void PickMenuItem(AnimationEditorHarness editor, string text)
    {
        editor.ViewModel.AnimationRightClickItems.Single(item => item.Text == text).Action!();
        editor.Layout();
    }

    private static void Copy(AnimationEditorHarness editor, AnimationViewModel animation)
    {
        editor.Click(editor.RowFor(editor.AnimationList, animation));
        editor.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control);
    }

    private static void Paste(AnimationEditorHarness editor)
    {
        editor.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);
        editor.Layout();
    }
}
