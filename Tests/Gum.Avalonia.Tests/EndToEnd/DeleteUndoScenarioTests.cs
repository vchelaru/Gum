using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.Services.Dialogs;
using Gum.StateAnimation.SaveClasses;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Deleting a component or a behavior through the tree's Delete key, with the dialog's "Delete file" options on, and then
/// Ctrl+Z puts it back: in the project, in the tree, selected, and on disk (#9315). Ctrl+Y deletes it again.
/// </summary>
[Trait("Category", "EndToEnd")]
public class DeleteUndoScenarioTests
{
    [AvaloniaFact]
    public void UndoAfterDeletingAComponentAndItsFiles_RestoresItInTheTreeAndOnDisk_AndRedoDeletesItAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Button");
        ComponentSave card = tree.Project.AddComponent("Controls/Card");
        ElementAnimationsSave animations = new ElementAnimationsSave();
        animations.Animations.Add(new AnimationSave { Name = "Show" });
        tree.Project.WriteAnimations(card, animations);
        tree.SaveAll();
        string cardFile = Path.Combine(tree.Project.ProjectFolder, "Components", "Controls", "Card.gucx");
        string cardAnimations = ElementAnimationFiles.GetPath(card, tree.Project.Project)!.FullPath;
        string savedCard = File.ReadAllText(cardFile);

        Delete(tree, tree.NodeFor(card));
        File.Exists(cardFile).ShouldBeFalse("the dialog's Delete file option is on");
        File.Exists(cardAnimations).ShouldBeFalse("the dialog's Delete Animation file option is on");
        tree.Undo();
        tree.Input.Layout();

        tree.Project.Project.Components.Select(item => item.Name).ShouldBe(new[] { "Button", "Controls/Card" });
        tree.NodeFor(card).ShouldNotBeNull();
        tree.SelectedState.SelectedElement.ShouldBe(card);
        File.ReadAllText(cardFile).ShouldBe(savedCard);
        File.Exists(cardAnimations).ShouldBeTrue();
        GumProjectSave onDisk = GumProjectSave.Load(tree.Project.ProjectFilePath, out _).ShouldNotBeNull();
        onDisk.ComponentReferences.Select(item => item.Name).ShouldBe(new[] { "Button", "Controls/Card" });
        tree.UndoManager.History.Actions.Single().Description.ShouldBe("Delete component: Controls/Card");

        tree.Redo();
        tree.Input.Layout();
        tree.Project.Project.Components.Select(item => item.Name).ShouldBe(new[] { "Button" });
        File.Exists(cardFile).ShouldBeFalse();
        File.Exists(cardAnimations).ShouldBeFalse();
        tree.Undo();
        tree.Input.Layout();
        File.ReadAllText(cardFile).ShouldBe(savedCard);
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void UndoAfterDeletingABehavior_RestoresItAndTheComponentsReference_InTheTreeAndOnDisk()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");
        tree.Dialogs.AnswerNextUserString("Clickable");
        tree.RightClick(tree.RootNode("Behaviors"));
        tree.PickMenu("Add Behavior");
        BehaviorSave clickable = tree.Project.Project.Behaviors.Single(item => item.Name == "Clickable");
        button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Clickable" });
        tree.SaveAll();
        string behaviorFile = Path.Combine(tree.Project.ProjectFolder, "Behaviors", "Clickable." + BehaviorReference.Extension);

        Delete(tree, tree.NodeFor(clickable));
        File.Exists(behaviorFile).ShouldBeFalse();
        tree.Undo();
        tree.Input.Layout();

        tree.NodeFor(clickable).ShouldNotBeNull();
        tree.SelectedState.SelectedBehavior.ShouldBe(clickable);
        button.Behaviors.Select(item => item.BehaviorName).ShouldBe(new[] { "Clickable" });
        File.Exists(behaviorFile).ShouldBeTrue();
        GumProjectSave onDisk = GumProjectSave.Load(tree.Project.ProjectFilePath, out _).ShouldNotBeNull();
        onDisk.BehaviorReferences.Select(item => item.Name).ShouldBe(new[] { "Clickable" });
        ComponentSave buttonOnDisk = (ComponentSave)FileManagerLoad(Path.Combine(tree.Project.ProjectFolder, "Components", "Button.gucx"));
        buttonOnDisk.Behaviors.Select(item => item.BehaviorName).ShouldBe(new[] { "Clickable" });
        tree.AssertOracles();
    }

    private static ElementSave FileManagerLoad(string path) =>
        ToolsUtilities.FileManager.XmlDeserialize<ComponentSave>(path);

    private static void Delete(ProjectTreeHarness tree, GumTreeNode node)
    {
        tree.Click(node);
        tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
        tree.Press(Key.Delete, PhysicalKey.Delete);
    }
}
