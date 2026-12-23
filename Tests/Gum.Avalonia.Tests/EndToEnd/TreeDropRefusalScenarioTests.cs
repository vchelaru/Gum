using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Presentation.Tests;
using Gum.ProjectServices.Editing;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A tree drop the tool refuses leaves the tree, the selection, the files and the undo history as they
/// were (#9547), and a drop on a behavior gives the instance a free name (#9543).
/// </summary>
[Trait("Category", "EndToEnd")]
public class TreeDropRefusalScenarioTests
{
    [AvaloniaFact]
    public void DroppingTheSameInstanceOnABehaviorTwice_NamesTheSecondOneUniquely()
    {
        using ProjectTreeHarness tree = CreateProject();
        BehaviorSave behavior = new BehaviorSave { Name = "Clickable" };
        tree.Project.Project.Behaviors.Add(behavior);
        tree.Project.Project.BehaviorReferences.Add(new BehaviorReference { Name = "Clickable" });
        Refresh(tree);
        InstanceSave front = Card(tree).GetInstance("Front")!;
        int steps = tree.UndoManager.History.Actions.Count;

        tree.Drag(tree.NodeFor(front), tree.NodeFor(behavior));
        ProjectFileSnapshot afterFirst = tree.SnapshotFiles();
        tree.Drag(tree.NodeFor(front), tree.NodeFor(behavior));

        behavior.RequiredInstances.Select(instance => instance.Name).ShouldBe(new[] { "Front", "Front1" });
        tree.ChildTexts(tree.NodeFor(behavior)).ShouldBe(new[] { "Front", "Front1" });
        tree.UndoManager.History.Actions.Count.ShouldBe(steps + 2);
        ProjectFileSnapshot afterSecond = tree.SnapshotFiles();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(afterFirst, "undo removes only the second drop");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(afterSecond, "redo adds it back under the same name");
        tree.AssertOracles();
    }

    // 0.5 drops into the row, 0.1 before it and 0.9 after it.
    [AvaloniaTheory]
    [InlineData("Front", "Back", 0.5)]
    [InlineData("Front", "Kid", 0.1)]
    [InlineData("Front", "Kid", 0.9)]
    [InlineData("Last", "Back", 0.5)]
    public void DropRefusedByContainedType_ChangesNothing(string dragged, string target, double fraction)
    {
        using ProjectTreeHarness tree = CreateProject();
        int output = tree.OutputWritten.Length;
        using CapturedToolLog log = new CapturedToolLog();

        DropShouldChangeNothing(tree, Card(tree).GetInstance(dragged)!, Card(tree).GetInstance(target)!, fraction);

        log.Lines("tree.drop").ShouldContain(line => line.Contains("refused: ") && line.Contains("type restriction of Sprite"));
        tree.OutputWritten.Substring(output).ShouldContain("type restriction of Sprite");
    }

    // The restriction is read from the default state, where Parent is written, not from the state being shown.
    [AvaloniaFact]
    public void DropRefusedByContainedType_WithACategoryStateSelected_ChangesNothing()
    {
        using ProjectTreeHarness tree = CreateProject();
        StateSaveCategory looks = tree.Project.AddCategory(Card(tree), "Looks");
        StateSave on = tree.Project.AddState(Card(tree), looks, "On");
        Refresh(tree);
        _ = tree.Grid;
        tree.Grid.Select(Card(tree).GetInstance("Front")!);
        tree.Grid.Select(on);

        DropShouldChangeNothing(tree, Card(tree).GetInstance("Front")!, Card(tree).GetInstance("Back")!, 0.5, clickFirst: false);

        on.Variables.ShouldBeEmpty();
    }

