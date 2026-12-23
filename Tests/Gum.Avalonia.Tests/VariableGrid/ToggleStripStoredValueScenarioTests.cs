using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using RenderingLibrary.Graphics;
using Shouldly;
using WpfDataUi.Controls;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// A units, origin, alignment or layout strip checks the button of the value the file holds (#9470).
/// </summary>
public class ToggleStripStoredValueScenarioTests
{
    private static readonly object[] Sizes =
    {
        DimensionUnitType.Absolute, DimensionUnitType.RelativeToParent, DimensionUnitType.RelativeToChildren,
        DimensionUnitType.PercentageOfParent, DimensionUnitType.PercentageOfSourceFile, DimensionUnitType.Ratio
    };

    private static readonly object[] HorizontalAlignments = { HorizontalAlignment.Left, HorizontalAlignment.Center, HorizontalAlignment.Right };

    private static readonly object[] VerticalAlignments = { VerticalAlignment.Top, VerticalAlignment.Center, VerticalAlignment.Bottom };

    // Variable, the type of the instance that has it, and its values.
    private static readonly Dictionary<string, (string InstanceType, object[] Values)> Strips = new()
    {
        ["WidthUnits"] = ("Sprite", Sizes),
        ["HeightUnits"] = ("Sprite", Sizes),
        ["XUnits"] = ("Container", new object[]
        {
            PositionUnitType.PixelsFromLeft, PositionUnitType.PixelsFromCenterX, PositionUnitType.PixelsFromRight, PositionUnitType.PercentageWidth
        }),
        ["YUnits"] = ("Container", new object[]
        {
            PositionUnitType.PixelsFromTop, PositionUnitType.PixelsFromCenterY, PositionUnitType.PixelsFromBottom
        }),
        ["XOrigin"] = ("Container", HorizontalAlignments),
        ["YOrigin"] = ("Container", VerticalAlignments),
        ["HorizontalAlignment"] = ("Text", HorizontalAlignments),
        ["VerticalAlignment"] = ("Text", VerticalAlignments),
        ["ChildrenLayout"] = ("Container", new object[]
        {
            ChildrenLayout.Regular, ChildrenLayout.TopToBottomStack, ChildrenLayout.LeftToRightStack
        }),
    };

    public static TheoryData<string> Variables => new TheoryData<string>(Strips.Keys);

    [AvaloniaTheory]
    [MemberData(nameof(Variables))]
    public void StoredValue_ShowsItsButtonChecked_AndPressingAnotherStoresIt(string variable)
    {
        (string instanceType, object[] values) = Strips[variable];
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave panel = grid.Project.AddComponent("Panel");
        // One instance per value, so that all of them come from a single load.
        for (int i = 0; i < values.Length; i++)
        {
            grid.Project.AddInstance(panel, "Box" + i, instanceType);
            panel.DefaultState!.SetValue($"Box{i}.{variable}", values[i], values[i].GetType().Name);
        }
        grid.Project.SaveAndReload();
        panel = grid.Project.Project.Components.Single();

        for (int i = 0; i < values.Length; i++)
        {
            object pressed = values[(i + 1) % values.Length];
            grid.Select(panel.GetInstance("Box" + i)!);
            CheckedValues(grid, variable).ShouldBe(new[] { values[i] });

            grid.PressToggle(variable, pressed);

            CheckedValues(grid, variable).ShouldBe(new[] { pressed });
            VariableGridHarness.StoredValue(panel, $"Box{i}.{variable}").ShouldBe(pressed);
            VariableGridHarness.StoredValue(grid.ReadSaved(panel), $"Box{i}.{variable}").ShouldBe((int)pressed);
        }
    }

    [AvaloniaFact]
    public void UnitStoredInACategoryStateWithAQualifiedTypeName_ShowsItsButtonChecked()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave panel = grid.Project.AddComponent("Panel");
        grid.Project.AddInstance(panel, "Box", "Container");
        StateSaveCategory sizes = grid.Project.AddCategory(panel, "Sizes");
        StateSave fit = grid.Project.AddState(panel, sizes, "Fit");
        fit.Variables.Add(new VariableSave
        {
            Name = "Box.HeightUnits", Type = "Gum.DataTypes.DimensionUnitType", Value = DimensionUnitType.RelativeToChildren, SetsValue = true
        });
        grid.Project.SaveAndReload();
        panel = grid.Project.Project.Components.Single();

        grid.Select(panel.GetInstance("Box")!);
        CheckedValues(grid, "HeightUnits").ShouldBe(new object[] { DimensionUnitType.Absolute }, "the default state stores no unit");

        grid.Select(panel.Categories.Single().States.Single());

        CheckedValues(grid, "HeightUnits").ShouldBe(new object[] { DimensionUnitType.RelativeToChildren });
    }

    private static object[] CheckedValues(VariableGridHarness grid, string variable) =>
        grid.Toggles(variable).Where(button => button.IsChecked == true).Select(button => ((ToggleButtonOption)button.Tag!).Value).ToArray();
}
