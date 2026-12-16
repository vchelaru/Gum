using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

/// <summary>
/// A category's own selector (<c>SizeState</c> for <c>Size</c>) never lands in that category's states: GUM0003.
/// </summary>
public class OwnCategorySelectorTests : BaseTestClass
{
    private (ComponentSave Hud, StateSaveCategory Size, StateSaveCategory Look) CreateHud()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        StateSaveCategory size = new StateSaveCategory { Name = "Size" };
        size.States.Add(new StateSave { Name = "Small", ParentContainer = hud });
        size.States.Add(new StateSave { Name = "Large", ParentContainer = hud });
        StateSaveCategory look = new StateSaveCategory { Name = "Look" };
        look.States.Add(new StateSave { Name = "Plain", ParentContainer = hud });
        hud.Categories.Add(size);
        hud.Categories.Add(look);
        // Add Category leaves the selector in Default with no value.
        hud.DefaultState!.Variables.Add(new VariableSave { Name = "SizeState", Type = "Size", SetsValue = true });
        hud.DefaultState!.Variables.Add(new VariableSave { Name = "LookState", Type = "Look", SetsValue = true });
        return (hud, size, look);
    }

    [Fact]
    public void PropagateVariablesInCategory_OwnSelector_AddsNothing_ButAnotherCategorysSelectorStillPropagates()
    {
        (ComponentSave hud, StateSaveCategory size, _) = CreateHud();

        IReadOnlyList<PropagatedVariable> ownAdded = new CategoryVariablePropagator().PropagateVariablesInCategory("SizeState", hud, size.States);
        new CategoryVariablePropagator().PropagateVariablesInCategory("LookState", hud, size.States);

        ownAdded.ShouldBeEmpty();
        size.States.ShouldAllBe(state => state.GetVariableSave("SizeState") == null);
        size.States.ShouldAllBe(state => (string?)state.GetValue("LookState") == "Plain");
    }

    [Fact]
    public void PropagateAllVariablesInCategory_StateHoldingItsOwnSelector_DoesNotSpreadIt()
    {
        (ComponentSave hud, StateSaveCategory size, _) = CreateHud();
        size.States[0].Variables.Add(new VariableSave { Name = "SizeState", Type = "Size", Value = "Small", SetsValue = true });

        new CategoryVariablePropagator().PropagateAllVariablesInCategory(hud, size);

        size.States[1].GetVariableSave("SizeState").ShouldBeNull();
    }

    [Fact]
    public void SetVariable_OwnSelectorInItsOwnState_WritesNothing_ButDefaultAndOtherCategoriesStillWrite()
    {
        (ComponentSave hud, StateSaveCategory size, StateSaveCategory look) = CreateHud();
        StateVariableWriter writer = new StateVariableWriter();

        writer.SetVariable(hud, size.States[1], "SizeState", "Small", instance: null, fallbackType: "Size");
        writer.SetVariable(hud, look.States[0], "SizeState", "Large", instance: null, fallbackType: "Size");
        writer.SetVariable(hud, hud.DefaultState!, "SizeState", "Small", instance: null, fallbackType: "Size");

        size.States[1].GetVariableSave("SizeState").ShouldBeNull();
        look.States[0].GetValue("SizeState").ShouldBe("Large");
        hud.DefaultState!.GetValue("SizeState").ShouldBe("Small");
    }

    [Fact]
    public void IsOwnSelector_InstanceSelectorWithTheSameCategoryName_IsNotOne()
    {
        (ComponentSave hud, StateSaveCategory size, _) = CreateHud();

        OwnCategorySelector.IsOwnSelector(hud, size.States[0], "Border.SizeState").ShouldBeFalse();
        OwnCategorySelector.IsOwnSelector(hud, size.States[0], "SizeState").ShouldBeTrue();
    }
}
