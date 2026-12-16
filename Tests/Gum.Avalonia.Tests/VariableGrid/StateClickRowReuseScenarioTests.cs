using System.Collections;
using Avalonia.Headless.XUnit;
using AvaloniaDataUi;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// Clicking another state of the element or instance already shown re-points the existing rows at
/// that state instead of rebuilding the grid, and shows exactly what a fresh selection of the state
/// would.
/// </summary>
public class StateClickRowReuseScenarioTests
{
    [AvaloniaFact]
    public void SelectingAnotherState_KeepsTheRows_AndShowsThatStatesValues()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave slider, InstanceSave track, StateSaveCategory category) = SetByAnyStateScenarioTests.BuildSlider(grid.Project);
        StateSave disabled = category.States.Single(state => state.Name == "Disabled");
        grid.Select(slider);
        grid.Select(track);
        grid.Select(slider.GetDefaultStateOrThrow());
        SingleDataUiContainer widthRow = grid.Row("Width");
        SingleDataUiContainer heightRow = grid.Row("Height");

        grid.Select(disabled);

        grid.Row("Width").ShouldBeSameAs(widthRow);
        grid.Row("Height").ShouldBeSameAs(heightRow);
        grid.FieldText("Width").ShouldBe("50");
        grid.ShowsSetMarker("Width").ShouldBeTrue();

        grid.Select(slider.GetDefaultStateOrThrow());

        grid.Row("Width").ShouldBeSameAs(widthRow);
        grid.FieldText("Width").ShouldBe("100");
    }

    [AvaloniaFact]
    public void SelectingAnotherState_AddsAndRemovesTheRowsThatStateShows()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave background = grid.Project.AddInstance(button, "Background", "Rectangle");
        StateSaveCategory category = grid.Project.AddCategory(button, "Fill");
        StateSave filled = grid.Project.AddState(button, category, "Filled");
        StateSave hollow = grid.Project.AddState(button, category, "Hollow");
        filled.SetValue("Background.IsFilled", true, "bool");
        hollow.SetValue("Background.IsFilled", false, "bool");
        grid.Select(button);
        grid.Select(background);
        grid.Select(hollow);
        grid.ShownMemberNames().ShouldNotContain("FillColor");
        SingleDataUiContainer widthRow = grid.Row("Width");

        grid.Select(filled);

        grid.ShownMemberNames().ShouldContain("FillColor");
        grid.Row("Width").ShouldBeSameAs(widthRow);

        grid.Select(hollow);

        grid.ShownMemberNames().ShouldNotContain("FillColor");
        grid.Row("Width").ShouldBeSameAs(widthRow);
    }

    [AvaloniaFact]
    public void SelectingEachStateOfARealSlider_ShowsWhatAFreshSelectionShows()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        grid.Project.AddComponent("Other");
        ComponentSave slider = DarkProSliderSetByScenarioTests.LoadSlider(grid);
        List<StateSave> states = new List<StateSave> { slider.GetDefaultStateOrThrow() };
        states.AddRange(slider.Categories.SelectMany(category => category.States));
        InstanceSave?[] shownObjects = { null, slider.Instances.Single(instance => instance.Name == "TrackBackground") };

        foreach (InstanceSave? instance in shownObjects)
        {
            Dictionary<StateSave, List<string>> fresh = new Dictionary<StateSave, List<string>>();
            foreach (StateSave state in states)
            {
                DarkProSliderSetByScenarioTests.Show(grid, slider, instance);
                grid.Select(state);
                fresh[state] = Snapshot(grid);
            }

            // Each state reached from the one before it by a state click, which keeps the rows.
            DarkProSliderSetByScenarioTests.Show(grid, slider, instance);
            for (int i = 1; i <= states.Count; i++)
            {
                StateSave state = states[i % states.Count];
                grid.Select(state);
                Snapshot(grid).ShouldBe(fresh[state], $"{instance?.Name ?? slider.Name}: {states[i - 1].Name} -> {state.Name}");
            }
        }
    }

    internal static List<string> Snapshot(VariableGridHarness grid)
    {
        List<string> lines = new List<string>();
        foreach (MemberCategory category in grid.Grid.Categories)
        {
            lines.Add($"[{category.Name}]");
            foreach (InstanceMember member in category.Members)
            {
                lines.Add(string.Join(" | ",
                    member.Name,
                    member.DisplayName,
                    Describe(member.Value),
                    member.IsDefault,
                    member.IsReadOnly,
                    member.DetailText,
                    member.MarkerColorName,
                    member.ToolTipText,
                    member.PreferredDisplayer?.Name));
            }
        }
        return lines;
    }

    private static string Describe(object? value) => value switch
    {
        null => "<null>",
        string text => text,
        IEnumerable items => string.Join(";", items.Cast<object?>()),
        _ => value.ToString() ?? "",
    };
}
