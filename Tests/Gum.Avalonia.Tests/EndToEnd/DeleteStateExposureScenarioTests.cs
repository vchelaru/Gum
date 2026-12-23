using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Plugins.Errors;
using Gum.ProjectServices.Editing;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Deleting a state clears the values that select it and keeps the exposures of its category's variable; deleting a state or
/// a category updates the variable reference lines that read what it set. The gumcli result is in EditRemoveStateExposureTests
/// (Gum.Cli.Tests).
/// </summary>
[Trait("Category", "EndToEnd")]
public class DeleteStateExposureScenarioTests
{
    private static T Get<T>() where T : notnull => TestAppBuilder.Services.GetRequiredService<T>();

    [AvaloniaFact]
    public void DeletingAState_ClearsItsValuesAtEveryDepth_AndKeepsTheExposures()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave root, StateSaveCategory looks) = AddRoot(tree);
        AddDerived(tree, "Card", "Root");
        ComponentSave fancy = AddDerived(tree, "Fancy", "Card");
        fancy.GetDefaultStateOrThrow().SetValue("LooksState", "Wide", "Looks");
        ComponentSave outer = tree.Project.AddComponent("Outer");
        tree.Project.AddInstance(outer, "Inst", "Fancy");
        Expose(outer, "Inst", "LooksState", "CardLooks").Value = "Wide";
        AddDerived(tree, "OuterDerived", "Outer");
        ComponentSave leaf = AddDerived(tree, "OuterLeaf", "OuterDerived");
        leaf.GetDefaultStateOrThrow().Variables.Add(new VariableSave
        {
            Name = "Inst.LooksState", Type = "Looks", Value = "Wide", SetsValue = true, ExposedAsName = "CardLooks"
        });
        ComponentSave top = tree.Project.AddComponent("Top");
        tree.Project.AddInstance(top, "Mid", "OuterLeaf");
        Expose(top, "Mid", "CardLooks", "TopLooks").Value = "Wide";
        ScreenSave game = tree.Project.AddScreen("Game");
        tree.Project.AddInstance(game, "O", "Outer");
        tree.Project.AddInstance(game, "T", "Top");
        tree.Project.AddInstance(game, "Other", "Top");
        StateSave paused = tree.Project.AddState(game, tree.Project.AddCategory(game, "Modes"), "Paused");
        foreach (StateSave state in new[] { game.GetDefaultStateOrThrow(), paused })
        {
            state.SetValue("O.CardLooks", "Wide", "Looks");
            state.SetValue("T.TopLooks", "Wide", "Looks");
            state.SetValue("Other.TopLooks", "Small", "Looks");
        }
        ProjectFileSnapshot before = Start(tree, root);
        int steps = tree.UndoManager.History.UndoIndex;

        string message = Delete(tree, root, looks, wholeCategory: false);

        message.ShouldContain("Inst.LooksState in Outer");
        message.ShouldContain("LooksState in Fancy");
        message.ShouldContain("Mid.CardLooks in Top");
        message.ShouldContain("T.TopLooks in Game");
        message.ShouldNotContain("Other.TopLooks");
        message.ShouldContain("will be cleared");
        looks.States.Select(state => state.Name).ShouldBe(new[] { "Small" });
        ShouldBeExposedWithNoValue(tree, outer, "Inst.LooksState", "CardLooks");
        ShouldBeExposedWithNoValue(tree, leaf, "Inst.LooksState", "CardLooks");
        ShouldBeExposedWithNoValue(tree, top, "Mid.CardLooks", "TopLooks");
        tree.Grid.ReadSaved(fancy).GetDefaultStateOrThrow().Variables.ShouldNotContain(item => item.Name == "LooksState");
        foreach (StateSave state in tree.Grid.ReadSaved(game).AllStates)
        {
            state.Variables.Where(item => item.Name.EndsWith("Looks")).Select(item => item.Name).ShouldBe(new[] { "Other.TopLooks" }, state.Name);
        }
        tree.Click(tree.NodeFor(outer.GetInstance("Inst")!));
        tree.Grid.ComboText("LooksState").ShouldBeNullOrEmpty();
        tree.AssertOracles();
        UndoAndRedoShouldBeExact(tree, before, steps);
    }

    // Lid follows Box, whose height comes from the state the element selects for itself.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Deleting_UpdatesALineInTheSameElement(bool wholeCategory)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave root, StateSaveCategory looks) = AddRoot(tree);
        root.GetDefaultStateOrThrow().SetValue("LooksState", "Wide", "Looks");
        InstanceSave lid = tree.Project.AddInstance(root, "Lid", "Container");
        tree.Click(tree.NodeFor(lid));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Width = Box.Height");
        ProjectFileSnapshot before = Start(tree, root);
        tree.Click(tree.NodeFor(lid));
        tree.Grid.FieldText("Width").ShouldBe("80");
        int steps = tree.UndoManager.History.UndoIndex;

        Delete(tree, root, looks, wholeCategory);

        tree.Grid.FieldText("Width").ShouldBe("150");
        tree.Grid.ReadSaved(root).GetDefaultStateOrThrow().GetValue("Lid.Width").ShouldBe(150f);
        UndoAndRedoShouldBeExact(tree, before, steps);
    }

    // Follower reads D in Game, which selects the state; Reader reads Follower from another screen.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Deleting_UpdatesTheLinesOfOtherElements(bool wholeCategory)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave root, StateSaveCategory looks) = AddRoot(tree);
        ComponentSave game = tree.Project.AddComponent("Game");
        tree.Project.AddInstance(game, "D", "Root");
        InstanceSave follower = tree.Project.AddInstance(game, "Follower", "Container");
        game.GetDefaultStateOrThrow().SetValue("D.LooksState", "Wide", "Looks");
        tree.Click(tree.NodeFor(follower));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Width = D.BoxHeight");
        ScreenSave other = tree.Project.AddScreen("Reading");
        InstanceSave reader = tree.Project.AddInstance(other, "Reader", "Container");
        tree.Click(tree.NodeFor(reader));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Width = Components/Game.Follower.Width");
        tree.Grid.FieldText("Width").ShouldBe("80");
        ProjectFileSnapshot before = Start(tree, root);
        int steps = tree.UndoManager.History.UndoIndex;

        Delete(tree, root, looks, wholeCategory);

        tree.Grid.ReadSaved(game).GetDefaultStateOrThrow().GetValue("Follower.Width").ShouldBe(150f);
        tree.Grid.ReadSaved(other).GetDefaultStateOrThrow().GetValue("Reader.Width").ShouldBe(150f);
        UndoAndRedoShouldBeExact(tree, before, steps);
    }

    // The line stays, so the Errors tab reports it as soon as what it names or reads is gone.
    [AvaloniaTheory]
    [InlineData(false, "LooksState = \"Wide\"")]
    [InlineData(true, "Text = LooksState")]
    public void Deleting_ShowsTheErrorOfALineThatUsesIt(bool wholeCategory, string line)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave root, StateSaveCategory looks) = AddRoot(tree);
        root.GetDefaultStateOrThrow().SetValue("LooksState", "Wide", "Looks");
        InstanceSave label = tree.Project.AddInstance(root, "Label", "Text");
        tree.Click(wholeCategory ? tree.NodeFor(label) : tree.NodeFor(root));
        tree.Grid.TypeLinesAndApply("VariableReferences", line);
        Start(tree, root);
        ErrorRows().ShouldBeEmpty();

        Delete(tree, root, looks, wholeCategory);

        ErrorRows().ShouldNotBeEmpty();
        tree.Undo();
        ErrorRows().ShouldBeEmpty();
    }

    [AvaloniaFact]
    public void DeletingACategory_ListsTheExposuresItRemoves()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave root, StateSaveCategory looks) = AddRoot(tree);
        ComponentSave outer = tree.Project.AddComponent("Outer");
        tree.Project.AddInstance(outer, "Inst", "Root");
        Expose(outer, "Inst", "LooksState", "CardLooks").Value = "Wide";
        ProjectFileSnapshot before = Start(tree, root);
        int steps = tree.UndoManager.History.UndoIndex;

        string message = Delete(tree, root, looks, wholeCategory: true);

        message.ShouldContain("will be removed");
        message.ShouldContain("Inst.LooksState in Outer, exposed as \"CardLooks\"");
        tree.Grid.ReadSaved(outer).GetDefaultStateOrThrow().Variables.ShouldNotContain(item => item.Name == "Inst.LooksState");
        UndoAndRedoShouldBeExact(tree, before, steps);
    }

    // A state can store a value on an instance inside a component instance, which has no row in the tool.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeletingOrRenamingAState_ReachesAValueOnANestedInstance(bool rename)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave root, StateSaveCategory looks) = AddRoot(tree);
        ComponentSave group = tree.Project.AddComponent("Group");
        tree.Project.AddInstance(group, "I0", "Root");
        ScreenSave game = tree.Project.AddScreen("Game");
        tree.Project.AddInstance(game, "G0", "Group");
        game.GetDefaultStateOrThrow().SetValue("G0.I0.LooksState", "Wide", "Looks");
        ProjectFileSnapshot before = Start(tree, root);
        int steps = tree.UndoManager.History.UndoIndex;

        if (rename)
        {
            tree.Dialogs.AnswerNextUserString("Broad");
            Get<IEditCommands>().AskToRenameState(looks.States.Single(state => state.Name == "Wide"), root);
        }
        else
        {
            Delete(tree, root, looks, wholeCategory: false).ShouldContain("G0.I0.LooksState in Game");
        }

        tree.Grid.ReadSaved(game).GetDefaultStateOrThrow().GetValue("G0.I0.LooksState").ShouldBe(rename ? "Broad" : null);
        UndoAndRedoShouldBeExact(tree, before, steps);
    }

    // The same lookup finds what a rename updates.
    [AvaloniaFact]
    public void RenamingAState_UpdatesTheValuesSetThroughAnExposure()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ComponentSave root, StateSaveCategory looks) = AddRoot(tree);
        root.GetDefaultStateOrThrow().SetValue("LooksState", "Wide", "Looks");
        ComponentSave outer = tree.Project.AddComponent("Outer");
        tree.Project.AddInstance(outer, "Inst", "Root");
        Expose(outer, "Inst", "LooksState", "CardLooks").Value = "Small";
        ScreenSave game = tree.Project.AddScreen("Game");
        tree.Project.AddInstance(game, "O", "Outer");
        game.GetDefaultStateOrThrow().SetValue("O.CardLooks", "Wide", "Looks");
        ProjectFileSnapshot before = Start(tree, root);
        int steps = tree.UndoManager.History.UndoIndex;
        tree.Dialogs.AnswerNextUserString("Broad");

        Get<IEditCommands>().AskToRenameState(looks.States.Single(state => state.Name == "Wide"), root);

        tree.Grid.ReadSaved(root).GetDefaultStateOrThrow().GetValue("LooksState").ShouldBe("Broad");
        tree.Grid.ReadSaved(outer).GetDefaultStateOrThrow().GetValue("Inst.LooksState").ShouldBe("Small");
        tree.Grid.ReadSaved(game).GetDefaultStateOrThrow().GetValue("O.CardLooks").ShouldBe("Broad");
        UndoAndRedoShouldBeExact(tree, before, steps);
    }

    private static List<string> ErrorRows()
    {
        object content = Get<AvaloniaTabManager>().AllTabs.Single(tab => tab.Title == "Errors").Content;
        AllErrorsViewModel errors = content as AllErrorsViewModel ?? (AllErrorsViewModel)((Control)content).DataContext!;
        return errors.Errors.Select(error => error.Message).Where(message => message.Contains("Looks")).ToList();
    }

    // Root shows a Box 150 high (a Container's height), 80 in the state Wide and 40 in Small.
    private static (ComponentSave Root, StateSaveCategory Looks) AddRoot(ProjectTreeHarness tree)
    {
        ComponentSave root = tree.Project.AddComponent("Root");
        tree.Project.AddInstance(root, "Box", "Container");
        Expose(root, "Box", "Height", "BoxHeight").SetsValue = false;
        StateSaveCategory looks = tree.Project.AddCategory(root, "Looks");
        tree.Project.AddState(root, looks, "Wide").SetValue("Box.Height", 80f, "float");
        tree.Project.AddState(root, looks, "Small").SetValue("Box.Height", 40f, "float");
        return (root, looks);
    }

    private static ComponentSave AddDerived(ProjectTreeHarness tree, string name, string baseType)
    {
        ComponentSave derived = tree.Project.AddComponent(name, baseType);
        Get<IInheritanceSync>().ReplaceInheritedInstances(derived);
        return derived;
    }

    private static VariableSave Expose(ElementSave element, string instance, string variable, string name)
    {
        VariableSave exposed = Get<IExposeVariableLogic>().Expose(element, element.GetInstance(instance)!, variable, name);
        exposed.SetsValue = true;
        return exposed;
    }

    private static ProjectFileSnapshot Start(ProjectTreeHarness tree, ComponentSave selected)
    {
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Input.Layout();
        tree.Click(tree.NodeFor(selected));
        return tree.SnapshotFiles();
    }

    // Returns the question the tool asked.
    private static string Delete(ProjectTreeHarness tree, ComponentSave root, StateSaveCategory looks, bool wholeCategory)
    {
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        if (wholeCategory)
        {
            Get<IEditCommands>().AskToDeleteStateCategory(looks, root);
        }
        else
        {
            Get<IEditCommands>().AskToDeleteState(looks.States.Single(state => state.Name == "Wide"), root);
        }
        tree.Grid.Settle();
        return tree.Dialogs.LastMessage.ShouldNotBeNull().Message.ShouldNotBeNull();
    }

    private static void ShouldBeExposedWithNoValue(ProjectTreeHarness tree, ComponentSave element, string name, string exposedName)
    {
        VariableSave saved = tree.Grid.ReadSaved(element).GetDefaultStateOrThrow().GetVariableSave(name).ShouldNotBeNull(element.Name);
        (saved.ExposedAsName, saved.Value, saved.SetsValue).ShouldBe((exposedName, null, false), element.Name);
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
