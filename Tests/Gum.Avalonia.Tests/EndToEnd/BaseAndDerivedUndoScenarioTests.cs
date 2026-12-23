using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.Undo;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9564, #9573: an edit in a base or a derived component undoes to exactly what every element of the chain was
/// before it, and redo repeats it exactly, also when a derived component has its own instance of the same name.
/// </summary>
[Trait("Category", "EndToEnd")]
public class BaseAndDerivedUndoScenarioTests
{
    // What the tool names the first Rectangle added to an element.
    private const string AddedName = "RectangleInstance";

    // Card <- BigCard <- HugeCard. BigCard has its own Own, Loose, Shared (which Card has too) and AddedName, HugeCard its own Deep.
    private sealed record Cards(ComponentSave Card, ComponentSave BigCard, ComponentSave HugeCard)
    {
        public ComponentSave[] All => new[] { Card, BigCard, HugeCard };
    }

    private static Cards Build(ProjectTreeHarness tree)
    {
        ComponentSave card = tree.Project.AddComponent("Card");
        foreach (string name in new[] { "Back", "Middle", "Front", "Shared" })
        {
            tree.Project.AddInstance(card, name, "Rectangle");
        }
        card.GetDefaultStateOrThrow().SetValue("Middle.X", 3f, "float");

        ComponentSave bigCard = AddDerived(tree, "BigCard", "Card");
        foreach (string name in new[] { "Own", AddedName })
        {
            tree.Project.AddInstance(bigCard, name, "Rectangle");
            bigCard.GetDefaultStateOrThrow().SetValue(name + ".X", 5f, "float");
        }
        // Loose sets no Parent, so it takes the one an instance of that name has in Card.
        tree.Project.AddInstance(bigCard, "Loose", "Rectangle");
        bigCard.GetInstance("Shared")!.DefinedByBase = false;
        bigCard.GetInstance("Shared")!.BaseType = "Text";
        bigCard.GetDefaultStateOrThrow().SetValue("Shared.X", 6f, "float");
        bigCard.GetDefaultStateOrThrow().SetValue("Own.Parent", "Front", "string");
        bigCard.GetDefaultStateOrThrow().SetValue("Middle.Y", 4f, "float");
        StateSaveCategory looks = tree.Project.AddCategory(bigCard, "Looks");
        tree.Project.AddState(bigCard, looks, "Wide").SetValue("Own.Width", 80f, "float");

        ComponentSave hugeCard = AddDerived(tree, "HugeCard", "BigCard");
        tree.Project.AddInstance(hugeCard, "Deep", "Rectangle");
        hugeCard.GetDefaultStateOrThrow().SetValue("Own.Y", 9f, "float");
        hugeCard.GetDefaultStateOrThrow().SetValue("Shared.Y", 9f, "float");
        hugeCard.GetDefaultStateOrThrow().SetValue(AddedName + ".Y", 9f, "float");
        hugeCard.Instances.Reverse();

        ComponentSave other = tree.Project.AddComponent("Other");
        tree.Project.AddInstance(other, "Own", "Rectangle");
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Click(tree.NodeFor(other));
        return new Cards(card, bigCard, hugeCard);
    }

    private static ComponentSave AddDerived(ProjectTreeHarness tree, string name, string baseType)
    {
        ComponentSave derived = tree.Project.AddComponent(name, baseType);
        TestAppBuilder.Services.GetRequiredService<IInheritanceSync>().ReplaceInheritedInstances(derived);
        return derived;
    }

    private static void Select(ProjectTreeHarness tree, ComponentSave element, string name) =>
        tree.Click(tree.NodeFor(element.GetInstance(name)!));

    private static void Drag(ProjectTreeHarness tree, ComponentSave from, string name, ComponentSave to, string target)
    {
        Select(tree, from, name);
        tree.Drag(tree.NodeFor(from.GetInstance(name)!), tree.NodeFor(to.GetInstance(target)!));
    }

