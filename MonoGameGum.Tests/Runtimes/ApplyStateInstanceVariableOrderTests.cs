using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// ApplyState orders an instance's category-state variable ahead of that instance's plain variables, like it does
/// for the element's own variables (ApplyStateVariableOrderTests). Whether "Child.LookState" is a state is decided
/// by the instance's element (its categories and exposed variables), so these pin that lookup per instance.
/// </summary>
public class ApplyStateInstanceVariableOrderTests : BaseTestClass
{
    private static ComponentSave CreateComponentWithCategory(string componentName, string categoryName, string stateName)
    {
        ComponentSave component = new() { Name = componentName };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        StateSaveCategory category = new() { Name = categoryName };
        StateSave state = new() { Name = stateName, ParentContainer = component };
        state.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = 5f, SetsValue = true });
        category.States.Add(state);
        component.Categories.Add(category);
        return component;
    }

    private static ContainerRuntime AddChild(ContainerRuntime root, ComponentSave outer, ComponentSave childComponent, string name)
    {
        outer.Instances.Add(new InstanceSave { Name = name, BaseType = childComponent.Name, ParentContainer = outer });
        ContainerRuntime child = new() { Name = name, ElementSave = childComponent };
        foreach (StateSaveCategory category in childComponent.Categories)
        {
            // A runtime keys categories by name, so a null-named one exists only in the save data.
            if (category.Name != null)
            {
                child.AddCategory(category);
            }
        }
        child.ElementGueContainingThis = root;
        root.AddChild(child);
        return child;
    }

    [Fact]
    public void ApplyState_InstanceStateListedAfterInstancePlainVariable_PlainVariableWins()
    {
        ComponentSave look = CreateComponentWithCategory("LookComponent", "Look", "Moved");
        ComponentSave outer = new() { Name = "Outer" };
        ObjectFinder.Self.GumProjectSave = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave.Components.Add(look);
        ObjectFinder.Self.GumProjectSave.Components.Add(outer);
        ContainerRuntime root = new() { ElementSave = outer };
        ContainerRuntime child = AddChild(root, outer, look, "Child");
        StateSave state = new() { Name = "Applied", ParentContainer = outer };
        state.Variables.Add(new VariableSave { Name = "Child.X", Type = "float", Value = 10f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Child.LookState", Type = "LookState", Value = "Moved", SetsValue = true });

        root.ApplyState(state);

        child.X.ShouldBe(10);
    }

    [Fact]
    public void ApplyState_InstanceElementHasANullNamedCategory_InstanceVariablesApplyInListOrder()
    {
        // A null-named category makes every instance variable a state, so the state no longer goes first.
        ComponentSave look = CreateComponentWithCategory("LookComponent", "Look", "Moved");
        look.Categories.Add(new StateSaveCategory { Name = null! });
        ComponentSave outer = new() { Name = "Outer" };
        ObjectFinder.Self.GumProjectSave = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave.Components.Add(look);
        ObjectFinder.Self.GumProjectSave.Components.Add(outer);
        ContainerRuntime root = new() { ElementSave = outer };
        ContainerRuntime child = AddChild(root, outer, look, "Child");
        StateSave state = new() { Name = "Applied", ParentContainer = outer };
        state.Variables.Add(new VariableSave { Name = "Child.X", Type = "float", Value = 10f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Child.LookState", Type = "LookState", Value = "Moved", SetsValue = true });

        root.ApplyState(state);

        child.X.ShouldBe(5);
    }

    [Fact]
    public void ApplyState_InterleavedInstancesOfDifferentComponents_EachInstanceStateAppliesFirst()
    {
        // Each category exists on only one of the two components, so deciding Child2's variable from Child1's
        // component (or the reverse) would treat the state as a plain variable and apply it last.
        ComponentSave look = CreateComponentWithCategory("LookComponent", "Look", "Moved");
        ComponentSave other = CreateComponentWithCategory("OtherComponent", "Other", "Shifted");
        ComponentSave outer = new() { Name = "Outer" };
        ObjectFinder.Self.GumProjectSave = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave.Components.Add(look);
        ObjectFinder.Self.GumProjectSave.Components.Add(other);
        ObjectFinder.Self.GumProjectSave.Components.Add(outer);
        ContainerRuntime root = new() { ElementSave = outer };
        ContainerRuntime child1 = AddChild(root, outer, look, "Child1");
        ContainerRuntime child2 = AddChild(root, outer, other, "Child2");
        StateSave state = new() { Name = "Applied", ParentContainer = outer };
        state.Variables.Add(new VariableSave { Name = "Child2.X", Type = "float", Value = 10f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Child1.X", Type = "float", Value = 20f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Child2.OtherState", Type = "OtherState", Value = "Shifted", SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Child1.LookState", Type = "LookState", Value = "Moved", SetsValue = true });

        root.ApplyState(state);

        child1.X.ShouldBe(20);
        child2.X.ShouldBe(10);
    }
}