    [AvaloniaFact]
    public void DropRefusedByContainedType_OfOneOfTwoInstances_MovesOnlyTheAllowedOne()
    {
        using ProjectTreeHarness tree = CreateProject();
        ComponentSave card = Card(tree);
        tree.Click(tree.NodeFor(card.GetInstance("Front")!));
        tree.Click(tree.NodeFor(card.GetInstance("Hero")!), RawInputModifiers.Control);

        tree.Drag(tree.NodeFor(card.GetInstance("Hero")!), tree.NodeFor(card.GetInstance("Back")!));

        Names(card).ShouldBe(new[] { "Front", "Back", "Kid", "Hero", "Middle", "Last" });
        card.GetDefaultStateOrThrow().GetValue("Hero.Parent").ShouldBe("Back");
        card.GetDefaultStateOrThrow().GetVariableSave("Front.Parent").ShouldBeNull();
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void DroppingAnInstanceWhoseTypeInheritsFromTheContainedType_IsAllowed()
    {
        using ProjectTreeHarness tree = CreateProject();
        tree.Project.AddComponent("FancySprite", "Sprite");
        ComponentSave card = Card(tree);
        InstanceSave fancy = tree.Project.AddInstance(card, "Fancy", "FancySprite");
        Refresh(tree);

        tree.Drag(tree.NodeFor(fancy), tree.NodeFor(card.GetInstance("Back")!));

        card.GetDefaultStateOrThrow().GetValue("Fancy.Parent").ShouldBe("Back");
        tree.AssertOracles();
    }

    [AvaloniaTheory]
    [InlineData("Middle")]
    [InlineData("Last")]
    public void DropRefusedByAContainedTypeOfAnotherElement_ChangesNothing(string dragged)
    {
        using ProjectTreeHarness tree = CreateProject();
        ComponentSave panel = tree.Project.AddComponent("Panel");
        InstanceSave slot = tree.Project.AddInstance(panel, "Slot", "Container");
        panel.GetDefaultStateOrThrow().SetValue("Slot.ContainedType", "Sprite", "string");
        Refresh(tree);

        DropShouldChangeNothing(tree, Card(tree).GetInstance(dragged)!, slot, 0.5);
    }

    [AvaloniaFact]
    public void DroppingAStandardsChip_RefusedByContainedType_ChangesNothing()
    {
        using ProjectTreeHarness tree = CreateProject();
        ComponentSave card = Card(tree);
        tree.Click(tree.NodeFor(card.GetInstance("Front")!));
        Before before = Take(tree);
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);

        tree.DropChipOn(ProjectTreeHarness.StandardChipData("Text"), tree.NodeFor(card.GetInstance("Back")!), fraction: 0.5);

        before.ShouldStillHold(tree);
        tree.Dialogs.Messages.ShouldContain(message => message.Contains("type restriction of Sprite"));
    }

    [AvaloniaTheory]
    [InlineData(0.5)]
    [InlineData(0.1)]
    public void DropRefusedByACircularParent_ChangesNothing(double fraction)
    {
        using ProjectTreeHarness tree = CreateProject();
        ComponentSave card = Card(tree);
        StateSave state = card.GetDefaultStateOrThrow();
        state.SetValue("Middle.Parent", "Front", "string");
        state.SetValue("Last.Parent", "Middle", "string");
        Refresh(tree);
        tree.UndoManager.RecordState();
        using CapturedToolLog log = new CapturedToolLog();

        DropShouldChangeNothing(tree, card.GetInstance("Front")!, card.GetInstance(fraction == 0.5 ? "Middle" : "Last")!, fraction);

        log.Lines("tree.drop").ShouldContain(line => line.Contains("refused: the tree takes no \"Front\""));
    }

