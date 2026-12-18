using Avalonia.Headless.XUnit;
using Avalonia.Input;
using CommunityToolkit.Mvvm.Messaging;
using Gum.DataTypes;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.Commands;
using Gum.DataTypes.Variables;
using Gum.Dialogs;
using Gum.Messages;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Edits made in the tool outside the Animations tab (renaming or deleting an instance, selecting
/// elements) and what reaches an animation sidecar: the sidecar follows the edit, undo and redo
/// restore it byte for byte, and merely selecting an element writes nothing. These share one rule:
/// the sidecar is saved only for a real edit, and every real edit saves it.
/// </summary>
[Trait("Category", "EndToEnd")]
public class AnimationToolEditScenarioTests
{
    private static IServiceProvider Services => TestAppBuilder.Services;

    #region Instances that play an animation

    [AvaloniaFact]
    public void RenamingAnInstance_FollowsIntoTheSubAnimationKeyframe_AndUndoAndRedoRestoreTheFile()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave button, InstanceSave icon) = ButtonPlayingItsIconsBlink(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();

        tree.Click(tree.NodeFor(icon));
        tree.Dialogs.AnswerNextUserString("Glyph");
        tree.Press(Key.F2, PhysicalKey.F2);

        File.ReadAllText(ButtonAnimations(tree)).ShouldContain("<Name>Glyph.Blink</Name>");
        File.ReadAllText(ButtonAnimations(tree)).ShouldNotContain("IconInstance.Blink");
        ProjectFileSnapshot renamed = tree.SnapshotFiles();

        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undoing the instance rename should restore the keyframe's reference");

        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(renamed, "redoing the instance rename should rename the reference again");

        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void DeletingAnInstance_LeavesTheKeyframePlayingItsAnimation_ForTheErrorCheck_AndUndoAndRedoRestoreTheFiles()
    {
        // Like deleting a state or an animation a keyframe uses, the keyframe stays and is flagged
        // broken; only moving the instance to another element drops it.
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave button, InstanceSave icon) = ButtonPlayingItsIconsBlink(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        string animationsBefore = File.ReadAllText(ButtonAnimations(tree));

        tree.Click(tree.NodeFor(icon));
        tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
        tree.Press(Key.Delete, PhysicalKey.Delete);

        button.Instances.ShouldBeEmpty();
        File.ReadAllText(ButtonAnimations(tree)).ShouldBe(animationsBefore);
        ProjectFileSnapshot deleted = tree.SnapshotFiles();

        tree.Undo();
        button.Instances.Single().Name.ShouldBe("IconInstance");
        tree.SnapshotFiles().ShouldMatch(start, "undoing the delete should bring the instance back");

        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(deleted, "redoing the delete should remove the instance again");

        // While deleted the keyframe is broken and fails the project check by design; undone it is clean.
        tree.Undo();
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void PromotingAContainerToAComponent_DropsTheKeyframesPlayingTheMovedChildrensAnimations_AndUndoRestoresTheFile()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave button, InstanceSave icon) = ButtonPlayingItsIconsBlink(tree);
        InstanceSave box = tree.Project.AddInstance(button, "Box", "Container");
        tree.Click(tree.NodeFor(icon));
        tree.Grid.PickComboItem("Parent", "Box");
        ReloadAnimations(tree, button);
        string animationsBefore = File.ReadAllText(ButtonAnimations(tree));
        animationsBefore.ShouldContain("IconInstance.Blink");
        List<ComponentSave> componentsBefore = tree.Project.Project.Components.ToList();

        // IconInstance moves into the new component with its parent, so Button no longer has it to play.
        tree.Dialogs.AnswerNext<CreateComponentDialogViewModel>(dialog => { dialog.IsCheckboxChecked = true; return true; });
        tree.RightClick(tree.NodeFor(box));
        tree.PickMenu("Create Component");

        File.ReadAllText(ButtonAnimations(tree)).ShouldNotContain("IconInstance.Blink");

        // The promotion is one step: undo removes the new component and puts Button's own files back.
        tree.Click(tree.NodeFor(button));
        tree.Undo();
        tree.Project.Project.Components.ShouldBe(componentsBefore);
        File.ReadAllText(ButtonAnimations(tree)).ShouldBe(animationsBefore, "undoing the promotion should restore the keyframe");

        tree.ThrowIfCrashed();
    }

    // The undo's own InstanceAdd / InstancesDelete notifications used to record a phantom edit when the
    // sidecar had changed, which dropped the redo tail (#7627).
    [AvaloniaFact]
    public void PromotingAContainerToAComponent_AndRedoingIt_TakesTheMovedInstancesOutOfTheElementAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave button, InstanceSave icon) = ButtonPlayingItsIconsBlink(tree);
        InstanceSave box = tree.Project.AddInstance(button, "Box", "Container");
        tree.Click(tree.NodeFor(icon));
        tree.Grid.PickComboItem("Parent", "Box");
        ReloadAnimations(tree, button);
        tree.Dialogs.AnswerNext<CreateComponentDialogViewModel>(dialog => { dialog.IsCheckboxChecked = true; return true; });
        tree.RightClick(tree.NodeFor(box));
        tree.PickMenu("Create Component");
        Component(tree, "Button").Instances.Select(instance => instance.Name).ShouldBe(new[] { "Box" });
        string animationsPromoted = File.ReadAllText(ButtonAnimations(tree));

        tree.Click(tree.NodeFor(button));
        tree.Undo();
        Component(tree, "Button").Instances.Select(instance => instance.Name).ShouldBe(new[] { "IconInstance", "Box" });

        tree.Redo();

        Component(tree, "Button").Instances.Select(instance => instance.Name).ShouldBe(new[] { "Box" }, tree.OutputWritten);
        File.ReadAllText(ButtonAnimations(tree)).ShouldBe(animationsPromoted);
    }

    [AvaloniaFact]
    public void PromotingAContainerToAComponent_AndUndoingAndRedoingItTwice_KeepsTheRedoAvailable()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave button, InstanceSave icon) = ButtonPlayingItsIconsBlink(tree);
        InstanceSave box = tree.Project.AddInstance(button, "Box", "Container");
        tree.Click(tree.NodeFor(icon));
        tree.Grid.PickComboItem("Parent", "Box");
        ReloadAnimations(tree, button);
        string animationsBefore = File.ReadAllText(ButtonAnimations(tree));
        tree.Dialogs.AnswerNext<CreateComponentDialogViewModel>(dialog => { dialog.IsCheckboxChecked = true; return true; });
        tree.RightClick(tree.NodeFor(box));
        tree.PickMenu("Create Component");
        string animationsPromoted = File.ReadAllText(ButtonAnimations(tree));
        tree.Click(tree.NodeFor(button));

        for (int cycle = 0; cycle < 2; cycle++)
        {
            tree.Undo();
            Component(tree, "Button").Instances.Select(instance => instance.Name).ShouldBe(new[] { "IconInstance", "Box" });
            File.ReadAllText(ButtonAnimations(tree)).ShouldBe(animationsBefore);

            tree.Redo();
            Component(tree, "Button").Instances.Select(instance => instance.Name).ShouldBe(new[] { "Box" }, tree.OutputWritten);
            File.ReadAllText(ButtonAnimations(tree)).ShouldBe(animationsPromoted);
        }

        tree.ThrowIfCrashed();
    }

    // Undo and redo of an edit that adds or removes instances notify plugins per instance; with a sidecar
    // loaded none of them may record an edit of their own, or the redo is lost (#7627). The four tests
    // below pin the edits that leave the sidecar alone.

    [AvaloniaFact]
    public void PromotingAContainerWithNoChildren_AndUndoingAndRedoingIt_KeepsTheSidecarAndTheRedo()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave button, _) = ButtonPlayingItsIconsBlink(tree);
        InstanceSave box = tree.Project.AddInstance(button, "Box", "Container");
        tree.Click(tree.NodeFor(box));
        string animationsBefore = File.ReadAllText(ButtonAnimations(tree));

        tree.Dialogs.AnswerNext<CreateComponentDialogViewModel>(dialog => { dialog.IsCheckboxChecked = true; return true; });
        tree.RightClick(tree.NodeFor(box));
        tree.PickMenu("Create Component");
        Component(tree, "Button").Instances.Single(instance => instance.Name == "Box").BaseType.ShouldBe("BoxComponent");

        tree.Click(tree.NodeFor(button));
        tree.Undo();
        Component(tree, "Button").Instances.Single(instance => instance.Name == "Box").BaseType.ShouldBe("Container");

        tree.Redo();
        Component(tree, "Button").Instances.Single(instance => instance.Name == "Box").BaseType.ShouldBe("BoxComponent", tree.OutputWritten);
        File.ReadAllText(ButtonAnimations(tree)).ShouldBe(animationsBefore);
    }

    [AvaloniaFact]
    public void PastingAnInstance_UndoRemovesIt_AndRedoPastesItAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave button, InstanceSave icon) = ButtonPlayingItsIconsBlink(tree);
        tree.Click(tree.NodeFor(icon));
        tree.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control);

        EditThenUndoAndRedo(tree, "the paste", () => tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control));

        button.Instances.Count.ShouldBe(2);
        tree.ThrowIfCrashed();
    }

    [AvaloniaFact]
    public void DuplicatingAnInstance_UndoRemovesIt_AndRedoDuplicatesItAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave button, InstanceSave icon) = ButtonPlayingItsIconsBlink(tree);
        tree.Click(tree.NodeFor(icon));

        EditThenUndoAndRedo(tree, "the duplicate", () => tree.Press(Key.D, PhysicalKey.D, RawInputModifiers.Control));

        button.Instances.Count.ShouldBe(2);
        tree.ThrowIfCrashed();
    }

    [AvaloniaFact]
    public void MovingAnInstanceToAnotherParent_AndUndoingAndRedoingIt_RestoresTheParentEachTime()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave button, InstanceSave icon) = ButtonPlayingItsIconsBlink(tree);
        tree.Project.AddInstance(button, "Box", "Container");
        ReloadAnimations(tree, button);
        tree.Click(tree.NodeFor(icon));

        EditThenUndoAndRedo(tree, "the reparent", () => tree.Grid.PickComboItem("Parent", "Box"));

        VariableGridHarness.StoredValue(Component(tree, "Button"), "IconInstance.Parent").ShouldBe("Box");
        tree.ThrowIfCrashed();
    }

    [AvaloniaFact]
    public void RenamingTheComponentAnInstanceIsOf_MovesItsSidecar_KeepsTheReferencingKeyframeValid_AndUndoRestoresTheFiles()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave button, InstanceSave icon) = ButtonPlayingItsIconsBlink(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        string buttonAnimationsBefore = File.ReadAllText(ButtonAnimations(tree));

        tree.Click(tree.NodeFor(Component(tree, "Icon")));
        tree.Dialogs.AnswerNext<RenameElementDialogViewModel>(dialog => { dialog.Value = "Glyph"; return true; });
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        tree.Press(Key.F2, PhysicalKey.F2);

        icon.BaseType.ShouldBe("Glyph");
        File.Exists(Path.Combine(tree.Project.ProjectFolder, "Components", "IconAnimations.ganx")).ShouldBeFalse();
        File.Exists(Path.Combine(tree.Project.ProjectFolder, "Components", "GlyphAnimations.ganx")).ShouldBeTrue();
        File.ReadAllText(ButtonAnimations(tree)).ShouldBe(buttonAnimationsBefore);

        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undoing the rename should move the sidecar back");

        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void RenamingAnInstance_OnAScreen_FollowsIntoTheSubAnimationKeyframe_AndUndoRestoresTheFile()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave icon = IconWithBlink(tree);
        ScreenSave title = tree.Project.AddScreen("Title");
        InstanceSave glyph = tree.Project.AddInstance(title, "IconInstance", icon.Name);
        string screenAnimations = Path.Combine(tree.Project.ProjectFolder, "Screens", "TitleAnimations.ganx");
        AnimationFixtures.WriteSubAnimation(tree.Project, title, "Intro", "IconInstance.Blink");
        ReloadAnimations(tree, title);
        ProjectFileSnapshot start = tree.SnapshotFiles();

        tree.Click(tree.NodeFor(glyph));
        tree.Dialogs.AnswerNextUserString("Glyph");
        tree.Press(Key.F2, PhysicalKey.F2);

        File.ReadAllText(screenAnimations).ShouldContain("<Name>Glyph.Blink</Name>");

        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undoing the instance rename should restore the screen's keyframe");

        tree.AssertOracles();
    }

    #endregion

    #region Selecting

    [AvaloniaFact]
    public void SelectingAnElement_WithAnAnimationFile_WritesNothing_TakesNoUndoStep_AndRequestsNoFullErrorCheck()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave button, InstanceSave icon) = ButtonPlayingItsIconsBlink(tree);
        // A file the tool did not write: selecting an element re-validates its keyframes, which must not
        // rewrite it in the tool's own format.
        string path = ButtonAnimations(tree);
        File.WriteAllText(path, File.ReadAllText(path).Replace("\r\n", "\n").Replace("\n", "\r\n"));
        tree.Click(tree.RootNode("Components"));
        tree.Click(tree.NodeFor(button));
        tree.SaveAll();
        ProjectFileSnapshot start = tree.SnapshotFiles();
        int fullErrorChecks = 0;
        IMessenger messenger = Services.GetRequiredService<IMessenger>();
        object recipient = new object();
        messenger.Register<object, RequestErrorRefreshMessage>(recipient, (_, message) =>
        {
            if (message.RequestingPlugin == null)
            {
                fullErrorChecks++;
            }
        });
        try
        {
            tree.Click(tree.NodeFor(Component(tree, "Icon")));
            tree.Click(tree.NodeFor(button));
            tree.Click(tree.NodeFor(icon));
            tree.Click(tree.NodeFor(button));
        }
        finally
        {
            messenger.UnregisterAll(recipient);
        }

        tree.SnapshotFiles().ShouldMatch(start, "selecting elements should not rewrite an animation file");
        fullErrorChecks.ShouldBe(0, "selecting an element is not an edit, so it should not request a full error check");
        tree.ThrowIfCrashed();
    }

    #endregion

    #region States, categories and elements a keyframe refers to

    [AvaloniaFact]
    public void RenamingAState_FollowsIntoTheKeyframe_AndUndoAndRedoRestoreTheFile()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = ButtonWithAPressedKeyframe(tree);

        ProjectFileSnapshot edited = EditThenUndoAndRedo(tree, "the state rename", () =>
        {
            tree.Dialogs.AnswerNextUserString("Down");
            Services.GetRequiredService<IEditCommands>().AskToRenameState(PressedState(button), button);
        });

        File.ReadAllText(ButtonAnimations(tree)).ShouldContain("<StateName>Looks/Down</StateName>");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void RenamingACategory_FollowsIntoTheKeyframe_AndUndoAndRedoRestoreTheFile()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = ButtonWithAPressedKeyframe(tree);

        EditThenUndoAndRedo(tree, "the category rename", () =>
        {
            tree.Dialogs.AnswerNextUserString("Shape");
            Services.GetRequiredService<IEditCommands>().AskToRenameStateCategory(button.Categories.Single(), button);
        });

        File.ReadAllText(ButtonAnimations(tree)).ShouldContain("<StateName>Shape/Pressed</StateName>");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void DeletingAState_LeavesTheKeyframeBroken_AndUndoAndRedoRestoreTheFiles()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = ButtonWithAPressedKeyframe(tree);

        EditThenUndoAndRedo(tree, "the state delete", () =>
        {
            // The animation plugin asks first (keyframes use it), then the general confirmation.
            tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
            tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
            Services.GetRequiredService<IEditCommands>().AskToDeleteState(PressedState(button), button);
        });

        File.ReadAllText(ButtonAnimations(tree)).ShouldContain("<StateName>Looks/Pressed</StateName>");
    }

    [AvaloniaFact]
    public void DeletingACategory_LeavesTheKeyframeBroken_AndUndoAndRedoRestoreTheFiles()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = ButtonWithAPressedKeyframe(tree);

        EditThenUndoAndRedo(tree, "the category delete", () =>
        {
            // The animation plugin asks first (keyframes use it), then the general confirmation.
            tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
            tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
            Services.GetRequiredService<IEditCommands>().AskToDeleteStateCategory(button.Categories.Single(), button);
        });

        File.ReadAllText(ButtonAnimations(tree)).ShouldContain("<StateName>Looks/Pressed</StateName>");
    }

    [AvaloniaFact]
    public void RenamingTheElement_MovesTheSidecar_AndUndoAndRedoMoveItBackAndForth()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ButtonWithAPressedKeyframe(tree);

        EditThenUndoAndRedo(tree, "the element rename", () =>
        {
            tree.Dialogs.AnswerNext<RenameElementDialogViewModel>(dialog => { dialog.Value = "PrimaryButton"; return true; });
            tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
            tree.Press(Key.F2, PhysicalKey.F2);
        });

        File.Exists(ButtonAnimations(tree)).ShouldBeFalse();
        File.Exists(Path.Combine(tree.Project.ProjectFolder, "Components", "PrimaryButtonAnimations.ganx")).ShouldBeTrue("after the undo and redo the sidecar is under the renamed element");
    }

    /// <summary>
    /// Runs <paramref name="edit"/> on the selected element, then undoes it and redoes it, each time
    /// comparing every project file byte for byte: undo restores the start, redo the edited state.
    /// </summary>
    private static ProjectFileSnapshot EditThenUndoAndRedo(ProjectTreeHarness tree, string what, Action edit)
    {
        ProjectFileSnapshot start = tree.SnapshotFiles();

        edit();
        ProjectFileSnapshot edited = tree.SnapshotFiles();

        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, $"undoing {what} should restore the files");

        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(edited, $"redoing {what} should apply it again");
        return edited;
    }

    /// <summary>A Button with a Looks category (Pressed, Released) and a Press animation keying Looks/Pressed; selected, files saved.</summary>
    private static ComponentSave ButtonWithAPressedKeyframe(ProjectTreeHarness tree)
    {
        ComponentSave button = tree.Project.AddComponent("Button");
        StateSaveCategory looks = tree.Project.AddCategory(button, "Looks");
        tree.Project.AddState(button, looks, "Pressed");
        tree.Project.AddState(button, looks, "Released");
        AnimationFixtures.Write(tree.Project, button, "Press", "Looks/Pressed");
        ReloadAnimations(tree, button);
        return button;
    }

    private static StateSave PressedState(ComponentSave button) =>
        button.Categories.Single().States.Single(state => state.Name == "Pressed");

    #endregion

    #region Fixtures

    /// <summary>
    /// An Icon component whose Blink animation keys its Dim state, and a Button with an IconInstance of
    /// it whose Walk animation plays IconInstance.Blink. Leaves Button selected with its file loaded.
    /// </summary>
    private static (ComponentSave Button, InstanceSave Icon) ButtonPlayingItsIconsBlink(ProjectTreeHarness tree)
    {
        ComponentSave icon = IconWithBlink(tree);
        ComponentSave button = tree.Project.AddComponent("Button");
        InstanceSave glyph = tree.Project.AddInstance(button, "IconInstance", icon.Name);
        AnimationFixtures.WriteSubAnimation(tree.Project, button, "Walk", "IconInstance.Blink");
        ReloadAnimations(tree, button);
        return (button, glyph);
    }

    private static ComponentSave IconWithBlink(ProjectTreeHarness tree)
    {
        ComponentSave icon = tree.Project.AddComponent("Icon");
        StateSaveCategory looks = tree.Project.AddCategory(icon, "Looks");
        tree.Project.AddState(icon, looks, "Dim");
        AnimationFixtures.Write(tree.Project, icon, "Blink", "Looks/Dim");
        return icon;
    }

    /// <summary>
    /// The Animations tab read the element's (then missing) file when the element was added; selecting
    /// another element and back makes it read the file written since. Saves so the files are the start state.
    /// </summary>
    private static void ReloadAnimations(ProjectTreeHarness tree, ElementSave element)
    {
        tree.Click(tree.RootNode(element is ScreenSave ? "Screens" : "Components"));
        tree.Click(tree.NodeFor(element));
        tree.SaveAll();
    }

    private static string ButtonAnimations(ProjectTreeHarness tree) =>
        Path.Combine(tree.Project.ProjectFolder, "Components", "ButtonAnimations.ganx");

    private static ComponentSave Component(ProjectTreeHarness tree, string name) =>
        tree.Project.Project.Components.Single(component => component.Name == name);

    #endregion
}
