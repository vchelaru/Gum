using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Shouldly;
using WpfDataUi.Controls;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// A toggle-strip option applies on pointer press, so a text field's focus-loss commit and the
/// toggle's commit land in the same input event, with no frame drawn in between.
/// </summary>
public class ToggleApplyOnPressScenarioTests
{
    [AvaloniaFact]
    public void PressingAUnitsToggle_WithAnUncommittedWidth_CommitsBothOnPress()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Select(button);
        grid.TypeAndEnter("Width", "100");
        grid.Input.TypeInto(grid.TextField("Width"), "0");
        ToggleButton relativeToChildren = ToggleFor(grid, "WidthUnits", DimensionUnitType.RelativeToChildren);

        grid.Input.PressLeftAt(grid.Input.CenterOf(relativeToChildren));

        VariableGridHarness.StoredValue(button, "Width").ShouldBe(0f);
        VariableGridHarness.StoredValue(button, "WidthUnits").ShouldBe(DimensionUnitType.RelativeToChildren);
    }

    [AvaloniaFact]
    public void SpaceOnAFocusedUnitsToggle_SetsTheUnits()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Select(button);
        ToggleButton relativeToParent = ToggleFor(grid, "WidthUnits", DimensionUnitType.RelativeToParent);
        relativeToParent.Focus();

        grid.Input.Press(Key.Space, PhysicalKey.Space);

        VariableGridHarness.StoredValue(button, "WidthUnits").ShouldBe(DimensionUnitType.RelativeToParent);
    }

    private static ToggleButton ToggleFor(VariableGridHarness grid, string memberName, object value) =>
        grid.Toggles(memberName).Single(toggle => Equals((toggle.Tag as ToggleButtonOption)?.Value, value));
}
