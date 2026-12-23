using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// A row shows the value of a state selected elsewhere: by the component on itself (#9557), or on the instance through an
/// exposed variable (#9575).
/// </summary>
public class OwnSelectedStateChildValueScenarioTests
{
    [AvaloniaFact]
    public void ChildRow_ShowsTheSelectedStatesValue_UntilDefaultSetsItsOwn()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave icon = grid.Project.AddComponent("Icon");
        icon.GetDefaultStateOrThrow().SetValue("Height", 10f, "float");
        ComponentSave card = grid.Project.AddComponent("Card");
        InstanceSave one = grid.Project.AddInstance(card, "One", "Icon");
        StateSave on = grid.Project.AddState(card, grid.Project.AddCategory(card, "Look"), "On");
        on.SetValue("One.Height", 91f, "float");
        card.GetDefaultStateOrThrow().SetValue("LookState", "On", "Look");
        grid.Select(card);
        grid.Select(one);

        grid.Member("Height").Value.ShouldBe(91f);

        grid.TypeAndEnter("Height", "50");
        grid.Member("Height").Value.ShouldBe(50f);
        on.GetVariableSave("One.Height")!.Value.ShouldBe(91f);
    }

    [AvaloniaFact]
    public void ExposedRow_ShowsTheValueOfTheStatePickedInTheExposedStateRow()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave core = grid.Project.AddComponent("Core");
        core.GetDefaultStateOrThrow().SetValue("Height", 10f, "float");
        grid.Project.AddState(core, grid.Project.AddCategory(core, "Style"), "Big").SetValue("Height", 44f, "float");
        ComponentSave icon = grid.Project.AddComponent("Icon");
        grid.Project.AddInstance(icon, "Inner", "Core");
        StateSave iconDefault = icon.GetDefaultStateOrThrow();
        iconDefault.Variables.Add(new VariableSave { Name = "Inner.StyleState", Type = "Style", ExposedAsName = "InnerStyle", SetsValue = false });
        iconDefault.Variables.Add(new VariableSave { Name = "Inner.Height", Type = "float", ExposedAsName = "CoreHeight", SetsValue = false });
        ComponentSave card = grid.Project.AddComponent("Card");
        InstanceSave one = grid.Project.AddInstance(card, "One", "Icon");
        grid.Select(card);
        grid.Select(one);
        grid.Member("CoreHeight").Value.ShouldBe(10f);

        grid.Member("InnerStyle").Value = "Big";

        grid.Member("CoreHeight").Value.ShouldBe(44f);
    }
}
