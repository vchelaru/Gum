using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Dialogs;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Renaming or moving a component or its folder renames it in every behavior that has it as the default, in the same undo step and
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

    // The gestures that change a component's name without selecting it.
    [AvaloniaTheory]
    [InlineData("DragComponent", "Behavior")]
    [InlineData("DragComponent", "Nothing")]
    [InlineData("DragComponent", "OtherComponent")]
    [InlineData("DragComponentToRoot", "Behavior")]
    [InlineData("DragFolder", "Behavior")]
    [InlineData("DragFolder", "Nothing")]
    [InlineData("RenameFolder", "Behavior")]
    public void MovingAnUnselectedComponent_IsOneStepWithTheBehaviorsDefault(string gesture, string selection)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave toggle = tree.Project.AddComponent("Widgets/Toggle");
        tree.Project.AddComponent("Controls/Label");
        ComponentSave panel = tree.Project.AddComponent("Panel");
        BehaviorSave behavior = AddBehavior(tree, "ToggleBehavior", "Widgets/Toggle", null);
        BehaviorSave overridden = AddBehavior(tree, "SwitchBehavior", "Widgets/Toggle", "Widgets/Toggle");
        tree.SaveAll();
        TestAppBuilder.Services.GetRequiredService<IGuiCommands>().RefreshElementTreeView();
        tree.Input.Layout();
        if (selection != "Nothing")
        {
            tree.Click(selection == "Behavior" ? tree.NodeFor(behavior) : tree.NodeFor(panel));
        }
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int stepsBefore = tree.UndoManager.History.Actions.Count;

        string newName;
        switch (gesture)
        {
            case "DragComponent":
                newName = "Controls/Toggle";
                tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
                tree.Drag(tree.NodeFor(toggle), tree.FolderNode("Components", "Controls"));
                break;
            case "DragComponentToRoot":
                newName = "Toggle";
                tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
                tree.Drag(tree.NodeFor(toggle), tree.RootNode("Components"));
                break;
            case "DragFolder":
                newName = "Controls/Widgets/Toggle";
                tree.Drag(tree.FolderNode("Components", "Widgets"), tree.FolderNode("Components", "Controls"));
                break;
            default:
                newName = "Inputs/Toggle";
                tree.Dialogs.AnswerNext<RenameFolderDialogViewModel>(dialog => { dialog.Value = "Inputs"; return true; });
                tree.RightClick(tree.FolderNode("Components", "Widgets"));
                tree.PickMenu("Rename Folder");
                break;
        }
        tree.Input.Layout();

        toggle.Name.ShouldBe(newName);
        ShouldBeDefault(tree, newName, behavior, overridden);
        tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1, "the component and the behaviors change in one step");
        ProjectFileSnapshot moved = tree.SnapshotFiles();

        tree.Undo();
        tree.Input.Layout();
        toggle.Name.ShouldBe("Widgets/Toggle");
        ShouldBeDefault(tree, "Widgets/Toggle", behavior, overridden);
        tree.SnapshotFiles().ShouldMatch(before, "undo restores every file");

        tree.Redo();
        tree.Input.Layout();
        toggle.Name.ShouldBe(newName);
        ShouldBeDefault(tree, newName, behavior, overridden);
        tree.SnapshotFiles().ShouldMatch(moved, "redo moves again");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void DraggingSeveralComponents_IsOneStepWithTheBehaviorsDefaults()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave toggle = tree.Project.AddComponent("Widgets/Toggle");
        ComponentSave knob = tree.Project.AddComponent("Widgets/Knob");
        tree.Project.AddInstance(toggle, "KnobInstance", "Widgets/Knob");
        tree.Project.AddComponent("Controls/Label");
        BehaviorSave toggleBehavior = AddBehavior(tree, "ToggleBehavior", "Widgets/Toggle", null);
        BehaviorSave knobBehavior = AddBehavior(tree, "KnobBehavior", "Widgets/Knob", null);
        tree.SaveAll();
        tree.Click(tree.NodeFor(knob));
        tree.Click(tree.NodeFor(toggle), RawInputModifiers.Control);
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int stepsBefore = tree.UndoManager.History.Actions.Count;

        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        tree.Drag(tree.NodeFor(toggle), tree.FolderNode("Components", "Controls"));
        tree.Input.Layout();

        ShouldBeMoved("Controls");
        tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1, "the drag is one step");
        ProjectFileSnapshot moved = tree.SnapshotFiles();

        tree.Undo();
        tree.Input.Layout();
        ShouldBeMoved("Widgets");
        tree.SnapshotFiles().ShouldMatch(before, "undo restores every file");

        tree.Redo();
        tree.Input.Layout();
        ShouldBeMoved("Controls");
        tree.SnapshotFiles().ShouldMatch(moved, "redo moves again");
        tree.AssertOracles();

        void ShouldBeMoved(string folder)
        {
            toggle.Name.ShouldBe(folder + "/Toggle");
            knob.Name.ShouldBe(folder + "/Knob");
            toggle.Instances.Single().BaseType.ShouldBe(folder + "/Knob");
            toggleBehavior.DefaultImplementation.ShouldBe(folder + "/Toggle");
            knobBehavior.DefaultImplementation.ShouldBe(folder + "/Knob");
        }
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
