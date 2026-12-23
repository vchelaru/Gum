using Avalonia.Headless.XUnit;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9644: a variable that is exposed again on other components follows when its own exposure goes. The gumcli result is in
/// EditUnexposeReexposedTests (Gum.Cli.Tests).
/// </summary>
[Trait("Category", "EndToEnd")]
public class UnexposeReexposedScenarioTests
{
    private const string UnexposeItem = "Un-expose Variable \"BoxHeight\" (Box.Height)";

    private sealed record Scene(ComponentSave Root, ComponentSave[] Others, ScreenSave Game);

    private static T Get<T>() where T : notnull => TestAppBuilder.Services.GetRequiredService<T>();

    private static ComponentSave AddDerived(ProjectTreeHarness tree, string name, string baseType)
    {
        ComponentSave derived = tree.Project.AddComponent(name, baseType);
        Get<IInheritanceSync>().ReplaceInheritedInstances(derived);
        return derived;
    }

    private static void Expose(ElementSave element, string instance, string variable, string name) =>
        Get<IExposeVariableService>().ExposeVariable(element.GetInstance(instance)!, variable, name).Succeeded.ShouldBeTrue();

    private static void ExposeSelector(ElementSave element, string instance, string variable, string name) =>
        Get<IExposeVariableLogic>().Expose(element, element.GetInstance(instance)!, variable, name);

    private static void AddOwnValue(StateSave state, string name, string exposedName) =>
        state.Variables.Add(new VariableSave { Name = name, Type = "float", Value = 7f, SetsValue = true, ExposedAsName = exposedName });

    // Root <- Card <- Fancy. Outer <- OuterDerived <- OuterLeaf expose a Fancy's BoxHeight again, and Top exposes that again.
    private static Scene Build(ProjectTreeHarness tree)
    {
        ComponentSave root = tree.Project.AddComponent("Root");
        InstanceSave box = tree.Project.AddInstance(root, "Box", "Container");
        Expose(root, "Box", "Height", "BoxHeight");
        AddDerived(tree, "Card", "Root");
        ComponentSave fancy = AddDerived(tree, "Fancy", "Card");
        AddOwnValue(fancy.GetDefaultStateOrThrow(), "Box.Height", "BoxHeight");
        AddOwnValue(tree.Project.AddState(fancy, tree.Project.AddCategory(fancy, "Moods"), "Happy"), "Box.Height", "BoxHeight");

        ComponentSave outer = tree.Project.AddComponent("Outer");
        tree.Project.AddInstance(outer, "Inst", "Fancy");
        Expose(outer, "Inst", "BoxHeight", "CardHeight");
        ComponentSave outerDerived = AddDerived(tree, "OuterDerived", "Outer");
        ComponentSave outerLeaf = AddDerived(tree, "OuterLeaf", "OuterDerived");
        AddOwnValue(outerLeaf.GetDefaultStateOrThrow(), "Inst.BoxHeight", "CardHeight");
        AddOwnValue(tree.Project.AddState(outerLeaf, tree.Project.AddCategory(outerLeaf, "Sizes"), "Big"), "Inst.BoxHeight", "CardHeight");
        ComponentSave top = tree.Project.AddComponent("Top");
        tree.Project.AddInstance(top, "Mid", "Outer");
        Expose(top, "Mid", "CardHeight", "TopHeight");

        ScreenSave game = tree.Project.AddScreen("Game");
        foreach ((string name, string type) in new[] { ("O", "Outer"), ("OL", "OuterLeaf"), ("T", "Top"), ("C", "Container") })
        {
            tree.Project.AddInstance(game, name, type);
        }
        StateSave paused = tree.Project.AddState(game, tree.Project.AddCategory(game, "Modes"), "Paused");
        foreach (StateSave state in new[] { game.GetDefaultStateOrThrow(), paused })
        {
            state.SetValue("O.CardHeight", 45f, "float");
            state.SetValue("O.Width", 43f, "float");
            state.SetValue("OL.CardHeight", 46f, "float");
            state.SetValue("T.TopHeight", 47f, "float");
        }
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Input.Layout();
        tree.Click(tree.NodeFor(box));
        return new Scene(root, new[] { fancy, outer, outerDerived, outerLeaf, top }, game);
    }

