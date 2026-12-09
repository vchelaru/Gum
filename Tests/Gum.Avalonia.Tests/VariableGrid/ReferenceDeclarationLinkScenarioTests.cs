using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// A row whose reference is declared in another state or a base element has no Unlink; its detail says where
/// the reference is declared, and that location is a link that selects it and focuses the row there.
/// </summary>
public class ReferenceDeclarationLinkScenarioTests
{
    [AvaloniaFact]
    public void ARowReferencedInDefault_ViewedInACategoryState_SaysSetInDefault_AndTheLinkSelectsDefault()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Project.AddInstance(button, "Leader", "Container");
        InstanceSave follower = grid.Project.AddInstance(button, "Follower", "Container");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        StateSave enabled = grid.Project.AddState(button, category, "Enabled");
        grid.Select(button);
        grid.Select(follower);
        grid.TypeLinesAndApply("VariableReferences", "Y = Leader.Y");
        grid.Select(enabled);

        grid.Member("Y").IsReadOnly.ShouldBeTrue();
        grid.Member("Y").DetailAction.ShouldBeNull();
        grid.Member("Y").DetailText.ShouldBe("Set by Leader.Y\nSet in Default state");

        grid.ClickDetailLink("Y", "Default state");

        grid.SelectedState.SelectedStateSave.ShouldBe(button.DefaultState);
        grid.SelectedState.SelectedElement.ShouldBe(button);
        grid.SelectedState.SelectedInstance.ShouldBe(follower);
        grid.FocusedMemberName().ShouldBe("Follower.Y");
        grid.Member("Y").DetailAction.ShouldNotBeNull();
    }

    [AvaloniaFact]
    public void AColorReferencedInDefault_ViewedInACategoryState_SaysSetInDefault_AndTheLinkSelectsDefault()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Project.AddInstance(button, "Leader", "Text");
        InstanceSave follower = grid.Project.AddInstance(button, "Follower", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        StateSave enabled = grid.Project.AddState(button, category, "Enabled");
        grid.Select(button);
        grid.Select(follower);
        grid.TypeLinesAndApply("VariableReferences", "Color = Leader.Color");
        grid.Select(enabled);

        grid.Member("Color").DetailAction.ShouldBeNull();
        grid.Member("Color").DetailText.ShouldBe("Set by Leader.Color\nSet in Default state");

        grid.ClickDetailLink("Color", "Default state");

        grid.SelectedState.SelectedStateSave.ShouldBe(button.DefaultState);
        grid.SelectedState.SelectedInstance.ShouldBe(follower);
        grid.Member("Color").DetailAction.ShouldNotBeNull();
    }

    [AvaloniaFact]
    public void ARowReferencedInTheBaseComponent_SaysSetInBase_AndTheLinkSelectsTheBaseInstance()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        // Created first, so adding the base's instances adds their inherited copies here.
        ComponentSave primary = grid.Project.AddComponent("PrimaryButton", "Button");
        grid.Project.AddInstance(button, "Leader", "Container");
        InstanceSave follower = grid.Project.AddInstance(button, "Follower", "Container");
        grid.Select(button);
        grid.Select(follower);
        grid.TypeLinesAndApply("VariableReferences", "Y = Leader.Y");
        InstanceSave inheritedFollower = primary.GetInstance("Follower").ShouldNotBeNull();
        grid.Select(primary);
        grid.Select(inheritedFollower);

        grid.Member("Y").DetailAction.ShouldBeNull();
        grid.Member("Y").DetailText.ShouldBe("Set by Leader.Y\nSet in base Button");

        grid.ClickDetailLink("Y", "Button");

        grid.SelectedState.SelectedElement.ShouldBe(button);
        grid.SelectedState.SelectedInstance.ShouldBe(follower);
        grid.SelectedState.SelectedStateSave.ShouldBe(button.DefaultState);
        grid.FocusedMemberName().ShouldBe("Follower.Y");
        grid.Member("Y").DetailAction.ShouldNotBeNull();
    }

    [AvaloniaFact]
    public void ARowWhoseDetailRecomputesOnAValueChange_KeepsTheSetInLineAndItsLink()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Project.AddInstance(button, "Leader", "Container");
        InstanceSave follower = grid.Project.AddInstance(button, "Follower", "Container");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        StateSave enabled = grid.Project.AddState(button, category, "Enabled");
        grid.Select(button);
        grid.Select(follower);
        grid.TypeLinesAndApply("VariableReferences", "XUnits = Leader.XUnits");
        grid.Select(enabled);
        string builtText = grid.Member("XUnits").DetailText.ShouldNotBeNull();
        builtText.ShouldContain("Set in Default state");

        // XUnits recomputes its detail text whenever its value changes.
        grid.Member("XUnits").SimulateValueChanged();
        grid.Settle();

        grid.Member("XUnits").DetailText.ShouldBe(builtText);
        grid.ClickDetailLink("XUnits", "Default state");
        grid.SelectedState.SelectedStateSave.ShouldBe(button.DefaultState);
        grid.FocusedMemberName().ShouldBe("Follower.XUnits");
    }
}
