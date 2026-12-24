using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.Wireframe;
using Shouldly;
using static Gum.Presentation.Tests.StateSelectionCanvasHarness;

namespace Gum.Presentation.Tests;

/// <summary>
/// A Forms control instance with nothing authored shows the category state its Forms defaults choose (Enabled for a
/// Button), as a running game does, not the bare Default state. This holds for an instance in a screen, in a
/// component, and nested inside a component instance. A category state set explicitly on the instance wins.
/// </summary>
public partial class StateSelectionCanvasPrecedenceTests
{
    #region Forms default category state on instances

    private static readonly (int Red, int Green, int Blue) White = (255, 255, 255);

    [Fact]
    public void RefreshAll_ScreenButtonInstanceWithNothingAuthored_ShowsEnabled()
    {
        ScreenSave screen = BuildContainerWithButton(new ScreenSave { Name = "Menu" });

        ButtonInstanceColor(Show(screen, screen.DefaultState!)).ShouldBe(ButtonColors["Enabled"]);
    }

    [Fact]
    public void RefreshAll_ComponentButtonInstanceWithNothingAuthored_ShowsEnabled()
    {
        ComponentSave toolbar = BuildContainerWithButton(new ComponentSave { Name = "Toolbar", BaseType = "Container" });

        ButtonInstanceColor(Show(toolbar, toolbar.DefaultState!)).ShouldBe(ButtonColors["Enabled"]);
    }

    [Fact]
    public void RefreshAll_ScreenStateSelectedOverButtonInstanceWithNothingAuthored_ShowsEnabled()
    {
        ScreenSave screen = BuildContainerWithButton(new ScreenSave { Name = "Menu" });
        StateSave moved = AddCategoryState(screen, "ModeCategory", "Moved", s =>
            s.Variables.Add(new VariableSave { Name = "Play.X", Value = 25f, Type = "float", SetsValue = true }));

        ButtonInstanceColor(Show(screen, moved)).ShouldBe(ButtonColors["Enabled"]);
    }

    [Fact]
    public void RefreshAll_ButtonInsideComponentInstanceWithNothingAuthored_ShowsEnabled()
    {
        ScreenSave screen = BuildScreenWithRowOfButton(rowCategoryState: null);

        NestedButtonColor(Show(screen, screen.DefaultState!)).ShouldBe(ButtonColors["Enabled"]);
    }

    [Fact]
    public void RefreshAll_ButtonInsideComponentInstanceWithCategoryStateSetByTheComponent_ShowsThatState()
    {
        ScreenSave screen = BuildScreenWithRowOfButton(rowCategoryState: "Highlighted");

        NestedButtonColor(Show(screen, screen.DefaultState!)).ShouldBe(ButtonColors["Highlighted"]);
    }

    [Fact]
    public void RefreshAll_ButtonInsideComponentInstanceWithCategoryStateSetByTheScreen_ShowsThatState()
    {
        ScreenSave screen = BuildScreenWithRowOfButton(rowCategoryState: null);
        screen.DefaultState!.Variables.Add(new VariableSave { Name = "Row1.Play.ButtonCategoryState", Value = "Pushed", Type = "ButtonCategory", SetsValue = true });

        NestedButtonColor(Show(screen, screen.DefaultState!)).ShouldBe(ButtonColors["Pushed"]);
    }

    [Fact]
    public void RefreshAll_ScreenButtonInstanceWithExplicitCategoryState_ShowsThatState()
    {
        ScreenSave screen = BuildContainerWithButton(new ScreenSave { Name = "Menu" });
        screen.DefaultState!.Variables.Add(new VariableSave { Name = "Play.ButtonCategoryState", Value = "Highlighted", Type = "ButtonCategory", SetsValue = true });

        ButtonInstanceColor(Show(screen, screen.DefaultState!)).ShouldBe(ButtonColors["Highlighted"]);
    }

    [Fact]
    public void RefreshAll_ScreenButtonInstanceWithIsEnabledFalseNotMaterialized_ShowsDisabled()
    {
        ScreenSave screen = BuildContainerWithButton(new ScreenSave { Name = "Menu" });
        screen.DefaultState!.Variables.Add(new VariableSave { Name = "Play.IsEnabled", Value = false, Type = "bool", SetsValue = true });

        ButtonInstanceColor(Show(screen, screen.DefaultState!)).ShouldBe(ButtonColors["Disabled"]);
    }

