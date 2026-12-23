using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9599: after a base type change nothing in the project keeps a value for a variable the component had only from its
/// old base, in one undo step. The gumcli result for the same edit is in EditBaseTypeLostVariablesTests (Gum.Cli.Tests).
/// </summary>
[Trait("Category", "EndToEnd")]
public class BaseTypeLostVariablesScenarioTests
{
    private sealed record Scene(ComponentSave Derived, ComponentSave Fancy, ComponentSave Outer, ComponentSave OuterDerived, ScreenSave Game);

    private static T Get<T>() where T : notnull => TestAppBuilder.Services.GetRequiredService<T>();

    private static ComponentSave AddDerived(ProjectTreeHarness tree, string name, string baseType)
    {
        ComponentSave derived = tree.Project.AddComponent(name, baseType);
        Get<IInheritanceSync>().ReplaceInheritedInstances(derived);
        return derived;
    }

    private static void Expose(ElementSave element, string instance, string variable, string name) =>
        Get<IExposeVariableService>().ExposeVariable(element.GetInstance(instance)!, variable, name).Succeeded.ShouldBeTrue();

    // Root <- Card <- Derived <- Fancy. Outer exposes a Derived's BoxHeight again, and OuterDerived derives from Outer.
    private static Scene Build(ProjectTreeHarness tree)
    {
        ComponentSave root = tree.Project.AddComponent("Root");
        tree.Project.AddInstance(root, "Box", "Container");
        Expose(root, "Box", "Height", "BoxHeight");
        root.GetDefaultStateOrThrow().Variables.Add(new VariableSave
        {
            Name = "Speed", Type = "float", Value = 1f, SetsValue = true, IsCustomVariable = true
        });
        AddDerived(tree, "Card", "Root");
        ComponentSave derived = AddDerived(tree, "Derived", "Card");
        ComponentSave fancy = AddDerived(tree, "Fancy", "Derived");
        fancy.GetDefaultStateOrThrow().SetValue("Speed", 5f, "float");
        StateSave happy = tree.Project.AddState(fancy, tree.Project.AddCategory(fancy, "Moods"), "Happy");
        happy.SetValue("Speed", 6f, "float");

        ComponentSave plain = tree.Project.AddComponent("Plain");
        tree.Project.AddInstance(plain, "Box", "Container");

        ComponentSave outer = tree.Project.AddComponent("Outer");
        tree.Project.AddInstance(outer, "Inst", "Derived");
        Expose(outer, "Inst", "BoxHeight", "CardHeight");
        ComponentSave outerDerived = AddDerived(tree, "OuterDerived", "Outer");
        outerDerived.GetDefaultStateOrThrow().Variables.Add(new VariableSave
        {
            Name = "Inst.BoxHeight", Type = "float", Value = 7f, SetsValue = true, ExposedAsName = "CardHeight"
        });

        ScreenSave game = tree.Project.AddScreen("Game");
        foreach ((string name, string type) in new[] { ("C", "Card"), ("D", "Derived"), ("F", "Fancy"), ("O", "Outer"), ("OD", "OuterDerived") })
        {
            tree.Project.AddInstance(game, name, type);
        }
        StateSave paused = tree.Project.AddState(game, tree.Project.AddCategory(game, "Modes"), "Paused");
        foreach (StateSave state in new[] { game.GetDefaultStateOrThrow(), paused })
        {
            state.SetValue("C.BoxHeight", 40f, "float");
            state.SetValue("D.BoxHeight", 41f, "float");
            state.SetValue("D.Speed", 42f, "float");
            state.SetValue("D.Width", 43f, "float");
            state.SetValue("F.BoxHeight", 44f, "float");
            state.SetValue("O.CardHeight", 45f, "float");
            state.SetValue("OD.CardHeight", 46f, "float");
            // What a reference line can store for an instance inside an instance.
            state.SetValue("O.Inst.BoxHeight", 47f, "float");
        }
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Input.Layout();
        tree.Click(tree.NodeFor(derived));
        return new Scene(derived, fancy, outer, outerDerived, game);
    }

    private static string[] Saved<T>(ProjectTreeHarness tree, T element) where T : ElementSave, new() =>
        tree.Grid.ReadSaved(element).AllStates
            .SelectMany(state => state.Variables.Select(item => $"{state.Name}: {item.Name}")).ToArray();

