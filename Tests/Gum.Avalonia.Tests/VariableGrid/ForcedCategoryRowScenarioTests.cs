using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// A Forms component whose behavior picks a category state from a Forms value (ButtonCategoryState from IsEnabled)
/// always shows that state on top of Default, so a Default value the category sets never shows.
/// </summary>
public class ForcedCategoryRowScenarioTests
{
    private const string ButtonLine = "ButtonCategoryState = IsEnabled ? \"Enabled\" : \"Disabled\"";

    [AvaloniaFact]
    public void DefaultSelected_VariableTheForcedCategorySets_RowIsEditable()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = AddButton(grid, ButtonLine);

        grid.Select(button);
        grid.Select(ring);

        grid.Member("Visible").IsReadOnly.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void DefaultSelected_VariableTheForcedCategoryDoesNotSet_RowIsEditable()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = AddButton(grid, ButtonLine);

        grid.Select(button);
        grid.Select(ring);

        grid.Member("Y").IsReadOnly.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void CategoryStateSelected_VariableItsCategorySets_RowIsEditable()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = AddButton(grid, ButtonLine);

        grid.Select(button);
        grid.Select(ring);
        grid.Select(button.Categories.Single().States.First());

        grid.Member("Visible").IsReadOnly.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void NoBehaviorLinePicksTheCategory_DefaultSelected_RowIsEditable()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = AddButton(grid, behaviorLine: null);

        grid.Select(button);
        grid.Select(ring);

        grid.Member("Visible").IsReadOnly.ShouldBeFalse();
    }

    /// <summary>
    /// A Button component with a Rectangle instance named Ring and a ButtonCategory whose Enabled and Disabled
    /// states both set Ring.Visible and Ring.Red/Green/Blue. With <paramref name="behaviorLine"/>, a ButtonBehavior
    /// (IsEnabled declared true) carries that line.
    /// </summary>
    internal static (ComponentSave Button, InstanceSave Ring) AddButton(VariableGridHarness grid, string? behaviorLine)
    {
        GumExpressionService.Initialize();
        ComponentSave button = grid.Project.AddComponent("Button");
        if (behaviorLine != null)
        {
            BehaviorSave behavior = new BehaviorSave { Name = "ButtonBehavior" };
            behavior.FormsProperties.Add(new VariableSave { Type = "bool", Name = "IsEnabled", Value = true });
            behavior.ToolOnlyVariableReferences.Add(behaviorLine);
            grid.Project.Project.Behaviors.Add(behavior);
            button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ButtonBehavior" });
        }
        InstanceSave ring = grid.Project.AddInstance(button, "Ring", "Rectangle");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        foreach ((string name, bool visible, int red) in new[] { ("Enabled", true, 10), ("Disabled", false, 20) })
        {
            StateSave state = grid.Project.AddState(button, category, name);
            state.SetValue("Ring.Visible", visible, "bool");
            state.SetValue("Ring.Red", red, "int");
            state.SetValue("Ring.Green", red, "int");
            state.SetValue("Ring.Blue", red, "int");
        }
        return (button, ring);
    }
}
