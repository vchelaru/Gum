using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>Typed values that would break layout or rendering are refused or raised to a floor (#9313).</summary>
public class OutOfRangeValueScenarioTests
{
    [AvaloniaFact]
    public void TypingAnOverflowingHeight_IsRefused_AndTheFieldShowsTheOldValue()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave box = grid.Project.AddInstance(button, "Box", "Rectangle");
        grid.Select(box);
        string before = grid.FieldText("Height");

        grid.TypeAndEnter("Height", "1e40");

        VariableGridHarness.StoredValue(button, "Box.Height").ShouldBeNull();
        grid.FieldText("Height").ShouldBe(before);
    }

    [AvaloniaFact]
    public void TypingAFontSizeOfZero_StoresOne()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);

        grid.TypeAndEnter("FontSize", "0");

        VariableGridHarness.StoredValue(button, "Label.FontSize").ShouldBe(1);
        grid.FieldText("FontSize").ShouldBe("1");
    }
}
