using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.Logic;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9482: moving an instance in a base component by any of the tool's routes prints a line to the Output tab for a
/// derived component that had its own order. Undo and redo print none and take the derived components along.
/// </summary>
[Trait("Category", "EndToEnd")]
public class DerivedOrderNoteScenarioTests
{
    private static readonly string[] CardOrder = { "Back", "Middle", "Front" };

    private static MainOutputViewModel Output => TestAppBuilder.Services.GetRequiredService<MainOutputViewModel>();

    private static string Note(string moved) =>
        $"\"BigCard\" had its own instance order. \"{moved}\" was moved to follow \"Card\".";

    private static string[] Names(ElementSave element) => element.Instances.Select(item => item.Name).ToArray();

    private static (ComponentSave Card, ComponentSave BigCard) BuildCards(ProjectTreeHarness tree, params string[] bigCardOrder)
    {
        ComponentSave card = tree.Project.AddComponent("Card");
        ComponentSave bigCard = tree.Project.AddComponent("BigCard", "Card");
        foreach (string name in CardOrder)
        {
            tree.Project.AddInstance(card, name, "Rectangle");
        }
        List<InstanceSave> ordered = bigCardOrder.Select(name => bigCard.GetInstance(name)!).ToList();
        bigCard.Instances.Clear();
        bigCard.Instances.AddRange(ordered);
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.NodeFor(card).IsExpanded = true;
        return (card, bigCard);
    }

    private static void Move(ProjectTreeHarness tree, ComponentSave card, string route, string moved)
    {
        tree.Click(tree.NodeFor(card.GetInstance(moved)!));
        IReorderLogic reorder = TestAppBuilder.Services.GetRequiredService<IReorderLogic>();
        switch (route)
        {
            case "AltUp": tree.Press(Key.Up, PhysicalKey.ArrowUp, RawInputModifiers.Alt); break;
            case "AltDown": tree.Press(Key.Down, PhysicalKey.ArrowDown, RawInputModifiers.Alt); break;
            case "BringToFront": reorder.MoveSelectedInstanceToFront(); break;
            case "SendToBack": reorder.MoveSelectedInstanceToBack(); break;
            case "MoveInFrontOf": reorder.MoveSelectedInstanceInFrontOf(card.GetInstance("Front")!); break;
            case "TreeDrag": tree.Drag(tree.NodeFor(card.GetInstance(moved)!), tree.NodeFor(card.GetInstance("Front")!), 0.9); break;
            default: throw new ArgumentException(route);
        }
    }

