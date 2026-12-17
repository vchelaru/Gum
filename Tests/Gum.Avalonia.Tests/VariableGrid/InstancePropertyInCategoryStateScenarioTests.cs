using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// Locked and Is Slot live on the instance, not in a state, so they are editable whichever state is selected.
/// Name and Base Type stay read-only outside the default state.
/// </summary>
public class InstancePropertyInCategoryStateScenarioTests
{
    [AvaloniaTheory]
    [InlineData("Locked")]
    [InlineData("IsSlot")]
    public void InstanceFlag_InCategoryState_IsEditable(string memberName)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave background, StateSave enabled) = SetInStateMarkerScenarioTests.BuildButton(grid);
        grid.Select(button);
        grid.Select(background);
        grid.Select(enabled);

        grid.Member(memberName).IsReadOnly.ShouldBeFalse();
    }

    [AvaloniaTheory]
    [InlineData("Name")]
    [InlineData("BaseType")]
    public void NameAndBaseType_InCategoryState_AreReadOnly(string memberName)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave background, StateSave enabled) = SetInStateMarkerScenarioTests.BuildButton(grid);
        grid.Select(button);
        grid.Select(background);
        grid.Select(enabled);

        grid.Member(memberName).IsReadOnly.ShouldBeTrue();
    }

    [AvaloniaTheory]
    [InlineData("Locked")]
    [InlineData("IsSlot")]
    public void TogglingInstanceFlag_InCategoryState_SetsTheInstance_AddsNoStateVariable_AndUndoes(string memberName)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave background, StateSave enabled) = SetInStateMarkerScenarioTests.BuildButton(grid);
        grid.Select(button);
        grid.Select(background);
        grid.Select(enabled);
        int enabledVariableCount = enabled.Variables.Count;
        int defaultVariableCount = button.GetDefaultStateOrThrow().Variables.Count;

        grid.Editor<AvaloniaDataUi.Controls.CheckBoxDisplay>(memberName).CheckBox.IsChecked = true;
        grid.Settle();

        Flag(background, memberName).ShouldBeTrue();
        enabled.Variables.Count.ShouldBe(enabledVariableCount);
        enabled.Variables.ShouldNotContain(variable => variable.Name == "Background." + memberName);
        button.GetDefaultStateOrThrow().Variables.Count.ShouldBe(defaultVariableCount);

        grid.Undo();

        Flag(button.GetInstance("Background")!, memberName).ShouldBeFalse();

        grid.Redo();

        Flag(button.GetInstance("Background")!, memberName).ShouldBeTrue();
    }

    [AvaloniaTheory]
    [InlineData("Locked")]
    [InlineData("IsSlot")]
    public void TogglingInstanceFlag_WithTwoInstancesInCategoryState_SetsBoth_AndOneUndoRevertsBoth(string memberName)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave background, StateSave enabled) = SetInStateMarkerScenarioTests.BuildButton(grid);
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(button);
        grid.Select(background, label);
        grid.Select(enabled);

        grid.Member(memberName).IsReadOnly.ShouldBeFalse();
        grid.Editor<AvaloniaDataUi.Controls.CheckBoxDisplay>(memberName).CheckBox.IsChecked = true;
        grid.Settle();

        Flag(background, memberName).ShouldBeTrue();
        Flag(label, memberName).ShouldBeTrue();

        grid.Undo();

        Flag(button.GetInstance("Background")!, memberName).ShouldBeFalse();
        Flag(button.GetInstance("Label")!, memberName).ShouldBeFalse();
    }

    private static bool Flag(InstanceSave instance, string memberName) =>
        memberName == "Locked" ? instance.Locked : instance.IsSlot;
}
