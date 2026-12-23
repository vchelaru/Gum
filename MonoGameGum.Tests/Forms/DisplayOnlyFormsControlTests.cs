using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using Xunit;
using MouseButton = Gum.Automation.MouseButton;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A Forms control authored with HasEvents false inside a button (a card's look inside a clickable host)
/// is display-only: the button around it gets the cursor, and its look follows its own properties and
/// whatever the button's states pick for it.
/// </summary>
public class DisplayOnlyFormsControlTests : BeginnerDriverTestBase
{
    private Button _host = null!;
    private RadioButton _look = null!;

    private static StateSave State(ElementSave element, string name, params (string Name, string Type, object Value)[] variables)
    {
        StateSave state = new StateSave { Name = name, ParentContainer = element };
        foreach ((string variableName, string type, object value) in variables)
        {
            state.Variables.Add(new VariableSave { Name = variableName, Type = type, Value = value, SetsValue = true });
        }
        return state;
    }

    private static ComponentSave AddComponent(GumProjectSave project, string name, string behavior, StateSaveCategory category)
    {
        project.Behaviors.Add(new BehaviorSave { Name = behavior });
        ComponentSave component = new ComponentSave { Name = name, BaseType = "Container" };
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = behavior });
        component.Categories.Add(category);
        project.Components.Add(component);
        return component;
    }

    private void BuildScreen(bool hostStatesPickTheLook)
    {
        GumProjectSave project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(project);

        StateSaveCategory cardCategory = new StateSaveCategory { Name = "RadioButtonCategory" };
        ComponentSave card = AddComponent(project, "Card", StandardFormsBehaviorNames.RadioButtonBehaviorName, cardCategory);
        card.Instances.Add(new InstanceSave { Name = "Background", BaseType = "NineSlice", ParentContainer = card });
        card.States.Add(State(card, "Default"));
        foreach ((string name, int red) in new[]
        {
            ("EnabledOff", 10), ("EnabledOn", 20), ("HighlightedOff", 30), ("PushedOff", 40),
            ("DisabledOff", 50), ("DisabledOn", 60), ("HighlightedOn", 70), ("PushedOn", 80),
        })
        {
            cardCategory.States.Add(State(card, name, ("Background.Red", "int", red)));
        }

        StateSaveCategory hostCategory = new StateSaveCategory { Name = "ButtonCategory" };
        ComponentSave host = AddComponent(project, "Host", StandardFormsBehaviorNames.ButtonBehaviorName, hostCategory);
        host.Instances.Add(new InstanceSave { Name = "Look", BaseType = "Card", ParentContainer = host });
        host.States.Add(State(host, "Default",
            ("Width", "float", 100f),
            ("WidthUnits", "DimensionUnitType", DimensionUnitType.Absolute),
            ("Height", "float", 40f),
            ("HeightUnits", "DimensionUnitType", DimensionUnitType.Absolute),
            ("Look.HasEvents", "bool", false),
            ("Look.Width", "float", 0f),
            ("Look.WidthUnits", "DimensionUnitType", DimensionUnitType.RelativeToParent),
            ("Look.Height", "float", 0f),
            ("Look.HeightUnits", "DimensionUnitType", DimensionUnitType.RelativeToParent)));
        foreach (string name in new[] { "Enabled", "Highlighted", "Pushed", "Disabled" })
        {
            StateSave state = State(host, name);
            if (hostStatesPickTheLook && name is ("Enabled" or "Highlighted"))
            {
                state = State(host, name, ("Look.RadioButtonCategoryState", "RadioButtonCategory", name + "Off"));
            }
            hostCategory.States.Add(state);
        }

        ScreenSave screen = new ScreenSave { Name = "TestScreen" };
        screen.States.Add(State(screen, "Default"));
        screen.Instances.Add(new InstanceSave { Name = "HostInstance", BaseType = "Host", ParentContainer = screen });
        project.Screens.Add(screen);

        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        StandardRuntimeRegistrations.Register();
        FormsUtilities.RegisterFromFileFormRuntimeDefaults();

        GraphicalUiElement screenVisual = screen.ToGraphicalUiElement();
        screenVisual.AddToRoot();
        InteractiveGue hostVisual = (InteractiveGue)screenVisual.GetGraphicalUiElementByName("HostInstance")!;
        _host = (Button)hostVisual.FormsControlAsObject!;
        _look = (RadioButton)((InteractiveGue)hostVisual.GetGraphicalUiElementByName("Look")!).FormsControlAsObject!;
        Driver.MoveTo(500, 500);
    }

    private void AssertLook(string state, int red)
    {
        _look.Visual.GetAppliedState("RadioButtonCategory").ShouldBe(state);
        ((NineSliceRuntime)_look.Visual.GetGraphicalUiElementByName("Background")!).Red.ShouldBe(red);
        _look.Visual.HasEvents.ShouldBeFalse();
    }

    [Fact]
    public void CursorOverDisplayOnlyChild_ReachesTheButtonAroundIt()
    {
        BuildScreen(hostStatesPickTheLook: false);
        int hostClicks = 0;
        _host.Click += (_, _) => hostClicks++;
        AssertLook("EnabledOff", 10);

        Driver.MoveTo(50, 20);
        Driver.Cursor.VisualOver.ShouldBe(_host.Visual);
        _host.Visual.GetAppliedState("ButtonCategory").ShouldBe("Highlighted");
        AssertLook("EnabledOff", 10);

        Driver.SetButton(MouseButton.Primary, held: true);
        _host.Visual.GetAppliedState("ButtonCategory").ShouldBe("Pushed");
        AssertLook("EnabledOff", 10);

        Driver.SetButton(MouseButton.Primary, held: false);
        hostClicks.ShouldBe(1);
        _look.IsChecked.ShouldBe(false);
        AssertLook("EnabledOff", 10);
    }

    [Fact]
    public void DisplayOnlyChild_LookFollowsItsOwnProperties()
    {
        BuildScreen(hostStatesPickTheLook: false);
        Driver.MoveTo(50, 20);

        _look.IsEnabled = false;
        AssertLook("DisabledOff", 50);

        _look.IsChecked = true;
        AssertLook("DisabledOn", 60);
    }

    [Fact]
    public void OuterStatePicksDisplayOnlyChildsCategory_HoldsWhileItsPropertiesDontChange()
    {
        BuildScreen(hostStatesPickTheLook: true);

        Driver.MoveTo(50, 20);
        AssertLook("HighlightedOff", 30);
        Driver.Step();
        AssertLook("HighlightedOff", 30);
        Driver.MoveTo(51, 20);
        AssertLook("HighlightedOff", 30);

        Driver.MoveTo(500, 500);
        AssertLook("EnabledOff", 10);

        _look.IsEnabled = false;
        AssertLook("DisabledOff", 50);
    }
}