    /// <summary>The route, the instance it moves, Card's order after it, and an order of BigCard's own that the move changes.</summary>
    public static TheoryData<string, string, string[], string[]> Routes => new()
    {
        { "AltUp", "Front", new[] { "Back", "Front", "Middle" }, new[] { "Front", "Middle", "Back" } },
        { "AltDown", "Middle", new[] { "Back", "Front", "Middle" }, new[] { "Middle", "Back", "Front" } },
        { "BringToFront", "Back", new[] { "Middle", "Front", "Back" }, new[] { "Back", "Front", "Middle" } },
        { "SendToBack", "Middle", new[] { "Middle", "Back", "Front" }, new[] { "Back", "Front", "Middle" } },
        { "MoveInFrontOf", "Back", new[] { "Middle", "Front", "Back" }, new[] { "Back", "Front", "Middle" } },
        { "TreeDrag", "Back", new[] { "Middle", "Front", "Back" }, new[] { "Back", "Front", "Middle" } },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Routes))]
    public void MoveInTheBase_WhenBigCardHasItsOwnOrder_PrintsTheNoteOnce_AndUndoRestoresThatOrder(string route, string moved, string[] expectedCard, string[] ownOrder)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave card, ComponentSave bigCard) = BuildCards(tree, ownOrder);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        Output.ClearOutputCommand.Execute(null);

        Move(tree, card, route, moved);

        Names(card).ShouldBe(expectedCard);
        string[] bigCardAfter = Names(bigCard);
        bigCardAfter.ShouldNotBe(ownOrder);
        Output.OutputText.Split(Note(moved)).Length.ShouldBe(2, Output.OutputText);
        ProjectFileSnapshot after = tree.SnapshotFiles();

        tree.Undo();
        Names(card).ShouldBe(CardOrder);
        Names(bigCard).ShouldBe(ownOrder);
        tree.SnapshotFiles().ShouldMatch(start, "undo should save BigCard's own order again");

        tree.Redo();
        Names(card).ShouldBe(expectedCard);
        Names(bigCard).ShouldBe(bigCardAfter);
        tree.SnapshotFiles().ShouldMatch(after, "redo should save the moved order again");
        Output.OutputText.Split("had its own instance order").Length.ShouldBe(2, Output.OutputText);
        tree.AssertOracles();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Routes))]
    public void MoveInTheBase_WhenBigCardFollows_MovesIt_ThroughUndoAndRedo_WithoutANote(string route, string moved, string[] expectedCard, string[] _)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave card, ComponentSave bigCard) = BuildCards(tree, CardOrder);
        Output.ClearOutputCommand.Execute(null);

        Move(tree, card, route, moved);
        Names(bigCard).ShouldBe(expectedCard);
        tree.Undo();
        Names(bigCard).ShouldBe(CardOrder);
        tree.Redo();
        Names(bigCard).ShouldBe(expectedCard);

        Output.OutputText.ShouldNotContain("had its own instance order");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void MoveInTheBase_AfterAnUndoneMove_FindsBigCardStillFollowing()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave card, ComponentSave bigCard) = BuildCards(tree, CardOrder);
        Output.ClearOutputCommand.Execute(null);

        Move(tree, card, "AltUp", "Front");
        tree.Undo();
        Move(tree, card, "AltDown", "Back");

        Names(bigCard).ShouldBe(new[] { "Middle", "Back", "Front" });
        Output.OutputText.ShouldNotContain("had its own instance order");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void UndoAndRedo_StepThroughMovesInTheBaseAndInADerivedComponent_AtEveryLevel()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave card, ComponentSave bigCard) = BuildCards(tree, CardOrder);
        ComponentSave hugeCard = tree.Project.AddComponent("HugeCard", "BigCard");
        TestAppBuilder.Services.GetRequiredService<IInheritanceSync>().ReplaceInheritedInstances(hugeCard);
        tree.SaveAll();
        Names(hugeCard).ShouldBe(CardOrder);
        List<(string[] Card, string[] BigCard, string[] HugeCard, ProjectFileSnapshot Files)> steps = new();
        void Record() => steps.Add((Names(card), Names(bigCard), Names(hugeCard), tree.SnapshotFiles()));
        void ShouldBeAt(int step)
        {
            Names(card).ShouldBe(steps[step].Card);
            Names(bigCard).ShouldBe(steps[step].BigCard);
            Names(hugeCard).ShouldBe(steps[step].HugeCard);
            tree.SnapshotFiles().ShouldMatch(steps[step].Files, $"the files should be as after move {step}");
        }

        Record();
        Move(tree, card, "AltUp", "Front");
        Record();
        tree.NodeFor(bigCard).IsExpanded = true;
        Move(tree, bigCard, "BringToFront", "Back");
        Record();
        Move(tree, card, "AltUp", "Front");
        Record();
        steps[3].Card.ShouldBe(new[] { "Front", "Back", "Middle" });
        steps[2].HugeCard.ShouldBe(new[] { "Front", "Middle", "Back" });

        for (int step = 2; step >= 0; step--)
        {
            tree.Undo();
            ShouldBeAt(step);
        }
        for (int step = 1; step <= 3; step++)
        {
            tree.Redo();
            ShouldBeAt(step);
        }
        tree.AssertOracles();
    }
}
