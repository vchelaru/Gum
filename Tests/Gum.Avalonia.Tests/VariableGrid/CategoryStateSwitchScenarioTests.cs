using Avalonia.Headless.XUnit;
using AvaloniaDataUi;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// Clicking a state's category in the States tab, then a state again: the category's view shows what a
/// fresh selection of it shows, and the state's rows come back with their editors, showing what a fresh
/// selection of the state shows.
/// </summary>
public class CategoryStateSwitchScenarioTests
{
    [AvaloniaFact]
    public void StateThenCategoryThenState_KeepsTheStateRows()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        grid.Project.AddComponent("Other");
        ComponentSave slider = DarkProSliderSetByScenarioTests.LoadSlider(grid);
        StateSaveCategory category = slider.Categories.Single();
        StateSave disabled = category.States.Single(state => state.Name == "Disabled");
        DarkProSliderSetByScenarioTests.Show(grid, slider, slider.Instances.Single(instance => instance.Name == "TrackBackground"));
        SingleDataUiContainer widthRow = grid.Row("Width");

        grid.SelectCategory(category);
        grid.Select(disabled);

        grid.Row("Width").ShouldBeSameAs(widthRow);
    }

    [AvaloniaFact]
    public void GoingThroughTheCategory_ShowsWhatAFreshSelectionShows()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        grid.Project.AddComponent("Other");
        ComponentSave slider = DarkProSliderSetByScenarioTests.LoadSlider(grid);
        StateSaveCategory category = slider.Categories.Single();
        List<StateSave> states = new List<StateSave> { slider.GetDefaultStateOrThrow() };
        states.AddRange(category.States);
        InstanceSave?[] shownObjects = { null, slider.Instances.Single(instance => instance.Name == "TrackBackground") };

        foreach (InstanceSave? instance in shownObjects)
        {
            string shown = instance?.Name ?? slider.Name;
            DarkProSliderSetByScenarioTests.Show(grid, slider, instance);
            grid.SelectCategory(category);
            List<string> freshCategory = StateClickRowReuseScenarioTests.Snapshot(grid);
            Dictionary<StateSave, List<string>> fresh = new Dictionary<StateSave, List<string>>();
            foreach (StateSave state in states)
            {
                DarkProSliderSetByScenarioTests.Show(grid, slider, instance);
                grid.Select(state);
                fresh[state] = StateClickRowReuseScenarioTests.Snapshot(grid);
            }

            DarkProSliderSetByScenarioTests.Show(grid, slider, instance);
            for (int i = 1; i <= states.Count; i++)
            {
                StateSave state = states[i % states.Count];
                grid.SelectCategory(category);
                StateClickRowReuseScenarioTests.Snapshot(grid).ShouldBe(freshCategory, $"{shown}: {states[i - 1].Name} -> category");
                ShouldEditExactlyTheShownRows(grid, $"{shown}: category");

                grid.Select(state);
                StateClickRowReuseScenarioTests.Snapshot(grid).ShouldBe(fresh[state], $"{shown}: category -> {state.Name}");
                ShouldEditExactlyTheShownRows(grid, $"{shown}: {state.Name}");
            }
        }
    }

    [AvaloniaFact]
    public void GoingThroughTheCategory_WithAFilter_ShowsWhatAFreshSelectionShows_AndAllRowsOnceCleared()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        grid.Project.AddComponent("Other");
        ComponentSave slider = DarkProSliderSetByScenarioTests.LoadSlider(grid);
        StateSaveCategory category = slider.Categories.Single();
        StateSave disabled = category.States.Single(state => state.Name == "Disabled");
        InstanceSave track = slider.Instances.Single(instance => instance.Name == "TrackBackground");
        DarkProSliderSetByScenarioTests.Show(grid, slider, track);
        grid.Select(disabled);
        List<string> freshUnfiltered = StateClickRowReuseScenarioTests.Snapshot(grid);
        try
        {
            grid.ViewModel.VariableFilterText = "Width";
            DarkProSliderSetByScenarioTests.Show(grid, slider, track);
            grid.Select(disabled);
            List<string> freshFiltered = StateClickRowReuseScenarioTests.Snapshot(grid);
            DarkProSliderSetByScenarioTests.Show(grid, slider, track);

            grid.SelectCategory(category);
            grid.Select(disabled);

            StateClickRowReuseScenarioTests.Snapshot(grid).ShouldBe(freshFiltered);
            grid.ViewModel.VariableFilterText = "";
            grid.Settle();
            StateClickRowReuseScenarioTests.Snapshot(grid).ShouldBe(freshUnfiltered);
            ShouldEditExactlyTheShownRows(grid, "filter cleared");
        }
        finally
        {
            grid.ViewModel.VariableFilterText = "";
        }
    }

    // Every shown row has one live editor, and no editor of a row the grid no longer shows is live.
    private static void ShouldEditExactlyTheShownRows(VariableGridHarness grid, string context)
    {
        grid.Settle();
        List<string> edited = grid.Grid.LiveContainers.Select(row => row.Member!.Name).OrderBy(name => name).ToList();
        edited.ShouldBe(grid.ShownMemberNames().OrderBy(name => name).ToList(), context);
    }
}
