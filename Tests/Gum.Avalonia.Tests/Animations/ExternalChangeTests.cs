using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.DataTypes;
using Gum.Managers;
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
    public void UndoingAnEditMadeBeforeAnExternalEdit_LeavesTheFileAlone()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = ShowButtonWithWalk(editor);
        editor.AddStateKeyframe($"{Category}/Released");
        ProjectFileSnapshot beforeExternal = editor.SnapshotFiles();
        string path = editor.AnimationFilePath(button);
        byte[] original = File.ReadAllBytes(path);
        AddRunOnDisk(editor, button);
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

    private static void AddRunOnDisk(AnimationEditorHarness editor, ComponentSave component)
    {
        string path = editor.AnimationFilePath(component);
        ElementAnimationsSave onDisk = ElementAnimationsSave.Load(path);
        onDisk.Animations.Add(new AnimationSave { Name = "Run" });
        onDisk.Save(path);
    }

    private static void LoadFromDisk(AnimationEditorHarness editor, ComponentSave component)
    {
        editor.Plugin.CallReactToFileChanged(new FilePath(editor.AnimationFilePath(component)));
        editor.Layout();
        editor.ThrowIfPluginFailed();
    }
}
