using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9586, #9587: removing a container leaves no component of the inheritance chain with a missing parent or with values
/// for something that is gone, and never takes out an instance the user did not remove.
/// </summary>
[Trait("Category", "EndToEnd")]
public class RemoveFromBaseScenarioTests
{
    private static T Get<T>() where T : notnull => TestAppBuilder.Services.GetRequiredService<T>();

    private static ComponentSave AddDerived(ProjectTreeHarness tree, string name, string baseType)
    {
        ComponentSave derived = tree.Project.AddComponent(name, baseType);
        Get<IInheritanceSync>().ReplaceInheritedInstances(derived);
        return derived;
    }

    private static void AddIn(ProjectTreeHarness tree, ComponentSave element, string name, string type, string? parent)
    {
        tree.Project.AddInstance(element, name, type);
        if (parent != null)
        {
            element.GetDefaultStateOrThrow().SetValue(name + ".Parent", parent, "string");
        }
    }

    private static void Finish(ProjectTreeHarness tree, ComponentSave selected)
    {
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Input.Layout();
        tree.Click(tree.NodeFor(selected));
    }

    private static void Delete(ProjectTreeHarness tree, ComponentSave element, string name, bool withChildren)
    {
        tree.Click(tree.NodeFor(element.GetInstance(name)!));
        tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(dialog =>
        {
            foreach (DeleteOptionChoiceViewModel choice in dialog.Choices)
            {
                choice.Options[0].IsChecked = !withChildren;
                choice.Options[1].IsChecked = withChildren;
            }
            return true;
        });
        tree.Press(Key.Delete, PhysicalKey.Delete);
    }

    private static void Cut(ProjectTreeHarness tree, ComponentSave element, string name)
    {
        tree.Click(tree.NodeFor(element.GetInstance(name)!));
        tree.Press(Key.X, PhysicalKey.X, RawInputModifiers.Control);
    }

    private static object? Saved(ProjectTreeHarness tree, ComponentSave element, string variable) =>
        tree.Grid.ReadSaved(element).GetDefaultStateOrThrow().GetVariableSave(variable)?.Value;

    private static string[] SavedNames(ProjectTreeHarness tree, ComponentSave element) =>
        tree.Grid.ReadSaved(element).Instances.Select(item => item.Name).ToArray();

    // Every place a saved element still says name: a value on it, a list, an event or a parent.
    private static string[] Mentions(ProjectTreeHarness tree, ComponentSave element, string name)
    {
        ComponentSave saved = tree.Grid.ReadSaved(element);
        return saved.AllStates.SelectMany(state => state.Variables
                .Where(item => item.SourceObject == name || (item.Value as string)?.Split('.')[0] == name)
                .Select(item => $"{state.Name}: {item.Name}")
                .Concat(state.VariableLists.Where(item => item.SourceObject == name).Select(item => $"{state.Name}: {item.Name}")))
            .Concat(saved.Events.Where(item => item.GetSourceObject() == name).Select(item => item.Name))
            .ToArray();
    }

    private static void UndoAndRedoShouldBeExact(ProjectTreeHarness tree, ProjectFileSnapshot before, int stepsBefore)
    {
        ProjectFileSnapshot after = tree.SnapshotFiles();
        (tree.UndoManager.History.UndoIndex - stepsBefore).ShouldBe(1);
        for (int round = 1; round <= 2; round++)
        {
            tree.Undo();
            tree.SnapshotFiles().ShouldMatch(before, $"after undo {round}");
            tree.Redo();
            tree.SnapshotFiles().ShouldMatch(after, $"after redo {round}");
        }
        tree.Undo();
        tree.AssertOracles();
    }

    // Outer holds Box, which holds Derived's inherited Side (with Own in it) and Derived's InBox.
    [AvaloniaTheory]
    [InlineData("delete with children", new[] { "Box", "InBox" })]
    [InlineData("delete", new[] { "Box" })]
    [InlineData("cut", new[] { "Box", "InBox" })]
    public void RemovingAnOwnContainer_LeavesAnInheritedChildAndWhatIsInIt_InTheContainersParent(string route, string[] removed)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        AddIn(tree, card, "Side", "Container", null);
        ComponentSave derived = AddDerived(tree, "Derived", "Card");
        AddIn(tree, derived, "Outer", "Container", null);
        AddIn(tree, derived, "Box", "Container", "Outer");
        AddIn(tree, derived, "InBox", "Sprite", "Box");
        AddIn(tree, derived, "Own", "Sprite", "Side");
        derived.GetDefaultStateOrThrow().SetValue("Side.Parent", "Box", "string");
        Finish(tree, derived);
        string[] names = SavedNames(tree, derived);
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.UndoIndex;