    // The code output plugin puts the old parent back after Parent is set.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void DropRefusedByAPlugin_ChangesNothing(bool selectCategoryState)
    {
        using ProjectTreeHarness tree = CreateProject();
        InstanceSave entry = tree.Project.AddInstance(Card(tree), "Entry", "Container");
        Card(tree).GetDefaultStateOrThrow().SetValue("Entry.IsXamarinFormsControl", true, "bool");
        StateSave on = tree.Project.AddState(Card(tree), tree.Project.AddCategory(Card(tree), "Looks"), "On");
        Refresh(tree);
        tree.Click(tree.NodeFor(entry));
        if (selectCategoryState)
        {
            tree.Grid.Select(on);
        }
        tree.UndoManager.RecordState();
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        using CapturedToolLog log = new CapturedToolLog();

        DropShouldChangeNothing(tree, entry, Card(tree).GetInstance("Front")!, 0.5, clickFirst: false);

        tree.Dialogs.Messages.ShouldContain(message => message.Contains("Can't add \"Entry\" to parent \"Front\""));
        log.Lines("tree.drop").ShouldContain(line => line.Contains("refused: "));
    }

    [AvaloniaFact]
    public void RefusedDrop_LeavesTheOrderOfAnInheritingComponentAlone()
    {
        using ProjectTreeHarness tree = CreateProject();
        ComponentSave bigCard = tree.Project.AddComponent("BigCard", "Card");
        TestAppBuilder.Services.GetRequiredService<IInheritanceSync>().ReplaceInheritedInstances(bigCard);
        Refresh(tree);
        string[] order = Names(bigCard);
        order.Length.ShouldBe(6);

        DropShouldChangeNothing(tree, Card(tree).GetInstance("Last")!, Card(tree).GetInstance("Back")!, 0.5);

        Names(bigCard).ShouldBe(order);
    }

    // The Variables tab sets Parent through the same rule. Stored first: the row's own value before the edit.
    [AvaloniaTheory]
    [InlineData("nothing", false)]
    [InlineData("null", false)]
    [InlineData("Middle", false)]
    [InlineData("nothing", true)]
    public void PickingAParentThatContainedTypeRefuses_ChangesNothing(string stored, bool selectCategoryState)
    {
        using ProjectTreeHarness tree = CreateProject();
        ComponentSave card = Card(tree);
        StateSaveCategory looks = tree.Project.AddCategory(card, "Looks");
        StateSave on = tree.Project.AddState(card, looks, "On");
        StateSave off = tree.Project.AddState(card, looks, "Off");
        if (stored != "nothing")
        {
            card.GetDefaultStateOrThrow().SetValue("Front.Parent", stored == "null" ? null : stored, "string");
        }
        Refresh(tree);
        PickRefusedParent(tree, selectCategoryState ? on : null, "Back");

        on.Variables.ShouldBeEmpty();
        off.Variables.ShouldBeEmpty();
        tree.OutputWritten.ShouldContain("type restriction of Sprite");
    }

    [AvaloniaFact]
    public void PickingACircularParent_ChangesNothing()
    {
        using ProjectTreeHarness tree = CreateProject();
        Card(tree).GetDefaultStateOrThrow().SetValue("Middle.Parent", "Front", "string");
        Refresh(tree);
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);

