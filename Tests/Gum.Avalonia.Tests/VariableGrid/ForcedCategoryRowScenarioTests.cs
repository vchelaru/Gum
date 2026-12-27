using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.ProjectServices.Editing;
using Shouldly;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// A Forms component whose behavior picks a category state from a Forms value (ButtonCategoryState from IsEnabled)
/// always shows that state on top of Default, so a Default value the category sets never shows.
/// </summary>
public class ForcedCategoryRowScenarioTests
{
    private const string ButtonLine = "ButtonCategoryState = IsEnabled ? \"Enabled\" : \"Disabled\"";

    [AvaloniaFact]
    public void DefaultSelected_VariableTheForcedCategorySets_RowIsReadOnly_WithATooltipNamingTheCategory()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = AddButton(grid, ButtonLine);

        grid.Select(button);
        grid.Select(ring);

        InstanceMember visible = grid.Member("Visible");
        visible.IsReadOnly.ShouldBeTrue();
        visible.ToolTipText.ShouldNotBeNull().ShouldContain("Edit it in the \"ButtonCategory\" states");
        ToolTip.GetTip(grid.Row("Visible")).ShouldBe(visible.ToolTipText);
    }

    [AvaloniaFact]
    public void DefaultSelected_ColorTheForcedCategorySets_SwatchIsReadOnly_WithTheTooltip()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = AddButton(grid, ButtonLine);

        grid.Select(button);
        grid.Select(ring);

        InstanceMember color = grid.Member("StrokeColor");
        color.IsReadOnly.ShouldBeTrue();
        color.ToolTipText.ShouldNotBeNull().ShouldContain("ButtonCategory");
    }

    [AvaloniaFact]
    public void ButtonInstanceInAScreen_ExposedVariableTheForcedCategorySets_RowIsReadOnly()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, _) = AddButton(grid, ButtonLine);
        button.GetDefaultStateOrThrow().SetValue("Ring.Visible", true, "bool");
        button.GetDefaultStateOrThrow().GetVariableSave("Ring.Visible").ExposedAsName = "RingVisible";
        ScreenSave screen = grid.Project.AddScreen("MenuScreen");
        InstanceSave instance = grid.Project.AddInstance(screen, "ButtonInstance", "Button");

        grid.Select(screen);
        grid.Select(instance);

        grid.Member("RingVisible").IsReadOnly.ShouldBeTrue();
        grid.Member("X").IsReadOnly.ShouldBeFalse();
    }

    // Button exposes three variables of Ring: its states set Visible and StrokeRed, and leave Y. FancyButton derives from it, Card
    // exposes those of the button in it again, and Board those of Card.
    [AvaloniaTheory]
    [InlineData("Button", null)]
    [InlineData("FancyButton", null)]
    [InlineData("Card", null)]
    [InlineData("Board", null)]
    [InlineData("MenuScreen", "OneFancyButton")]
    [InlineData("MenuScreen", "OneCard")]
    [InlineData("MenuScreen", "OneBoard")]
    public void ExposedVariableAForcedCategorySets_RowIsReadOnly_AndTheOneItLeavesIsNot(string elementName, string? instanceName)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddExposures(grid);
        ElementSave element = grid.Project.Project.AllElements.Single(item => item.Name == elementName);
        InstanceSave? instance = instanceName == null ? null : element.GetInstance(instanceName);

        grid.Select(element);
        if (instance != null)
        {
            grid.Select(instance);
        }

        VariableLocks locks = new VariableLocks(element, instance, element.GetDefaultStateOrThrow());
        foreach ((string name, bool isLocked) in new[] { ("RingVisible", true), ("RingRed", true), ("RingY", false), ("Width", false) })
        {
            grid.Member(name).IsReadOnly.ShouldBe(isLocked, name + " in the grid");
            locks.IsLocked(name).ShouldBe(isLocked, name + " in the locks");
        }
        grid.Member("RingVisible").ToolTipText.ShouldNotBeNull().ShouldContain("Edit it in the \"ButtonCategory\" states");
        locks.Find("RingVisible").ShouldNotBeNull().Describe().ShouldContain("Edit it in the \"ButtonCategory\" states of \"Button\": Enabled, Disabled.");
    }

    // A state applied after the control picked its own shows its value.
    [AvaloniaTheory]
    [InlineData("Button", null)]
    [InlineData("Card", null)]
    [InlineData("MenuScreen", "OneCard")]
    public void ExposedVariableInAStateOfAnotherCategory_RowIsEditable(string elementName, string? instanceName)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddExposures(grid);
        ElementSave element = grid.Project.Project.AllElements.Single(item => item.Name == elementName);
        InstanceSave? instance = instanceName == null ? null : element.GetInstance(instanceName);
        StateSave big = grid.Project.AddState(element, grid.Project.AddCategory(element, "Looks"), "Big");

        grid.Select(element);
        if (instance != null)
        {
            grid.Select(instance);
        }
        grid.Select(big);

        grid.Member("RingVisible").IsReadOnly.ShouldBeFalse();
        new VariableLocks(element, instance, big).IsLocked("RingVisible").ShouldBeFalse();
    }

    [AvaloniaTheory]
    [InlineData("Button")]
    [InlineData("Card")]
    public void NoBehaviorLinePicksTheCategory_ExposedRowIsEditable(string elementName)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddExposures(grid, behaviorLine: null);
        ElementSave element = grid.Project.Project.AllElements.Single(item => item.Name == elementName);

        grid.Select(element);

        grid.Member("RingVisible").IsReadOnly.ShouldBeFalse();
        new VariableLocks(element, null, element.GetDefaultStateOrThrow()).IsLocked("RingVisible").ShouldBeFalse();
    }

    // The button in Card is disabled, and only Enabled sets X.
    [AvaloniaTheory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ExposedVariableOnlyOneStateSets_RowIsReadOnlyWhenTheControlPicksThatState(bool isDisabled, bool isReadOnly)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddExposures(grid);
        ComponentSave button = grid.Project.Project.Components.Single(item => item.Name == "Button");
        ComponentSave card = grid.Project.Project.Components.Single(item => item.Name == "Card");
        Expose(button, "Ring.X", 1f, "float", "RingX");
        button.Categories.Single().States.Single(item => item.Name == "Enabled").SetValue("Ring.X", 2f, "float");
        Expose(card, "Inner.RingX", 1f, "float", "RingX");
        if (isDisabled)
        {
            card.GetDefaultStateOrThrow().SetValue("Inner.IsEnabled", false, "bool");
        }

        grid.Select(card);

        grid.Member("RingX").IsReadOnly.ShouldBe(isReadOnly);
        new VariableLocks(card, null, card.GetDefaultStateOrThrow()).IsLocked("RingX").ShouldBe(isReadOnly);
    }

    [AvaloniaFact]
    public void MakeDefault_OnACoveredExposedRow_RemovesTheValue_AndUndoRestoresIt()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        AddExposures(grid);
        ComponentSave card = grid.Project.Project.Components.Single(item => item.Name == "Card");
        grid.Select(card);

        grid.PickRowMenuItem("RingVisible", grid.RowMenu("RingVisible").Single(header => header.StartsWith("Make Default")));

        VariableGridHarness.StoredValue(card, "Inner.RingVisible").ShouldBeNull();
        grid.Member("RingVisible").IsReadOnly.ShouldBeTrue();

        grid.Undo();
        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Inner.RingVisible").ShouldBe(true);
        grid.Member("RingVisible").IsReadOnly.ShouldBeTrue();
    }

    // The control picks its state from IsEnabled whatever the instance's default stores (#9717, #9747); a selected state storing one
    // shows its own, unless it also disables the control.
    [AvaloniaTheory]
    [InlineData(true, false, false, true)]
    [InlineData(true, true, false, false)]
    [InlineData(false, false, false, true)]
    [InlineData(false, true, true, true)]
    public void InstanceStoringACategoryState_ExposedVariableTheCategorySets_RowIsReadOnlyWhenTheControlDecides(
        bool isBaseDisabled, bool isStoredInSelectedState, bool isDisabledBesideIt, bool isReadOnly)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, _) = AddButton(grid, ButtonLine);
        StateSave buttonDefault = button.GetDefaultStateOrThrow();
        buttonDefault.SetValue("Ring.Visible", true, "bool");
        buttonDefault.GetVariableSave("Ring.Visible").ExposedAsName = "RingVisible";
        if (isBaseDisabled)
        {
            buttonDefault.SetValue("IsEnabled", false, "bool");
        }
        ScreenSave screen = grid.Project.AddScreen("MenuScreen");
        InstanceSave instance = grid.Project.AddInstance(screen, "ButtonInstance", "Button");
        StateSave state = isStoredInSelectedState
            ? grid.Project.AddState(screen, grid.Project.AddCategory(screen, "Mode"), "Lit")
            : screen.GetDefaultStateOrThrow();
        state.SetValue("ButtonInstance.ButtonCategoryState", "Enabled", "ButtonCategory");
        if (isDisabledBesideIt)
        {
            state.SetValue("ButtonInstance.IsEnabled", false, "bool");
        }

        grid.Select(screen);
        grid.Select(instance);
        if (isStoredInSelectedState)
        {
            grid.Select(state);
        }

        grid.Member("RingVisible").IsReadOnly.ShouldBe(isReadOnly);
        new VariableLocks(screen, instance, state).IsLocked("RingVisible").ShouldBe(isReadOnly);
    }

    [AvaloniaFact]
    public void VariableAddedToTheCategory_ShowsReadOnlyInDefault_AndUndoMakesItEditableAgain()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = AddButton(grid, ButtonLine);
        grid.Select(button);
        grid.Select(ring);
        grid.Select(button.Categories.Single().States.First());
        grid.TypeAndEnter("X", "70");

        grid.Select(grid.SelectedState.SelectedElement!.DefaultState!);
        grid.Member("X").IsReadOnly.ShouldBeTrue();

        // Undo selects the state it changed (Enabled); back in Default the row reads the restored category.
        grid.Undo();
        grid.Select(grid.SelectedState.SelectedElement!.DefaultState!);
        grid.Member("X").IsReadOnly.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void DefaultSelected_VariableTheForcedCategoryDoesNotSet_RowIsEditable()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = AddButton(grid, ButtonLine);

        grid.Select(button);
        grid.Select(ring);

        grid.Member("Y").IsReadOnly.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void CategoryStateSelected_VariableItsCategorySets_RowIsEditable()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = AddButton(grid, ButtonLine);

        grid.Select(button);
        grid.Select(ring);
        grid.Select(button.Categories.Single().States.First());

        grid.Member("Visible").IsReadOnly.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void NoBehaviorLinePicksTheCategory_DefaultSelected_RowIsEditable()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = AddButton(grid, behaviorLine: null);

        grid.Select(button);
        grid.Select(ring);

        grid.Member("Visible").IsReadOnly.ShouldBeFalse();
    }

    // The value under the category never shows, but a new state of the category takes it (#9922).
    [AvaloniaFact]
    public void MakeDefault_OnACoveredDefaultValue_RemovesIt_KeepsTheRowReadOnly_AndUndoRestoresIt()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = AddButton(grid, ButtonLine);
        button.GetDefaultStateOrThrow().SetValue("Ring.Visible", false, "bool");
        grid.Select(button);
        grid.Select(ring);

        grid.PickRowMenuItem("Visible", grid.RowMenu("Visible").Single(header => header.StartsWith("Make Default")));

        VariableGridHarness.StoredValue(button, "Ring.Visible").ShouldBeNull();
        VariableGridHarness.StoredValue(grid.ReadSaved(button), "Ring.Visible").ShouldBeNull();
        grid.Member("Visible").IsReadOnly.ShouldBeTrue();
        grid.ShowsSetMarker("Visible").ShouldBeFalse();

        grid.Undo();
        VariableGridHarness.StoredValue(grid.SelectedState.SelectedElement!, "Ring.Visible").ShouldBe(false);
    }

    [AvaloniaFact]
    public void MakeDefault_OnACoveredColor_RemovesEveryChannel_AndOneUndoRestoresThem()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = AddButton(grid, ButtonLine);
        SetStroke(button.GetDefaultStateOrThrow(), 99);
        grid.Select(button);
        grid.Select(ring);

        grid.PickRowMenuItem("StrokeColor", "Make Default");

        StrokeOf(button).ShouldBe(new object?[] { null, null, null });
        grid.Member("StrokeColor").IsReadOnly.ShouldBeTrue();

        grid.Undo();
        StrokeOf(grid.SelectedState.SelectedElement!).ShouldBe(new object?[] { 99, 99, 99 });
    }

    // A line on one channel still locks the whole color, in the tab and in gumcli's check.
    [AvaloniaFact]
    public void MakeDefault_OnACoveredColorWithALineOnOneChannel_IsNotOffered()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = AddButton(grid, ButtonLine);
        StateSave state = button.GetDefaultStateOrThrow();
        SetStroke(state, 99);
        state.VariableLists.Add(new VariableListSave<string>
            { Name = "Ring.VariableReferences", Type = "string", Value = new List<string> { "StrokeRed = StrokeWidth" } });
        grid.Select(button);
        grid.Select(ring);

        grid.RowMenu("StrokeColor").ShouldNotContain("Make Default");
        new VariableLocks(button, ring, state).FindForClear("StrokeGreen").ShouldNotBeNull().Setter.ShouldNotBeNull();
    }

    [AvaloniaFact]
    public void MakeDefault_OnACoveredValueOfALockedInstance_IsNotOffered_AndChangesNothing()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave ring) = AddButton(grid, ButtonLine);
        StateSave state = button.GetDefaultStateOrThrow();
        state.SetValue("Ring.Visible", false, "bool");
        ring.Locked = true;
        grid.Select(button);
        grid.Select(ring);

        grid.RowMenu("Visible").ShouldNotContain(header => header.StartsWith("Make Default"));
        grid.Member("Visible").IsDefault = true;

        VariableGridHarness.StoredValue(button, "Ring.Visible").ShouldBe(false);
        new VariableLocks(button, ring, state).FindForClear("Visible").ShouldNotBeNull().LockedInstance.ShouldBe(ring);
    }

    // Both buttons store a value their own type's category covers.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void MakeDefault_OnTheCoveredExposedValueOfAnInstance_RemovesIt(bool areBothSelected)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, _) = AddButton(grid, ButtonLine);
        button.GetDefaultStateOrThrow().SetValue("Ring.Visible", true, "bool");
        button.GetDefaultStateOrThrow().GetVariableSave("Ring.Visible").ExposedAsName = "RingVisible";
        ScreenSave screen = grid.Project.AddScreen("MenuScreen");
        InstanceSave one = grid.Project.AddInstance(screen, "One", "Button");
        InstanceSave two = grid.Project.AddInstance(screen, "Two", "Button");
        screen.GetDefaultStateOrThrow().SetValue("One.RingVisible", false, "bool");
        screen.GetDefaultStateOrThrow().SetValue("Two.RingVisible", false, "bool");
        grid.Select(screen);
        grid.Select(areBothSelected ? new[] { one, two } : new[] { one });

        grid.PickRowMenuItem("RingVisible", grid.RowMenu("RingVisible").Single(header => header.StartsWith("Make Default")));

        VariableGridHarness.StoredValue(screen, "One.RingVisible").ShouldBeNull();
        VariableGridHarness.StoredValue(screen, "Two.RingVisible").ShouldBe(areBothSelected ? null : false);
        grid.Member("RingVisible").IsReadOnly.ShouldBeTrue();
    }

    // A state of the screen's own category must keep the variable, so it takes the default state's value.
    [AvaloniaFact]
    public void MakeDefault_OnACoveredInstanceValueInTheScreensOwnCategoryState_TakesTheDefaultStatesValue()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, _) = AddButton(grid, ButtonLine);
        button.GetDefaultStateOrThrow().SetValue("Ring.X", 1f, "float");
        button.GetDefaultStateOrThrow().GetVariableSave("Ring.X").ExposedAsName = "RingX";
        foreach (StateSave buttonState in button.Categories.Single().States)
        {
            buttonState.SetValue("Ring.X", 2f, "float");
        }
        ScreenSave screen = grid.Project.AddScreen("MenuScreen");
        InstanceSave one = grid.Project.AddInstance(screen, "One", "Button");
        StateSave big = grid.Project.AddState(screen, grid.Project.AddCategory(screen, "Looks"), "Big");
        screen.GetDefaultStateOrThrow().SetValue("One.RingX", 5f, "float");
        big.SetValue("One.RingX", 9f, "float");
        grid.Select(screen);
        grid.Select(big);
        grid.Select(one);
        grid.Member("RingX").IsReadOnly.ShouldBeTrue();

        grid.PickRowMenuItem("RingX", "Make Default");

        VariableGridHarness.StoredValue(screen, "One.RingX", big).ShouldBe(5f);
        VariableGridHarness.StoredValue(screen, "One.RingX").ShouldBe(5f);
        grid.Member("RingX").IsReadOnly.ShouldBeTrue();
    }

    private static void AddExposures(VariableGridHarness grid, string? behaviorLine = ButtonLine)
    {
        (ComponentSave button, _) = AddButton(grid, behaviorLine);
        grid.Project.AddComponent("FancyButton", "Button");
        ComponentSave card = grid.Project.AddComponent("Card");
        grid.Project.AddInstance(card, "Inner", "Button");
        ComponentSave board = grid.Project.AddComponent("Board");
        grid.Project.AddInstance(board, "Inner", "Card");
        ScreenSave screen = grid.Project.AddScreen("MenuScreen");
        foreach (string type in new[] { "FancyButton", "Card", "Board" })
        {
            grid.Project.AddInstance(screen, "One" + type, type);
        }
        foreach ((string name, object value, string type, string exposedName) in new (string, object, string, string)[]
            { ("Visible", true, "bool", "RingVisible"), ("StrokeRed", 1, "int", "RingRed"), ("Y", 3f, "float", "RingY") })
        {
            Expose(button, "Ring." + name, value, type, exposedName);
            Expose(card, "Inner." + exposedName, value, type, exposedName);
            Expose(board, "Inner." + exposedName, value, type, exposedName);
        }
    }

    private static void Expose(ComponentSave component, string name, object value, string type, string exposedName)
    {
        StateSave state = component.GetDefaultStateOrThrow();
        state.SetValue(name, value, type);
        state.GetVariableSave(name).ExposedAsName = exposedName;
    }

    private static readonly string[] StrokeChannels = { "Ring.StrokeRed", "Ring.StrokeGreen", "Ring.StrokeBlue" };

    private static void SetStroke(StateSave state, int value)
    {
        foreach (string name in StrokeChannels)
        {
            state.SetValue(name, value, "int");
        }
    }

    private static object?[] StrokeOf(ElementSave element) =>
        StrokeChannels.Select(name => VariableGridHarness.StoredValue(element, name)).ToArray();

    /// <summary>
    /// A Button component with a Rectangle instance named Ring and a ButtonCategory whose Enabled and Disabled
    /// states both set Ring.Visible and Ring.StrokeRed/Green/Blue. With <paramref name="behaviorLine"/>, a ButtonBehavior
    /// (IsEnabled declared true) carries that line.
    /// </summary>
    internal static (ComponentSave Button, InstanceSave Ring) AddButton(VariableGridHarness grid, string? behaviorLine)
    {
        GumExpressionService.Initialize();
        ComponentSave button = grid.Project.AddComponent("Button");
        if (behaviorLine != null)
        {
            AddButtonBehavior(grid, button, behaviorLine);
        }
        InstanceSave ring = grid.Project.AddInstance(button, "Ring", "Rectangle");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        foreach ((string name, bool visible, int red) in new[] { ("Enabled", true, 10), ("Disabled", false, 20) })
        {
            StateSave state = grid.Project.AddState(button, category, name);
            state.SetValue("Ring.Visible", visible, "bool");
            state.SetValue("Ring.StrokeRed", red, "int");
            state.SetValue("Ring.StrokeGreen", red, "int");
            state.SetValue("Ring.StrokeBlue", red, "int");
        }
        return (button, ring);
    }

    /// <summary>Gives <paramref name="component"/> a ButtonBehavior (IsEnabled declared true) that carries <paramref name="line"/>.</summary>
    internal static void AddButtonBehavior(VariableGridHarness grid, ComponentSave component, string line = ButtonLine)
    {
        BehaviorSave behavior = new BehaviorSave { Name = "ButtonBehavior" };
        behavior.FormsProperties.Add(new VariableSave { Type = "bool", Name = "IsEnabled", Value = true });
        behavior.ToolOnlyVariableReferences.Add(line);
        grid.Project.Project.Behaviors.Add(behavior);
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ButtonBehavior" });
    }
}
