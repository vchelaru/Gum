using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.Logic;
using Gum.Managers;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9482: moving an instance in a base component by any of the tool's routes prints a line to the Output tab for a
/// derived component that had its own order, and undo and redo print none.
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

    /// <summary>The route, the instance it moves, and Card's order after it; BigCard's own order is one that move changes.</summary>
    public static TheoryData<string, string, string[], string[]> Routes => new()
    {
        { "AltUp", "Front", new[] { "Back", "Front", "Middle" }, new[] { "Front", "Middle", "Back" } },
        { "AltDown", "Middle", new[] { "Back", "Front", "Middle" }, new[] { "Middle", "Back", "Front" } },
        { "BringToFront", "Back", new[] { "Middle", "Front", "Back" }, new[] { "Back", "Front", "Middle" } },
        { "SendToBack", "Middle", new[] { "Middle", "Back", "Front" }, new[] { "Back", "Front", "Middle" } },
        { "MoveInFrontOf", "Back", new[] { "Middle", "Back", "Front" }, new[] { "Back", "Front", "Middle" } },
        { "TreeDrag", "Back", new[] { "Middle", "Front", "Back" }, new[] { "Back", "Front", "Middle" } },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Routes))]
    public void MovingAnInstanceInTheBase_PrintsTheNoteOnce_AndUndoAndRedoPrintNone(string route, string moved, string[] expectedCard, string[] bigCardBefore)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave card, ComponentSave bigCard) = BuildCards(tree, bigCardBefore);
        tree.Click(tree.NodeFor(card.GetInstance(moved)!));
        Output.ClearOutputCommand.Execute(null);

        IReorderLogic reorder = TestAppBuilder.Services.GetRequiredService<IReorderLogic>();
        switch (route)
        {
            case "AltUp": tree.Press(Key.Up, PhysicalKey.ArrowUp, RawInputModifiers.Alt); break;
            case "AltDown": tree.Press(Key.Down, PhysicalKey.ArrowDown, RawInputModifiers.Alt); break;
            case "BringToFront": reorder.MoveSelectedInstanceToFront(); break;
            case "SendToBack": reorder.MoveSelectedInstanceToBack(); break;
            case "MoveInFrontOf": reorder.MoveSelectedInstanceInFrontOf(card.GetInstance("Middle")!); break;
            case "TreeDrag": tree.Drag(tree.NodeFor(card.GetInstance(moved)!), tree.NodeFor(card.GetInstance("Front")!), 0.9); break;
        }

        Names(card).ShouldBe(expectedCard);
        Names(bigCard).ShouldNotBe(bigCardBefore);
        Output.OutputText.Split(Note(moved)).Length.ShouldBe(2, Output.OutputText);

        tree.Undo();
        Names(card).ShouldBe(CardOrder);
        tree.Redo();
        Names(card).ShouldBe(expectedCard);
        Output.OutputText.Split("had its own instance order").Length.ShouldBe(2, Output.OutputText);
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void MoveInFrontOf_InTheBase_MovesTheInstanceInAFollowingComponent_WithoutANote()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave card, ComponentSave bigCard) = BuildCards(tree, CardOrder);
        tree.Click(tree.NodeFor(card.GetInstance("Back")!));
        Output.ClearOutputCommand.Execute(null);

        TestAppBuilder.Services.GetRequiredService<IReorderLogic>().MoveSelectedInstanceInFrontOf(card.GetInstance("Front")!);

        Names(bigCard).ShouldBe(new[] { "Middle", "Front", "Back" });
        Output.OutputText.ShouldNotContain("had its own instance order");
        tree.AssertOracles();
    }
}
