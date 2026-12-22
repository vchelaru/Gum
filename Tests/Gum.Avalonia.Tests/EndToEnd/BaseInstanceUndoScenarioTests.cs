using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.Undo;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9501: deleting, adding or retyping an instance in a base component changes the components that derive from it, at any
/// depth. Undo puts each of those back exactly as it was, its own instance order included.
/// </summary>
[Trait("Category", "EndToEnd")]
public class BaseInstanceUndoScenarioTests
{
    private static readonly string[] CardOrder = { "Back", "Middle", "Front", "Icon" };
    private static readonly string[] BigCardOrder = { "Icon", "Front", "Badge", "Back", "Middle" };
    private static readonly string[] HugeCardOrder = { "Middle", "Front", "Icon", "Back", "Badge" };

    private static string[] Names(ElementSave element) => element.Instances.Select(item => item.Name).ToArray();

    private static string[] Without(string[] order, string[] removed) => order.Except(removed).ToArray();

    private static void SetOrder(ElementSave element, string[] order)
    {
        List<InstanceSave> ordered = order.Select(name => element.GetInstance(name)!).ToList();
        element.Instances.Clear();
        element.Instances.AddRange(ordered);
    }

    // Card <- BigCard <- HugeCard, each in its own order. Icon is Front's child in Card, and Badge, BigCard's own
    // instance, is too. The derived components set values, a category state, an event and a reference on Front.
    private static (ComponentSave Card, ComponentSave BigCard, ComponentSave HugeCard) BuildCards(ProjectTreeHarness tree)
    {
        ComponentSave card = tree.Project.AddComponent("Card");
        foreach (string name in CardOrder)
        {
            tree.Project.AddInstance(card, name, "Rectangle");
        }
        card.GetDefaultStateOrThrow().SetValue("Icon.Parent", "Front", "string");
        card.GetDefaultStateOrThrow().SetValue("Front.Y", 7f, "float");
        TestAppBuilder.Services.GetRequiredService<IExposeVariableService>()
            .ExposeVariable(card.GetInstance("Front")!, "Width", "FrontWidth").Succeeded.ShouldBeTrue();

        ComponentSave bigCard = AddDerived(tree, "BigCard", "Card");
        tree.Project.AddInstance(bigCard, "Badge", "Rectangle");
        bigCard.GetDefaultStateOrThrow().SetValue("Front.X", 12f, "float");
        bigCard.GetDefaultStateOrThrow().SetValue("Front.Width", 33f, "float");
        bigCard.GetDefaultStateOrThrow().SetValue("Badge.Parent", "Front", "string");
        bigCard.GetDefaultStateOrThrow().SetValue("Middle.X", 12f, "float");
        bigCard.GetDefaultStateOrThrow().SetValue("Middle.Y", 7f, "float");
        VariableListSave<string> references = new VariableListSave<string> { Name = "Middle.VariableReferences", Type = "string" };
        references.Value.Add("X = Front.X");
        // Front.Y has a value only in Card.
        references.Value.Add("Y = Front.Y");
        bigCard.GetDefaultStateOrThrow().VariableLists.Add(references);
        bigCard.Events.Add(new EventSave { Name = "Front.Click", Enabled = true });
        StateSaveCategory looks = tree.Project.AddCategory(bigCard, "Looks");
        tree.Project.AddState(bigCard, looks, "Wide").SetValue("Front.Width", 80f, "float");

        ComponentSave hugeCard = AddDerived(tree, "HugeCard", "BigCard");
        hugeCard.GetDefaultStateOrThrow().SetValue("Front.Width", 44f, "float");
        hugeCard.GetDefaultStateOrThrow().SetValue("Front.Y", 9f, "float");

        SetOrder(bigCard, BigCardOrder);
        SetOrder(hugeCard, HugeCardOrder);

        ComponentSave other = tree.Project.AddComponent("Other");
        tree.Project.AddInstance(other, "Front", "Rectangle");
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        // Starts the undo baselines from the scene as it is saved.
        tree.Click(tree.NodeFor(card));
        tree.NodeFor(card).IsExpanded = true;
        return (card, bigCard, hugeCard);
    }

