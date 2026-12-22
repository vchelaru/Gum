using Avalonia.Headless.XUnit;
using AvaloniaDataUi.Controls;
using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;
using WpfDataUi.Controls;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// #9510: a units row shows and saves the right unit whichever unit type the file stored it with.
/// </summary>
public class StoredUnitTypeScenarioTests
{
    [AvaloniaTheory]
    [InlineData("GradientX1Units", nameof(GeneralUnitType))]
    [InlineData("GradientY1Units", nameof(GeneralUnitType))]
    [InlineData("GradientY1Units", nameof(PositionUnitType))]
    [InlineData("YUnits", nameof(GeneralUnitType))]
    public void EveryButton_SavesAUnitThatReloadsAsThatButton(string name, string storedType)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Project.AddInstance(button, "Panel", "Rectangle");
        button.DefaultState!.SetValue("Panel.UseGradient", true, "bool");
        PositionUnitType bottomOrRight = name.Contains('X') ? PositionUnitType.PixelsFromRight : PositionUnitType.PixelsFromBottom;
        button.DefaultState.Variables.Add(new VariableSave
        {
            Name = "Panel." + name,
            Type = storedType,
            Value = storedType == nameof(GeneralUnitType) ? GeneralUnitType.PixelsFromLarge : bottomOrRight,
            SetsValue = true
        });

        button = Reload(grid);
        PressedValue(grid, name).ShouldBe(bottomOrRight, "the stored unit's button is selected");

        List<PositionUnitType> units = grid.Editor<ToggleButtonOptionDisplay>(name).Buttons
            .Select(item => (PositionUnitType)((ToggleButtonOption)item.Tag!).Value).ToList();
        units.Count.ShouldBeGreaterThanOrEqualTo(4);
        // The one already selected goes last, so that pressing it is a change.
        foreach (PositionUnitType unit in units.OrderBy(unit => unit == bottomOrRight))
        {
            grid.PressToggle(name, unit);
            button = Reload(grid);

            PressedValue(grid, name).ShouldBe(unit);
            VariableSave saved = button.DefaultState!.GetVariableSave("Panel." + name)!;
            saved.Value.ShouldBe(unit);
            saved.Type.ShouldBe(nameof(PositionUnitType));
        }
    }

    // PercentageOfFile is no position unit, so it keeps its type on load and no button stands for it.
    [AvaloniaFact]
    public void PressingAButtonOnAUnitWithNoCounterpart_SavesThatButton()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Project.AddInstance(button, "Panel", "Rectangle");
        button.DefaultState!.Variables.Add(new VariableSave
        {
            Name = "Panel.YUnits", Type = nameof(GeneralUnitType), Value = GeneralUnitType.PercentageOfFile, SetsValue = true
        });
        Reload(grid);
        PressedValue(grid, "YUnits").ShouldBeNull();

        grid.PressToggle("YUnits", PositionUnitType.PixelsFromBottom);
        Reload(grid);

        PressedValue(grid, "YUnits").ShouldBe(PositionUnitType.PixelsFromBottom);
    }

    private static ComponentSave Reload(VariableGridHarness grid)
    {
        grid.Project.SaveAndReload();
        ComponentSave button = grid.Project.Project.Components.Single(item => item.Name == "Button");
        grid.Select(button);
        grid.Select(button.GetInstance("Panel")!);
        return button;
    }

    private static object? PressedValue(VariableGridHarness grid, string variable) =>
        (grid.Editor<ToggleButtonOptionDisplay>(variable).Buttons.SingleOrDefault(item => item.IsChecked == true)?.Tag as ToggleButtonOption)?.Value;
}
