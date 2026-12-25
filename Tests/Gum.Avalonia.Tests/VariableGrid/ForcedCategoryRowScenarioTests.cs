using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.ProjectServices.Editing;
using Shouldly;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// A Forms component whose behavior picks a category state from a Forms value (ButtonCategoryState from IsEnabled)
/// always shows that state on top of Default, so a Default value the category sets never shows.
/// </summary>
public class ForcedCategoryRowScenarioTests
{
    private const string ButtonLine = "ButtonCategoryState = IsEnabled ? \"Enabled\" : \"Disabled\"";

    [AvaloniaFact]
    public void DefaultSelected_VariableTheForcedCategorySets_RowIsReadOnly_WithATooltipNamingTheCategory()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = AddButton(grid, ButtonLine);

        grid.Select(button);
        grid.Select(ring);

        InstanceMember visible = grid.Member("Visible");
        visible.IsReadOnly.ShouldBeTrue();
        visible.ToolTipText.ShouldNotBeNull().ShouldContain("Edit it in the \"ButtonCategory\" states");
        ToolTip.GetTip(grid.Row("Visible")).ShouldBe(visible.ToolTipText);
    }

    [AvaloniaFact]
    public void DefaultSelected_ColorTheForcedCategorySets_SwatchIsReadOnly_WithTheTooltip()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = AddButton(grid, ButtonLine);

        grid.Select(button);
        grid.Select(ring);

        InstanceMember color = grid.Member("StrokeColor");
        color.IsReadOnly.ShouldBeTrue();
        color.ToolTipText.ShouldNotBeNull().ShouldContain("ButtonCategory");
    }

    [AvaloniaFact]
    public void ButtonInstanceInAScreen_ExposedVariableTheForcedCategorySets_RowIsReadOnly()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, _) = AddButton(grid, ButtonLine);
        button.GetDefaultStateOrThrow().SetValue("Ring.Visible", true, "bool");
        button.GetDefaultStateOrThrow().GetVariableSave("Ring.Visible").ExposedAsName = "RingVisible";
        ScreenSave screen = grid.Project.AddScreen("MenuScreen");
        InstanceSave instance = grid.Project.AddInstance(screen, "ButtonInstance", "Button");

        grid.Select(screen);
        grid.Select(instance);

        grid.Member("RingVisible").IsReadOnly.ShouldBeTrue();
        grid.Member("X").IsReadOnly.ShouldBeFalse();
    }

    // The control picks its state from IsEnabled whatever the instance's default stores (#9717, #9747); a selected state storing one
    // shows its own, unless it also disables the control.
    [AvaloniaTheory]
    [InlineData(true, false, false, true)]
    [InlineData(true, true, false, false)]
    [InlineData(false, false, false, true)]
    [InlineData(false, true, true, true)]
    public void InstanceStoringACategoryState_ExposedVariableTheCategorySets_RowIsReadOnlyWhenTheControlDecides(
        bool isBaseDisabled, bool isStoredInSelectedState, bool isDisabledBesideIt, bool isReadOnly)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, _) = AddButton(grid, ButtonLine);
        StateSave buttonDefault = button.GetDefaultStateOrThrow();
        buttonDefault.SetValue("Ring.Visible", true, "bool");
        buttonDefault.GetVariableSave("Ring.Visible").ExposedAsName = "RingVisible";
        if (isBaseDisabled)
        {
            buttonDefault.SetValue("IsEnabled", false, "bool");
        }
        ScreenSave screen = grid.Project.AddScreen("MenuScreen");
        InstanceSave instance = grid.Project.AddInstance(screen, "ButtonInstance", "Button");
        StateSave state = isStoredInSelectedState
            ? grid.Project.AddState(screen, grid.Project.AddCategory(screen, "Mode"), "Lit")
            : screen.GetDefaultStateOrThrow();
        state.SetValue("ButtonInstance.ButtonCategoryState", "Enabled", "ButtonCategory");
        if (isDisabledBesideIt)
        {
            state.SetValue("ButtonInstance.IsEnabled", false, "bool");
        }

        grid.Select(screen);
        grid.Select(instance);
        if (isStoredInSelectedState)
        {
            grid.Select(state);
        }

        grid.Member("RingVisible").IsReadOnly.ShouldBe(isReadOnly);
        new VariableLocks(screen, instance, state).IsLocked("RingVisible").ShouldBe(isReadOnly);
    }

    [AvaloniaFact]
    public void VariableAddedToTheCategory_ShowsReadOnlyInDefault_AndUndoMakesItEditableAgain()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = AddButton(grid, ButtonLine);
        grid.Select(button);
        grid.Select(ring);
        grid.Select(button.Categories.Single().States.First());
        grid.TypeAndEnter("X", "70");

        grid.Select(grid.SelectedState.SelectedElement!.DefaultState!);
        grid.Member("X").IsReadOnly.ShouldBeTrue();

        // Undo selects the state it changed (Enabled); back in Default the row reads the restored category.
        grid.Undo();
        grid.Select(grid.SelectedState.SelectedElement!.DefaultState!);
        grid.Member("X").IsReadOnly.ShouldBeFalse();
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
    /// states both set Ring.Visible and Ring.StrokeRed/Green/Blue. With <paramref name="behaviorLine"/>, a ButtonBehavior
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
            state.SetValue("Ring.StrokeRed", red, "int");
            state.SetValue("Ring.StrokeGreen", red, "int");
            state.SetValue("Ring.StrokeBlue", red, "int");
        }
        return (button, ring);
    }
}