    private static ComponentSave AddDerived(ProjectTreeHarness tree, string name, string baseType)
    {
        ComponentSave derived = tree.Project.AddComponent(name, baseType);
        TestAppBuilder.Services.GetRequiredService<IInheritanceSync>().ReplaceInheritedInstances(derived);
        return derived;
    }

    private static bool Confirm(DeleteOptionsDialogViewModel dialog, bool deleteChildren)
    {
        foreach (DeleteOptionChoiceViewModel choice in dialog.Choices)
        {
            choice.Options[0].IsChecked = !deleteChildren;
            choice.Options[1].IsChecked = deleteChildren;
        }
        return true;
    }

    private static void Delete(ProjectTreeHarness tree, ComponentSave card, string route)
    {
        tree.Click(tree.NodeFor(card.GetInstance("Front")!));
        switch (route)
        {
            case "KeepChildren":
            case "WithChildren":
                tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(dialog => Confirm(dialog, route == "WithChildren"));
                tree.Press(Key.Delete, PhysicalKey.Delete);
                break;
            case "MultiSelect":
                tree.Click(tree.NodeFor(card.GetInstance("Back")!), RawInputModifiers.Control);
                tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(dialog => Confirm(dialog, deleteChildren: false));
                tree.Press(Key.Delete, PhysicalKey.Delete);
                break;
            case "Cut":
                tree.Press(Key.X, PhysicalKey.X, RawInputModifiers.Control);
                break;
            default: throw new ArgumentException(route);
        }
    }

