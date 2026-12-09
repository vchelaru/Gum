using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ToolStates;
using Shouldly;

namespace Gum.Presentation.Tests;

public class VariableHighlightResolverTests : BaseTestClass
{
    private readonly GumProjectSave _project = new GumProjectSave();

    public VariableHighlightResolverTests()
    {
        ObjectFinder.Self.GumProjectSave = _project;
    }

    private ComponentSave AddComponent(string name, string baseType = "Container")
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        _project.Components.Add(component);
        return component;
    }

    private static InstanceSave AddInstance(ElementSave owner, string name, string baseType)
    {
        InstanceSave instance = new InstanceSave { Name = name, BaseType = baseType, ParentContainer = owner };
        owner.Instances.Add(instance);
        return instance;
    }

    private static void Expose(ElementSave owner, string innerName, string exposedAs) =>
        owner.DefaultState!.Variables.Add(new VariableSave { Name = innerName, Type = "float", Value = 5f, SetsValue = true, ExposedAsName = exposedAs });

    [Fact]
    public void Resolve_PlainVariables_UseTheInstanceOrTheElement()
    {
        ComponentSave button = AddComponent("Button");
        InstanceSave box = AddInstance(button, "Box", "Rectangle");
        VariableHighlightResolver resolver = new VariableHighlightResolver();

        resolver.Resolve(button, box, "Width").ShouldBe(new HighlightedVariable(box, "Width"));
        resolver.Resolve(button, null, "Width").ShouldBe(new HighlightedVariable(button, "Width"));
    }

    [Fact]
    public void Resolve_ExposedVariable_MapsToTheInnerInstance()
    {
        ComponentSave label = AddComponent("Label");
        InstanceSave text = AddInstance(label, "TextInstance", "Text");
        Expose(label, "TextInstance.Width", "TextWidth");
        ComponentSave button = AddComponent("Button");
        InstanceSave caption = AddInstance(button, "Caption", "Label");
        Expose(button, "Caption.TextWidth", "CaptionWidth");
        ComponentSave screenLike = AddComponent("Menu");
        InstanceSave okButton = AddInstance(screenLike, "Ok", "Button");
        ComponentSave fancyButton = AddComponent("FancyButton", baseType: "Button");
        VariableHighlightResolver resolver = new VariableHighlightResolver();

        // The element's own exposed row, one level and two levels deep.
        resolver.Resolve(label, null, "TextWidth").ShouldBe(new HighlightedVariable(text, "Width"));
        resolver.Resolve(button, null, "CaptionWidth").ShouldBe(new HighlightedVariable(text, "Width"));
        // An instance's row for a variable its component exposes.
        resolver.Resolve(screenLike, okButton, "CaptionWidth").ShouldBe(new HighlightedVariable(text, "Width"));
        // An exposure inherited from a base component.
        resolver.Resolve(fancyButton, null, "CaptionWidth").ShouldBe(new HighlightedVariable(text, "Width"));
        // A name nothing exposes stays on its owner.
        resolver.Resolve(screenLike, okButton, "Width").ShouldBe(new HighlightedVariable(okButton, "Width"));
    }
}
