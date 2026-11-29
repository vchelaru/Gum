using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;

namespace MonoGameGum.Tests.DataTypes;

/// <summary>
/// #8615: building a component by name applies each child's standard default state. A child must end with
/// the values it would have if every default-state variable were set on a fresh runtime and then the
/// component's instance variables, whether or not the runtime's constructor already holds them.
/// </summary>
public class ByNameStandardDefaultStateTests : BaseTestClass
{
    private static readonly string[] ChildTypes = { "Container", "Circle", "Rectangle", "Text", "Sprite", "NineSlice" };

    private readonly GumProjectSave _project = new GumProjectSave();

    public ByNameStandardDefaultStateTests()
    {
        StandardRuntimeRegistrations.Register();
        ElementSaveExtensions.RegisterGueInstantiation("Circle", () => new CircleRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Rectangle", () => new RectangleRuntime());
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(_project);
        ObjectFinder.Self.GumProjectSave = _project;
    }

    public override void Dispose()
    {
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    private ComponentSave AddComponent()
    {
        ComponentSave component = new ComponentSave { Name = "Ball", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        foreach (string type in ChildTypes)
        {
            component.Instances.Add(new InstanceSave { Name = type + "Instance", BaseType = type, ParentContainer = component });
        }
        _project.Components.Add(component);
        return component;
    }

    private static void SetVariable(StateSave state, string name, string type, object value) =>
        state.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });

    private static void ReplaceVariable(StateSave state, string name, string type, object value)
    {
        state.Variables.RemoveAll(v => v.Name == name);
        SetVariable(state, name, type, value);
    }

    // The values a child has when every standard default variable is set on a fresh runtime, then the
    // component's own variables for that instance.
    private Dictionary<string, object?> ExpectedValues(ComponentSave component, string type)
    {
        ElementSave standard = ObjectFinder.Self.GetElementSave(type)!;
        GraphicalUiElement fresh = ElementSaveExtensions.CreateGueForElement(standard);
        foreach (VariableSave variable in standard.DefaultState!.Variables.Where(v => v.SetsValue && v.Value != null))
        {
            fresh.SetProperty(variable.Name, variable.Value);
        }
        string prefix = type + "Instance.";
        foreach (VariableSave variable in component.DefaultState!.Variables.Where(v => v.Name.StartsWith(prefix)))
        {
            fresh.SetProperty(variable.Name.Substring(prefix.Length), variable.Value);
        }
        return Snapshot(fresh);
    }

    // Every readable value-typed or string property of the visual and its renderable. Layout results and
    // identity are left out: the fresh runtime has no parent, no name and no layout.
    private static Dictionary<string, object?> Snapshot(GraphicalUiElement element)
    {
        Dictionary<string, object?> values = new Dictionary<string, object?>();
        foreach ((object? target, string prefix) in new (object?, string)[] { (element, ""), (element.RenderableComponent, "Renderable.") })
        {
            if (target == null) continue;
            foreach (PropertyInfo property in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                System.Type propertyType = property.PropertyType;
                if (!property.CanRead || property.GetIndexParameters().Length > 0 ||
                    !(propertyType.IsValueType || propertyType == typeof(string)) ||
                    property.Name.StartsWith("Absolute") || property.Name is "Name" or "IsFullyCreated" ||
                    (prefix != "" && property.Name is "X" or "Y" or "Width" or "Height"))
                {
                    continue;
                }
                values[prefix + property.Name] = property.GetValue(target);
            }
        }
        return values;
    }

    private void AssertEveryChildMatches(ComponentSave component)
    {
        GraphicalUiElement built = component.ToGraphicalUiElement();
        foreach (string type in ChildTypes)
        {
            GraphicalUiElement child = built.GetGraphicalUiElementByName(type + "Instance")!;
            Dictionary<string, object?> expected = ExpectedValues(component, type);
            Dictionary<string, object?> actual = Snapshot(child);
            foreach (KeyValuePair<string, object?> pair in expected)
            {
                actual[pair.Key].ShouldBe(pair.Value, $"{type}.{pair.Key}");
            }
        }
    }

    [Fact]
    public void ToGraphicalUiElement_StockStandards_EveryChildHasTheDefaultStateValues()
    {
        AssertEveryChildMatches(AddComponent());
    }

    [Fact]
    public void ToGraphicalUiElement_StandardDefaultsEditedInTheProject_EveryChildHasTheEditedValues()
    {
        ComponentSave component = AddComponent();
        StateSave circle = ObjectFinder.Self.GetElementSave("Circle")!.DefaultState!;
        ReplaceVariable(circle, "StrokeWidth", "float", 5f);
        ReplaceVariable(circle, "Red", "int", 10);
        StateSave nineSlice = ObjectFinder.Self.GetElementSave("NineSlice")!.DefaultState!;
        ReplaceVariable(nineSlice, "Width", "float", 100f);
        StateSave container = ObjectFinder.Self.GetElementSave("Container")!.DefaultState!;
        ReplaceVariable(container, "Width", "float", 32f);

        AssertEveryChildMatches(component);
    }

    [Fact]
    public void ToGraphicalUiElement_InstanceOverridesDefaults_EveryChildHasTheInstanceValues()
    {
        ComponentSave component = AddComponent();
        StateSave state = component.DefaultState!;
        // Equal to the constructor's value but not to the standard default, and the reverse.
        SetVariable(state, "CircleInstance.StrokeWidth", "float", 1f);
        SetVariable(state, "CircleInstance.Radius", "float", 20f);
        SetVariable(state, "RectangleInstance.Width", "float", 50f);
        SetVariable(state, "NineSliceInstance.Width", "float", 100f);
        SetVariable(state, "TextInstance.Text", "string", "Hello World");
        SetVariable(state, "ContainerInstance.ClipsChildren", "bool", true);

        AssertEveryChildMatches(component);
    }
}
