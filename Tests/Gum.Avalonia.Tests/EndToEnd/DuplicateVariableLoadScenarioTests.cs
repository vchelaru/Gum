using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.Errors;
using Gum.ProjectServices;
using Gum.Services;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Vector2 = System.Numerics.Vector2;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9481: a state holding two entries for one variable, as a source control merge leaves it. Opening the project
/// keeps both values in the file, the Errors tab lists what gumcli check does, and
/// editing changes only the value in use.
/// </summary>
[Trait("Category", "EndToEnd")]
public class DuplicateVariableLoadScenarioTests
{
    private static IServiceProvider Services => TestAppBuilder.Services;

    [AvaloniaTheory]
    [InlineData("Harness.gumx", "Screen", false)]
    [InlineData("Harness.gumx", "Component", true)]
    [InlineData("Harness.gumx", "Standard", false)]
    [InlineData("Harness.gumj", "Component", false)]
    [InlineData("Harness.gumj", "Standard", true)]
    public void OpeningAProject_KeepsBothValues_AndListsTheErrorsGumcliCheckLists(string projectFileName, string kind, bool inCategoryState)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness(projectFileName);
        string elementName = kind == "Standard" ? "Polygon" : "Holder";
        ElementSave element = kind switch
        {
            "Screen" => tree.Project.AddScreen(elementName),
            "Component" => tree.Project.AddComponent(elementName, "Polygon"),
            _ => tree.Project.Standard(elementName),
        };
        string prefix = "";
        if (kind == "Screen")
        {
            tree.Project.AddInstance(element, "Box", "Polygon");
            prefix = "Box.";
        }
        StateSave state = inCategoryState
            ? tree.Project.AddState(element, tree.Project.AddCategory(element, "Look"), "On")
            : element.GetDefaultStateOrThrow();
        SetTwice(state, prefix + "X", 20f, 300f);
        SetPointsTwice(state, prefix + "Points", 7f, 9f);

        tree.Project.SaveAndReload();

        // What the tool holds, then what it left on disk.
        AssertBothKept(Reopened(tree, elementName), inCategoryState, prefix);
        GumProjectSave onDisk = new ProjectLoader().Load(tree.Project.ProjectFilePath).Project!;
        ElementSave elementOnDisk = onDisk.AllElements.Single(item => item.Name == elementName);
        AssertBothKept(elementOnDisk, inCategoryState, prefix);