    [AvaloniaTheory]
    [InlineData("KeepChildren", new[] { "Front" })]
    [InlineData("WithChildren", new[] { "Front", "Icon" })]
    [InlineData("MultiSelect", new[] { "Front", "Back" })]
    [InlineData("Cut", new[] { "Front", "Icon" })]
    public void DeleteInTheBase_RemovesFromEveryDerived_AndUndoRestoresEachExactly(string route, string[] removed)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave card, ComponentSave bigCard, ComponentSave hugeCard) = BuildCards(tree);
        string otherFile = Directory.EnumerateFiles(tree.Project.ProjectFolder, "Other.gucx", SearchOption.AllDirectories).Single();
        DateTime untouched = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(otherFile, untouched);
        ProjectFileSnapshot start = tree.SnapshotFiles();

        void ShouldBeDeleted(string when)
        {
            Names(card).ShouldBe(Without(CardOrder, removed), when);
            Names(bigCard).ShouldBe(Without(BigCardOrder, removed), when);
            Names(hugeCard).ShouldBe(Without(HugeCardOrder, removed), when);
        }
        void ShouldBeRestored(string when)
        {
            Names(card).ShouldBe(CardOrder, when);
            Names(bigCard).ShouldBe(BigCardOrder, when);
            Names(hugeCard).ShouldBe(HugeCardOrder, when);
            tree.SnapshotFiles().ShouldMatch(start, when);
        }

        Delete(tree, card, route);
        ShouldBeDeleted("after the delete");
        ProjectFileSnapshot after = tree.SnapshotFiles();

        tree.Undo();
        ShouldBeRestored("after undo");
        tree.Redo();
        ShouldBeDeleted("after redo");
        tree.SnapshotFiles().ShouldMatch(after, "after redo");
        tree.Undo();
        ShouldBeRestored("after the second undo");

        File.GetLastWriteTimeUtc(otherFile).ShouldBe(untouched, "a component that doesn't derive from Card is not saved");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void DeleteAcrossTwoComponents_OneUndoRestoresBothAndTheDerived()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave card, ComponentSave bigCard, ComponentSave hugeCard) = BuildCards(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();

        tree.Click(tree.NodeFor(bigCard.GetInstance("Badge")!));
        tree.Click(tree.NodeFor(card.GetInstance("Front")!), RawInputModifiers.Control);
        tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(dialog => Confirm(dialog, deleteChildren: false));
        tree.Press(Key.Delete, PhysicalKey.Delete);
        Names(card).ShouldBe(new[] { "Back", "Middle", "Icon" });
        Names(bigCard).ShouldBe(new[] { "Icon", "Back", "Middle" });
        Names(hugeCard).ShouldBe(new[] { "Middle", "Icon", "Back" });

        tree.Undo();
        Names(card).ShouldBe(CardOrder);
        tree.SnapshotFiles().ShouldMatch(start, "after undo");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void AddInTheBase_UndoRemovesItFromEveryDerived_AndRedoAddsItWhereItWas()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave card, ComponentSave bigCard, ComponentSave hugeCard) = BuildCards(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();

        tree.Click(tree.NodeFor(card.GetInstance("Front")!));
        tree.Click(tree.NodeFor(card.GetInstance("Back")!), RawInputModifiers.Control);
        tree.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control);
        tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);
        Names(card).Length.ShouldBeGreaterThan(CardOrder.Length);
        string[] bigCardAfter = Names(bigCard);
        string[] hugeCardAfter = Names(hugeCard);
        bigCardAfter.Length.ShouldBeGreaterThan(BigCardOrder.Length);
        ProjectFileSnapshot after = tree.SnapshotFiles();

        tree.Undo();
        Names(bigCard).ShouldBe(BigCardOrder);
        Names(hugeCard).ShouldBe(HugeCardOrder);
        tree.SnapshotFiles().ShouldMatch(start, "after undo");

        tree.Redo();
        Names(bigCard).ShouldBe(bigCardAfter);
        Names(hugeCard).ShouldBe(hugeCardAfter);
        tree.SnapshotFiles().ShouldMatch(after, "after redo");
        tree.AssertOracles();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void DropIntoTheBase_WhileADerivedIsSelected_IsAStepOfTheBase(bool fromPalette)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave card, ComponentSave bigCard, _) = BuildCards(tree);
        ComponentSave other = tree.Project.Project.Components.Single(item => item.Name == "Other");
        ProjectFileSnapshot start = tree.SnapshotFiles();

        tree.Click(tree.NodeFor(bigCard));
        if (fromPalette)
        {
            tree.DropChipOn(ProjectTreeHarness.StandardChipData("Rectangle"), tree.NodeFor(card), 0.5);
        }
        else
        {
            tree.Drag(tree.NodeFor(other), tree.NodeFor(card));
        }
        Names(bigCard).Length.ShouldBe(BigCardOrder.Length + 1);
        HistoryAction step = tree.UndoManager.History.Actions[^1];
        step.Element.ShouldBe(card);
        step.Parts.ShouldNotBeNull().Select(part => part.Element!.Name).ShouldBe(new[] { "BigCard", "HugeCard" }, ignoreOrder: true);

        tree.Undo();
        tree.SelectedState.SelectedElement.ShouldBe(card);
        tree.SnapshotFiles().ShouldMatch(start, "after undo");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void UndoAndRedoOfADelete_TellPluginsAboutTheBaseOnly()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave card, _, _) = BuildCards(tree);
        string journal = Path.Combine(tree.Project.ProjectFolder, "EventExport", "gum_events.json");
        int Rows() => File.ReadAllText(journal).Split("\"TimestampUtc\"").Length - 1;
        Delete(tree, card, "KeepChildren");

        int before = Rows();
        tree.Undo();
        Rows().ShouldBe(before + 1, "one row for Card.Front, none for each derived component");
        tree.Redo();
        Rows().ShouldBe(before + 2);
    }

    [AvaloniaFact]
    public void RetypeInTheBase_UndoRestoresTheTypeInEveryDerived()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave card, _, ComponentSave hugeCard) = BuildCards(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();

        tree.Click(tree.NodeFor(card.GetInstance("Middle")!));
        tree.Grid.PickComboItem("BaseType", "Container");
        hugeCard.GetInstance("Middle")!.BaseType.ShouldBe("Container");
        ProjectFileSnapshot after = tree.SnapshotFiles();

        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "after undo");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(after, "after redo");
        tree.AssertOracles();
    }
}