    private static void Copy(ProjectTreeHarness tree, ComponentSave from, string name, ComponentSave to, Key copyOrCut)
    {
        Select(tree, from, name);
        tree.Press(copyOrCut, copyOrCut == Key.C ? PhysicalKey.C : PhysicalKey.X, RawInputModifiers.Control);
        tree.Click(tree.NodeFor(to));
        tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);
    }

    private static void SetInGrid(ProjectTreeHarness tree, ComponentSave element, string name, string member, string value)
    {
        Select(tree, element, name);
        if (member == "BaseType")
        {
            tree.Grid.PickComboItem(member, value);
        }
        else
        {
            tree.Grid.TypeAndEnter(member, value);
        }
    }

    private static void Delete(ProjectTreeHarness tree, ComponentSave element, string name)
    {
        Select(tree, element, name);
        tree.Dialogs.AnswerNext<Gum.Services.Dialogs.DeleteOptionsDialogViewModel>(_ => true);
        tree.Press(Key.Delete, PhysicalKey.Delete);
    }

    private static void MoveUp(ProjectTreeHarness tree, ComponentSave element, string name)
    {
        Select(tree, element, name);
        tree.Press(Key.Up, PhysicalKey.ArrowUp, RawInputModifiers.Alt);
    }

    private static void Do(ProjectTreeHarness tree, Cards cards, string gesture)
    {
        (ComponentSave card, ComponentSave bigCard, ComponentSave hugeCard) = cards;
        switch (gesture)
        {
            case "add to the base": tree.DropChipOn(ProjectTreeHarness.StandardChipData("Rectangle"), tree.NodeFor(card), 0.5); break;
            case "add to the middle": tree.DropChipOn(ProjectTreeHarness.StandardChipData("Rectangle"), tree.NodeFor(bigCard), 0.5); break;
            case "drag derived into base": Drag(tree, bigCard, "Own", card, "Front"); break;
            case "drag deepest into base": Drag(tree, hugeCard, "Deep", card, "Front"); break;
            case "drag inherited into base": Drag(tree, hugeCard, "Own", card, "Front"); break;
            case "drag unset into base": Drag(tree, bigCard, "Loose", card, "Front"); break;
            case "drag within the base": Drag(tree, card, "Middle", card, "Front"); break;
            case "drag base into derived": Drag(tree, card, "Middle", bigCard, "Own"); break;
            case "paste derived into base": Copy(tree, bigCard, "Own", card, Key.C); break;
            case "paste base into derived": Copy(tree, card, "Middle", bigCard, Key.C); break;
            case "cut derived, paste into base": Copy(tree, bigCard, "Own", card, Key.X); break;
            case "cut base, paste into derived": Copy(tree, card, "Middle", bigCard, Key.X); break;
            case "add own to base":
                Select(tree, bigCard, "Own");
                tree.RightClick(tree.NodeFor(bigCard.GetInstance("Own")!));
                tree.PickMenu("Add \"Own\" to base");
                break;
            case "rename in the base": SetInGrid(tree, card, "Middle", "Name", "Renamed"); break;
            case "rename in the middle": SetInGrid(tree, bigCard, "Own", "Name", "Renamed"); break;
            case "rename in the base to a derived name": SetInGrid(tree, card, "Middle", "Name", "Own"); break;
            case "rename shared": SetInGrid(tree, card, "Shared", "Name", "Renamed"); break;
            case "delete in the base": Delete(tree, card, "Middle"); break;
            case "delete in the middle": Delete(tree, bigCard, "Own"); break;
            case "delete shared": Delete(tree, card, "Shared"); break;
            case "retype in the base": SetInGrid(tree, card, "Middle", "BaseType", "Container"); break;
            case "retype shared": SetInGrid(tree, card, "Shared", "BaseType", "Container"); break;
            case "reorder in the base": MoveUp(tree, card, "Middle"); break;
            case "reorder shared": MoveUp(tree, card, "Shared"); break;
            case "change the middle's base type":
                tree.Click(tree.NodeFor(bigCard));
                tree.Grid.PickComboItem("BaseType", "Other");
                break;
            default: throw new ArgumentException(gesture);
        }
    }

    // What the tool holds in memory, and what the tree shows, for each element.
    private static string Describe(ProjectTreeHarness tree, Cards cards) => string.Join("\n", cards.All.Select(element =>
        $"{element.Name} : {element.BaseType} [{string.Join(", ", element.Instances.Select(item => $"{item.Name} {item.BaseType}{(item.DefinedByBase ? " inherited" : "")}"))}]" +
        $" tree {Rows(tree.NodeFor(element))}"));

    private static void ShouldShowWhatWasSaved(ProjectTreeHarness tree) =>
        ProjectOracles.AssertTreeMatchesSavedProject(tree.TreeManager, tree.Project.ProjectFilePath);

    private static string Rows(GumTreeNode node) =>
        "(" + string.Join(", ", node.Nodes.Select(child => child.Text + (child.Nodes.Any() ? Rows(child) : ""))) + ")";

    [AvaloniaTheory]
    [InlineData("add to the base")]
    [InlineData("add to the middle")]
    [InlineData("drag derived into base")]
    [InlineData("drag deepest into base")]
    [InlineData("drag inherited into base")]
    [InlineData("drag unset into base")]
    [InlineData("drag within the base")]
    [InlineData("drag base into derived")]
    [InlineData("paste derived into base")]
    [InlineData("paste base into derived")]
    [InlineData("cut derived, paste into base", 2)]
    [InlineData("cut base, paste into derived", 2)]
    [InlineData("add own to base", 2)]
    [InlineData("rename in the base")]
    [InlineData("rename in the middle")]
    [InlineData("rename in the base to a derived name")]
    [InlineData("rename shared")]
    [InlineData("delete in the base")]
    [InlineData("delete in the middle")]
    [InlineData("delete shared")]
    [InlineData("retype in the base")]
    [InlineData("retype shared")]
    [InlineData("reorder in the base")]
    [InlineData("reorder shared")]
    [InlineData("change the middle's base type")]
    public void Undo_RestoresTheWholeChain_AndRedoRepeatsTheEdit(string gesture, int steps = 1)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Cards cards = Build(tree);
        ProjectFileSnapshot filesBefore = tree.SnapshotFiles();
        string before = Describe(tree, cards);
        int stepsBefore = tree.UndoManager.History.UndoIndex;

        Do(tree, cards, gesture);
        ShouldShowWhatWasSaved(tree);
        ProjectFileSnapshot filesAfter = tree.SnapshotFiles();
        string after = Describe(tree, cards);
        after.ShouldNotBe(before);
        (tree.UndoManager.History.UndoIndex - stepsBefore).ShouldBe(steps);

        // Twice: a redo that repeats the edit in another way shows in the undo after it.
        for (int round = 1; round <= 2; round++)
        {
            for (int i = 0; i < steps; i++)
            {
                tree.Undo();
            }
            Describe(tree, cards).ShouldBe(before, $"after undo {round}");
            tree.SnapshotFiles().ShouldMatch(filesBefore, $"after undo {round}");
            ShouldShowWhatWasSaved(tree);

            for (int i = 0; i < steps; i++)
            {
                tree.Redo();
            }
            Describe(tree, cards).ShouldBe(after, $"after redo {round}");
            tree.SnapshotFiles().ShouldMatch(filesAfter, $"after redo {round}");
            ShouldShowWhatWasSaved(tree);
        }
        for (int i = 0; i < steps; i++)
        {
            tree.Undo();
        }
        tree.AssertOracles();
    }
}