        tree.SelectedState.SelectedElement = Reopened(tree, elementName);
        string[] shown = DuplicateRows().Select(row => row.Message).ToArray();
        string[] checkedByCli = Services.GetRequiredService<IHeadlessErrorChecker>().GetErrorsFor(elementOnDisk, onDisk)
            .Where(error => error.Code == "GUM0022").Select(error => error.Message).ToArray();
        shown.ShouldBe(checkedByCli);
        shown.Length.ShouldBe(2);
        shown[0].ShouldContain($"\"{prefix}X\"");
        shown[0].ShouldContain("20, 300");
        shown[1].ShouldContain($"\"{prefix}Points\"");
        tree.ThrowIfCrashed();
    }

    [AvaloniaFact]
    public void OpeningAProject_CollapsesAnExactDuplicate_WithoutAnError()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ScreenSave screen = tree.Project.AddScreen("Main");
        tree.Project.AddInstance(screen, "Box", "Polygon");
        SetTwice(screen.GetDefaultStateOrThrow(), "Box.X", 20f, 20f);
        SetPointsTwice(screen.GetDefaultStateOrThrow(), "Box.Points", 7f, 7f);

        tree.Project.SaveAndReload();

        StateSave state = Reopened(tree, "Main").GetDefaultStateOrThrow();
        state.Variables.Where(variable => variable.Name == "Box.X").ShouldHaveSingleItem().Value.ShouldBe(20f);
        state.VariableLists.Where(list => list.Name == "Box.Points").ShouldHaveSingleItem();
        tree.Click(tree.NodeFor(Reopened(tree, "Main")));
        DuplicateRows().ShouldBeEmpty();
    }

    [AvaloniaFact]
    public void EditingADuplicate_ChangesTheValueInUse_AndKeepsTheOther()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ScreenSave screen = ReopenWithBoxX(tree, 20f, 300f);
        tree.Click(tree.NodeFor(screen.Instances.Single()));
        tree.Grid.FieldText("X").ShouldBe("300");

        tree.Grid.TypeAndEnter("X", "400");
        tree.ThrowIfCrashed();

        BoxX(screen).ShouldBe(new object?[] { 20f, 400f });
        BoxX(tree.Grid.ReadSaved(screen)).ShouldBe(new object?[] { 20f, 400f });
        DuplicateRows().ShouldHaveSingleItem().Message.ShouldContain("20, 400");

        tree.Undo();
        tree.ThrowIfCrashed();
        BoxX(screen).ShouldBe(new object?[] { 20f, 300f });
        tree.Redo();
        tree.ThrowIfCrashed();
        BoxX(screen).ShouldBe(new object?[] { 20f, 400f });
    }

    [AvaloniaFact]
    public void MakeDefault_RemovesBothValues_AndUndoRestoresThem()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ScreenSave screen = ReopenWithBoxX(tree, 20f, 300f);
        tree.Click(tree.NodeFor(screen.Instances.Single()));

        tree.Grid.PickRowMenuItem("X", "Make Default");
        tree.ThrowIfCrashed();

        BoxX(screen).ShouldBeEmpty();
        BoxX(tree.Grid.ReadSaved(screen)).ShouldBeEmpty();
        DuplicateRows().ShouldBeEmpty();

        tree.Undo();
        tree.ThrowIfCrashed();
        BoxX(screen).ShouldBe(new object?[] { 20f, 300f });
    }

    [AvaloniaFact]
    public void ExposedDuplicate_ShowsOneRow_AndGeneratesOneProperty()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = code.Project.AddComponent("Card");
        code.Project.AddInstance(card, "Label", "Text");
        foreach (string text in new[] { "Hi", "Bye" })
        {
            card.GetDefaultStateOrThrow().Variables.Add(new VariableSave
            {
                Name = "Label.Text", Type = "string", Value = text, SetsValue = true, ExposedAsName = "LabelText"
            });
        }
        code.Project.SaveAndReload();
        ComponentSave reopened = code.Project.Project.Components.Single(component => component.Name == "Card");
        reopened.GetDefaultStateOrThrow().VariablesInFile.Count(variable => variable.Name == "Label.Text").ShouldBe(2);
        code.Select(reopened);

        code.Tree.Grid.Grid.Categories.SelectMany(category => category.Members)
            .Count(member => member.DisplayName == "Label Text").ShouldBe(1);
        code.SetUpManualGeneration();
        code.ClickGenerate();

        string generated = File.ReadAllText(code.CodeFile("Components/Card.Generated.cs"));
        generated.Split("public string LabelText").Length.ShouldBe(2);
        code.Tree.ThrowIfCrashed();
    }

    private static ScreenSave ReopenWithBoxX(ProjectTreeHarness tree, float first, float second)
    {
        ScreenSave screen = tree.Project.AddScreen("Main");
        tree.Project.AddInstance(screen, "Box", "Container");
        SetTwice(screen.GetDefaultStateOrThrow(), "Box.X", first, second);
        tree.Project.SaveAndReload();
        ScreenSave reopened = (ScreenSave)Reopened(tree, "Main");
        tree.Click(tree.NodeFor(reopened));
        tree.ThrowIfCrashed();
        return reopened;
    }

    private static object?[] BoxX(ElementSave element) => element.GetDefaultStateOrThrow().VariablesInFile
        .Where(variable => variable.Name == "Box.X").Select(variable => variable.Value).ToArray();

    private static ElementSave Reopened(ProjectTreeHarness tree, string name) =>
        tree.Project.Project.AllElements.Single(element => element.Name == name);

    private static void SetTwice(StateSave state, string name, float first, float second)
    {
        state.Variables.RemoveAll(variable => variable.Name == name);
        state.Variables.Add(new VariableSave { Name = name, Type = "float", Value = first, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = name, Type = "float", Value = second, SetsValue = true });
    }

    private static void SetPointsTwice(StateSave state, string name, float first, float second)
    {
        state.VariableLists.RemoveAll(list => list.Name == name);
        foreach (float x in new[] { first, second })
        {
            state.VariableLists.Add(new VariableListSave<Vector2>
            {
                Name = name,
                Type = "Vector2",
                Value = new List<Vector2> { new Vector2(x, 0), new Vector2(50, 0), new Vector2(50, 50), new Vector2(x, 0) }
            });
        }
    }

    private static void AssertBothKept(ElementSave element, bool inCategoryState, string prefix)
    {
        StateSave state = inCategoryState ? element.Categories.Single(category => category.Name == "Look").States.Single()
            : element.GetDefaultStateOrThrow();
        state.Variables.Count(variable => variable.Name == prefix + "X").ShouldBe(1);
        state.VariablesInFile.Where(variable => variable.Name == prefix + "X").Select(variable => variable.Value)
            .ShouldBe(new object?[] { 20f, 300f });
        state.VariableListsInFile.Where(list => list.Name == prefix + "Points").Select(list => ((Vector2)list.ValueAsIList[0]!).X)
            .ShouldBe(new[] { 7f, 9f });
    }

    private static ErrorViewModel[] DuplicateRows() =>
        ((AllErrorsViewModel)((Control)ErrorsTab().Content).DataContext!).Errors.Where(error => error.Code == "GUM0022").ToArray();

    private static AvaloniaPluginTab ErrorsTab() =>
        ((AvaloniaTabManager)Services.GetRequiredService<ITabManager>()).AllTabs.Single(tab => tab.Title == "Errors");
}
