using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Services.Dialogs;
using Gum.StateAnimation.SaveClasses;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using StateAnimationPlugin.ViewModels;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.Animations;

/// <summary>
/// The tab under changes it did not make: sidecars edited or deleted on disk, undo after moving
/// between elements, and fast switching between animated elements.
/// </summary>
public class ExternalChangeTests
{
    private const string Category = "AnimationCategory";

    [AvaloniaFact]
    public void DeletingTheSidecarOnDisk_EmptiesTheTab_WhichKeepsWorking()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        editor.Select(button);
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/Pressed");
        string path = editor.AnimationFilePath(button);
        File.Delete(path);

        editor.Plugin.CallReactToFileChanged(new FilePath(path));
        editor.Layout();

        editor.ThrowIfPluginFailed();
        editor.ViewModel.Animations.ShouldBeEmpty();
        editor.ViewModel.AnimationColumnTitle.ShouldBe("Button Animations");

        editor.AddAnimation("Run");

        File.Exists(path).ShouldBeTrue();
        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Single().Name.ShouldBe("Run");
    }

    [AvaloniaFact]
    public void AnExternalEdit_IsReadByTheTab_ButNotRewrittenByIt()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        editor.Select(button);
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/Pressed");
        string path = editor.AnimationFilePath(button);
        // An editor of the user's saves the file its own way; the tab only reads it.
        string external = File.ReadAllText(path).Replace("\r\n", "\n").Replace("\n", "\r\n").Replace("<Name>Walk</Name>", "<Name>Run</Name>");
        File.WriteAllText(path, external);
        DateTime writtenAt = File.GetLastWriteTimeUtc(path);

        editor.Plugin.CallReactToFileChanged(new FilePath(path));
        editor.Layout();

        editor.ViewModel.Animations.Single().Name.ShouldBe("Run");
        File.ReadAllText(path).ShouldBe(external, "reading an edited file should not rewrite it");
        File.GetLastWriteTimeUtc(path).ShouldBe(writtenAt);
    }

    [AvaloniaFact]
    public void AnEditToAnotherElementsSidecar_LeavesTheTabAlone()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave icon = editor.AddComponent("Icon", Category, "Dim");
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed");
        editor.Select(icon);
        editor.AddAnimation("Blink");
        editor.Select(button);
        AnimationViewModel walk = editor.AddAnimation("Walk");
        ElementAnimationsViewModel tab = editor.ViewModel;
        string iconPath = editor.AnimationFilePath(icon);
        ElementAnimationsSave iconAnimations = ElementAnimationsSave.Load(iconPath);
        iconAnimations.Animations[0].Name = "Wink";
        iconAnimations.Save(iconPath);

        editor.Plugin.CallReactToFileChanged(new FilePath(iconPath));
        editor.Layout();

        editor.ViewModel.ShouldBeSameAs(tab);
        editor.ViewModel.SelectedAnimation.ShouldBeSameAs(walk);
    }

    [AvaloniaFact]
    public void AnExternalEdit_ThatRemovesTheSelectedKeyframe_ReloadsWithoutCrashing()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        editor.Select(button);
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/Pressed");
        AnimatedKeyframeViewModel second = editor.AddStateKeyframe($"{Category}/Released");
        editor.Click(editor.RowFor(editor.KeyframeList, second));
        string path = editor.AnimationFilePath(button);
        ElementAnimationsSave onDisk = ElementAnimationsSave.Load(path);
        onDisk.Animations[0].States.RemoveAt(1);
        onDisk.Save(path);

        editor.Plugin.CallReactToFileChanged(new FilePath(path));
        editor.Layout();

        editor.ThrowIfPluginFailed();
        AnimationViewModel walk = editor.ViewModel.Animations.Single();
        walk.Keyframes.Select(keyframe => keyframe.StateName).ShouldBe(new[] { $"{Category}/Pressed" });
        editor.ViewModel.SelectedAnimation.ShouldBeSameAs(walk);
        editor.KeyframeList.Items.Count.ShouldBe(1);
        editor.Timeline.Rows[0].Items.Count.ShouldBe(1);
    }

    [AvaloniaFact]
    public void ASidecarCorruptedOnDisk_EmptiesTheTab_WhichKeepsWorking_AndWritesAReadableFileAgain()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        ComponentSave other = editor.AddComponent("Other", Category, "A");
        editor.Select(button);
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/Pressed");
        string path = editor.AnimationFilePath(button);
        File.WriteAllText(path, "<ElementAnimationsSave><Animations><AnimationSave><Name>Walk");

        editor.Plugin.CallReactToFileChanged(new FilePath(path));
        editor.Layout();

        editor.ThrowIfPluginFailed();
        editor.ViewModel.Element.ShouldBeSameAs(button);
        editor.ViewModel.Animations.ShouldBeEmpty();
        editor.ViewModel.AnimationColumnTitle.ShouldBe("Button Animations");

        editor.Select(other);
        editor.Select(button);
        editor.ViewModel.Animations.ShouldBeEmpty();
        editor.AddAnimation("Run");
        editor.AddStateKeyframe($"{Category}/Released");

        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Single().Name.ShouldBe("Run");
    }

    [AvaloniaFact]
    public void Undo_AfterVisitingAnotherElement_RevertsTheFirstElementsAnimationEdit()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        ComponentSave icon = editor.AddComponent("Icon", Category, "Dim");
        editor.Select(button);
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/Pressed");
        editor.AddStateKeyframe($"{Category}/Released");
        editor.Select(icon);
        editor.Select(button);
        editor.ViewModel.Animations.Single().Keyframes.Count.ShouldBe(2);

        editor.UndoManager.PerformUndo();
        editor.Layout();

        editor.ViewModel.Animations.Single().Keyframes.Select(keyframe => keyframe.StateName).ShouldBe(new[] { $"{Category}/Pressed" });
        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Single().States.Count.ShouldBe(1);
    }

    [AvaloniaFact]
    public void SwitchingBetweenAnimatedElementsRepeatedly_AlwaysShowsTheRightOne()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed");
        ComponentSave icon = editor.AddComponent("Icon", Category, "Dim");
        editor.Select(button);
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/Pressed");
        editor.Select(icon);
        editor.AddAnimation("Blink");
        editor.AddStateKeyframe($"{Category}/Dim");

        for (int i = 0; i < 10; i++)
        {
            editor.Select(button);
            editor.ViewModel.Animations.Single().Name.ShouldBe("Walk");
            editor.AnimationList.Items.Count.ShouldBe(1);
            editor.Select(icon);
            AnimationViewModel blink = editor.ViewModel.Animations.Single();
            blink.Name.ShouldBe("Blink");
            // A reloaded element starts with no animation selected, so the timeline is empty.
            editor.Timeline.Rows.ShouldBeEmpty();
            editor.Click(editor.RowFor(editor.AnimationList, blink));
            editor.Timeline.Rows.Single().Items.Single().StateName.ShouldBe($"{Category}/Dim");
        }
    }

    [AvaloniaFact]
    public void UndoingAnEditMadeAfterAnExternalEdit_RevertsOnlyTheEdit()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        AddRunOnDisk(editor, button);
        LoadFromDisk(editor, button);
        ProjectFileSnapshot external = editor.SnapshotFiles();
        editor.AddStateKeyframe($"{Category}/Released");
        ProjectFileSnapshot edited = editor.SnapshotFiles();

        editor.Undo();
        editor.SnapshotFiles().ShouldMatch(external, "undo");
        editor.ViewModel.Animations.Select(animation => animation.Name).ShouldBe(new[] { "Walk", "Run" });
        editor.Redo();
        editor.SnapshotFiles().ShouldMatch(edited, "redo");
    }

    [AvaloniaFact]
    public void UndoingAnEditOfAnInstanceInAnotherElement_KeepsAnExternalEditOfThatElementsAnimations()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        ComponentSave menu = editor.AddComponent("Menu", Category, "Open");
        InstanceSave inButton = editor.AddInstance(button, "IconInstance", editor.AddComponent("Icon", Category, "Dim"));
        InstanceSave inMenu = editor.AddInstance(menu, "ButtonInstance", button);
        editor.Select(menu);
        editor.SelectedState.SelectedInstances = new[] { inMenu, inButton };
        AddRunOnDisk(editor, button);
        LoadFromDisk(editor, button);
        using (editor.UndoManager.RequestLock())
        {
            button.GetDefaultStateOrThrow().SetValue("IconInstance.X", 5f, "float");
        }
        editor.UndoManager.History.Actions.Last().SelfAndParts.ShouldContain(part => part.Element == button);

        editor.UndoManager.PerformUndo();

        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Select(animation => animation.Name).ShouldBe(new[] { "Walk", "Run" });
    }

    [AvaloniaFact]
    public void UndoingAnEditOfAnAnimation_KeepsAnotherOneAddedOnDisk()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        editor.AddStateKeyframe($"{Category}/Released");
        AddRunOnDisk(editor, button);
        LoadFromDisk(editor, button);
        ProjectFileSnapshot external = editor.SnapshotFiles();

        editor.Undo();
        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Select(animation => (animation.Name, animation.States.Count))
            .ShouldBe(new[] { ("Walk", 1), ("Run", 1) });
        editor.Redo();
        editor.SnapshotFiles().ShouldMatch(external, "redo");
        editor.AssertOracles();
    }

    [AvaloniaFact]
    public void UndoingAnEditOfAnAnimationThatChangedOnDisk_LeavesTheFileAlone()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        editor.AddStateKeyframe($"{Category}/Released");
        ProjectFileSnapshot beforeExternal = editor.SnapshotFiles();
        string path = editor.AnimationFilePath(button);
        byte[] original = File.ReadAllBytes(path);
        ElementAnimationsSave onDisk = ElementAnimationsSave.Load(path);
        onDisk.Animations.Single().States[0].Time = 0.25f;
        onDisk.Save(path);
        LoadFromDisk(editor, button);
        ProjectFileSnapshot external = editor.SnapshotFiles();

        editor.Undo();
        editor.SnapshotFiles().ShouldMatch(external, "undo");
        editor.Redo();
        editor.SnapshotFiles().ShouldMatch(external, "redo");

        // With the file put back, the step applies again.
        File.WriteAllBytes(path, original);
        LoadFromDisk(editor, button);
        editor.Undo();
        editor.ViewModel.Animations.Single().Keyframes.Count.ShouldBe(1);
        editor.Redo();
        editor.SnapshotFiles().ShouldMatch(beforeExternal, "redo with the file put back");
    }

    // The older step names what the rename renamed, so it can only be undone once the rename is.
    [AvaloniaTheory]
    [InlineData("state", false)]
    [InlineData("state", true)]
    [InlineData("category", false)]
    [InlineData("category", true)]
    [InlineData("instance", false)]
    [InlineData("instance", true)]
    public void UndoingPastARename_AfterAnExternalEdit_KeepsTheElementAndItsKeyframesTogether(string renamed, bool changesWalkOnDisk)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave icon = editor.AddComponent("Icon", Category, "Dim");
        editor.Select(icon);
        editor.AddAnimation("Blink");
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        InstanceSave instance = editor.AddInstance(button, "IconInstance", icon);
        editor.Select(button);
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/Pressed");
        string path = editor.AnimationFilePath(button);
        ElementAnimationsSave withBlink = ElementAnimationsSave.Load(path);
        withBlink.Animations.Single().Animations.Add(new AnimationReferenceSave { Name = "IconInstance.Blink", Time = 1 });
        withBlink.Save(path);
        LoadFromDisk(editor, button);
        editor.StartScenario();
        StateSave pressed = button.Categories.Single().States[0];
        using (editor.UndoManager.RequestLock())
        {
            pressed.SetValue("X", 5f, "float");
            button.GetDefaultStateOrThrow().SetValue("IconInstance.X", 5f, instance);
        }
        string[] before = NamesIn(editor, button);
        Rename(editor, button, renamed);
        string[] after = NamesIn(editor, button);
        after.ShouldNotBe(before);
        ElementAnimationsSave onDisk = ElementAnimationsSave.Load(path);
        AnimationSave run = FileManager.CloneSaveObject(onDisk.Animations.Single());
        run.Name = "Run";
        onDisk.Animations.Add(run);
        if (changesWalkOnDisk)
        {
            onDisk.Animations[0].States[0].Time = 0.25f;
        }
        onDisk.Save(path);
        LoadFromDisk(editor, button);
        ProjectFileSnapshot external = editor.SnapshotFiles();

        for (int round = 0; round < 2; round++)
        {
            editor.Undo();
            NamesIn(editor, button).ShouldBe(before);
            button.GetDefaultStateOrThrow().GetValue("IconInstance.X").ShouldBe(5f);
            editor.Undo();
            NamesIn(editor, button).ShouldBe(before);
            button.GetDefaultStateOrThrow().Variables.ShouldNotContain(item => item.Name.EndsWith("Instance.X", StringComparison.Ordinal));
            editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations[0].States[0].Time.ShouldBe(changesWalkOnDisk ? 0.25f : 0f);
            editor.Redo();
            editor.Redo();
            NamesIn(editor, button).ShouldBe(after);
            editor.SnapshotFiles().ShouldMatch(external, "undo twice, redo twice");
        }
        editor.Undo();
        editor.Undo();
        editor.AssertOracles();
    }

    [AvaloniaFact]
    public void UndoingAnAnimationRename_AfterItChangedOnDisk_TakesTheNameBackAndKeepsTheChange()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        editor.Dialogs.AnswerNextUserString("Stroll");
        editor.ViewModel.AnimationRightClickItems.Single(item => item.Text == "Rename Animation").Action!();
        string path = editor.AnimationFilePath(button);
        ElementAnimationsSave onDisk = ElementAnimationsSave.Load(path);
        onDisk.Animations.Single().States[0].Time = 0.25f;
        onDisk.Animations.Add(new AnimationSave { Name = "Run", Animations = { new AnimationReferenceSave { Name = "Stroll" } } });
        onDisk.Save(path);
        LoadFromDisk(editor, button);
        ProjectFileSnapshot external = editor.SnapshotFiles();

        editor.Undo();
        ElementAnimationsSave undone = editor.ReadSavedAnimations(button).ShouldNotBeNull();
        undone.Animations.Select(animation => animation.Name).ShouldBe(new[] { "Walk", "Run" });
        undone.Animations[0].States.Single().Time.ShouldBe(0.25f);
        undone.Animations[1].Animations.Single().Name.ShouldBe("Walk");
        editor.Redo();
        editor.SnapshotFiles().ShouldMatch(external, "redo");
        editor.AssertOracles();
    }

    // The keyframes name what the rename gives, so a rename can repair one without rewriting it.
    [AvaloniaTheory]
    [InlineData("state")]
    [InlineData("instance")]
    public void UndoingARename_WithNoChangeOnDisk_LeavesAKeyframeTheRenameRepaired(string renamed)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithIcon(editor, new AnimationSave
        {
            Name = "Walk",
            States = { new AnimatedStateSave { StateName = $"{Category}/Down" } },
            Animations = { new AnimationReferenceSave { Name = "Badge.Blink", Time = 1 } },
        });

        AssertRenameUndoesByteForByte(editor, button, renamed);
    }

    [AvaloniaFact]
    public void RedoingAnInstanceRename_WithNoChangeOnDisk_LeavesADerivedElementsAnimationsAsTheEditDid()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithIcon(editor, new AnimationSave { Name = "Walk" });
        ComponentSave derived = editor.AddComponent("Derived", "Own", "A");
        derived.BaseType = "Button";
        derived.Instances.Add(new InstanceSave { Name = "IconInstance", BaseType = "Icon", ParentContainer = derived, DefinedByBase = true });
        editor.Select(derived);
        editor.AddAnimation("Glow");
        ChangeOnDisk(editor, derived, animations => animations[0].Animations.Add(new AnimationReferenceSave { Name = "IconInstance.Blink" }));
        LoadFromDisk(editor, derived);
        editor.SaveAll();
        editor.Select(button);

        AssertRenameUndoesByteForByte(editor, button, "instance");
    }

    private static void AssertRenameUndoesByteForByte(AnimationEditorHarness editor, ComponentSave button, string renamed)
    {
        ProjectFileSnapshot start = editor.SnapshotFiles();
        Rename(editor, button, renamed);
        ProjectFileSnapshot edited = editor.SnapshotFiles();
        for (int round = 0; round < 2; round++)
        {
            editor.Undo();
            editor.SnapshotFiles().ShouldMatch(start, "undo");
            editor.Redo();
            editor.SnapshotFiles().ShouldMatch(edited, "redo");
        }
    }

    [AvaloniaFact]
    public void UndoingAnAnimationDelete_WhenTheFileCannotBeRead_LeavesTheFileAloneAndSaysSo()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        editor.AddAnimation("Jump");
        editor.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        editor.ViewModel.DeleteSelectedAnimation();
        string path = editor.AnimationFilePath(button);
        File.WriteAllText(path, "<ElementAnimationsSave><Animations>");
        LoadFromDisk(editor, button);

        AssertLeavesTheFileAlone(editor, path);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void UndoingAnEditOfOneOfTwoAnimationsWithTheSameName_AfterAnExternalEdit_LeavesTheFileAloneAndSaysSo(bool isRename)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        ChangeOnDisk(editor, button, animations =>
            animations.Add(new AnimationSave { Name = "Walk", States = { new AnimatedStateSave { StateName = $"{Category}/Released", Time = 2 } } }));
        LoadFromDisk(editor, button);
        editor.Click(editor.RowFor(editor.AnimationList, editor.ViewModel.Animations[1]));
        if (isRename)
        {
            editor.Dialogs.AnswerNextUserString("Stride");
            editor.ViewModel.AnimationRightClickItems.Single(item => item.Text == "Rename Animation").Action!();
        }
        else
        {
            editor.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
            editor.ViewModel.DeleteSelectedAnimation();
        }
        AddRunOnDisk(editor, button);
        LoadFromDisk(editor, button);

        AssertLeavesTheFileAlone(editor, editor.AnimationFilePath(button));
    }

    private static void AssertLeavesTheFileAlone(AnimationEditorHarness editor, string path)
    {
        MainOutputViewModel output = TestAppBuilder.Services.GetRequiredService<MainOutputViewModel>();
        string external = File.ReadAllText(path);
        int undoIndex = editor.UndoManager.History.UndoIndex;
        int before = output.OutputText.Length;

        editor.Undo();
        File.ReadAllText(path).ShouldBe(external);
        editor.UndoManager.History.UndoIndex.ShouldBe(undoIndex - 1);
        output.OutputText.Substring(before).Split("Undo left the animations of \"Button\" alone").Length.ShouldBe(2);
        editor.Redo();
        File.ReadAllText(path).ShouldBe(external);
        editor.UndoManager.History.UndoIndex.ShouldBe(undoIndex);
    }

    [AvaloniaFact]
    public void Undo_BeforeTheTabReadAnExternalEdit_KeepsIt()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        AddRunOnDisk(editor, button);
        ProjectFileSnapshot external = editor.SnapshotFiles();

        editor.Undo();
        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Select(animation => (animation.Name, animation.States.Count))
            .ShouldBe(new[] { ("Walk", 0), ("Run", 1) });
        editor.ViewModel.Animations.Select(animation => animation.Name).ShouldBe(new[] { "Walk", "Run" });
        editor.Redo();
        editor.SnapshotFiles().ShouldMatch(external, "redo");
    }

    [AvaloniaFact]
    public void AnExternalEditOfAnotherElement_DuringAnEdit_LeavesTheEditUndoable()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave other = editor.AddComponent("Other", Category, "Pressed");
        editor.Select(other);
        editor.AddAnimation("Blink");
        ComponentSave button = ShowButtonWithWalk(editor);
        int steps = editor.UndoManager.History.Actions.Count();

        using (editor.UndoManager.RequestLock())
        {
            editor.ViewModel.SelectedAnimation!.Keyframes[0].Time = 3;
            AddRunOnDisk(editor, other);
            LoadFromDisk(editor, other);
        }

        editor.UndoManager.History.Actions.Count().ShouldBe(steps + 1);
        editor.Undo();
        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Single().States.Single().Time.ShouldBe(0);
    }

    [AvaloniaTheory]
    [InlineData("Add Animation", "Walk:Pressed, Run:Pressed, Jump:")]
    [InlineData("Rename Animation", "Jump:Pressed, Run:Pressed")]
    [InlineData("Squash/Stretch Frame Times", "Walk:Pressed, Run:Pressed")]
    [InlineData("Delete Animation", "Run:Pressed")]
    [InlineData("DeleteSelectedAnimation", "Run:Pressed")]
    [InlineData("DeleteSelectedKeyframe", "Walk:, Run:Pressed")]
    [InlineData("AddSubAnimation", "Walk:Pressed>Run, Run:Pressed")]
    [InlineData("AddNamedEvent", "Walk:Pressed!Step, Run:Pressed")]
    public void AnEditFromADialog_WhenTheTabReloadedMeanwhile_IsMadeAndSaved(string edit, string expected)
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        AnimatedKeyframeViewModel pressed = editor.ViewModel.SelectedAnimation!.Keyframes.Single();
        pressed.Time = 1;
        editor.ViewModel.SelectedAnimation.SelectedKeyframe = pressed;
        ElementAnimationsViewModel opened = editor.ViewModel;
        void Reload()
        {
            AddRunOnDisk(editor, button);
            LoadFromDisk(editor, button);
            editor.ViewModel.ShouldNotBeSameAs(opened);
        }

        switch (edit)
        {
            case "Add Animation":
                editor.Dialogs.AnswerNext<AddAnimationDialogViewModel>(dialog =>
                {
                    Reload();
                    dialog.Name = "Run";
                    dialog.Validator!("Run").ShouldNotBeNull("the reload brought a Run");
                    dialog.Name = "Jump";
                    return true;
                });
                opened.AddAnimation();
                editor.ViewModel.SelectedAnimation.ShouldNotBeNull().Name.ShouldBe("Jump");
                break;
            case "Rename Animation":
                editor.Dialogs.AnswerNextUserStringAfter(Reload, "Jump");
                opened.AnimationRightClickItems.Single(item => item.Text == edit).Action!();
                break;
            case "Squash/Stretch Frame Times":
                editor.Dialogs.AnswerNextUserStringAfter(Reload, "4");
                opened.AnimationRightClickItems.Single(item => item.Text == edit).Action!();
                editor.ViewModel.SelectedAnimation.ShouldNotBeNull().Keyframes.Single().Time.ShouldBe(4);
                break;
            case "AddNamedEvent":
                editor.Dialogs.AnswerNextUserStringAfter(Reload, "Step");
                opened.AddNamedEvent();
                break;
            case "AddSubAnimation":
                editor.Dialogs.AnswerNext<SubAnimationSelectionDialogViewModel>(dialog =>
                {
                    Reload();
                    dialog.SelectedAnimation = editor.ViewModel.Animations.Single(animation => animation.Name == "Run");
                    return true;
                });
                opened.AddSubAnimation();
                break;
            default:
                editor.Dialogs.AnswerNextMessageAfter(Reload, MessageDialogResult.Affirmative);
                if (edit == "Delete Animation")
                {
                    opened.AnimationRightClickItems.Single(item => item.Text == edit).Action!();
                }
                else if (edit == "DeleteSelectedAnimation")
                {
                    opened.DeleteSelectedAnimation();
                }
                else
                {
                    opened.DeleteSelectedKeyframe();
                }
                break;
        }
        editor.Layout();
        editor.ThrowIfPluginFailed();

        Describe(editor.ReadSavedAnimations(button).ShouldNotBeNull()).ShouldBe(expected);
        Describe(editor.ViewModel.ToSave()).ShouldBe(expected);
        editor.Undo();
        Describe(editor.ReadSavedAnimations(button).ShouldNotBeNull()).ShouldBe("Walk:Pressed, Run:Pressed");
    }

    private static string Describe(ElementAnimationsSave save) => string.Join(", ", save.Animations.Select(animation =>
        $"{animation.Name}:{string.Concat(animation.States.Select(state => state.StateName.Split('/').Last()))}" +
        string.Concat(animation.Animations.Select(played => $">{played.Name}")) + string.Concat(animation.Events.Select(named => $"!{named.Name}"))));

    private static ComponentSave ShowButtonWithIcon(AnimationEditorHarness editor, AnimationSave animation)
    {
        ComponentSave icon = editor.AddComponent("Icon", Category, "Dim");
        editor.Select(icon);
        editor.AddAnimation("Blink");
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        editor.AddInstance(button, "IconInstance", icon);
        editor.Select(button);
        editor.AddAnimation("Setup");
        ChangeOnDisk(editor, button, animations =>
        {
            animations.Clear();
            animations.Add(animation);
        });
        LoadFromDisk(editor, button);
        // Selecting it again takes the undo baseline from the file.
        editor.Select(icon);
        editor.Select(button);
        editor.StartScenario();
        return button;
    }

    private static void ChangeOnDisk(AnimationEditorHarness editor, ComponentSave component, Action<List<AnimationSave>> change)
    {
        string path = editor.AnimationFilePath(component);
        ElementAnimationsSave onDisk = ElementAnimationsSave.Load(path);
        change(onDisk.Animations);
        onDisk.Save(path);
    }

    // What each animation's keyframes name, checked against what the element has.
    private static string[] NamesIn(AnimationEditorHarness editor, ComponentSave button)
    {
        StateSaveCategory category = button.Categories.Single();
        ElementAnimationsSave saved = editor.ReadSavedAnimations(button).ShouldNotBeNull();
        foreach (AnimationSave animation in saved.Animations)
        {
            animation.States.Single().StateName.ShouldBe($"{category.Name}/{category.States[0].Name}", animation.Name);
            animation.Animations.Single().SourceObject.ShouldBe(button.Instances.Single().Name, animation.Name);
        }
        button.GetDefaultStateOrThrow().Variables.Where(item => item.SourceObject != null)
            .ShouldAllBe(item => item.SourceObject == button.Instances.Single().Name);
        button.GetDefaultStateOrThrow().Variables.Where(item => item.Name.EndsWith("State", StringComparison.Ordinal) && item.Name != "State" && item.SourceObject == null)
            .ShouldAllBe(item => item.Name == category.Name + "State");
        return new[] { category.Name, category.States[0].Name, button.Instances.Single().Name };
    }

    private static void Rename(AnimationEditorHarness editor, ComponentSave button, string what)
    {
        IEditCommands edit = TestAppBuilder.Services.GetRequiredService<IEditCommands>();
        if (what == "instance")
        {
            InstanceSave instance = button.Instances.Single();
            editor.SelectedState.SelectedInstance = instance;
            instance.Name = "Badge";
            TestAppBuilder.Services.GetRequiredService<ISetVariableLogic>()
                .PropertyValueChanged("Name", "IconInstance", instance, button.GetDefaultStateOrThrow());
        }
        else
        {
            editor.Dialogs.AnswerNextUserString("Down");
            if (what == "state")
            {
                edit.AskToRenameState(button.Categories.Single().States[0], button);
            }
            else
            {
                edit.AskToRenameStateCategory(button.Categories.Single(), button);
            }
        }
        editor.Layout();
        editor.ThrowIfPluginFailed();
    }

    [AvaloniaFact]
    public void ABrokenAnimationFile_IsReportedOnce_HoweverManyNamesAreChecked()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        MainOutputViewModel output = TestAppBuilder.Services.GetRequiredService<MainOutputViewModel>();
        File.WriteAllText(editor.AnimationFilePath(button), "<ElementAnimationsSave><Animations>");
        INameVerifier names = TestAppBuilder.Services.GetRequiredService<INameVerifier>();
        int before = output.OutputText.Length;

        for (int i = 0; i < 5; i++)
        {
            names.IsNameValidTopLevel("Jump", button, null, out _).ShouldBeTrue();
        }

        string added = output.OutputText.Substring(before);
        added.Split("Could not read").Length.ShouldBe(2, added);
        added.ShouldNotContain("   at ");
    }

    [AvaloniaFact]
    public void AnAnimationAddedOnDisk_TakesItsName_BeforeTheTabLoadsIt()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        AddRunOnDisk(editor, button);
        editor.Dialogs.AnswerNextUserString(null);

        editor.ViewModel.AnimationRightClickItems.Single(item => item.Text == "Rename Animation").Action!();

        Func<string?, string?> whyInvalid = editor.Dialogs.LastUserStringPrompt!.Value.Options!.Validator!;
        whyInvalid("Run").ShouldNotBeNull().ShouldContain("Run");
        whyInvalid("WALK").ShouldBeNull("the animation being renamed is in the file too");
        whyInvalid("Jump").ShouldBeNull();
        INameVerifier names = TestAppBuilder.Services.GetRequiredService<INameVerifier>();
        names.IsNameValidTopLevel("Run", button, null, out _).ShouldBeFalse();
    }

    private static ComponentSave ShowButtonWithWalk(AnimationEditorHarness editor)
    {
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        editor.Select(button);
        editor.StartScenario();
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/Pressed");
        return button;
    }

    private static void AddRunOnDisk(AnimationEditorHarness editor, ComponentSave component) => ChangeOnDisk(editor, component, animations =>
        animations.Add(new AnimationSave { Name = "Run", States = { new AnimatedStateSave { StateName = $"{Category}/Pressed" } } }));

    private static void LoadFromDisk(AnimationEditorHarness editor, ComponentSave component)
    {
        editor.Plugin.CallReactToFileChanged(new FilePath(editor.AnimationFilePath(component)));
        editor.Layout();
        editor.ThrowIfPluginFailed();
    }
}
