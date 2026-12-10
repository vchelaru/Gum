using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Plugins.InternalPlugins.DesignTokens;
using Gum.ProjectServices;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// The Tokens tab's Show usages takes the user to a row that reads the token, as a Set by link does: it selects the
/// element, instance and state, and focuses the variable's row (#9018).
/// </summary>
public class DesignTokenUsageNavigationScenarioTests
{
    [AvaloniaFact]
    public void ShowingAUsageInACategoryState_SelectsItsInstanceAndState_AndFocusesTheRow()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = grid.Project.AddComponent("Card");
        InstanceSave background = grid.Project.AddInstance(card, "Background", "Container");
        StateSaveCategory category = grid.Project.AddCategory(card, "Look");
        StateSave highlighted = grid.Project.AddState(card, category, "Highlighted");
        ComponentSave other = grid.Project.AddComponent("Other");
        grid.Select(other);

        TestAppBuilder.Services.GetRequiredService<IDesignTokenUsageNavigator>()
            .Show(new DesignTokenUsage(card, highlighted, "Background.Y", false));
        grid.Settle();

        grid.SelectedState.SelectedElement.ShouldBe(card);
        grid.SelectedState.SelectedInstance.ShouldBe(background);
        grid.SelectedState.SelectedStateSave.ShouldBe(highlighted);
        grid.FocusedMemberName().ShouldBe("Background.Y");
    }

    [AvaloniaFact]
    public void ShowingAUsageOnTheElementItself_SelectsTheElement_AndFocusesItsRow()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = grid.Project.AddComponent("Card");
        grid.Project.AddInstance(card, "Background", "Container");
        grid.Select(grid.Project.AddComponent("Other"));

        TestAppBuilder.Services.GetRequiredService<IDesignTokenUsageNavigator>()
            .Show(new DesignTokenUsage(card, card.DefaultState!, "Height", false));
        grid.Settle();

        grid.SelectedState.SelectedElement.ShouldBe(card);
        grid.SelectedState.SelectedInstance.ShouldBeNull();
        grid.FocusedMemberName().ShouldBe("Height");
    }

    [AvaloniaFact]
    public void ShowingABBCodeTextUsage_SelectsTheTextInstance_AndFocusesItsTextRow()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = grid.Project.AddComponent("Card");
        InstanceSave label = grid.Project.AddInstance(card, "Label", "Text");
        grid.Select(grid.Project.AddComponent("Other"));

        TestAppBuilder.Services.GetRequiredService<IDesignTokenUsageNavigator>()
            .Show(new DesignTokenUsage(card, card.DefaultState!, "Label.Text", true));
        grid.Settle();

        grid.SelectedState.SelectedElement.ShouldBe(card);
        grid.SelectedState.SelectedInstance.ShouldBe(label);
        grid.FocusedMemberName().ShouldBe("Label.Text");
    }

    [AvaloniaFact]
    public void ShowingAUsage_BringsTheVariablesTabForward()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = grid.Project.AddComponent("Card");
        grid.Select(grid.Project.AddComponent("Other"));
        ToolStartup.VariablesTab.IsSelected = false;
        ToolStartup.VariablesTab.IsSelected.ShouldBeFalse();

        TestAppBuilder.Services.GetRequiredService<IDesignTokenUsageNavigator>()
            .Show(new DesignTokenUsage(card, card.DefaultState!, "Height", false));
        grid.Settle();

        ToolStartup.VariablesTab.IsSelected.ShouldBeTrue();
        grid.FocusedMemberName().ShouldBe("Height");
    }
}
