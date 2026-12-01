using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Cli.Tests;

public partial class GeneratedFormsConstructionTests
{
    // #8692
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_InstanceExposeChildrenEvents_MatchesByName(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            ComponentSave card = AddComponent(project, "Gaps/EventCard", "Container", ("Panel", "Container"));
            SetValue(card, "Panel.ExposeChildrenEvents", "bool", false);
        }, element => element.Name == "Gaps/EventCard");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    // #8693
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_RootHasEventsSetByTheComponent_MatchesByName(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            ComponentSave card = AddComponent(project, "Gaps/QuietCard", "Container", ("Panel", "Container"));
            SetValue(card, "HasEvents", "bool", false);
        }, element => element.Name == "Gaps/QuietCard");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    // Every event flag set away from its default on a root and on an instance, in the default state and in a
    // category state that flips it back.
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_EventFlagsOnRootsAndInstances_MatchByName(OutputLibrary outputLibrary)
    {
        (string Name, bool NonDefault)[] flags =
        {
            ("HasEvents", false),
            ("ExposeChildrenEvents", false),
            ("RaiseChildrenEventsOutsideOfBounds", true),
        };
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            foreach ((string name, bool nonDefault) in flags)
            {
                foreach (string target in new[] { "", "Panel." })
                {
                    string componentName = "Flags/" + name + (target == "" ? "OnRoot" : "OnInstance");
                    ComponentSave component = AddComponent(project, componentName, "Container", ("Panel", "Container"));
                    SetValue(component, target + name, "bool", nonDefault);
                    StateSaveCategory category = new StateSaveCategory { Name = "Flip" };
                    StateSave back = new StateSave { Name = "Back", ParentContainer = component };
                    back.Variables.Add(new VariableSave { Name = target + name, Type = "bool", Value = !nonDefault, SetsValue = true });
                    category.States.Add(back);
                    component.Categories.Add(category);
                }
            }
            // Sprite is not an InteractiveGue, so its flags must not become a typed assignment that cannot compile.
            ComponentSave sprites = AddComponent(project, "Flags/OnSprite", "Container", ("Icon", "Sprite"));
            foreach ((string name, bool nonDefault) in flags)
            {
                SetValue(sprites, "Icon." + name, "bool", nonDefault);
            }
        }, element => element.Name.StartsWith("Flags/"));

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    // #8694
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_CategoryStateSetInTheComponentsOwnDefault_IsApplied(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            ComponentSave card = AddLookCard(project, "Gaps/LookCard");
            SetValue(card, "LookState", "Look", "Big");
        }, element => element.Name == "Gaps/LookCard");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    // #8695
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_DerivedComponentSettingABaseCategoryState_IsApplied(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            AddLookCard(project, "Gaps/LookBase");
            ComponentSave derived = AddComponent(project, "Gaps/LookDerived", "Gaps/LookBase", ("Extra", "Container"));
            SetValue(derived, "LookState", "Look", "Big");
        }, element => element.Name == "Gaps/LookDerived");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    // #8694, #8695: category states a default state picks, on the root and on instances, own and inherited, through
    // two levels of inheritance and on a screen, with states that set several instances and an exposed variable, and
    // plain values in the same default that override what a state sets.
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_CategoryStatesPickedInDefaultStates_MatchAByNameBuild(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            ComponentSave card = AddComponent(project, "Gaps/Card", "Container", ("Label", "Text"));
            card.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Rectangle", ParentContainer = card });
            card.DefaultState!.Variables.Add(new VariableSave { Name = "Label.Text", Type = "string", Value = "Default", SetsValue = true, ExposedAsName = "LabelText" });
            SetValue(card, "Box.Width", "float", 10f);
            AddCategory(card, "Look",
                ("Big", new (string, string, object)[] { ("Width", "float", 220f), ("Box.Height", "float", 21f), ("Label.Width", "float", 77f) }),
                ("Small", new (string, string, object)[] { ("Box.X", "float", 5f), ("Label.FontSize", "int", 30) }));
            AddCategory(card, "Size",
                ("Tall", new (string, string, object)[] { ("Height", "float", 90f), ("Box.Width", "float", 33f), ("LabelText", "string", "Tall") }),
                ("Short", new (string, string, object)[] { ("Height", "float", 15f), ("Label.Y", "float", 4f) }));
            SetValue(card, "LookState", "Look", "Big");
            SetValue(card, "SizeState", "Size", "Tall");
            // Plain values in the same default override the states: Width over Big's, Box.Width over Tall's.
            SetValue(card, "Width", "float", 150f);

            ComponentSave derived = AddComponent(project, "Gaps/CardDerived", "Gaps/Card", ("Extra", "Rectangle"));
            SetValue(derived, "SizeState", "Size", "Short");

            ComponentSave derived2 = AddComponent(project, "Gaps/CardDerived2", "Gaps/CardDerived", ("Extra2", "Rectangle"));
            AddCategory(derived2, "Tone",
                ("Dark", new (string, string, object)[] { ("Extra2.Width", "float", 13f), ("Extra.Height", "float", 14f), ("Label.Text", "string", "Dark") }));
            SetValue(derived2, "LookState", "Look", "Small");
            SetValue(derived2, "ToneState", "Tone", "Dark");

            ComponentSave holder = AddComponent(project, "Gaps/Holder", "Container", ("Card1", "Gaps/Card"));
            holder.Instances.Add(new InstanceSave { Name = "Card2", BaseType = "Gaps/CardDerived2", ParentContainer = holder });
            SetValue(holder, "Card1.SizeState", "Size", "Short");
            SetValue(holder, "Card2.ToneState", "Tone", "Dark");

            ScreenSave screen = AddScreen(project, "Screens/GapsScreen", null, ("Holder1", "Gaps/Holder"));
            screen.Instances.Add(new InstanceSave { Name = "Title", BaseType = "Text", ParentContainer = screen });
            AddCategory(screen, "Mode",
                ("On", new (string, string, object)[] { ("Holder1.X", "float", 30f), ("Title.Text", "string", "On") }));
            SetValue(screen, "ModeState", "Mode", "On");
        }, element => element.Name.StartsWith("Gaps/") || element.Name == "Screens/GapsScreen");

        differences.ShouldBeEmpty($"{differences.Count} differences:\n" + string.Join("\n", differences.Take(100)));
    }

    // An instance value in the default state overrides the same value set by the category state the root picks.
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_InstanceValueInDefault_OverridesTheRootsPickedState(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            ComponentSave card = AddComponent(project, "Gaps/OverrideCard", "Container", ("Box", "Rectangle"));
            AddCategory(card, "Size", ("Tall", new (string, string, object)[] { ("Box.Width", "float", 33f) }));
            SetValue(card, "SizeState", "Size", "Tall");
            SetValue(card, "Box.Width", "float", 10f);
        }, element => element.Name == "Gaps/OverrideCard");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    private static void AddCategory(ElementSave element, string name, params (string State, (string Name, string Type, object Value)[] Values)[] states)
    {
        StateSaveCategory category = new StateSaveCategory { Name = name };
        foreach ((string stateName, (string Name, string Type, object Value)[] values) in states)
        {
            StateSave state = new StateSave { Name = stateName, ParentContainer = element };
            foreach ((string variableName, string type, object value) in values)
            {
                state.Variables.Add(new VariableSave { Name = variableName, Type = type, Value = value, SetsValue = true });
            }
            category.States.Add(state);
        }
        element.Categories.Add(category);
    }

    private static ComponentSave AddLookCard(GumProjectSave project, string name)
    {
        ComponentSave card = AddComponent(project, name, "Container", ("Label", "Text"));
        SetValue(card, "Width", "float", 120f);
        StateSaveCategory look = new StateSaveCategory { Name = "Look" };
        StateSave big = new StateSave { Name = "Big", ParentContainer = card };
        big.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 220f, SetsValue = true });
        big.Variables.Add(new VariableSave { Name = "Label.Text", Type = "string", Value = "Big", SetsValue = true });
        look.States.Add(big);
        card.Categories.Add(look);
        return card;
    }

    // A component derived from the Label template has a Text root, whose Text-only members (color channels, font)
    // exist on TextRuntime and not on the InteractiveGue that Visual is typed as.
    [Fact]
    public void FullyInCode_LabelDerivedRootTextMembers_CompileAndMatchByName()
    {
        List<string> differences = CompareElementsWithByName(OutputLibrary.GumForms, project =>
        {
            ComponentSave label = AddComponent(project, "Gaps/TintedLabel", "Controls/Label", ("Extra", "Container"));
            SetValue(label, "Red", "int", 40);
            SetValue(label, "FontSize", "int", 30);
            StateSaveCategory category = new StateSaveCategory { Name = "Tint" };
            StateSave reddish = new StateSave { Name = "Reddish", ParentContainer = label };
            reddish.Variables.Add(new VariableSave { Name = "Red", Type = "int", Value = 10, SetsValue = true });
            reddish.Variables.Add(new VariableSave { Name = "FontSize", Type = "int", Value = 20, SetsValue = true });
            category.States.Add(reddish);
            label.Categories.Add(category);
        }, element => element.Name == "Gaps/TintedLabel");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    // #8705 siblings: a component two levels above each standard a Forms control can sit on (and above the Label
    // and Button templates) sets a member that only that standard's runtime can set, in its default state and in a
    // category state.
    [Fact]
    public void FullyInCode_TwoLevelDerivedRootStandardMembers_CompileAndMatchByName()
    {
        (string Base, string Variable, string Type, object Value, object StateValue)[] roots =
        {
            ("Controls/Label", "Red", "int", 40, 10),
            ("Controls/ButtonStandard", "IsRenderTarget", "bool", true, false),
            ("Container", "IsRenderTarget", "bool", true, false),
            ("Text", "FontSize", "int", 30, 20),
            ("NineSlice", "Red", "int", 40, 10),
        };
        List<string> differences = CompareElementsWithByName(OutputLibrary.GumForms, project =>
        {
            foreach ((string baseType, string variable, string type, object value, object stateValue) in roots)
            {
                string name = baseType.Substring(baseType.LastIndexOf('/') + 1);
                ComponentSave level1 = AddComponent(project, "Levels/" + name + "Level1", baseType, ("Extra1", "Container"));
                if (!baseType.Contains('/') && baseType != "Container")
                {
                    // A Gum Forms component on a non-Container standard needs a Forms behavior.
                    level1.Behaviors.Add(new Gum.DataTypes.Behaviors.ElementBehaviorReference { BehaviorName = Gum.DataTypes.Behaviors.StandardFormsBehaviorNames.ButtonBehaviorName });
                }
                ComponentSave level2 = AddComponent(project, "Levels/" + name + "Level2", level1.Name, ("Extra2", "Container"));
                SetValue(level2, variable, type, value);
                AddCategory(level2, "Look", ("Changed", new (string, string, object)[] { (variable, type, stateValue) }));
            }
        }, element => element.Name.StartsWith("Levels/") && element.Name.EndsWith("Level2"));
        // The Button's hidden FocusedIndicator (root renderable child C2) keeps the position of its last layout,
        // since layout of hidden children is deferred (#6307), so its Y values differ only while it is hidden.
        string[] hiddenIndicatorYKeys =
        {
            "/FocusedIndicator.AbsoluteY:", "/FocusedIndicator.AbsoluteTop:", "/FocusedIndicator.AbsoluteBottom:", "/FocusedIndicator.R.Y:",
            ".R.C2.AbsoluteY:", ".R.C2.AbsoluteTop:", ".R.C2.AbsoluteBottom:",
        };
        differences = differences.Where(item => !item.StartsWith("Levels/ButtonStandardLevel2") ||
            !hiddenIndicatorYKeys.Any(key => item.Contains(key))).ToList();

        differences.ShouldBeEmpty($"{differences.Count} differences:\n" + string.Join("\n", differences.Take(100)));
    }
}
