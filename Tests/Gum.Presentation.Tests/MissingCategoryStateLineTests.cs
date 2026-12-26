using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// A behavior line that gives a state its category lacks (Disabled for a ScrollViewer) stores nothing, as a game
/// ignores that state (#9937).
/// </summary>
public class MissingCategoryStateLineTests : BaseTestClass
{
    private const string Selector = "ButtonCategoryState";
    private readonly Func<string, ISystemManagers, IRenderable?>? _previousRenderableFunc;

    public MissingCategoryStateLineTests()
    {
        GumExpressionService.Initialize();
        _previousRenderableFunc = ElementSaveExtensions.CustomCreateGraphicalComponentFunc;
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = (name, _) =>
            ObjectFinder.Self.GumProjectSave?.StandardElements.Any(standard => standard.Name == name) == true
                ? new StateSelectionCanvasHarness.RecordingRenderable()
                : null;
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = _previousRenderableFunc;
        ElementSaveExtensions.CustomEvaluateExpression = null;
        base.Dispose();
    }

    [Theory]
    [InlineData("Enabled,Disabled", null, "Disabled")]
    [InlineData("Enabled,Focused", null, null)]
    [InlineData("Enabled,Focused", "Disabled", null)]
    [InlineData("Enabled,Focused", "Focused", null)]
    public void Apply_DisabledInstance_StoresOnlyAStateTheCategoryHas(string states, string? storedBefore, string? expected)
    {
        ComponentSave component = CreateControl(states);
        (ScreenSave screen, StateSave state) = CreateScreen(component.Name);
        Set(state, "Control.IsEnabled", false);
        Set(state, "Control." + Selector, storedBefore);

        BehaviorToolOnlyReferencesApplier.Apply(screen, state);

        state.GetValue("Control." + Selector).ShouldBe(expected);
    }

    // The component keeps the resting state as its baseline. A category with neither state keeps what the author stored.
    [Theory]
    [InlineData("Enabled,Disabled", "Enabled", "Disabled")]
    [InlineData("Enabled,Focused", null, null)]
    [InlineData("Enabled,Focused", "Enabled", "Enabled")]
    [InlineData("Enabled,Focused", "Disabled", "Enabled")]
    [InlineData("On,Off", "On", "On")]
    [InlineData("On,Off", "Disabled", null)]
    public void Apply_DisabledComponent_StoresOnlyAStateTheCategoryHas(string states, string? storedBefore, string? expected)
    {
        ComponentSave component = CreateControl(states);
        Set(component.DefaultState!, "IsEnabled", false);
        Set(component.DefaultState!, Selector, storedBefore);

        BehaviorToolOnlyReferencesApplier.Apply(component, component.DefaultState!);

        component.DefaultState!.GetValue(Selector).ShouldBe(expected);
    }

    [Fact]
    public void Apply_InheritingPass_RemovesAStateStoredByAnOlderVersion()
    {
        ComponentSave component = CreateControl("Enabled,Focused");
        (ScreenSave screen, StateSave state) = CreateScreen(component.Name);
        Set(state, "Control.IsEnabled", false);
        Set(state, "Control." + Selector, "Disabled");

        BehaviorToolOnlyReferencesApplier.Apply(screen, state, skipsInherited: true);

        state.GetValue("Control." + Selector).ShouldBeNull();
    }

    // The category is the base's, so the derived component has no typed entry for it.
    [Fact]
    public void Apply_ComponentDerivedFromTheControl_RemovesAStateStoredByAnOlderVersion()
    {
        ComponentSave component = CreateControl("Enabled,Focused");
        ComponentSave derived = new ComponentSave { Name = "Fancy", BaseType = component.Name };
        StateSave state = new StateSave { Name = "Default", ParentContainer = derived };
        derived.States.Add(state);
        ObjectFinder.Self.GumProjectSave!.Components.Add(derived);
        Set(state, "IsEnabled", false);
        Set(state, Selector, "Disabled");

        BehaviorToolOnlyReferencesApplier.Apply(derived, state);

        state.GetValue(Selector).ShouldNotBe("Disabled");
    }

    [Fact]
    public void Canvas_DisabledScrollViewer_IsLaidOutLikeTheEnabledOne()
    {
        StandardElementsManager.Self.Initialize();
        ProjectLoadResult result = new ProjectLoader().Load(Path.Combine(TemplatesDirectory.Find(), "FormsTemplate", "GumProject.gumx"));
        ObjectFinder.Self.GumProjectSave = result.Project!;
        (ScreenSave screen, StateSave state) = CreateScreen("Controls/ScrollViewer");
        List<string> enabled = ReadLayout(StateSelectionCanvasHarness.Show(screen, state));
        Set(state, "Control.IsEnabled", false);

        BehaviorToolOnlyReferencesApplier.Apply(screen, state);

        state.Variables.ShouldNotContain(item => item.Name == "Control.ScrollViewerCategoryState");
        ReadLayout(StateSelectionCanvasHarness.Show(screen, state)).ShouldBe(enabled);
    }

    /// <summary>The visibility and size of everything inside the control.</summary>
    private static List<string> ReadLayout(GraphicalUiElement root)
    {
        List<string> result = new List<string>();
        void Read(GraphicalUiElement item)
        {
            result.Add($"{item.Name} {item.Visible} {item.X} {item.Y} {item.Width} {item.Height}");
            foreach (GraphicalUiElement child in item.Children)
            {
                Read(child);
            }
        }
        Read(root.GetGraphicalUiElementByName("Control")!);
        result.Count.ShouldBeGreaterThan(3);
        return result;
    }

    private static ComponentSave CreateControl(string states)
    {
        BehaviorSave behavior = new BehaviorSave { Name = "ButtonBehavior" };
        behavior.FormsProperties.Add(new VariableSave { Type = "bool", Name = "IsEnabled", Value = true });
        behavior.ToolOnlyVariableReferences.Add($"{Selector} = IsEnabled ? \"Enabled\" : \"Disabled\"");

        ComponentSave component = new ComponentSave { Name = "Control", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        StateSaveCategory category = new StateSaveCategory { Name = "ButtonCategory" };
        category.States.AddRange(states.Split(',').Select(name => new StateSave { Name = name, ParentContainer = component }));
        component.Categories.Add(category);
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = behavior.Name });

        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        project.Behaviors.Add(behavior);
        ObjectFinder.Self.GumProjectSave = project;
        return component;
    }

    private static (ScreenSave, StateSave) CreateScreen(string baseType)
    {
        ScreenSave screen = new ScreenSave { Name = "Screen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);
        screen.Instances.Add(new InstanceSave { Name = "Control", BaseType = baseType, ParentContainer = screen });
        ObjectFinder.Self.GumProjectSave!.Screens.Add(screen);
        return (screen, state);
    }

    private static void Set(StateSave state, string name, object? value)
    {
        if (value != null)
        {
            state.Variables.Add(new VariableSave { Type = value is bool ? "bool" : "string", Name = name, Value = value, SetsValue = true });
        }
    }
}