    [AvaloniaTheory]
    [InlineData("Plain")]
    [InlineData("Container")]
    public void ChangingTheBaseType_RemovesEveryValueForAVariableOnlyTheOldBaseHad_InOneUndoStep(string newBase)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Scene scene = Build(tree);
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.UndoIndex;

        tree.Grid.PickComboItem("BaseType", newBase);

        Saved(tree, scene.Game).ShouldBe(
            new[] { "Default: ModesState", "Default: C.BoxHeight", "Default: D.Width", "Paused: C.BoxHeight", "Paused: D.Width" }, ignoreOrder: true);
        foreach (ComponentSave element in new[] { scene.Fancy, scene.Outer, scene.OuterDerived })
        {
            Saved(tree, element).ShouldNotContain(item => item.Contains("BoxHeight") || item.Contains("Speed"), element.Name);
        }
        tree.AssertOracles();
        UndoAndRedoShouldBeExact(tree, before, steps);
    }

    // The own value is stored on the old base's Box, and the new base exposes BoxHeight from another instance.
    [AvaloniaTheory]
    [InlineData("Derived")]
    [InlineData("Fancy")]
    public void ChangingTheBaseType_KeepsValuesOfAVariableTheNewBaseHas_WhenAComponentStoresItsOwn(string storing)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Scene scene = Build(tree);
        ComponentSave same = tree.Project.AddComponent("Same");
        tree.Project.AddInstance(same, "Q", "Container");
        Expose(same, "Q", "Height", "BoxHeight");
        (storing == "Derived" ? scene.Derived : scene.Fancy).GetDefaultStateOrThrow().Variables.Add(new VariableSave
        {
            Name = "Box.Height", Type = "float", Value = 33f, SetsValue = true, ExposedAsName = "BoxHeight"
        });
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Input.Layout();
        tree.Click(tree.NodeFor(scene.Game));
        tree.Click(tree.NodeFor(scene.Derived));
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.UndoIndex;

        tree.Grid.PickComboItem("BaseType", "Same");

        string[] game = Saved(tree, scene.Game);
        foreach (string kept in new[] { "D.BoxHeight", "F.BoxHeight", "O.CardHeight", "OD.CardHeight", "O.Inst.BoxHeight" })
        {
            game.ShouldContain("Default: " + kept);
            game.ShouldContain("Paused: " + kept);
        }
        Saved(tree, scene.Outer).ShouldContain("Default: Inst.BoxHeight");
        tree.AssertOracles();
        UndoAndRedoShouldBeExact(tree, before, steps);
    }

    [AvaloniaFact]
    public void ChangingTheBaseType_KeepsReferenceLinesThatReadOrSetALostVariable_AndUndoIsExact()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Scene scene = Build(tree);
        StateSave state = scene.Game.GetDefaultStateOrThrow();
        AddLine(state, "D.VariableReferences", "BoxHeight = C.Width");
        AddLine(state, "C.VariableReferences", "Y = D.BoxHeight");
        state.SetValue("C.Width", 41f, "float");
        state.SetValue("C.Y", 41f, "float");
        tree.SaveAll();
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.UndoIndex;

        tree.Grid.PickComboItem("BaseType", "Plain");

        tree.Grid.ReadSaved(scene.Game).GetDefaultStateOrThrow().VariableLists.SelectMany(item => item.ValueAsIList.Cast<string>())
            .ShouldBe(new[] { "Y = D.BoxHeight", "BoxHeight = C.Width" }, ignoreOrder: true);
        UndoAndRedoShouldBeExact(tree, before, steps);
    }

    private static void AddLine(StateSave state, string list, string line)
    {
        VariableListSave<string> references = new VariableListSave<string> { Name = list, Type = "string" };
        references.Value.Add(line);
        state.VariableLists.Add(references);
    }

    private static void UndoAndRedoShouldBeExact(ProjectTreeHarness tree, ProjectFileSnapshot before, int stepsBefore)
    {
        (tree.UndoManager.History.UndoIndex - stepsBefore).ShouldBe(1);
        ProjectFileSnapshot after = tree.SnapshotFiles();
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
}