        PickRefusedParent(tree, null, "Middle");
    }

    [AvaloniaFact]
    public void PickingAParentThatAPluginRefuses_ChangesNothing()
    {
        using ProjectTreeHarness tree = CreateProject();
        Card(tree).GetDefaultStateOrThrow().SetValue("Front.IsXamarinFormsControl", true, "bool");
        Refresh(tree);
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);

        PickRefusedParent(tree, null, "Middle");
    }

    [AvaloniaFact]
    public void PickingAParentThatContainedTypeRefuses_ForOneOfTwoInstances_ChangesOnlyTheOther()
    {
        using ProjectTreeHarness tree = CreateProject();
        ComponentSave card = Card(tree);
        tree.Grid.Select(card.GetInstance("Front")!, card.GetInstance("Hero")!);
        int steps = tree.UndoManager.History.Actions.Count;

        tree.Grid.PickComboItem("Parent", "Back");

        card.GetDefaultStateOrThrow().GetVariableSave("Front.Parent").ShouldBeNull();
        card.GetDefaultStateOrThrow().GetValue("Hero.Parent").ShouldBe("Back");
        tree.NodeFor(card.GetInstance("Front")!).Parent.ShouldBe(tree.NodeFor(card));
        tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
        tree.AssertOracles();
    }

    private static void PickRefusedParent(ProjectTreeHarness tree, StateSave? state, string parent)
    {
        tree.Grid.Select(Card(tree).GetInstance("Front")!);
        if (state != null)
        {
            tree.Grid.Select(state);
        }
        tree.UndoManager.RecordState();
        Before before = Take(tree);
        using CapturedToolLog log = new CapturedToolLog();

        tree.Grid.PickComboItem("Parent", parent);

        before.ShouldStillHold(tree);
        log.Lines("edit.parent").ShouldHaveSingleItem().ShouldContain("Front.Parent refused");
    }

    // Dropping before an instance of another component adds the copy at that place, not at the end.
    [AvaloniaFact]
    public void DroppingBeforeAnInstanceOfAnotherElement_SavesAndShowsTheOrder()
    {
        using ProjectTreeHarness tree = CreateProject();
        ComponentSave panel = tree.Project.AddComponent("Panel");
        InstanceSave holder = tree.Project.AddInstance(panel, "Holder", "Container");
        InstanceSave inner = tree.Project.AddInstance(panel, "InnerKid", "Sprite");
        panel.GetDefaultStateOrThrow().SetValue("InnerKid.Parent", "Holder", "string");
        Refresh(tree);
        tree.Click(tree.NodeFor(Card(tree).GetInstance("Front")!));
        tree.UndoManager.RecordState();
        ProjectFileSnapshot start = tree.SnapshotFiles();

        tree.Drag(tree.NodeFor(Card(tree).GetInstance("Front")!), tree.NodeFor(inner), 0.1);

        Names(panel).ShouldBe(new[] { "Holder", "Front", "InnerKid" });
        tree.ChildTexts(tree.NodeFor(holder)).ShouldBe(new[] { "Front", "InnerKid" });
        ProjectFileSnapshot after = tree.SnapshotFiles();
        tree.SaveAll();
        tree.SnapshotFiles().ShouldMatch(after, "the drop saved the new order");
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "undone");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(after, "redone");
        tree.AssertOracles();
    }

    // Host's children go into its Default Slot; Contained Type counts on Host and on the slot instance itself.
    [AvaloniaTheory]
    [InlineData("Host", false)]
    [InlineData("Host", true)]
    [InlineData("Slot", false)]
    [InlineData("Slot", true)]
    public void DropIntoADefaultSlot_RefusedByContainedType_ChangesNothing(string restricted, bool isChip)
    {
        using ProjectTreeHarness tree = CreateProjectWithSlot(restricted);
        InstanceSave host = Card(tree).GetInstance("Host")!;

        if (isChip)
        {
            tree.Click(tree.NodeFor(Card(tree).GetInstance("Front")!));
            Before before = Take(tree);
            tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);

            tree.DropChipOn(ProjectTreeHarness.StandardChipData("Text"), tree.NodeFor(host), fraction: 0.5);

            before.ShouldStillHold(tree);
            tree.Dialogs.Messages.ShouldContain(message => message.Contains("type restriction of Sprite"));
        }
        else
        {
            DropShouldChangeNothing(tree, Card(tree).GetInstance("Front")!, host, 0.5);
        }
    }

    [AvaloniaFact]
    public void DropIntoADefaultSlot_OfTheContainedType_IsAllowed()
    {
        using ProjectTreeHarness tree = CreateProjectWithSlot("Host");

        tree.Drag(tree.NodeFor(Card(tree).GetInstance("Hero")!), tree.NodeFor(Card(tree).GetInstance("Host")!));

        Card(tree).GetDefaultStateOrThrow().GetValue("Hero.Parent").ShouldBe("Host.Slot");
        tree.AssertOracles();
    }

    private static ProjectTreeHarness CreateProjectWithSlot(string restricted)
    {
        ProjectTreeHarness tree = CreateProject();
        ComponentSave box = tree.Project.AddComponent("Box");
        tree.Project.AddInstance(box, "Slot", "Container");
        box.GetDefaultStateOrThrow().SetValue("DefaultChildContainer", "Slot", "string");
        tree.Project.AddInstance(Card(tree), "Host", "Box");
        ElementSave owner = restricted == "Host" ? Card(tree) : box;
        owner.GetDefaultStateOrThrow().SetValue(restricted + ".ContainedType", "Sprite", "string");
        Refresh(tree);
        tree.SelectedState.SelectedElement = Card(tree);
        tree.UndoManager.RecordState();
        return tree;
    }

    private sealed record Before(ProjectFileSnapshot Files, string[] Order, List<string> Rows, List<string> Selected, string? Element, int Steps)
    {
        public void ShouldStillHold(ProjectTreeHarness tree)
        {
            Names(Card(tree)).ShouldBe(Order, "instances");
            TreeRows(tree).ShouldBe(Rows, "tree");
            SelectedNames(tree).ShouldBe(Selected, "selection");
            tree.SelectedState.SelectedElement?.Name.ShouldBe(Element, "selected element");
            tree.SnapshotFiles().ShouldMatch(Files, "a refused drop writes nothing");
            tree.UndoManager.History.Actions.Count.ShouldBe(Steps, "undo steps");
            // Written again from memory: nothing of the drop is left there for a later save.
            tree.SaveAll();
            tree.SnapshotFiles().ShouldMatch(Files, "a refused drop leaves nothing in memory");
            tree.AssertOracles();
        }
    }

    private static Before Take(ProjectTreeHarness tree) => new Before(tree.SnapshotFiles(), Names(Card(tree)), TreeRows(tree),
        SelectedNames(tree), tree.SelectedState.SelectedElement?.Name, tree.UndoManager.History.Actions.Count);

    private static void DropShouldChangeNothing(ProjectTreeHarness tree, InstanceSave dragged, InstanceSave target, double fraction, bool clickFirst = true)
    {
        if (clickFirst)
        {
            tree.Click(tree.NodeFor(dragged));
        }
        Before before = Take(tree);

        tree.Drag(tree.NodeFor(dragged), tree.NodeFor(target), fraction);

        before.ShouldStillHold(tree);
    }

    private static List<string> SelectedNames(ProjectTreeHarness tree) =>
        tree.SelectedState.SelectedInstances.Select(instance => instance.Name).ToList();

    private static List<string> TreeRows(ProjectTreeHarness tree) =>
        tree.RootNode("Components").SelfAndDescendants().Select(node => node.Parent?.Text + "/" + node.Text).ToList();

    private static string[] Names(ElementSave element) => element.Instances.Select(instance => instance.Name).ToArray();

    private static ComponentSave Card(ProjectTreeHarness tree) => tree.Project.Project.Components.Single(item => item.Name == "Card");

    // Back takes only Sprites and holds Kid.
    private static ProjectTreeHarness CreateProject()
    {
        ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        tree.Project.AddInstance(card, "Front", "Container");
        tree.Project.AddInstance(card, "Hero", "Sprite");
        tree.Project.AddInstance(card, "Back", "Container");
        tree.Project.AddInstance(card, "Kid", "Sprite");
        tree.Project.AddInstance(card, "Middle", "Container");
        tree.Project.AddInstance(card, "Last", "Container");
        card.GetDefaultStateOrThrow().SetValue("Back.ContainedType", "Sprite", "string");
        card.GetDefaultStateOrThrow().SetValue("Kid.Parent", "Back", "string");
        Refresh(tree);
        // The lines above write the state directly; the undo baseline has to include them.
        tree.UndoManager.RecordState();
        return tree;
    }

    private static void Refresh(ProjectTreeHarness tree)
    {
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Input.Layout();
    }
}
