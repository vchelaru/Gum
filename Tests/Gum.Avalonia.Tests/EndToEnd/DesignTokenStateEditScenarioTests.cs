using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>Design token bindings (#8975) through the States tab: duplicate a bound state, rename its category.</summary>
public class DesignTokenStateEditScenarioTests
{
    private static string Json(int md) =>
        "{ \"spacing\": { \"md\": { \"$type\": \"dimension\", \"$value\": \"" + md + "px\" } } }";

    private static ComponentSave Button(ProjectTreeHarness tree) =>
        tree.Project.Project.Components.Single(component => component.Name == "Button");

    private static void ChangeTokens(ProjectTreeHarness tree, int md)
    {
        string path = Path.Combine(tree.Project.ProjectFolder, "Brand.tokens.json");
        File.WriteAllText(path, Json(md));
        TestAppBuilder.Services.GetRequiredService<FileChangeReactionLogic>().ReactToFileChanged(new FilePath(path));
        tree.Grid.Settle();
    }

    private static ProjectTreeHarness CreateBoundBigState()
    {
        ProjectTreeHarness tree = new ProjectTreeHarness();
        File.WriteAllText(Path.Combine(tree.Project.ProjectFolder, "Brand.tokens.json"), Json(16));
        tree.Project.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        ComponentSave button = tree.Project.AddComponent("Button");
        StateSave big = tree.Project.AddState(button, tree.Project.AddCategory(button, "Look"), "Big");
        tree.Click(tree.NodeFor(button));
        tree.States.Click(tree.States.ItemFor("Look", "Big"));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Width = {Brand:spacing.md} * 2");
        return tree;
    }

    [AvaloniaFact]
    public void DuplicatingABoundState_TheCopyKeepsTheBinding_AndBothRebake()
    {
        using ProjectTreeHarness tree = CreateBoundBigState();
        tree.States.RightClick(tree.States.ItemFor("Look", "Big"));
        tree.States.PickMenu("Duplicate \"Big\"");

        StateSave copy = Button(tree).Categories.Single().States.Single(state => state.Name != "Big");
        copy.GetVariableListSave("VariableReferences")!.ValueAsIList.Cast<string>().ShouldBe(new[] { "Width = {Brand:spacing.md} * 2" });
        copy.GetVariableSave("Width")!.Value.ShouldBe(32f);

        ChangeTokens(tree, 5);
        foreach (StateSave state in Button(tree).Categories.Single().States)
        {
            state.GetVariableSave("Width")!.Value.ShouldBe(10f, state.Name);
        }
    }

    [AvaloniaFact]
    public void RenamingTheCategoryOfABoundState_KeepsTheBinding_AndItRebakes()
    {
        using ProjectTreeHarness tree = CreateBoundBigState();
        tree.Dialogs.AnswerNextUserString("Size");
        tree.States.RightClick(tree.States.ItemFor("Look"));
        tree.States.PickMenu("Rename Category");

        StateSaveCategory category = Button(tree).Categories.Single();
        category.Name.ShouldBe("Size");
        ChangeTokens(tree, 7);
        Button(tree).Categories.Single().States.Single().GetVariableSave("Width")!.Value.ShouldBe(14f);
    }

    [AvaloniaFact]
    public void RenamingACategoryNamedLikeTheAlias_DoesNotRewriteTokenReferences()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        File.WriteAllText(Path.Combine(tree.Project.ProjectFolder, "Brand.tokens.json"), Json(16));
        tree.Project.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        ComponentSave button = tree.Project.AddComponent("Button");
        tree.Project.AddState(button, tree.Project.AddCategory(button, "Brand"), "On");
        tree.Click(tree.NodeFor(button));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Width = {Brand:spacing.md}");

        tree.Dialogs.AnswerNextUserString("Theme");
        tree.States.RightClick(tree.States.ItemFor("Brand"));
        tree.States.PickMenu("Rename Category");

        Button(tree).DefaultState.GetVariableListSave("VariableReferences")!.ValueAsIList.Cast<string>()
            .ShouldBe(new[] { "Width = {Brand:spacing.md}" });
    }
}
