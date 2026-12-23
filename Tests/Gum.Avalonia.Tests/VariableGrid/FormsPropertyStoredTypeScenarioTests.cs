using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>The type name the Variables tab saves for a Forms property is the one its behavior declares (#9470).</summary>
public class FormsPropertyStoredTypeScenarioTests
{
    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData("System.Double")]
    public void SliderInstance_TypingMaximum_SavesOneDouble_ThroughUndoAndRedo(string? typeStoredBefore)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave slider = FormsTemplateInstanceVariablesScenarioTests.AddStandardInstance(grid, "SliderInstance", "Controls/Slider");
        ElementSave owner = grid.SelectedState.SelectedElement!;
        if (typeStoredBefore != null)
        {
            owner.DefaultState!.SetValue("SliderInstance.Maximum", 50.0, slider, typeStoredBefore);
        }
        grid.Select(slider);
        grid.FieldText("Maximum").ShouldBe(typeStoredBefore == null ? "100" : "50");

        grid.TypeAndEnter("Maximum", "4");
        ShouldHoldFour(owner);
        grid.Undo();
        grid.Redo();
        ShouldHoldFour(owner);
        ShouldHoldFour(SaveAndReload(grid));

        void ShouldHoldFour(ElementSave element)
        {
            VariableSave saved = element.DefaultState!.Variables.Single(item => item.Name == "SliderInstance.Maximum");
            saved.Type.ShouldBe(typeStoredBefore ?? "double");
            saved.Value.ShouldBe(4.0);
        }
    }

    [AvaloniaFact]
    public void InstanceOfAComponentHoldingSystemDouble_TypingMaximumOverASetValue_StoresTheTypedValue()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave slider = FormsTemplateInstanceVariablesScenarioTests.AddStandardInstance(grid, "SliderInstance", "MySlider");
        ElementSave owner = grid.SelectedState.SelectedElement!;
        ComponentSave derived = grid.Project.AddComponent("MySlider");
        derived.BaseType = "Controls/Slider";
        derived.DefaultState!.Variables.Add(new VariableSave { Name = "Maximum", Type = "System.Double", Value = 50.0, SetsValue = true });
        owner.DefaultState!.SetValue("SliderInstance.Maximum", 8.0, slider, "System.Double");
        grid.Select(owner);
        grid.Select(slider);

        grid.TypeAndEnter("Maximum", "18");

        VariableGridHarness.StoredValue(owner, "SliderInstance.Maximum").ShouldBe(18.0);
    }

    [AvaloniaFact]
    public void ScrollBarInstance_PickingOrientation_SavesTheDeclaredTypeName()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave scrollBar = FormsTemplateInstanceVariablesScenarioTests.AddStandardInstance(grid, "ScrollBarInstance", "Controls/ScrollBar");
        grid.Select(scrollBar);

        grid.PickComboItem("Orientation", "Horizontal");

        SaveAndReload(grid).DefaultState!.GetVariableSave("ScrollBarInstance.Orientation")!.Type.ShouldBe("Orientation");
    }

    private static ElementSave SaveAndReload(VariableGridHarness grid)
    {
        grid.Project.SaveAndReload();
        return grid.Project.Project.Screens.Single(item => item.Name == "TemplateScreen");
    }
}
