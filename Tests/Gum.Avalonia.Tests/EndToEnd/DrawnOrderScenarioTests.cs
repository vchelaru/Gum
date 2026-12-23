using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.Wireframe;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9615: the tree lists the drawn order, and Alt+Up/Down and a
/// tree drag move past the neighbor the tree shows or are refused.
/// </summary>
[Trait("Category", "EndToEnd")]
public class DrawnOrderScenarioTests
{
    // Page: Box(Label Second) Host(Inside) Tail. PageDerived takes Label and Second out of Box, and PageBelow inherits that.
    private static (ComponentSave Derived, ComponentSave Below) BuildPages(ProjectTreeHarness tree)
    {
        ComponentSave page = tree.Project.AddComponent("Page");
        foreach (string name in new[] { "Box", "Label", "Second", "Host", "Inside", "Tail" })
        {
            tree.Project.AddInstance(page, name, name is "Box" or "Host" ? "Container" : "Rectangle");
        }
        page.DefaultState!.SetValue("Label.Parent", "Box", "string");
        page.DefaultState.SetValue("Second.Parent", "Box", "string");
        page.DefaultState.SetValue("Inside.Parent", "Host", "string");
        ComponentSave derived = tree.Project.AddComponent("PageDerived", "Page");
        ComponentSave below = tree.Project.AddComponent("PageBelow", "PageDerived");
        IInheritanceSync inheritanceSync = TestAppBuilder.Services.GetRequiredService<IInheritanceSync>();
        inheritanceSync.ReplaceInheritedInstances(derived);
        inheritanceSync.ReplaceInheritedInstances(below);
        derived.DefaultState!.SetValue("Label.Parent", "", "string");
        derived.DefaultState.SetValue("Second.Parent", "", "string");
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.NodeFor(derived).IsExpanded = true;
        return (derived, below);
    }

    private static string Shown(ProjectTreeHarness tree, ElementSave element) => string.Join(" ", tree.ChildTexts(tree.NodeFor(element)));

    private static void ShouldShowTheDrawnOrder(ProjectTreeHarness tree, ElementSave element, string expected)
    {
        Shown(tree, element).ShouldBe(expected);
        GraphicalUiElement built = ProjectOracles.BuildAsTheCanvasDoes(element);
        string.Join(" ", built.Children.Select(child => child.Name)).ShouldBe(expected, "the canvas");
    }

    private static void PressUp(ProjectTreeHarness tree) => tree.Press(Key.Up, PhysicalKey.ArrowUp, RawInputModifiers.Alt);

    private static void PressDown(ProjectTreeHarness tree) => tree.Press(Key.Down, PhysicalKey.ArrowDown, RawInputModifiers.Alt);

