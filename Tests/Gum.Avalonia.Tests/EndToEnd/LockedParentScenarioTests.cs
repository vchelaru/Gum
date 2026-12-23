using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>An instance whose Parent is read-only in the Variables tab keeps its parent in the tree too (#9534).</summary>
[Trait("Category", "EndToEnd")]
public class LockedParentScenarioTests
{
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void DroppingOnAnotherInstance_IsRefused_ButReorderingWorks(bool isInstanceLocked)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = AddCard(tree, isInstanceLocked);
        ProjectFileSnapshot start = tree.SnapshotFiles();

        tree.Drag(tree.NodeFor(card.GetInstance("A")!), tree.NodeFor(card.GetInstance("Panel")!)).ShouldBe(DragDropEffects.None);

        ParentOf(card, "A").ShouldBeNull();
        tree.SnapshotFiles().ShouldMatch(start, "a refused drop changes nothing");

        tree.Drag(tree.NodeFor(card.GetInstance("A")!), tree.NodeFor(card.GetInstance("B")!), fraction: 0.9).ShouldBe(DragDropEffects.Move);

        card.Instances.Select(instance => instance.Name).ShouldBe(new[] { "B", "A", "Panel" });
        ParentOf(card, "A").ShouldBeNull();
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void DroppingSeveral_MovesOnlyTheFreeOnes()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = AddCard(tree, isInstanceLocked: true);
        tree.Click(tree.NodeFor(card.GetInstance("A")!));
        tree.Click(tree.NodeFor(card.GetInstance("B")!), RawInputModifiers.Control);

        tree.BeginDrag(tree.NodeFor(card.GetInstance("B")!));
        tree.DropOn(tree.NodeFor(card.GetInstance("Panel")!));

        ParentOf(card, "A").ShouldBeNull();
        ParentOf(card, "B").ShouldBe("Panel");
        tree.AssertOracles();
    }

    [AvaloniaTheory]
    [InlineData("A", false)]
    [InlineData("B", true)]
    public void TheMenu_OffersAParentObject_OnlyWhenParentIsFree(string selected, bool isOffered)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = AddCard(tree, isInstanceLocked: true);
        tree.Click(tree.NodeFor(card.GetInstance(selected)!));

        tree.RightClick(tree.NodeFor(card.GetInstance(selected)!));

        tree.MenuHeaders().Any(header => header.StartsWith("Add parent object")).ShouldBe(isOffered);
    }

    // B's name is free, whatever state is selected.
    [AvaloniaTheory]
    [InlineData("A", false, "A")]
    [InlineData("B", false, "Renamed")]
    [InlineData("B", true, "Renamed")]
    public void F2_RenamesOnlyAnUnlockedInstance(string selected, bool isCategoryStateSelected, string expected)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = AddCard(tree, isInstanceLocked: true);
        InstanceSave instance = card.GetInstance(selected)!;
        StateSave hover = new StateSave { Name = "Hover", ParentContainer = card };
        card.Categories.Add(new StateSaveCategory { Name = "Look", States = { hover } });
        tree.Click(tree.NodeFor(instance));
        if (isCategoryStateSelected)
        {
            tree.Grid.Select(hover);
            tree.Grid.Select(instance);
        }
        if (expected != selected)
        {
            tree.Dialogs.AnswerNextUserString("Renamed");
        }

        tree.Press(Key.F2, PhysicalKey.F2);

        instance.Name.ShouldBe(expected);
    }

    // The name comes from the base.
    [AvaloniaFact]
    public void F2_LeavesAnInheritedInstanceAlone()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = AddCard(tree, isInstanceLocked: true);
        ComponentSave bigCard = tree.Project.AddComponent("BigCard", "Card");
        tree.Project.AddInstance(card, "C", "Container");
        InstanceSave inherited = bigCard.GetInstance("C")!;
        tree.Click(tree.NodeFor(bigCard));
        tree.Grid.Select(inherited);

        tree.Press(Key.F2, PhysicalKey.F2);

        inherited.Name.ShouldBe("C");
    }

    // A is locked, by Locked or by a line in its component; B and Panel are free.
    private static ComponentSave AddCard(ProjectTreeHarness tree, bool isInstanceLocked)
    {
        ComponentSave icon = tree.Project.AddComponent("Icon");
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave locked = tree.Project.AddInstance(card, "A", "Icon");
        tree.Project.AddInstance(card, "B", "Container");
        tree.Project.AddInstance(card, "Panel", "Container");
        locked.Locked = isInstanceLocked;
        if (!isInstanceLocked)
        {
            tree.Project.AddInstance(icon, "Label", "Text");
            icon.GetDefaultStateOrThrow().SetValue("Label.Text", "", "string");
            icon.GetDefaultStateOrThrow().VariableLists.Add(new VariableListSave<string>
            {
                Name = "VariableReferences", Type = "string", Value = new List<string> { "Parent = Label.Text" }
            });
        }
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Click(tree.NodeFor(card));
        return card;
    }

    private static object? ParentOf(ComponentSave card, string name) => card.GetDefaultStateOrThrow().GetValue(name + ".Parent");
}
