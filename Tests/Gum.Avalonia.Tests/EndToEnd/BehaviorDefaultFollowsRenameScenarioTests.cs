using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Dialogs;
using Gum.Services.Dialogs;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Renaming a component or its folder renames it in every behavior that has it as the default, in the same undo step and
/// on disk, in the behavior file and in the project's override (#9469).
/// </summary>
[Trait("Category", "EndToEnd")]
public class BehaviorDefaultFollowsRenameScenarioTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void RenamingAComponentOrItsFolder_UpdatesTheBehaviorsDefault_AndUndoAndRedoFollow(bool isFolderRename)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave toggle = tree.Project.AddComponent("Widgets/Toggle");
        BehaviorSave behavior = AddBehavior(tree, "ToggleBehavior", "Widgets/Toggle", null);
        BehaviorSave overridden = AddBehavior(tree, "SwitchBehavior", "Widgets/Toggle", "Widgets/Toggle");
        tree.SaveAll();
        tree.Click(tree.NodeFor(toggle));
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int stepsBefore = tree.UndoManager.History.Actions.Count;
        string newName = isFolderRename ? "Controls/Toggle" : "Widgets/Switch";

        if (isFolderRename)
        {
            tree.Dialogs.AnswerNext<RenameFolderDialogViewModel>(dialog => { dialog.Value = "Controls"; return true; });
            tree.RightClick(tree.FolderNode("Components", "Widgets"));
            tree.PickMenu("Rename Folder");
        }
        else
        {
            tree.Dialogs.AnswerNext<RenameElementDialogViewModel>(dialog => { dialog.Value = "Switch"; return true; });
            tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
            tree.Press(Key.F2, PhysicalKey.F2);
        }

        ShouldBeDefault(tree, newName, behavior, overridden);
        tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1, "the behaviors change in the rename's own step");
        ProjectFileSnapshot renamed = tree.SnapshotFiles();

        tree.Undo();
        tree.Input.Layout();
        ShouldBeDefault(tree, "Widgets/Toggle", behavior, overridden);
        tree.SnapshotFiles().ShouldMatch(before, "undo restores every file");

        tree.Redo();
        tree.Input.Layout();
        ShouldBeDefault(tree, newName, behavior, overridden);
        tree.SnapshotFiles().ShouldMatch(renamed, "redo renames again");
        tree.AssertOracles();
    }

    private static BehaviorSave AddBehavior(ProjectTreeHarness tree, string name, string defaultImplementation, string? overrideName)
    {
        BehaviorSave behavior = new BehaviorSave { Name = name, DefaultImplementation = defaultImplementation };
        tree.Project.Project.Behaviors.Add(behavior);
        tree.Project.Project.BehaviorReferences.Add(new BehaviorReference { Name = name, DefaultImplementationOverride = overrideName });
        return behavior;
    }

    private static void ShouldBeDefault(ProjectTreeHarness tree, string componentName, params BehaviorSave[] behaviors)
    {
        behaviors.ShouldAllBe(behavior => behavior.DefaultImplementation == componentName);
        GumProjectSave onDisk = GumProjectSave.Load(tree.Project.ProjectFilePath, out _).ShouldNotBeNull();
        onDisk.Behaviors.Select(behavior => behavior.DefaultImplementation).ShouldBe(new[] { componentName, componentName });
        onDisk.BehaviorReferences.Single(reference => reference.Name == "SwitchBehavior").DefaultImplementationOverride.ShouldBe(componentName);
    }
}