        if (route == "cut")
        {
            Cut(tree, derived, "Box");
        }
        else
        {
            Delete(tree, derived, "Box", withChildren: route == "delete with children");
        }

        SavedNames(tree, derived).ShouldBe(names.Except(removed));
        Saved(tree, derived, "Side.Parent").ShouldBe("Outer");
        Saved(tree, derived, "Own.Parent").ShouldBe("Side");
        Mentions(tree, derived, "Box").ShouldBeEmpty();
        tree.AssertOracles();
        UndoAndRedoShouldBeExact(tree, before, steps);
    }

    private sealed record Chain(ComponentSave Card, ComponentSave Derived, ComponentSave Deep, ComponentSave Other, ScreenSave Game);

    // Card <- Derived <- Deep. Card's Box is in its Outer and holds its Kid. Other, a base to change to, has only Outer.
    private static Chain BuildChain(ProjectTreeHarness tree)
    {
        ComponentSave frame = tree.Project.AddComponent("Frame");
        AddIn(tree, frame, "Slot", "Container", null);
        ComponentSave card = tree.Project.AddComponent("Card");
        AddIn(tree, card, "Outer", "Container", null);
        AddIn(tree, card, "Box", "Frame", "Outer");
        AddIn(tree, card, "Kid", "Container", "Box");
        ComponentSave other = tree.Project.AddComponent("Other");
        AddIn(tree, other, "Outer", "Container", null);

        ComponentSave derived = AddDerived(tree, "Derived", "Card");
        AddIn(tree, derived, "Icon", "Sprite", "Box");
        AddIn(tree, derived, "Pinned", "Sprite", "Box.Slot");
        AddIn(tree, derived, "InKid", "Sprite", "Kid");
        StateSave state = derived.GetDefaultStateOrThrow();
        state.SetValue("Box.X", 12f, "float");
        // What the reference below gives it.
        state.SetValue("Icon.Y", 5f, "float");
        state.SetValue("Box.Y", 5f, "float");
        VariableListSave<string> references = new VariableListSave<string> { Name = "Box.VariableReferences", Type = "string" };
        references.Value.Add("Y = Icon.Y");
        state.VariableLists.Add(references);
        derived.Events.Add(new EventSave { Name = "Box.Click", Enabled = true });
        StateSaveCategory looks = tree.Project.AddCategory(derived, "Looks");
        StateSave wide = tree.Project.AddState(derived, looks, "Wide");
        wide.SetValue("Box.Width", 80f, "float");
        wide.SetValue("Icon.Parent", "Box", "string");
        Get<IExposeVariableService>().ExposeVariable(derived.GetInstance("Box")!, "Height", "BoxHeight").Succeeded.ShouldBeTrue();

        ComponentSave deep = AddDerived(tree, "Deep", "Derived");
        AddIn(tree, deep, "Leaf", "Sprite", "Box");
        deep.GetDefaultStateOrThrow().SetValue("Box.X", 9f, "float");

        ScreenSave game = tree.Project.AddScreen("Game");
        tree.Project.AddInstance(game, "DerivedInstance", "Derived");
        game.GetDefaultStateOrThrow().SetValue("DerivedInstance.BoxHeight", 44f, "float");
        Finish(tree, card);
        return new Chain(card, derived, deep, other, game);
    }

    [AvaloniaTheory]
    [InlineData("delete", true)]
    [InlineData("delete with children", false)]
    [InlineData("base type", false)]
    public void ABaseLosingAContainer_MovesTheDerivedComponentsOwnChildrenUp_AndDropsTheirValuesForIt(string route, bool keepsKid)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Chain chain = BuildChain(tree);
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.UndoIndex;

        switch (route)
        {
            case "base type":
                tree.Click(tree.NodeFor(chain.Derived));
                tree.Grid.PickComboItem("BaseType", "Other");
                break;
            default: Delete(tree, chain.Card, "Box", withChildren: route == "delete with children"); break;
        }

        string[] kid = keepsKid ? new[] { "Kid" } : Array.Empty<string>();
        SavedNames(tree, chain.Derived).ShouldBe(new[] { "Outer", "Icon", "Pinned", "InKid" }.Concat(kid), ignoreOrder: true);
        SavedNames(tree, chain.Deep).ShouldBe(new[] { "Outer", "Icon", "Pinned", "InKid", "Leaf" }.Concat(kid), ignoreOrder: true);
        foreach (ComponentSave element in new[] { chain.Derived, chain.Deep })
        {
            Mentions(tree, element, "Box").ShouldBeEmpty(element.Name);
        }
        Saved(tree, chain.Derived, "Icon.Parent").ShouldBe("Outer");
        tree.Grid.ReadSaved(chain.Derived).Categories.Single().States.Single().GetValue("Icon.Parent").ShouldBe("Outer");
        Saved(tree, chain.Derived, "Pinned.Parent").ShouldBeNull("nothing else has the slot");
        Saved(tree, chain.Derived, "InKid.Parent").ShouldBe(keepsKid ? "Kid" : "Outer");
        Saved(tree, chain.Deep, "Leaf.Parent").ShouldBe("Outer");
        tree.Grid.ReadSaved(chain.Game).GetDefaultStateOrThrow().GetVariableSave("DerivedInstance.BoxHeight")
            .ShouldBeNull("the exposed variable went with Box");
        tree.AssertOracles();
        UndoAndRedoShouldBeExact(tree, before, steps);
    }

    // Cut and paste is how a container moves, so what derived components have for it must still be there after the paste.
    [AvaloniaFact]
    public void CuttingABaseContainerAndPastingItBack_KeepsWhatDerivedComponentsHaveInItAndSetOnIt()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Chain chain = BuildChain(tree);
        ElementSave[] elements = { chain.Card, chain.Derived, chain.Deep, chain.Game };
        string[][] before = elements.Select(item => SavedLines(tree, item)).ToArray();
        ProjectFileSnapshot files = tree.SnapshotFiles();

        Cut(tree, chain.Card, "Box");

        SavedNames(tree, chain.Derived).ShouldBe(new[] { "Outer", "Icon", "Pinned", "InKid" }, ignoreOrder: true);
        SavedNames(tree, chain.Deep).ShouldBe(new[] { "Outer", "Icon", "Pinned", "InKid", "Leaf" }, ignoreOrder: true);
        Saved(tree, chain.Derived, "Box.X").ShouldBe(12f);
        Saved(tree, chain.Derived, "Icon.Parent").ShouldBe("Box");

        tree.Click(tree.NodeFor(chain.Card.GetInstance("Outer")!));
        tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);

        // Sorted, because the pasted instances come last in the instance order.
        for (int i = 0; i < elements.Length; i++)
        {
            SavedLines(tree, elements[i]).ShouldBe(before[i], elements[i].Name);
        }
        tree.Undo();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(files, "after undoing the paste and the cut");
    }

    private static string[] SavedLines(ProjectTreeHarness tree, ElementSave element) =>
        File.ReadAllLines(Path.Combine(tree.Project.ProjectFolder, element is ScreenSave ? "Screens" : "Components",
            element.Name + (element is ScreenSave ? ".gusx" : ".gucx"))).Order(StringComparer.Ordinal).ToArray();

    // Derived's Box is its own, although Card has one too.
    [AvaloniaTheory]
    [InlineData("delete")]
    [InlineData("delete with children")]
    [InlineData("cut")]
    public void ABaseLosingAContainer_LeavesADerivedComponentsOwnInstanceOfThatName(string route)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        AddIn(tree, card, "Box", "Container", null);
        Get<IExposeVariableService>().ExposeVariable(card.GetInstance("Box")!, "Height", "BoxHeight").Succeeded.ShouldBeTrue();
        ComponentSave derived = AddDerived(tree, "Derived", "Card");
        derived.GetInstance("Box")!.DefinedByBase = false;
        derived.GetDefaultStateOrThrow().SetValue("Box.X", 12f, "float");
        derived.GetDefaultStateOrThrow().Variables.RemoveAll(item => item.Name == "Box.Height");
        derived.GetDefaultStateOrThrow().Variables.Add(new VariableSave
        {
            Name = "Box.Height", Type = "float", Value = 7f, SetsValue = true, ExposedAsName = "BoxHeight"
        });
        AddIn(tree, derived, "Icon", "Sprite", "Box");
        ComponentSave deep = AddDerived(tree, "Deep", "Derived");
        AddIn(tree, deep, "Leaf", "Sprite", "Box");
        deep.GetDefaultStateOrThrow().SetValue("Box.Y", 9f, "float");
        ScreenSave game = tree.Project.AddScreen("Game");
        tree.Project.AddInstance(game, "DerivedInstance", "Derived");
        game.GetDefaultStateOrThrow().SetValue("DerivedInstance.BoxHeight", 44f, "float");
        game.GetDefaultStateOrThrow().SetValue("DerivedInstance.Box.X", 45f, "float");
        Finish(tree, card);
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.UndoIndex;

        if (route == "cut")
        {
            Cut(tree, card, "Box");
        }
        else
        {
            Delete(tree, card, "Box", withChildren: route == "delete with children");
        }

        SavedNames(tree, card).ShouldBeEmpty();
        SavedNames(tree, derived).ShouldBe(new[] { "Box", "Icon" });
        SavedNames(tree, deep).ShouldBe(new[] { "Box", "Icon", "Leaf" });
        Saved(tree, derived, "Box.X").ShouldBe(12f);
        Saved(tree, derived, "Box.Height").ShouldBe(7f);
        Saved(tree, derived, "Icon.Parent").ShouldBe("Box");
        Saved(tree, deep, "Box.Y").ShouldBe(9f);
        Saved(tree, deep, "Leaf.Parent").ShouldBe("Box");
        StateSave gameState = tree.Grid.ReadSaved(game).GetDefaultStateOrThrow();
        gameState.GetValue("DerivedInstance.BoxHeight").ShouldBe(44f);
        gameState.GetValue("DerivedInstance.Box.X").ShouldBe(45f);
        UndoAndRedoShouldBeExact(tree, before, steps);
    }

    [AvaloniaFact]
    public void ReplacingABaseContainerWithAComponent_KeepsWhatADerivedComponentHasInItAndSetOnIt()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        AddIn(tree, card, "Box", "Container", null);
        AddIn(tree, card, "Inside", "Container", "Box");
        ComponentSave derived = AddDerived(tree, "Derived", "Card");
        AddIn(tree, derived, "Icon", "Sprite", "Box");
        AddIn(tree, derived, "Leaf", "Sprite", "Inside");
        derived.GetDefaultStateOrThrow().SetValue("Box.X", 12f, "float");
        derived.GetDefaultStateOrThrow().SetValue("Inside.X", 13f, "float");
        Finish(tree, card);
        ProjectFileSnapshot before = tree.SnapshotFiles();

        Get<Gum.Logic.ICopyPasteLogic>().CreateComponentFromInstance(card.GetInstance("Box")!, "BoxPart", replaceWithInstance: true);

        derived.GetInstance("Box")!.BaseType.ShouldBe("BoxPart");
        Saved(tree, derived, "Box.X").ShouldBe(12f);
        Saved(tree, derived, "Icon.Parent").ShouldBe("Box");
        Saved(tree, derived, "Leaf.Parent").ShouldBe("Box", "Inside moved into the new component");
        Mentions(tree, derived, "Inside").ShouldBeEmpty();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(before, "after undo");
    }

    // The gumcli result for the same edit is in EditInheritanceSyncTests (Gum.Cli.Tests).
    [AvaloniaFact]
    public void ReplacingAnOwnContainerWithAComponent_LeavesInheritedInstancesInTheReplacement()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        AddIn(tree, card, "Kid", "Container", null);
        AddIn(tree, card, "Kid2", "Container", null);
        ComponentSave derived = AddDerived(tree, "Derived", "Card");
        AddIn(tree, derived, "Outer", "Container", null);
        AddIn(tree, derived, "OwnBox", "Container", "Outer");
        AddIn(tree, derived, "Inside", "Container", "OwnBox");
        AddIn(tree, derived, "InKid", "Sprite", "Kid");
        derived.GetDefaultStateOrThrow().SetValue("Kid.Parent", "OwnBox", "string");
        derived.GetDefaultStateOrThrow().SetValue("Kid.X", 8f, "float");
        derived.GetDefaultStateOrThrow().SetValue("Kid2.Parent", "Inside", "string");
        Finish(tree, derived);
        tree.Click(tree.NodeFor(derived.GetInstance("OwnBox")!));
        ProjectFileSnapshot before = tree.SnapshotFiles();

        Get<Gum.Logic.ICopyPasteLogic>().CreateComponentFromInstance(derived.GetInstance("OwnBox")!, "BoxPart", replaceWithInstance: true);

        SavedNames(tree, derived).ShouldBe(new[] { "Kid", "Kid2", "Outer", "OwnBox", "InKid" });
        Saved(tree, derived, "Kid.Parent").ShouldBe("OwnBox");
        Saved(tree, derived, "Kid.X").ShouldBe(8f);
        Saved(tree, derived, "Kid2.Parent").ShouldBe("OwnBox", "Inside moved into the new component");
        Saved(tree, derived, "InKid.Parent").ShouldBe("Kid");
        Saved(tree, derived, "OwnBox.Parent").ShouldBe("Outer");
        ComponentSave part = tree.Project.Project.Components.Single(item => item.Name == "BoxPart");
        SavedNames(tree, part).ShouldBe(new[] { "Inside" });
        Mentions(tree, part, "Kid").ShouldBeEmpty();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(before, "after undo");
        tree.Redo();
        tree.AssertOracles();
    }
}
