using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Every way to change a behavior's instances is saved at once and is one undo step, alone or together with a
/// component's instance (#9517, #9535). The project holds the component Card (Front, Back) and the behaviors Clickable
/// (One, Two, Three) and Draggable (Four), all Containers.
/// </summary>
[Trait("Category", "EndToEnd")]
public class BehaviorInstanceEditScenarioTests
{
    private const string Card = "Card: Front Container, Back Container";
    private const string Clickable = "Clickable: One Container, Two Container, Three Container";
    private const string Draggable = "Draggable: Four Container";

    public static TheoryData<string, string[], string[]> Edits => new TheoryData<string, string[], string[]>
    {
        { "BaseType", new[] { "One" }, new[] { Card, "Clickable: One Sprite, Two Container, Three Container", Draggable } },
        { "BaseType", new[] { "One", "Two" }, new[] { Card, "Clickable: One Sprite, Two Sprite, Three Container", Draggable } },
        { "BaseType", new[] { "One", "Four" }, new[] { Card, "Clickable: One Sprite, Two Container, Three Container", "Draggable: Four Sprite" } },
        { "BaseType", new[] { "Front", "One", "Four" }, new[] { "Card: Front Sprite, Back Container", "Clickable: One Sprite, Two Container, Three Container", "Draggable: Four Sprite" } },
        { "BaseType", new[] { "One", "Front" }, new[] { "Card: Front Sprite, Back Container", "Clickable: One Sprite, Two Container, Three Container", Draggable } },
        { "Name", new[] { "One" }, new[] { Card, "Clickable: Renamed Container, Two Container, Three Container", Draggable } },
        { "F2", new[] { "One" }, new[] { Card, "Clickable: Renamed Container, Two Container, Three Container", Draggable } },
        { "Delete", new[] { "One" }, new[] { Card, "Clickable: Two Container, Three Container", Draggable } },
        { "Delete", new[] { "One", "Two" }, new[] { Card, "Clickable: Three Container", Draggable } },
        { "Delete", new[] { "One", "Four" }, new[] { Card, "Clickable: Two Container, Three Container", "Draggable:" } },
        { "Delete", new[] { "Front", "One", "Two" }, new[] { "Card: Back Container", "Clickable: Three Container", Draggable } },
        { "Delete", new[] { "One", "Front", "Four" }, new[] { "Card: Back Container", "Clickable: Two Container, Three Container", "Draggable:" } },
        { "Delete", new[] { "Card", "One" }, new[] { "Clickable: Two Container, Three Container", Draggable } },
        { "Delete", new[] { "Draggable", "One" }, new[] { Card, "Clickable: Two Container, Three Container" } },
        { "AltDown", new[] { "One" }, new[] { Card, "Clickable: Two Container, One Container, Three Container", Draggable } },
        { "AltUp", new[] { "Three" }, new[] { Card, "Clickable: One Container, Three Container, Two Container", Draggable } },
        { "Add", new[] { "Clickable" }, new[] { Card, Clickable + ", SpriteInstance Sprite", Draggable } },
        { "DropOnClickable", new[] { "Front" }, new[] { Card, Clickable + ", Front Container", Draggable } },
        { "DropOnClickable", new[] { "Four" }, new[] { Card, Clickable + ", Four Container", Draggable } },
        { "DropOnClickable", new[] { "Front", "Four" }, new[] { Card, Clickable + ", Front Container, Four Container", Draggable } },
        { "DropOnCard", new[] { "One" }, new[] { Card + ", One Container", Clickable, Draggable } },
        { "PasteOnCard", new[] { "One" }, new[] { Card + ", One Container", Clickable, Draggable } },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Edits))]
    public void Edit_IsSaved_AndIsOneUndoStep(string gesture, string[] selected, string[] expected)
    {
        using ProjectTreeHarness tree = CreateProject();
        string[] original = Contents(tree);
        original.ShouldBe(new[] { Card, Clickable, Draggable });
        ProjectFileSnapshot filesBefore = tree.SnapshotFiles();
        int stepsBefore = tree.UndoManager.History.Actions.Count;
        Select(tree, selected);

        Perform(tree, gesture, selected);

        Contents(tree).ShouldBe(expected, "after the edit");
        ShouldBeSaved(tree, expected, "after the edit");
        tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1, "one edit is one step");
        ShouldSelectOnlyLiveInstances(tree);
        ProjectFileSnapshot filesAfter = tree.SnapshotFiles();

        tree.Undo();
        Contents(tree).ShouldBe(original, "after undo");
        tree.SnapshotFiles().ShouldMatch(filesBefore, "undo writes the project back as it was");
        ShouldSelectOnlyLiveInstances(tree);

        tree.Redo();
        Contents(tree).ShouldBe(expected, "after redo");
        tree.SnapshotFiles().ShouldMatch(filesAfter, "redo writes what the edit wrote");
        ShouldSelectOnlyLiveInstances(tree);
        tree.AssertOracles();
    }

    [AvaloniaTheory]
    [InlineData("One")]
    [InlineData("One", "Two")]
    [InlineData("Front", "One", "Four")]
    public void ChangingTheBaseType_KeepsTheInstancesSelected_AndUndoKeepsTheirContainerSelected(params string[] selected)
    {
        using ProjectTreeHarness tree = CreateProject();
        Select(tree, selected);

        Perform(tree, "BaseType", selected);

        tree.SelectedState.SelectedInstances.Select(instance => instance.Name).ShouldBe(selected, ignoreOrder: true);
        tree.UndoManager.History.Actions.Last().DisplayDescription.ShouldContain("Change Base Type of One: Container to Sprite");
        string? selectedContainer = SelectedContainerName(tree);
        selectedContainer.ShouldNotBeNull();
        tree.Undo();
        SelectedContainerName(tree).ShouldBe(selectedContainer);
        tree.Redo();
        SelectedContainerName(tree).ShouldBe(selectedContainer);
    }

    [AvaloniaTheory]
    [InlineData("BaseType")]
    [InlineData("Name")]
    [InlineData("Delete")]
    public void Edit_WithAutoSaveOff_IsMarkedUnsaved_AndIsOneUndoStep(string gesture)
    {
        using ProjectTreeHarness tree = CreateProject();
        IProjectManager projectManager = TestAppBuilder.Services.GetRequiredService<IProjectManager>();
        IUnsavedChangesTracker unsavedChanges = TestAppBuilder.Services.GetRequiredService<IUnsavedChangesTracker>();
        bool autoSave = projectManager.AutoSave;
        try
        {
            projectManager.AutoSave = false;
            string[] original = Contents(tree);
            int stepsBefore = tree.UndoManager.History.Actions.Count;
            Select(tree, new[] { "One" });

            Perform(tree, gesture, new[] { "One" });

            Contents(tree).ShouldNotBe(original);
            ShouldBeSaved(tree, original, "file is untouched");
            unsavedChanges.HasUnsavedChanges(tree.Project.Project.Behaviors.Single(behavior => behavior.Name == "Clickable")).ShouldBeTrue();
            tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1);
            tree.Undo();
            Contents(tree).ShouldBe(original);
        }
        finally
        {
            projectManager.AutoSave = autoSave;
        }
    }

    [AvaloniaTheory]
    [InlineData("BaseType", "One", "Two", "Three")]
    [InlineData("BaseType", "One")]
    [InlineData("Name", "One")]
    public void Edit_WritesTheBehaviorsFileOnce(string gesture, params string[] selected)
    {
        using ProjectTreeHarness tree = CreateProject();
        Select(tree, selected);
        int outputBefore = tree.OutputWritten.Length;

        Perform(tree, gesture, selected);

        SavesOf("Clickable", tree, outputBefore).ShouldBe(1);
    }

    [AvaloniaFact]
    public void RenamingToATakenName_WritesNothing()
    {
        using ProjectTreeHarness tree = CreateProject();
        string[] original = Contents(tree);
        int stepsBefore = tree.UndoManager.History.Actions.Count;
        Select(tree, new[] { "One" });
        int outputBefore = tree.OutputWritten.Length;
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);

        tree.Grid.TypeAndEnter("Name", "Two");

        Contents(tree).ShouldBe(original);
        SavesOf("Clickable", tree, outputBefore).ShouldBe(0);
        tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore);
    }

    // A behavior's selected state stays selected next to an element's instance, whose rows must not read it.
    [AvaloniaFact]
    public void ChangingTheBaseType_WithABehaviorStateSelected_EditsBothInstances()
    {
        using ProjectTreeHarness tree = CreateProject();
        SelectBehaviorState(tree);
        tree.Click(NodeFor(tree, "One"));
        tree.Click(NodeFor(tree, "Front"), RawInputModifiers.Control);
        tree.Grid.Settle();

        Perform(tree, "BaseType", new[] { "One", "Front" });

        Contents(tree).ShouldBe(new[] { "Card: Front Sprite, Back Container", "Clickable: One Sprite, Two Container, Three Container", Draggable });
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void CtrlClickingASprite_WithABehaviorStateSelected_KeepsTheVariablesTabWorking()
    {
        using ProjectTreeHarness tree = CreateProject();
        tree.Project.Project.Components.Single().Instances[0].BaseType = "Sprite";
        tree.SaveAll();
        SelectBehaviorState(tree);
        tree.Click(NodeFor(tree, "One"));

        tree.Click(NodeFor(tree, "Front"), RawInputModifiers.Control);
        tree.Grid.Settle();

        tree.Grid.ShownMemberNames().ShouldContain("Front.X");
        tree.AssertOracles();
    }

    // A contained type the dropped instance does not have refuses the drop.
    [AvaloniaTheory]
    [InlineData(null, "Back")]
    [InlineData("Sprite", null)]
    public void DroppingOnAComponentInstance_WithABehaviorStateSelected_ReadsTheComponentsState(string? containedType, string? expectedParent)
    {
        using ProjectTreeHarness tree = CreateProject();
        ComponentSave card = tree.Project.Project.Components.Single();
        tree.Project.AddComponent("Panel");
        card.Instances[1].BaseType = "Panel";
        if (containedType != null)
        {
            card.GetDefaultStateOrThrow().SetValue("Back.ContainedType", containedType, "string");
        }
        TestAppBuilder.Services.GetRequiredService<IGuiCommands>().RefreshElementTreeView();
        tree.Input.Layout();
        SelectBehaviorState(tree);

        tree.Drag(NodeFor(tree, "Front"), NodeFor(tree, "Back"));

        card.GetDefaultStateOrThrow().GetValue("Front.Parent").ShouldBe(expectedParent);
        tree.ThrowIfCrashed();
    }

    private static void SelectBehaviorState(ProjectTreeHarness tree)
    {
        _ = tree.Grid;
        tree.Click(NodeFor(tree, "Clickable"));
        tree.States.Click(tree.States.ItemFor("Looks", "On"));
        tree.Grid.Settle();
        tree.SelectedState.SelectedStateSave?.Name.ShouldBe("On");
    }

    private static int SavesOf(string name, ProjectTreeHarness tree, int outputBefore) =>
        tree.OutputWritten.Substring(outputBefore).Split('\n').Count(line => line.Contains("Saved " + name + " "));

    private static string? SelectedContainerName(ProjectTreeHarness tree) =>
        tree.SelectedState.SelectedBehavior?.Name ?? tree.SelectedState.SelectedElement?.Name;

    private static void Perform(ProjectTreeHarness tree, string gesture, string[] selected)
    {
        switch (gesture)
        {
            case "BaseType":
                tree.Grid.PickComboItem("BaseType", "Sprite");
                break;
            case "Name":
                tree.Grid.TypeAndEnter("Name", "Renamed");
                break;
            case "F2":
                tree.Dialogs.AnswerNextUserString("Renamed");
                tree.Press(Key.F2, PhysicalKey.F2);
                break;
            case "Delete":
                tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
                tree.Press(Key.Delete, PhysicalKey.Delete);
                break;
            case "AltDown":
                tree.Press(Key.Down, PhysicalKey.ArrowDown, RawInputModifiers.Alt);
                break;
            case "AltUp":
                tree.Press(Key.Up, PhysicalKey.ArrowUp, RawInputModifiers.Alt);
                break;
            case "Add":
                tree.RightClick(NodeFor(tree, "Clickable"));
                tree.PickMenu("Add object to \"Clickable\"", "Sprite");
                break;
            case "DropOnClickable":
                tree.Drag(NodeFor(tree, selected[0]), NodeFor(tree, "Clickable"));
                break;
            case "DropOnCard":
                tree.Drag(NodeFor(tree, selected[0]), NodeFor(tree, "Card"));
                break;
            case "PasteOnCard":
                tree.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control);
                tree.Click(NodeFor(tree, "Card"));
                tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(gesture), gesture, null);
        }
        tree.Grid.Settle();
    }

    private static void Select(ProjectTreeHarness tree, string[] names)
    {
        _ = tree.Grid;
        tree.Click(NodeFor(tree, names[0]));
        foreach (string name in names.Skip(1))
        {
            tree.Click(NodeFor(tree, name), RawInputModifiers.Control);
        }
        tree.Grid.Settle();
    }

    private static GumTreeNode NodeFor(ProjectTreeHarness tree, string name) =>
        new[] { "Components", "Behaviors" }
            .SelectMany(root => tree.RootNode(root).Nodes)
            .SelectMany(node => node.Nodes.Prepend(node))
            .First(node => node.Text == name);

    private static string[] Contents(ProjectTreeHarness tree) => Contents(tree.Project.Project);

    private static string[] Contents(GumProjectSave project) => project.Components.Cast<IInstanceContainer>().Concat(project.Behaviors)
        .Select(container => $"{container.Name}: {string.Join(", ", container.Instances.Select(instance => $"{instance.Name} {instance.BaseType}"))}".TrimEnd())
        .ToArray();

    private static void ShouldBeSaved(ProjectTreeHarness tree, string[] expected, string because)
    {
        GumProjectSave saved = GumProjectSave.Load(tree.Project.ProjectFilePath, out GumLoadResult result).ShouldNotBeNull();
        result.ErrorMessage.ShouldBeNullOrEmpty();
        Contents(saved).ShouldBe(expected, "saved " + because);
    }

    private static void ShouldSelectOnlyLiveInstances(ProjectTreeHarness tree)
    {
        GumProjectSave project = tree.Project.Project;
        List<InstanceSave> live = project.Components.SelectMany(component => component.Instances)
            .Concat(project.Behaviors.SelectMany(behavior => behavior.RequiredInstances)).ToList();
        tree.SelectedState.SelectedInstances.ShouldBeSubsetOf(live);
        tree.SelectedState.SelectedBehaviors.ShouldBeSubsetOf(project.Behaviors);
        tree.SelectedState.SelectedElements.ShouldBeSubsetOf(project.Components);
    }

    private static ProjectTreeHarness CreateProject()
    {
        ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        tree.Project.AddInstance(card, "Front", "Container");
        tree.Project.AddInstance(card, "Back", "Container");
        AddBehavior(tree, "Clickable", "One", "Two", "Three");
        AddBehavior(tree, "Draggable", "Four");
        tree.SaveAll();
        TestAppBuilder.Services.GetRequiredService<IGuiCommands>().RefreshElementTreeView();
        tree.Input.Layout();
        return tree;
    }

    private static void AddBehavior(ProjectTreeHarness tree, string name, params string[] instanceNames)
    {
        BehaviorSave behavior = new BehaviorSave { Name = name };
        behavior.RequiredInstances.AddRange(instanceNames.Select(instance => new BehaviorInstanceSave { Name = instance, BaseType = "Container" }));
        StateSaveCategory looks = new StateSaveCategory { Name = "Looks" };
        looks.States.Add(new StateSave { Name = "On" });
        behavior.Categories.Add(looks);
        tree.Project.Project.Behaviors.Add(behavior);
        tree.Project.Project.BehaviorReferences.Add(new BehaviorReference { Name = name });
    }
}
