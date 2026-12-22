using System.Text.Json;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.ProjectServices.Editing;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9482: a derived component can order the instances it inherits, and Alt+Up/Down, a tree drag and
/// <c>gumcli edit</c> save the same files for the same move.
/// </summary>
[Trait("Category", "EndToEnd")]
public class InheritedReorderScenarioTests
{
    private static readonly string[] CardOrder = { "Back", "Panel", "One", "Two", "Front" };

    private static string[] Names(ElementSave element) => element.Instances.Select(item => item.Name).ToArray();

    // Panel holds One and Two; everything else is at the root.
    private static (ComponentSave Card, ComponentSave BigCard, ComponentSave HugeCard) BuildCards(ProjectTreeHarness tree)
    {
        ComponentSave card = tree.Project.AddComponent("Card");
        foreach (string name in CardOrder)
        {
            tree.Project.AddInstance(card, name, name == "Panel" ? "Container" : "Rectangle");
        }
        card.DefaultState!.SetValue("One.Parent", "Panel", "string");
        card.DefaultState.SetValue("Two.Parent", "Panel", "string");
        ComponentSave bigCard = tree.Project.AddComponent("BigCard", "Card");
        ComponentSave hugeCard = tree.Project.AddComponent("HugeCard", "BigCard");
        IInheritanceSync inheritanceSync = TestAppBuilder.Services.GetRequiredService<IInheritanceSync>();
        inheritanceSync.ReplaceInheritedInstances(bigCard);
        inheritanceSync.ReplaceInheritedInstances(hugeCard);
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        Names(bigCard).ShouldBe(CardOrder);
        Names(hugeCard).ShouldBe(CardOrder);
        return (card, bigCard, hugeCard);
    }

    private static void GumcliMove(ProjectTreeHarness tree, string moved, string position, string anchor)
    {
        IServiceProvider services = TestAppBuilder.Services;
        // The name validator is only for moving states.
        ReorderEditOperations operations = new ReorderEditOperations(
            services.GetRequiredService<IInheritanceSync>(),
            services.GetRequiredService<IStateRemovalLogic>(),
            services.GetRequiredService<ICategoryVariablePropagator>(),
            nameValidator: null!);
        using JsonDocument operation = JsonDocument.Parse(
            $$"""{ "op": "moveInstance", "element": "BigCard", "name": "{{moved}}", "{{position}}": "{{anchor}}" }""");
        operations.MoveInstance(tree.Project.Project, operation.RootElement);
        tree.SaveAll();
        // The operation runs outside the tool, which would reload the project.
        tree.TreeManager.RefreshUi();
    }

    [AvaloniaTheory]
    [InlineData("Back", "after", "Panel", false, new[] { "Panel", "Back", "One", "Two", "Front" })]
    [InlineData("Front", "before", "Panel", false, new[] { "Back", "Front", "Panel", "One", "Two" })]
    [InlineData("One", "after", "Two", false, new[] { "Back", "Panel", "Two", "One", "Front" })]
    [InlineData("Back", "after", "Panel", true, new[] { "Panel", "Back", "One", "Two", "Front" })]
    public void ReorderingAnInheritedInstance_SavesTheSameFiles_ByKey_ByDrag_AndByGumcli(
        string moved, string position, string anchor, bool locked, string[] expected)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave card, ComponentSave bigCard, ComponentSave hugeCard) = BuildCards(tree);
        bigCard.GetInstance(moved)!.Locked = locked;
        tree.SaveAll();
        ProjectFileSnapshot start = tree.SnapshotFiles();
        bool isAfter = position == "after";

        tree.Click(tree.NodeFor(bigCard.GetInstance(moved)!));
        tree.Press(isAfter ? Key.Down : Key.Up, isAfter ? PhysicalKey.ArrowDown : PhysicalKey.ArrowUp, RawInputModifiers.Alt);
        Names(bigCard).ShouldBe(expected);
        Names(hugeCard).ShouldBe(expected);
        ProjectFileSnapshot byKey = tree.SnapshotFiles();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undoing the key should restore the files");

        tree.Drag(tree.NodeFor(bigCard.GetInstance(moved)!), tree.NodeFor(bigCard.GetInstance(anchor)!), isAfter ? 0.9 : 0.1);
        tree.SnapshotFiles().ShouldMatch(byKey, "the drag should save what the key saved");
        tree.AssertOracles();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undoing the drag should restore the files");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(byKey, "redoing the drag should save the order again");
        tree.AssertOracles();
        tree.Undo();

        GumcliMove(tree, moved, position, anchor);
        tree.SnapshotFiles().ShouldMatch(byKey, "gumcli should save what the key saved");

        Names(card).ShouldBe(CardOrder);
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void DraggingAnInheritedInstance_WhileAnotherElementIsSelected_SavesTheElementItIsIn()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave card, ComponentSave bigCard, _) = BuildCards(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        tree.NodeFor(bigCard).IsExpanded = true;
        tree.Click(tree.NodeFor(card));

        tree.Drag(tree.NodeFor(bigCard.GetInstance("Back")!), tree.NodeFor(bigCard.GetInstance("Front")!), 0.9);

        Names(bigCard).ShouldBe(new[] { "Panel", "One", "Two", "Front", "Back" });
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undoing the drag should restore the files");
        tree.AssertOracles();
    }

    [AvaloniaTheory]
    [InlineData("Back", "Panel", 0.5)]
    [InlineData("Back", "One", 0.1)]
    [InlineData("One", "Front", 0.9)]
    [InlineData("One", null, 0.5)]
    public void DraggingAnInheritedInstanceToAnotherParent_IsRefusedWithAMessage(string moved, string? target, double fraction)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (_, ComponentSave bigCard, _) = BuildCards(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);

        tree.Drag(tree.NodeFor(bigCard.GetInstance(moved)!),
            target == null ? tree.NodeFor(bigCard) : tree.NodeFor(bigCard.GetInstance(target)!), fraction);

        tree.Dialogs.Messages.ShouldHaveSingleItem().ShouldContain($"\"{moved}\" cannot be added as a child of");
        tree.SnapshotFiles().ShouldMatch(start, "a refused drag should change nothing");
        tree.AssertOracles();
    }

    [AvaloniaTheory]
    [InlineData("One", "Panel", 0.5)]
    [InlineData("Back", null, 0.5)]
    [InlineData("Back", "Back", 0.9)]
    public void DraggingAnInheritedInstanceToWhereItIs_ChangesNothing_AndShowsNoMessage(string moved, string? target, double fraction)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (_, ComponentSave bigCard, _) = BuildCards(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();

        tree.Drag(tree.NodeFor(bigCard.GetInstance(moved)!),
            target == null ? tree.NodeFor(bigCard) : tree.NodeFor(bigCard.GetInstance(target)!), fraction);

        tree.Dialogs.Messages.ShouldBeEmpty();
        tree.SnapshotFiles().ShouldMatch(start, "nothing moved");
        tree.AssertOracles();
    }
}
