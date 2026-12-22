using Avalonia.Headless.XUnit;
using AvaloniaDataUi.Controls;
using Gum.DataTypes;
using Gum.Managers;
using Shouldly;
using WpfDataUi.Controls;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// #9457: a stored position unit of the other axis shows as the unit layout reads it as, and a new variable
/// reference cannot write one.
/// </summary>
public class UnitAxisScenarioTests
{
    [AvaloniaTheory]
    [InlineData("YUnits", PositionUnitType.PixelsFromLeft, PositionUnitType.PixelsFromTop)]
    [InlineData("YUnits", PositionUnitType.PixelsFromRight, PositionUnitType.PixelsFromBottom)]
    [InlineData("YUnits", PositionUnitType.PixelsFromCenterX, PositionUnitType.PixelsFromCenterY)]
    [InlineData("YUnits", PositionUnitType.PercentageWidth, PositionUnitType.PercentageHeight)]
    [InlineData("XUnits", PositionUnitType.PixelsFromBottom, PositionUnitType.PixelsFromRight)]
    [InlineData("GradientY1Units", PositionUnitType.PixelsFromRight, PositionUnitType.PixelsFromBottom)]
    public void StoredUnitOfTheOtherAxis_ShowsItsCounterpart_AndPressingThatButtonStoresIt(
        string variable, PositionUnitType stored, PositionUnitType shown)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave panel = grid.Project.AddInstance(button, "Panel", "Rectangle");
        button.DefaultState!.SetValue("Panel.UseGradient", true, "bool");
        button.DefaultState.SetValue("Panel." + variable, stored, nameof(PositionUnitType));

        // Selecting the instance that is already selected would not rebuild the rows.
        grid.Select(button);
        grid.Select(panel);

        PressedValue(grid, variable).ShouldBe(shown);
        VariableGridHarness.StoredValue(button, "Panel." + variable).ShouldBe(stored, "showing the value should not change it");

        grid.PressToggle(variable, shown);

        PressedValue(grid, variable).ShouldBe(shown);
        VariableGridHarness.StoredValue(button, "Panel." + variable).ShouldBe(shown);
    }

    [AvaloniaFact]
    public void TypedReferenceToAUnitOfTheOtherAxis_IsCommentedOut_ButAStoredOneStays()
    {
        const string line = "YUnits = PositionUnitType.PixelsFromLeft";
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave typed = grid.Project.AddInstance(button, "Typed", "Container");
        InstanceSave storedOn = grid.Project.AddInstance(button, "Stored", "Container");
        button.DefaultState!.VariableLists.Add(new Gum.DataTypes.Variables.VariableListSave<string>
        {
            Name = "Stored.VariableReferences", Type = "string", Value = new List<string> { line }
        });

        grid.Dialogs.AnswerNextMessage(Gum.Services.Dialogs.MessageDialogResult.Affirmative);
        grid.Select(typed);
        grid.TypeLinesAndApply("VariableReferences", line);
        grid.Select(storedOn);
        grid.TypeLinesAndApply("VariableReferences", line, "X = Typed.X");

        grid.Dialogs.Messages.ShouldHaveSingleItem().ShouldContain("PixelsFromLeft, which is an X-axis unit");
        Lines(button, "Typed").ShouldHaveSingleItem().ShouldStartWith("//");
        Lines(button, "Stored").ShouldContain(line);
    }

    private static object? PressedValue(VariableGridHarness grid, string variable) =>
        (grid.Editor<ToggleButtonOptionDisplay>(variable).Buttons.SingleOrDefault(item => item.IsChecked == true)?.Tag as ToggleButtonOption)?.Value;

    private static List<string> Lines(ElementSave element, string instance) =>
        element.DefaultState!.GetVariableListSave(instance + ".VariableReferences")!.ValueAsIList.Cast<string>().ToList();
}
