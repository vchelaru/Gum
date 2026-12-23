using Avalonia.Headless.XUnit;
using AvaloniaDataUi.Controls;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// Default selects a state of the instance's type that has reference lines. A category state neither shows nor stores
/// those lines, and can override the variables they set.
/// </summary>
public class SelectedStateLinesInCategoryStateScenarioTests
{
    [AvaloniaFact]
    public void AddingALine_StoresOnlyThatLine()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        StateSave hovered = SelectInstanceInHovered(grid);

        grid.TypeLinesAndApply("VariableReferences", ShownLines(grid).Append("X = Y").ToArray());

        hovered.GetVariableListSave("One.VariableReferences")!.ValueAsIList.ShouldBe(new[] { "X = Y" });
        hovered.GetVariableSave("One.Width").ShouldBeNull();
    }

    [AvaloniaFact]
    public void AVariableTheLinesSet_CanBeOverridden()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        StateSave hovered = SelectInstanceInHovered(grid);
        grid.Member("Width").IsReadOnly.ShouldBeFalse();
        ShownLines(grid).ShouldBeEmpty();

        grid.TypeAndEnter("Width", "50");

        hovered.GetVariableSave("One.Width")!.Value.ShouldBe(50f);
    }

    private static string[] ShownLines(VariableGridHarness grid) =>
        (grid.Editor<StringListTextBoxDisplay>("VariableReferences").EditorTextBox.Text ?? "")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static StateSave SelectInstanceInHovered(VariableGridHarness grid)
    {
        ComponentSave icon = grid.Project.AddComponent("Icon");
        StateSave unique = grid.Project.AddState(icon, grid.Project.AddCategory(icon, "Style"), "Unique");
        unique.SetValue("Height", 44f, "float");
        unique.SetValue("Width", 44f, "float");
        unique.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences",
            Type = "string",
            Value = new List<string> { "Width = Height" },
        });
        ComponentSave card = grid.Project.AddComponent("Card");
        InstanceSave one = grid.Project.AddInstance(card, "One", "Icon");
        card.GetDefaultStateOrThrow().SetValue("One.StyleState", "Unique", "Style");
        StateSave hovered = grid.Project.AddState(card, grid.Project.AddCategory(card, "Look"), "Hovered");
        grid.Select(card);
        grid.Select(hovered);
        grid.Select(one);
        grid.SelectedState.SelectedStateSave.ShouldBe(hovered);
        return hovered;
    }
}
