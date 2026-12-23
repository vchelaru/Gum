using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using static Gum.Presentation.Tests.StateSelectionCanvasHarness;

namespace Gum.Presentation.Tests;

/// <summary>
/// The canvas shows a value set on an instance over the state picked next to it through an exposed variable that the
/// instance's component inherits (#9580).
/// </summary>
public class InheritedExposedStateCanvasTests : BaseTestClass
{
    private readonly Func<string, ISystemManagers, IRenderable?>? _previousRenderableFunc;

    public InheritedExposedStateCanvasTests()
    {
        _previousRenderableFunc = ElementSaveExtensions.CustomCreateGraphicalComponentFunc;
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = (name, _) =>
            ObjectFinder.Self.GumProjectSave?.StandardElements.Any(standard => standard.Name == name) == true
                ? new RecordingRenderable()
                : null;
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomCreateGraphicalComponentFunc = _previousRenderableFunc;
        base.Dispose();
    }

    private static ComponentSave BuildComponent(string name, string baseType, string instanceName, string instanceType, bool definedByBase = false)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = instanceName, BaseType = instanceType, DefinedByBase = definedByBase, ParentContainer = component });
        return component;
    }

    private static StateSave AddState(ComponentSave component, string category, string name)
    {
        StateSave state = new StateSave { Name = name, ParentContainer = component };
        StateSaveCategory added = new StateSaveCategory { Name = category };
        added.States.Add(state);
        component.Categories.Add(added);
        return state;
    }

    [Theory]
    [InlineData("Mid")]
    [InlineData("Derived")]
    public void RefreshAll_ValueNextToAnExposedStatePick_ShowsTheValueInDefaultAndInAState(string type)
    {
        ComponentSave icon = BuildComponent("Icon", "Container", "Fill", "Rectangle");
        AddState(icon, "Style", "Big").SetValue("Height", 44f, "float");
        ComponentSave mid = BuildComponent("Mid", "Container", "Inner", "Icon");
        mid.DefaultState!.Variables.Add(new VariableSave { Name = "Inner.StyleState", Type = "Style", ExposedAsName = "InnerStyle", SetsValue = false });
        mid.DefaultState.Variables.Add(new VariableSave { Name = "Inner.Height", Type = "float", ExposedAsName = "InnerHeight", SetsValue = false });
        ComponentSave derived = BuildComponent("Derived", "Mid", "Inner", "Icon", definedByBase: true);
        ComponentSave card = BuildComponent("Card", "Container", "One", type);
        card.DefaultState!.SetValue("One.InnerHeight", 5f, "float");
        card.DefaultState.SetValue("One.InnerStyle", "Big", "Style");
        StateSave on = AddState(card, "Mode", "On");
        on.SetValue("One.InnerHeight", 6f, "float");
        on.SetValue("One.InnerStyle", "Big", "Style");
        BuildProject(icon, mid, derived, card);

        CanvasSession session = new CanvasSession(card, card.DefaultState);
        InnerHeight(session).ShouldBe(5f);

        session.Select(on);
        InnerHeight(session).ShouldBe(6f);
    }

    private static float InnerHeight(CanvasSession session) =>
        session.Root!.GetGraphicalUiElementByName("One")!.GetGraphicalUiElementByName("Inner")!.Height;
}
