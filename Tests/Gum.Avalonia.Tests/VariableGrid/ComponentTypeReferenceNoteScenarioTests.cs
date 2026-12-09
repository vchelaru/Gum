using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// An instance row whose reference is declared in the instance's component type (or a base of it): the line is evaluated
/// in that component's scope, and the row says where it is set, as a link that selects it there.
/// </summary>
public class ComponentTypeReferenceNoteScenarioTests
{
    [AvaloniaFact]
    public void AnInstanceOfAComponentWithAReference_ShowsNoNote_AndTheSetInLinkSelectsTheComponent()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Project.AddInstance(button, "Leader", "Container");
        grid.Select(button);
        grid.TypeLinesAndApply("VariableReferences", "Y = Leader.Y");
        ScreenSave screen = grid.Project.AddScreen("MainScreen");
        InstanceSave buttonInstance = grid.Project.AddInstance(screen, "ButtonInstance", "Button");
        grid.Select(screen);
        grid.Select(buttonInstance);

        grid.Member("Y").DetailText.ShouldBe("Set by Leader.Y\nSet in Button, Default state");

        grid.ClickDetailLink("Y", "Button, Default state");

        grid.SelectedState.SelectedElement.ShouldBe(button);
        grid.SelectedState.SelectedInstance.ShouldBeNull();
        grid.SelectedState.SelectedStateSave.ShouldBe(button.DefaultState);
        grid.FocusedMemberName().ShouldBe("Y");
        grid.Member("Y").DetailAction.ShouldNotBeNull();
    }

    [AvaloniaFact]
    public void AnInstanceOfAComponentWithAReference_TheSetByLinkSelectsTheSourceInTheComponent()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave leader = grid.Project.AddInstance(button, "Leader", "Container");
        grid.Select(button);
        grid.TypeLinesAndApply("VariableReferences", "Y = Leader.Y");
        ScreenSave screen = grid.Project.AddScreen("MainScreen");
        InstanceSave buttonInstance = grid.Project.AddInstance(screen, "ButtonInstance", "Button");
        grid.Select(screen);
        grid.Select(buttonInstance);

        grid.ClickDetailLink("Y");

        grid.SelectedState.SelectedElement.ShouldBe(button);
        grid.SelectedState.SelectedInstance.ShouldBe(leader);
        grid.FocusedMemberName().ShouldBe("Leader.Y");
    }

    [AvaloniaFact]
    public void AnInstanceInAComponent_WhoseTypeInheritsTheReference_SaysSetInTheBaseOfItsType()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Project.AddInstance(button, "Leader", "Container");
        grid.Select(button);
        grid.TypeLinesAndApply("VariableReferences", "Y = Leader.Y");
        grid.Project.AddComponent("PrimaryButton", "Button");
        ComponentSave dialog = grid.Project.AddComponent("Dialog");
        InstanceSave okButton = grid.Project.AddInstance(dialog, "OkButton", "PrimaryButton");
        grid.Select(dialog);
        grid.Select(okButton);

        grid.Member("Y").DetailText.ShouldBe("Set by Leader.Y\nSet in Button, Default state");
    }

    [AvaloniaFact]
    public void AReferenceWithNoValueInItsComponent_StillShowsTheNoteOnTheInstance()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave leader = grid.Project.AddInstance(button, "Leader", "Container");
        grid.Select(button);
        grid.Select(leader);
        grid.TypeAndEnter("Height", "10");
        grid.Select(button);
        grid.TypeLinesAndApply("VariableReferences", "Y = 100 / Leader.Height");
        grid.Select(leader);
        grid.TypeAndEnter("Height", "0");
        ScreenSave screen = grid.Project.AddScreen("MainScreen");
        InstanceSave buttonInstance = grid.Project.AddInstance(screen, "ButtonInstance", "Button");
        grid.Select(screen);
        grid.Select(buttonInstance);

        string detail = grid.Member("Y").DetailText.ShouldNotBeNull();
        detail.ShouldStartWith("Set by 100 / Leader.Height\nSet in Button, Default state\nNot updating: ");
        detail.ShouldNotContain("MainScreen");
    }

    private static (ComponentSave Button, ScreenSave Screen, InstanceSave ButtonInstance, InstanceSave Other) SelectInstanceOfButtonReferencingY(VariableGridHarness grid)
    {
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Project.AddInstance(button, "Leader", "Container");
        grid.Select(button);
        grid.TypeLinesAndApply("VariableReferences", "Y = Leader.Y");
        ScreenSave screen = grid.Project.AddScreen("MainScreen");
        InstanceSave other = grid.Project.AddInstance(screen, "Other", "Container");
        InstanceSave buttonInstance = grid.Project.AddInstance(screen, "ButtonInstance", "Button");
        grid.Select(screen);
        grid.Select(buttonInstance);
        return (button, screen, buttonInstance, other);
    }

    [AvaloniaFact]
    public void TheScreenAndTheTypeBothReferenceY_TheScreensLineWins()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (_, ScreenSave screen, InstanceSave buttonInstance, InstanceSave other) = SelectInstanceOfButtonReferencingY(grid);
        grid.TypeLinesAndApply("VariableReferences", "Y = Other.Y");
        grid.Select(screen);
        grid.Select(buttonInstance);

        grid.Member("Y").DetailText.ShouldBe("Set by Other.Y");
        grid.ClickDetailLink("Y");
        grid.SelectedState.SelectedElement.ShouldBe(screen);
        grid.SelectedState.SelectedInstance.ShouldBe(other);
    }

    [AvaloniaFact]
    public void TheScreenReferencesX_AndTheTypeReferencesY_TheYRowStillSaysSetInButton()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, ScreenSave screen, InstanceSave buttonInstance, _) = SelectInstanceOfButtonReferencingY(grid);
        grid.TypeLinesAndApply("VariableReferences", "X = Other.X");
        grid.Select(screen);
        grid.Select(buttonInstance);

        grid.Member("X").DetailText.ShouldBe("Set by Other.X");
        grid.Member("Y").DetailText.ShouldBe("Set by Leader.Y\nSet in Button, Default state");
        grid.Member("Y").IsReadOnly.ShouldBeTrue();
        grid.Member("Y").DetailAction.ShouldBeNull();
        grid.ClickDetailLink("Y");
        grid.SelectedState.SelectedElement.ShouldBe(button);
    }
}