    // The game's side of these is StoredCategoryStateOnInstanceTests in MonoGameGum.Tests (#9717).
    [Theory]
    [InlineData(null)]
    [InlineData("Enabled")]
    [InlineData("Highlighted")]
    public void RefreshAll_BaseButtonGetsIsEnabledFalse_InstanceShowsDisabledWhateverItStores(string? stored)
    {
        ScreenSave screen = BuildContainerWithButton(new ScreenSave { Name = "Menu" });
        StateSave buttonDefault = ObjectFinder.Self.GetElementSave("Controls/ButtonStandard")!.DefaultState!;
        if (stored != null)
        {
            screen.DefaultState!.Variables.Add(new VariableSave { Name = "Play.ButtonCategoryState", Value = stored, Type = "ButtonCategory", SetsValue = true });
        }
        CanvasSession session = new CanvasSession(screen, screen.DefaultState!);
        ButtonInstanceColor(session.Root!).ShouldBe(ButtonColors[stored ?? "Enabled"]);
        VariableSave isEnabled = new VariableSave { Name = "IsEnabled", Value = false, Type = "bool", SetsValue = true };

        buttonDefault.Variables.Add(isEnabled);
        session.Refresh();

        ButtonInstanceColor(session.Root!).ShouldBe(ButtonColors["Disabled"]);
        // The canvas decides, so the stored value stays for when the base is enabled again.
        screen.DefaultState!.GetValue("Play.ButtonCategoryState").ShouldBe(stored);

        buttonDefault.Variables.Remove(isEnabled);
        session.Refresh();

        ButtonInstanceColor(session.Root!).ShouldBe(ButtonColors[stored ?? "Enabled"]);
    }

    [Fact]
    public void RefreshAll_NestedButtonStoringEnabled_BaseIsEnabledFalse_ShowsDisabled()
    {
        ScreenSave screen = BuildScreenWithRowOfButton(rowCategoryState: "Enabled");
        DisableBaseButton();

        NestedButtonColor(Show(screen, screen.DefaultState!)).ShouldBe(ButtonColors["Disabled"]);
    }

    [Fact]
    public void RefreshAll_InstanceStoringEnabled_BaseOfItsBaseIsEnabledFalse_ShowsDisabled()
    {
        ScreenSave screen = BuildContainerWithButton(new ScreenSave { Name = "Menu" });
        DisableBaseButton();
        screen.Instances.Single().BaseType = AddFancyButton().Name;
        screen.DefaultState!.Variables.Add(StoredState("Play.ButtonCategoryState", "Enabled"));

        ButtonInstanceColor(Show(screen, screen.DefaultState!)).ShouldBe(ButtonColors["Disabled"]);
    }

