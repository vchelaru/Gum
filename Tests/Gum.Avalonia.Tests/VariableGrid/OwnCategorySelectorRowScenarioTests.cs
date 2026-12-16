using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// A category's own selector row (<c>FillState</c> for <c>Fill</c>) is not offered in that category's states,
/// where setting it would be circular (GUM0003). Another category's selector still is.
/// </summary>
public class OwnCategorySelectorRowScenarioTests
{
    [AvaloniaFact]
    public void ACategorysState_HidesItsOwnSelectorRow_ButShowsOtherCategories_AndDefaultShowsBoth()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ScreenSave menu = grid.Project.AddScreen("Menu");
        StateSaveCategory fill = grid.Project.AddCategory(menu, "Fill");
        StateSave filled = grid.Project.AddState(menu, fill, "Filled");
        grid.Project.AddState(menu, fill, "Hollow");
        StateSaveCategory size = grid.Project.AddCategory(menu, "Size");
        grid.Project.AddState(menu, size, "Big");
        // Add Category leaves each selector in Default with no value.
        menu.GetDefaultStateOrThrow().Variables.Add(new VariableSave { Name = "FillState", Type = "Fill", SetsValue = true });
        menu.GetDefaultStateOrThrow().Variables.Add(new VariableSave { Name = "SizeState", Type = "Size", SetsValue = true });
        grid.Select(menu);
        grid.ShownMemberNames().ShouldContain("FillState");
        grid.ShownMemberNames().ShouldContain("SizeState");

        grid.Select(filled);

        grid.ShownMemberNames().ShouldNotContain("FillState");
        grid.ShownMemberNames().ShouldContain("SizeState");

        grid.Select(menu.GetDefaultStateOrThrow());

        grid.ShownMemberNames().ShouldContain("FillState");
    }
}