    // Returns the question the tool asked.
    private static string Unexpose(ProjectTreeHarness tree, string answer)
    {
        string? message = null;
        tree.Dialogs.AnswerNext<ChoiceDialogViewModel>(dialog =>
        {
            message = dialog.Message;
            dialog.SelectedValue = answer;
            return true;
        });
        tree.Grid.PickRowMenuItem("Height", UnexposeItem);
        return message.ShouldNotBeNull();
    }

    private static string[] Saved<T>(ProjectTreeHarness tree, T element) where T : ElementSave, new() =>
        tree.Grid.ReadSaved(element).AllStates
            .SelectMany(state => state.Variables.Select(item => $"{state.Name}: {item.Name}")).ToArray();

    [AvaloniaFact]
    public void Unexposing_AndClearing_RemovesWhatIsExposedAgainAndItsValues_InOneUndoStep()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Scene scene = Build(tree);
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.UndoIndex;

        string message = Unexpose(tree, "Un-expose and clear values");

        message.ShouldContain("Inst in Outer, exposed as \"CardHeight\"");
        message.ShouldContain("Mid in Top, exposed as \"TopHeight\"");
        message.ShouldContain("O in Game");
        message.ShouldContain("T in Game");
        Saved(tree, scene.Game).ShouldBe(new[] { "Default: ModesState", "Default: O.Width", "Paused: O.Width" }, ignoreOrder: true);
        foreach (ComponentSave element in scene.Others)
        {
            Saved(tree, element).ShouldNotContain(item => item.Contains("Height"), element.Name);
        }
        tree.AssertOracles();
        UndoAndRedoShouldBeExact(tree, before, steps);
    }

    [AvaloniaFact]
    public void Unexposing_AndKeeping_LeavesWhatIsExposedAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Scene scene = Build(tree);
        string[] game = Saved(tree, scene.Game);

        Unexpose(tree, "Un-expose, keep values");

        Saved(tree, scene.Game).ShouldBe(game);
        Saved(tree, scene.Others[1]).ShouldContain("Default: Inst.BoxHeight");
    }

    [AvaloniaFact]
    public void Unexposing_WhenALineReadsTheNameItIsExposedAgainUnder_IsRefused()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Scene scene = Build(tree);
        AddLine(scene.Game.GetDefaultStateOrThrow(), "C.VariableReferences", "Y = Components/Top.TopHeight");
        tree.SaveAll();
        ProjectFileSnapshot before = tree.SnapshotFiles();
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);

        tree.Grid.PickRowMenuItem("Height", UnexposeItem);

        tree.Dialogs.LastMessage.ShouldNotBeNull().Message.ShouldNotBeNull().ShouldContain("Y = Components/Top.TopHeight");
        tree.SnapshotFiles().ShouldMatch(before, "a refused un-expose changes nothing");
    }

    [AvaloniaFact]
    public void DeletingACategory_RemovesItsSelectorExposedAgainAndTheValues_InOneUndoStep()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        Scene scene = Build(tree);
        StateSaveCategory looks = tree.Project.AddCategory(scene.Root, "Looks");
        tree.Project.AddState(scene.Root, looks, "Wide");
        ExposeSelector(scene.Others[1], "Inst", "LooksState", "CardLooks");
        ExposeSelector(scene.Others[4], "Mid", "CardLooks", "TopLooks");
        foreach (StateSave state in scene.Game.AllStates)
        {
            state.SetValue("O.CardLooks", "Wide", "Looks");
            state.SetValue("T.TopLooks", "Wide", "Looks");
        }
        tree.SaveAll();
        ProjectFileSnapshot before = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.UndoIndex;
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);

        Get<IEditCommands>().AskToDeleteStateCategory(looks, scene.Root);

        tree.Dialogs.LastMessage.ShouldNotBeNull().Message.ShouldNotBeNull().ShouldContain("T.TopLooks in Game");
        foreach (ElementSave element in scene.Others)
        {
            Saved(tree, (ComponentSave)element).ShouldNotContain(item => item.Contains("Looks"), element.Name);
        }
        Saved(tree, scene.Game).ShouldNotContain(item => item.Contains("Looks"));
        tree.AssertOracles();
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