    // A game applies the selected state after creating the control, so its stored state shows (#9717).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RefreshAll_SelectedScreenStateStoresHighlighted_BaseIsEnabledFalse_ShowsHighlighted(bool isBaseOfBase)
    {
        ScreenSave screen = BuildContainerWithButton(new ScreenSave { Name = "Menu" });
        DisableBaseButton();
        if (isBaseOfBase)
        {
            screen.Instances.Single().BaseType = AddFancyButton().Name;
        }
        StateSave lit = AddCategoryState(screen, "ModeCategory", "Lit", s => s.Variables.Add(StoredState("Play.ButtonCategoryState", "Highlighted")));
        StateSave moved = AddCategoryState(screen, "MoveCategory", "Moved", s =>
            s.Variables.Add(new VariableSave { Name = "Play.X", Value = 25f, Type = "float", SetsValue = true }));
        screen.DefaultState!.Variables.Add(StoredState("Play.ButtonCategoryState", "Enabled"));

        ButtonInstanceColor(Show(screen, lit)).ShouldBe(ButtonColors["Highlighted"]);
        ButtonInstanceColor(Show(screen, moved)).ShouldBe(ButtonColors["Disabled"]);
        ButtonInstanceColor(Show(screen, screen.DefaultState!)).ShouldBe(ButtonColors["Disabled"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RefreshAll_SelectedScreenStateSetsNestedButtonState_BaseIsEnabledFalse_ShowsThatState(bool isThroughRowState)
    {
        ScreenSave screen = BuildScreenWithRowOfButton(rowCategoryState: "Enabled");
        DisableBaseButton();
        AddCategoryState(ObjectFinder.Self.GetElementSave("Row")!, "RowMode", "Busy", s =>
            s.Variables.Add(StoredState("Play.ButtonCategoryState", "Pushed")));
        StateSave lit = AddCategoryState(screen, "ModeCategory", "Lit", s => s.Variables.Add(isThroughRowState
            ? new VariableSave { Name = "Row1.RowModeState", Value = "Busy", Type = "RowMode", SetsValue = true }
            : StoredState("Row1.Play.ButtonCategoryState", "Pushed")));

        NestedButtonColor(Show(screen, lit)).ShouldBe(ButtonColors["Pushed"]);
        NestedButtonColor(Show(screen, screen.DefaultState!)).ShouldBe(ButtonColors["Disabled"]);
    }

    private static VariableSave StoredState(string name, string value) =>
        new VariableSave { Name = name, Value = value, Type = "ButtonCategory", SetsValue = true };

    private static void DisableBaseButton() => ObjectFinder.Self.GetElementSave("Controls/ButtonStandard")!.DefaultState!.Variables
        .Add(new VariableSave { Name = "IsEnabled", Value = false, Type = "bool", SetsValue = true });

    /// <summary>A component derived from the Button, setting nothing itself.</summary>
    private static ComponentSave AddFancyButton()
    {
        ComponentSave fancy = new ComponentSave { Name = "Controls/Fancy", BaseType = "Controls/ButtonStandard" };
        fancy.States.Add(new StateSave { Name = "Default", ParentContainer = fancy });
        fancy.Instances.Add(new InstanceSave { Name = "Background", BaseType = "NineSlice", DefinedByBase = true, ParentContainer = fancy });
        ObjectFinder.Self.GumProjectSave!.Components.Add(fancy);
        return fancy;
    }

    [Fact]
    public void GetFormsDefaultCategoryStates_CheckBoxInstanceWithNothingAuthored_GivesEnabledOff()
    {
        BuildFullButton(defaultReference: false, materialized: true);
        GumProjectSave project = ObjectFinder.Self.GumProjectSave!;
        BehaviorSave behavior = new BehaviorSave { Name = "CheckBoxBehavior" };
        behavior.FormsProperties.Add(new VariableSave { Type = "bool", Name = "IsEnabled", Value = true });
        behavior.FormsProperties.Add(new VariableSave { Type = "bool", Name = "IsChecked", Value = false });
        behavior.ToolOnlyVariableReferences.Add("CheckBoxCategoryState = IsEnabled ? (IsChecked ? \"EnabledOn\" : \"EnabledOff\") : (IsChecked ? \"DisabledOn\" : \"DisabledOff\")");
        project.Behaviors.Add(behavior);

        ComponentSave checkBox = new ComponentSave { Name = "Controls/CheckBox", BaseType = "Container" };
        StateSave checkBoxDefault = new StateSave { Name = "Default", ParentContainer = checkBox };
        // The tool adds a category's state variable to the Default state when it creates the category.
        checkBoxDefault.Variables.Add(new VariableSave { Name = "CheckBoxCategoryState", Type = "CheckBoxCategory", SetsValue = false });
        checkBox.States.Add(checkBoxDefault);
        checkBox.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "CheckBoxBehavior" });
        StateSaveCategory category = new StateSaveCategory { Name = "CheckBoxCategory" };
        foreach (string name in new[] { "EnabledOn", "EnabledOff", "DisabledOn", "DisabledOff" })
        {
            category.States.Add(new StateSave { Name = name, ParentContainer = checkBox });
        }
        checkBox.Categories.Add(category);
        project.Components.Add(checkBox);

        ScreenSave screen = new ScreenSave { Name = "Settings" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Controls/CheckBox", ParentContainer = screen });
        project.Screens.Add(screen);

        StateSave result = BehaviorToolOnlyReferencesApplier.GetFormsDefaultCategoryStates(screen, selectedState: null);

        result.Variables.Single().Name.ShouldBe("Box.CheckBoxCategoryState");
        result.Variables.Single().Value.ShouldBe("EnabledOff");
    }

    [Fact]
    public void RefreshAll_SelectedScreenCategoryStateSetsButtonInstanceState_ShowsThatState()
    {
        ScreenSave screen = BuildContainerWithButton(new ScreenSave { Name = "Menu" });
        StateSave pressed = AddCategoryState(screen, "ModeCategory", "Pressed", s =>
            s.Variables.Add(new VariableSave { Name = "Play.ButtonCategoryState", Value = "Pushed", Type = "ButtonCategory", SetsValue = true }));

        ButtonInstanceColor(Show(screen, pressed)).ShouldBe(ButtonColors["Pushed"]);
    }

    [Fact]
    public void RefreshAll_ScreenActivatesRowCategoryStateThatSetsNestedButtonState_ShowsThatState()
    {
        ScreenSave screen = BuildScreenWithRowOfButton(rowCategoryState: null);
        ComponentSave row = (ComponentSave)ObjectFinder.Self.GetElementSave("Row")!;
        AddCategoryState(row, "RowMode", "Busy", s =>
            s.Variables.Add(new VariableSave { Name = "Play.ButtonCategoryState", Value = "Pushed", Type = "ButtonCategory", SetsValue = true }));
        screen.DefaultState!.Variables.Add(new VariableSave { Name = "Row1.RowModeState", Value = "Busy", Type = "RowMode", SetsValue = true });

        NestedButtonColor(Show(screen, screen.DefaultState!)).ShouldBe(ButtonColors["Pushed"]);
    }

    [Fact]
    public void RefreshAll_BaseScreenDefaultSetsButtonInstanceState_DerivedScreenShowsThatState()
    {
        ScreenSave baseScreen = BuildContainerWithButton(new ScreenSave { Name = "MenuBase" });
        baseScreen.DefaultState!.Variables.Add(new VariableSave { Name = "Play.ButtonCategoryState", Value = "Highlighted", Type = "ButtonCategory", SetsValue = true });
        ScreenSave derived = new ScreenSave { Name = "Menu", BaseType = "MenuBase" };
        derived.States.Add(new StateSave { Name = "Default", ParentContainer = derived });
        derived.Instances.Add(new InstanceSave { Name = "Play", BaseType = "Controls/ButtonStandard", DefinedByBase = true, ParentContainer = derived });
        ObjectFinder.Self.GumProjectSave!.Screens.Add(derived);

        ButtonInstanceColor(Show(derived, derived.DefaultState!)).ShouldBe(ButtonColors["Highlighted"]);
    }

    [Fact]
    public void GetFormsDefaultCategoryStates_NonFormsComponentInstance_GivesNothing()
    {
        BuildWhiteDefaultButton();
        ComponentSave plain = new ComponentSave { Name = "Plain", BaseType = "Container" };
        plain.States.Add(new StateSave { Name = "Default", ParentContainer = plain });
        AddCategoryState(plain, "LookCategory", "Big", s => { });
        ObjectFinder.Self.GumProjectSave!.Components.Add(plain);
        ScreenSave screen = new ScreenSave { Name = "S" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "P", BaseType = "Plain", ParentContainer = screen });
        ObjectFinder.Self.GumProjectSave!.Screens.Add(screen);

        BehaviorToolOnlyReferencesApplier.GetFormsDefaultCategoryStates(screen, selectedState: null).Variables.ShouldBeEmpty();
    }

    [Fact]
    public void GetFormsDefaultCategoryStates_FiftyButtonInstances_GivesOneStateEach()
    {
        ScreenSave screen = BuildContainerWithButton(new ScreenSave { Name = "Big" });
        for (int i = 0; i < 49; i++)
        {
            screen.Instances.Add(new InstanceSave { Name = "B" + i, BaseType = "Controls/ButtonStandard", ParentContainer = screen });
        }

        StateSave result = BehaviorToolOnlyReferencesApplier.GetFormsDefaultCategoryStates(screen, selectedState: null);

        result.Variables.Count.ShouldBe(50);
    }

    /// <summary>A component that contains itself would recurse forever; the walk stops after 16 levels of nesting.</summary>
    [Fact]
    public void GetFormsDefaultCategoryStates_ComponentContainingItself_StopsAtTheDepthLimit()
    {
        BuildWhiteDefaultButton();
        ComponentSave loop = new ComponentSave { Name = "Loop", BaseType = "Container" };
        loop.States.Add(new StateSave { Name = "Default", ParentContainer = loop });
        loop.Instances.Add(new InstanceSave { Name = "Play", BaseType = "Controls/ButtonStandard", ParentContainer = loop });
        loop.Instances.Add(new InstanceSave { Name = "Inner", BaseType = "Loop", ParentContainer = loop });
        ObjectFinder.Self.GumProjectSave!.Components.Add(loop);
        ScreenSave screen = new ScreenSave { Name = "S" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Loop1", BaseType = "Loop", ParentContainer = screen });
        ObjectFinder.Self.GumProjectSave!.Screens.Add(screen);

        StateSave result = BehaviorToolOnlyReferencesApplier.GetFormsDefaultCategoryStates(screen, selectedState: null);

        result.Variables.Count.ShouldBe(16);
        result.Variables[0].Name.ShouldBe("Loop1.Play.ButtonCategoryState");
    }

    private static (int, int, int) NestedButtonColor(GraphicalUiElement root)
    {
        GraphicalUiElement background = FindByName(FindByName(FindByName(root, "Row1"), "Play"), "Background");
        RecordingRenderable renderable = (RecordingRenderable)background.RenderableComponent!;
        return (renderable.Red, renderable.Green, renderable.Blue);
    }

    /// <summary>
    /// The full Button with a white Default look (so Default and Enabled can be told apart), no reference row on Default.
    /// </summary>
    private static ComponentSave BuildWhiteDefaultButton()
    {
        ComponentSave button = BuildFullButton(defaultReference: false, materialized: true);
        StateSave defaultState = button.DefaultState!;
        defaultState.Variables.RemoveAll(item => item.Name is "Background.Red" or "Background.Green" or "Background.Blue");
        SetFill(defaultState, "Background", White, prefix: "");
        return button;
    }

    private static T BuildContainerWithButton<T>(T container) where T : ElementSave
    {
        BuildWhiteDefaultButton();
        container.States.Add(new StateSave { Name = "Default", ParentContainer = container });
        container.Instances.Add(new InstanceSave { Name = "Play", BaseType = "Controls/ButtonStandard", ParentContainer = container });
        if (container is ScreenSave screen)
        {
            ObjectFinder.Self.GumProjectSave!.Screens.Add(screen);
        }
        else
        {
            ObjectFinder.Self.GumProjectSave!.Components.Add((ComponentSave)(ElementSave)container);
        }
        return container;
    }

    /// <summary>Row holds a Button as Play (nothing exposed); the screen holds a Row as Row1.</summary>
    private static ScreenSave BuildScreenWithRowOfButton(string? rowCategoryState)
    {
        BuildWhiteDefaultButton();
        GumProjectSave project = ObjectFinder.Self.GumProjectSave!;

        ComponentSave row = new ComponentSave { Name = "Row", BaseType = "Container" };
        StateSave rowDefault = new StateSave { Name = "Default", ParentContainer = row };
        row.States.Add(rowDefault);
        row.Instances.Add(new InstanceSave { Name = "Play", BaseType = "Controls/ButtonStandard", ParentContainer = row });
        if (rowCategoryState != null)
        {
            rowDefault.Variables.Add(new VariableSave { Name = "Play.ButtonCategoryState", Value = rowCategoryState, Type = "ButtonCategory", SetsValue = true });
        }
        project.Components.Add(row);

        ScreenSave screen = new ScreenSave { Name = "Options" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Row1", BaseType = "Row", ParentContainer = screen });
        project.Screens.Add(screen);
        return screen;
    }

    #endregion
}
