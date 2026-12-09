using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// A row built from several variables (Color from Red/Green/Blue, CornerRadius, BorderScale) says "Set by X"
/// when a category sets any of its variables, like a plain row does, even when the row is editable.
/// </summary>
public class CompositeSetByCategoryScenarioTests
{
    private static void ShowWithCategorySetting(VariableGridHarness grid, string standardType, params (string Name, object Value, string Type)[] variables) =>
        ShowWithCategorySetting(grid, standardType, _ => { }, variables);

    private static void ShowWithCategorySetting(VariableGridHarness grid, string standardType, Action<StateSave> setDefaults,
        params (string Name, object Value, string Type)[] variables)
    {
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave instance = grid.Project.AddInstance(button, "Inner", standardType);
        setDefaults(button.GetDefaultStateOrThrow());
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        StateSave highlighted = grid.Project.AddState(button, category, "Highlighted");
        foreach ((string name, object value, string type) in variables)
        {
            highlighted.SetValue("Inner." + name, value, type);
        }

        grid.Select(button);
        grid.Select(instance);
        grid.Select(button.GetDefaultStateOrThrow());
    }

    [AvaloniaFact]
    public void ColorRow_EveryChannelSetByCategory_SaysSetByTheCategory()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShowWithCategorySetting(grid, "Text", ("Red", 10, "int"), ("Green", 20, "int"), ("Blue", 30, "int"));

        grid.Member("Color").DetailText.ShouldNotBeNull().ShouldContain("Set by ButtonCategory");
    }

    [AvaloniaFact]
    public void ColorRow_OneChannelSetByCategory_SaysSetByTheCategory()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShowWithCategorySetting(grid, "Text", ("Green", 20, "int"));

        grid.Member("Color").DetailText.ShouldNotBeNull().ShouldContain("Set by ButtonCategory");
    }

    [AvaloniaFact]
    public void DropshadowColorRow_ChannelSetByCategory_SaysSetByTheCategory()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShowWithCategorySetting(grid, "Text", defaults => defaults.SetValue("Inner.HasDropshadow", true, "bool"),
            ("DropshadowRed", 10, "int"));

        grid.Member("DropshadowColor").DetailText.ShouldNotBeNull().ShouldContain("Set by ButtonCategory");
    }

    [AvaloniaFact]
    public void StrokeColorRow_ChannelSetByCategory_SaysSetByTheCategory()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShowWithCategorySetting(grid, "Rectangle", ("StrokeBlue", 10, "int"));

        grid.Member("StrokeColor").DetailText.ShouldNotBeNull().ShouldContain("Set by ButtonCategory");
    }

    [AvaloniaFact]
    public void CornerRadiusRow_OverrideSetByCategory_SaysSetByTheCategory()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShowWithCategorySetting(grid, "Rectangle", ("CustomRadiusTopLeft", 4f, "float?"));

        grid.Member("CornerRadius").DetailText.ShouldNotBeNull().ShouldContain("Set by ButtonCategory");
    }

    [AvaloniaFact]
    public void BorderScaleRow_SetByCategory_SaysSetByTheCategory()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShowWithCategorySetting(grid, "NineSlice", ("BorderScale", 2f, "float"));

        grid.Member("BorderScale").DetailText.ShouldNotBeNull().ShouldContain("Set by ButtonCategory");
    }

    [AvaloniaFact]
    public void ColorRow_NoCategorySetsIt_HasNoSetByLine()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ShowWithCategorySetting(grid, "Text", ("Width", 50f, "float"));

        (grid.Member("Color").DetailText ?? "").ShouldNotContain("Set by");
    }
}
