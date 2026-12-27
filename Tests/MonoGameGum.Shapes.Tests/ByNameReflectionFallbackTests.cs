using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Renderables;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;

namespace MonoGameGum.Shapes.Tests;

/// <summary>
/// #8615: a component built by name from Apos.Shapes children (a container with circles, a rectangle and an arc,
/// each with instance values such as fill/stroke colors) sets every variable through a typed case.
/// </summary>
public class ByNameReflectionFallbackTests : RegistrationIsolatedTest
{
    private readonly GumProjectSave _project = new GumProjectSave();
    private readonly GumProjectSave? _previousProject = ObjectFinder.Self.GumProjectSave;

    public ByNameReflectionFallbackTests()
    {
        AposShapeRuntime.RegisterRuntimeTypes();
        ShapeRenderer.Self.SetIsInitializedForTesting(true);
        ElementSaveExtensions.RegisterGueInstantiation("Container", () => new ContainerRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Circle", () => new CircleRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Rectangle", () => new RectangleRuntime());
#pragma warning disable CS0618 // core registers the obsolete type (#3380)
        ElementSaveExtensions.RegisterGueInstantiation("Arc", () => new global::MonoGameGum.GueDeriving.ArcRuntime());
#pragma warning restore CS0618
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(_project);
        // Arc is contributed by the shapes package, so the built-in seeding leaves it out.
        StandardElementSave arc = new StandardElementSave { Name = "Arc" };
        arc.Initialize(StandardElementsManager.GetArcState());
        _project.StandardElements.Add(arc);
        ObjectFinder.Self.GumProjectSave = _project;
    }

    public override void Dispose()
    {
        GraphicalUiElement.ReflectionFallbackObserver = null;
        ObjectFinder.Self.GumProjectSave = _previousProject;
        base.Dispose();
    }

    private static void Set(StateSave state, string name, string type, object value) =>
        state.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });

    [Fact]
    public void ToGraphicalUiElement_ComponentOfAposShapes_NeverUsesReflection()
    {
        ComponentSave component = new ComponentSave { Name = "Ball", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        foreach ((string name, string type) in new[] { ("Body", "Circle"), ("Highlight", "Circle"), ("Outline", "Circle"), ("Box", "Rectangle"), ("Ring", "Arc"), ("Group", "Container") })
        {
            component.Instances.Add(new InstanceSave { Name = name, BaseType = type, ParentContainer = component });
        }
        foreach (string circle in new[] { "Body", "Highlight", "Outline", "Box" })
        {
            Set(state, circle + ".FillRed", "int", 10);
            Set(state, circle + ".FillGreen", "int", 20);
            Set(state, circle + ".FillBlue", "int", 30);
            Set(state, circle + ".FillAlpha", "int", 40);
            Set(state, circle + ".StrokeRed", "int", 50);
            Set(state, circle + ".StrokeGreen", "int", 60);
            Set(state, circle + ".StrokeBlue", "int", 70);
            Set(state, circle + ".StrokeAlpha", "int", 80);
            Set(state, circle + ".StrokeWidth", "float", 3f);
            Set(state, circle + ".IsFilled", "bool", false);
            Set(state, circle + ".Blend", "Blend", Gum.RenderingLibrary.Blend.Additive);
            Set(state, circle + ".DropshadowBlur", "float", 4f);
        }
        Set(state, "Box.CornerRadius", "float", 6f);
        Set(state, "Ring.Thickness", "float", 8f);
        Set(state, "Group.Alpha", "int", 128);
        Set(state, "Group.IsRenderTarget", "bool", true);
        _project.Components.Add(component);
        List<string> reflected = new List<string>();
        GraphicalUiElement.ReflectionFallbackObserver = (element, name) => reflected.Add(element.Name + "." + name);

        GraphicalUiElement built = component.ToGraphicalUiElement();

        built.GetGraphicalUiElementByName("Ring").ShouldBeOfType<global::MonoGameGum.GueDeriving.ArcRuntime>();
        reflected.ShouldBeEmpty($"({reflected.Count}): {string.Join(", ", reflected)}");
    }
}
