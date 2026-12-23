using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>A component's Default selects one of its own states, which sets a variable on a child (#9557).</summary>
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
}
