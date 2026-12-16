using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// The set-in-state marker left of a row name: rows whose value lives on the instance or element itself
/// (Name, Base Type, Locked, Is Slot) are never set by a category state, so they show no marker there.
/// </summary>
public class SetInStateMarkerScenarioTests
{
    internal static (ComponentSave Button, InstanceSave Background, StateSave Enabled) BuildButton(VariableGridHarness grid)
    {
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave background = grid.Project.AddInstance(button, "Background", "NineSlice");
        button.GetDefaultStateOrThrow().SetValue("Background.X", 10f, "float");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        StateSave enabled = grid.Project.AddState(button, category, "Enabled");
        enabled.SetValue("Background.X", 20f, "float");
        return (button, background, enabled);
    }

    [AvaloniaTheory]
    [InlineData("Name")]
    [InlineData("BaseType")]
    [InlineData("Locked")]
    [InlineData("IsSlot")]
    public void InstancePropertyRow_InCategoryState_ShowsNoMarker(string memberName)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave background, StateSave enabled) = BuildButton(grid);
        grid.Select(button);
        grid.Select(background);
        grid.Select(enabled);

        grid.ShowsSetMarker(memberName).ShouldBeFalse();
    }

    [AvaloniaFact]
    public void VariableSetInCategoryState_ShowsMarker()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave background, StateSave enabled) = BuildButton(grid);
        grid.Select(button);
        grid.Select(background);
        grid.Select(enabled);

        grid.ShowsSetMarker("Background.X").ShouldBeTrue();
    }

    [AvaloniaFact]
    public void Marker_InCategoryState_ToolTipNamesTheState()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave background, StateSave enabled) = BuildButton(grid);
        grid.Select(button);
        grid.Select(background);
        grid.Select(enabled);

        grid.SetMarkerToolTip("Background.X").ShouldBe("Set in Enabled state");
    }

    [AvaloniaFact]
    public void Marker_InDefaultState_ToolTipNamesTheState_AndAnUnsetRowHasNone()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave background, _) = BuildButton(grid);
        grid.Select(button);
        grid.Select(background);

        grid.SetMarkerToolTip("Background.X").ShouldBe("Set in Default state");
        grid.SetMarkerToolTip("Background.Width").ShouldBeNull();
    }

    [AvaloniaFact]
    public void Marker_RightClick_OffersTheRowMenu_AndMakeDefaultWorks()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave background, StateSave enabled) = BuildButton(grid);
        grid.Select(button);
        grid.Select(background);
        grid.Select(enabled);

        grid.PickSetMarkerMenuItem("Background.X", "Make Default");

        // A category's states all keep the variable, so Make Default copies the default state's value.
        VariableGridHarness.StoredValue(button, "Background.X", enabled).ShouldBe(10f);
    }

    [AvaloniaFact]
    public void InstancePropertyRow_InDefaultState_ShowsMarker()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave background, _) = BuildButton(grid);
        grid.Select(button);
        grid.Select(background);

        grid.ShowsSetMarker("Locked").ShouldBeTrue();
    }
}
