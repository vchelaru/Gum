using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using AvaloniaDataUi.Controls;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Plugins.Errors;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9715: an edit elsewhere takes away the variable a reference line sets. The Errors tab names the line, the Variable
/// References box shows it, and removing it there clears the error.
/// </summary>
[Trait("Category", "EndToEnd")]
public class ReferenceSetsMissingVariableScenarioTests
{
    private static T Get<T>() where T : notnull => TestAppBuilder.Services.GetRequiredService<T>();

    [AvaloniaFact]
    public void ABaseTypeChange_ThatTakesTheVariableAway_ReportsTheLine_UntilItIsRemoved()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave root = tree.Project.AddComponent("Root");
        tree.Project.AddInstance(root, "Box", "Container");
        Get<IExposeVariableService>().ExposeVariable(root.GetInstance("Box")!, "Height", "BoxHeight").Succeeded.ShouldBeTrue();
        ComponentSave card = tree.Project.AddComponent("Card", "Root");
        Get<IInheritanceSync>().ReplaceInheritedInstances(card);
        ScreenSave game = tree.Project.AddScreen("Game");
        InstanceSave target = tree.Project.AddInstance(game, "D", "Card");
        InstanceSave source = tree.Project.AddInstance(game, "C", "Container");
        Start(tree);
        tree.Grid.Select(target);
        tree.Grid.TypeLinesAndApply("VariableReferences", "BoxHeight = C.Width");
        ErrorRows().ShouldBeEmpty();

        tree.Click(tree.NodeFor(card));
        tree.Grid.PickComboItem("BaseType", "Container");

        // The line still writes when its source changes.
        tree.Grid.Select(source);
        tree.Grid.TypeAndEnter("Width", "77");
        tree.Grid.ReadSaved(game).GetDefaultStateOrThrow().GetValue("D.BoxHeight").ShouldBe(77f);
        ReportsTheLineUntilRemoved(tree, () => tree.Grid.Select(target), "D.VariableReferences", "BoxHeight = C.Width", "Card");
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void DeletingACategory_ALineSets_ReportsTheLine_UntilItIsRemoved(bool onInstance)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave root = tree.Project.AddComponent("Root");
        StateSaveCategory looks = tree.Project.AddCategory(root, "Looks");
        tree.Project.AddState(root, looks, "Wide").SetValue("Width", 80f, "float");
        ScreenSave game = tree.Project.AddScreen("Game");
        InstanceSave instance = tree.Project.AddInstance(game, "D", "Root");
        Start(tree);
        Action select = onInstance ? () => tree.Grid.Select(instance) : () => tree.Grid.Select(root);
        select();
        tree.Grid.TypeLinesAndApply("VariableReferences", "LooksState = \"Wide\"");
        ErrorRows().ShouldBeEmpty();

        tree.Click(tree.NodeFor(root));
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        Get<IEditCommands>().AskToDeleteStateCategory(looks, root);
        tree.Grid.Settle();

        // An edit applies the element's lines again, which stores the dead value.
        select();
        tree.Grid.TypeAndEnter("X", "12");
        ReportsTheLineUntilRemoved(tree, select, onInstance ? "D.VariableReferences" : "VariableReferences", "LooksState = \"Wide\"", "Root");
    }

    private static void ReportsTheLineUntilRemoved(ProjectTreeHarness tree, Action select, string list, string line, string type)
    {
        select();
        tree.Grid.Settle();
        ErrorRows().ShouldHaveSingleItem().ShouldContain($"the {list} line \"{line}\" sets \"{line.Split(' ')[0]}\", which \"{type}\" does not have");
        tree.Grid.Editor<StringListTextBoxDisplay>("VariableReferences").EditorTextBox.Text.ShouldNotBeNull().Trim().ShouldBe(line);

        tree.Grid.TypeLinesAndApply("VariableReferences");

        ErrorRows().ShouldBeEmpty();
    }

    private static void Start(ProjectTreeHarness tree)
    {
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Input.Layout();
    }

    private static List<string> ErrorRows()
    {
        object content = Get<AvaloniaTabManager>().AllTabs.Single(tab => tab.Title == "Errors").Content;
        AllErrorsViewModel errors = content as AllErrorsViewModel ?? (AllErrorsViewModel)((Control)content).DataContext!;
        return errors.Errors.Select(error => error.Message).Where(message => message.Contains("does not have")).ToList();
    }
}