    [AvaloniaFact]
    public void ReorderingByKeyAndDrag_MovesPastTheNeighborTheTreeShows_ThroughUndoRedoAndAReload()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave derived, ComponentSave below) = BuildPages(tree);
        ShouldShowTheDrawnOrder(tree, derived, "Box Host Tail Label Second");
        ShouldShowTheDrawnOrder(tree, below, "Box Host Tail Label Second");
        ProjectFileSnapshot start = tree.SnapshotFiles();

        tree.Click(tree.NodeFor(derived.GetInstance("Second")!));
        PressUp(tree);
        ShouldShowTheDrawnOrder(tree, derived, "Box Host Tail Second Label");
        ShouldShowTheDrawnOrder(tree, below, "Box Host Tail Second Label");
        ProjectFileSnapshot byKey = tree.SnapshotFiles();
        tree.Undo();
        ShouldShowTheDrawnOrder(tree, derived, "Box Host Tail Label Second");
        tree.SnapshotFiles().ShouldMatch(start, "undoing the key should restore the files");

        tree.Drag(tree.NodeFor(derived.GetInstance("Second")!), tree.NodeFor(derived.GetInstance("Label")!), 0.1);
        tree.SnapshotFiles().ShouldMatch(byKey, "the drag should save what the key saved");
        tree.Undo();
        tree.Redo();
        ShouldShowTheDrawnOrder(tree, derived, "Box Host Tail Second Label");

        tree.Click(tree.NodeFor(derived.GetInstance("Box")!));
        PressDown(tree);
        ShouldShowTheDrawnOrder(tree, derived, "Host Box Tail Second Label");

        tree.Project.SaveAndReload();
        ComponentSave reloaded = tree.Project.Project.Components.Single(item => item.Name == "PageDerived");
        ShouldShowTheDrawnOrder(tree, reloaded, "Host Box Tail Second Label");
    }

    [AvaloniaTheory]
    [InlineData("key")]
    [InlineData("drag")]
    public void AMoveTheListCannotGive_SaysWhy_AndChangesNoFileNoHistoryAndNoSelection(string route)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave derived, _) = BuildPages(tree);
        InstanceSave label = derived.GetInstance("Label")!;
        tree.Click(tree.NodeFor(label));
        ProjectFileSnapshot start = tree.SnapshotFiles();
        int undoIndex = tree.UndoManager.History.UndoIndex;
        MainOutputViewModel output = TestAppBuilder.Services.GetRequiredService<MainOutputViewModel>();
        output.ClearOutputCommand.Execute(null);

        if (route == "key")
        {
            PressUp(tree);
        }
        else
        {
            tree.Drag(tree.NodeFor(label), tree.NodeFor(derived.GetInstance("Tail")!), 0.1);
        }

        output.OutputText.ShouldContain("\"Label\" cannot be moved behind \"Tail\" in \"PageDerived\".");
        output.OutputText.ShouldContain("To order them, clear \"Label\"'s Parent in \"Page\".");
        tree.SnapshotFiles().ShouldMatch(start, "a refused move should change nothing");
        tree.UndoManager.History.UndoIndex.ShouldBe(undoIndex);
        tree.SelectedState.SelectedInstance.ShouldBe(label);
        ShouldShowTheDrawnOrder(tree, derived, "Box Host Tail Label Second");
    }

    // Card: Box(Label More) Tail. BigCard adds Own in Box and Free at the root, and moves no inherited instance.
    private static ComponentSave BuildCards(ProjectTreeHarness tree)
    {
        ComponentSave card = tree.Project.AddComponent("Card");
        foreach (string name in new[] { "Box", "Label", "More", "Tail" })
        {
            tree.Project.AddInstance(card, name, name == "Box" ? "Container" : "Rectangle");
        }
        card.DefaultState!.SetValue("Label.Parent", "Box", "string");
        card.DefaultState.SetValue("More.Parent", "Box", "string");
        ComponentSave bigCard = tree.Project.AddComponent("BigCard", "Card");
        TestAppBuilder.Services.GetRequiredService<IInheritanceSync>().ReplaceInheritedInstances(bigCard);
        tree.Project.AddInstance(bigCard, "Own", "Rectangle");
        tree.Project.AddInstance(bigCard, "Free", "Rectangle");
        bigCard.DefaultState!.SetValue("Own.Parent", "Box", "string");
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.NodeFor(bigCard).IsExpanded = true;
        tree.NodeFor(bigCard.GetInstance("Box")!).IsExpanded = true;
        // Adding an instance selects it. Selecting another element makes the next selection start undo from these files.
        tree.Click(tree.NodeFor(card));
        return bigCard;
    }

    [AvaloniaFact]
    public void AltUp_OnAnOwnInstanceAfterAnInheritedOne_IsRefused_WhenNoInheritedInstanceMoves()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave bigCard = BuildCards(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        tree.Click(tree.NodeFor(bigCard.GetInstance("Own")!));

        PressUp(tree);

        tree.SnapshotFiles().ShouldMatch(start, "a refused move should change nothing");
        tree.ChildTexts(tree.NodeFor(bigCard.GetInstance("Box")!)).ShouldBe(new[] { "Label", "More", "Own" });
        ShouldShowTheDrawnOrderEverywhere(tree, bigCard, "Box");
    }

    [AvaloniaFact]
    public void DragIntoAnotherParent_AtAPlaceTheListCannotGive_KeepsTheParent_AsOneUndoStep()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave bigCard = BuildCards(tree);
        InstanceSave free = bigCard.GetInstance("Free")!;
        tree.Click(tree.NodeFor(free));
        ProjectFileSnapshot start = tree.SnapshotFiles();
        int undoIndex = tree.UndoManager.History.UndoIndex;
        MainOutputViewModel output = TestAppBuilder.Services.GetRequiredService<MainOutputViewModel>();
        output.ClearOutputCommand.Execute(null);

        tree.Drag(tree.NodeFor(free), tree.NodeFor(bigCard.GetInstance("Label")!), 0.1);

        output.OutputText.ShouldContain("\"Free\" cannot be moved behind");
        bigCard.DefaultState!.GetValue("Free.Parent").ShouldBe("Box");
        tree.ChildTexts(tree.NodeFor(bigCard.GetInstance("Box")!)).ShouldBe(new[] { "Label", "More", "Own", "Free" });
        ShouldShowTheDrawnOrderEverywhere(tree, bigCard, "Box");
        tree.UndoManager.History.UndoIndex.ShouldBe(undoIndex + 1);
        ProjectFileSnapshot dropped = tree.SnapshotFiles();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "one undo should restore the files");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(dropped, "redo should save the drop again");
    }

    [AvaloniaTheory]
    [InlineData("chip")]
    [InlineData("instance")]
    public void DroppingSomethingNew_AtAPlaceTheListCannotGive_AddsItLast_AndSaysWhy_AsOneUndoStep(string dropped)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave other = tree.Project.AddComponent("Other");
        tree.Project.AddInstance(other, "Sprite0", "Sprite");
        ComponentSave bigCard = BuildCards(tree);
        tree.NodeFor(other).IsExpanded = true;
        tree.Click(tree.NodeFor(bigCard));
        ProjectFileSnapshot start = tree.SnapshotFiles();
        MainOutputViewModel output = TestAppBuilder.Services.GetRequiredService<MainOutputViewModel>();
        output.ClearOutputCommand.Execute(null);
        List<string> namesBefore = bigCard.Instances.Select(item => item.Name).ToList();

        void DropAt(string target, double fraction)
        {
            GumTreeNode node = tree.NodeFor(bigCard.GetInstance(target)!);
            if (dropped == "chip")
            {
                tree.DropChipOn(ProjectTreeHarness.StandardChipData("Sprite"), node, fraction);
            }
            else
            {
                tree.Drag(tree.NodeFor(other.GetInstance("Sprite0")!), node, fraction);
            }
        }
        DropAt("Label", 0.1);

        string added = bigCard.Instances.Select(item => item.Name).Except(namesBefore).Single();
        output.OutputText.ShouldContain($"\"{added}\" cannot be moved behind \"More\"");
        output.OutputText.ShouldContain($"define \"{added}\" in \"Card\" with Parent \"Box\" instead.");
        tree.ChildTexts(tree.NodeFor(bigCard.GetInstance("Box")!)).ShouldBe(new[] { "Label", "More", added, "Own" });
        ShouldShowTheDrawnOrderEverywhere(tree, bigCard, "Box");
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "one undo should restore the files");

        // A place the list can give says nothing.
        output.ClearOutputCommand.Execute(null);
        DropAt("Own", 0.1);
        output.OutputText.ShouldNotContain("cannot be moved");
        tree.ChildTexts(tree.NodeFor(bigCard.GetInstance("Box")!)).Last().ShouldBe("Own");
        ShouldShowTheDrawnOrderEverywhere(tree, bigCard, "Box");
    }

    [AvaloniaFact]
    public void InAComponentThatInheritsNothing_ChildrenOfAPartAreShownWhereItIsDrawn_AndMovesFollow()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave holder = tree.Project.AddComponent("Holder");
        tree.Project.AddInstance(holder, "Other", "Container");
        ComponentSave page = tree.Project.AddComponent("Page");
        tree.Project.AddInstance(page, "Host", "Holder");
        foreach (string name in new[] { "A", "B", "C" })
        {
            tree.Project.AddInstance(page, name, "Rectangle");
            page.DefaultState!.SetValue(name + ".Parent", name == "B" ? "Host.Other" : "Host", "string");
        }
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.NodeFor(page).IsExpanded = true;
        GumTreeNode host = tree.NodeFor(page.GetInstance("Host")!);
        host.IsExpanded = true;
        tree.ChildTexts(host).ShouldBe(new[] { "B", "A", "C" });
        GraphicalUiElement built = ProjectOracles.BuildAsTheCanvasDoes(page).GetGraphicalUiElementByName("Host")!;
        built.Children.Select(child => child.Name).ShouldBe(new[] { "Other", "A", "C" });
        tree.Click(tree.NodeFor(holder));

        tree.Click(tree.NodeFor(page.GetInstance("C")!));
        PressUp(tree);
        tree.ChildTexts(host).ShouldBe(new[] { "B", "C", "A" });
        ProjectFileSnapshot moved = tree.SnapshotFiles();
        PressUp(tree);
        tree.SnapshotFiles().ShouldMatch(moved, "C cannot go behind what is inside Other");
        tree.OutputWritten.ShouldContain("Their Parents are \"Host\" and \"Host.Other\"");
        tree.Drag(tree.NodeFor(page.GetInstance("A")!), tree.NodeFor(page.GetInstance("C")!), 0.1);
        tree.ChildTexts(host).ShouldBe(new[] { "B", "A", "C" });
    }

    // The list has Own first, but it is drawn, and shown, last.
    [AvaloniaFact]
    public void DraggingTwoInstances_KeepsTheOrderTheTreeShows()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave bigCard = BuildCards(tree);
        InstanceSave own = bigCard.GetInstance("Own")!;
        bigCard.Instances.Remove(own);
        bigCard.Instances.Insert(0, own);
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        MainOutputViewModel output = TestAppBuilder.Services.GetRequiredService<MainOutputViewModel>();
        output.ClearOutputCommand.Execute(null);

        tree.Click(tree.NodeFor(bigCard.GetInstance("Label")!));
        tree.Click(tree.NodeFor(own), RawInputModifiers.Control);
        tree.BeginDrag(tree.NodeFor(own));
        tree.DropOn(tree.NodeFor(bigCard.GetInstance("More")!), 0.9);

        output.OutputText.ShouldNotContain("cannot be moved");
        tree.ChildTexts(tree.NodeFor(bigCard.GetInstance("Box")!)).ShouldBe(new[] { "More", "Label", "Own" });
        ShouldShowTheDrawnOrderEverywhere(tree, bigCard, "Box");
    }

    [AvaloniaFact]
    public void AddingPastingAndDeletingInTheDerivedComponent_KeepsTheTreeInDrawnOrder()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave derived, _) = BuildPages(tree);
        derived.DefaultState!.SetValue("Second.Parent", "Host", "string");
        tree.SaveAll();
        tree.TreeManager.RefreshUi();

        foreach (string copied in new[] { "Label", "Second", "Inside" })
        {
            tree.Click(tree.NodeFor(derived.GetInstance(copied)!));
            tree.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control);
            tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);
            ShouldShowTheDrawnOrderEverywhere(tree, derived, "Box", "Host");
        }
        InstanceSave own = derived.Instances.First(item => !item.DefinedByBase);
        tree.Drag(tree.NodeFor(own), tree.NodeFor(derived.GetInstance("Inside")!), 0.9);
        ShouldShowTheDrawnOrderEverywhere(tree, derived, "Box", "Host");
        tree.Click(tree.NodeFor(own));
        tree.Dialogs.AnswerNextMessage(Gum.Services.Dialogs.MessageDialogResult.Affirmative);
        TestAppBuilder.Services.GetRequiredService<IDeleteLogic>().RemoveInstance(own, derived);
        tree.TreeManager.RefreshUi();
        ShouldShowTheDrawnOrderEverywhere(tree, derived, "Box", "Host");
    }

    private static void ShouldShowTheDrawnOrderEverywhere(ProjectTreeHarness tree, ComponentSave derived, params string[] parents)
    {
        GraphicalUiElement built = ProjectOracles.BuildAsTheCanvasDoes(derived);
        Shown(tree, derived).ShouldBe(string.Join(" ", built.Children.Select(child => child.Name)));
        foreach (string parent in parents)
        {
            string.Join(" ", tree.ChildTexts(tree.NodeFor(derived.GetInstance(parent)!)))
                .ShouldBe(string.Join(" ", built.GetGraphicalUiElementByName(parent)!.Children.Select(child => child.Name)), parent);
        }
    }
}
