using System.Collections.Generic;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using GumRuntime;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

public class StateApplyOrderTests : BaseTestClass
{
    private static StateSave CreateState(ComponentSave outer, params string[] variableNames)
    {
        StateSave state = new() { Name = "Applied", ParentContainer = outer };
        foreach (string name in variableNames)
        {
            state.Variables.Add(new VariableSave { Name = name, Value = 1f, SetsValue = true });
        }
        return state;
    }

    private static List<string> Fill(StateSave state, ElementSave owner)
    {
        StateApplyOrder order = StateApplyOrder.Rent();
        try
        {
            order.Fill(state, owner);
            return order.Ordered.ConvertAll(item => item.Name);
        }
        finally
        {
            StateApplyOrder.Return(order);
        }
    }

    private static ComponentSave CreateOuterWithChildren(params string[] childNames)
    {
        ComponentSave child = new() { Name = "ChildComponent" };
        child.States.Add(new StateSave { Name = "Default", ParentContainer = child });
        StateSaveCategory look = new() { Name = "Look" };
        look.States.Add(new StateSave { Name = "Moved", ParentContainer = child });
        child.Categories.Add(look);
        ComponentSave outer = new() { Name = "Outer" };
        outer.States.Add(new StateSave { Name = "Default", ParentContainer = outer });
        foreach (string name in childNames)
        {
            outer.Instances.Add(new InstanceSave { Name = name, BaseType = "ChildComponent", ParentContainer = outer });
        }
        ObjectFinder.Self.GumProjectSave = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave.Components.Add(child);
        ObjectFinder.Self.GumProjectSave.Components.Add(outer);
        return outer;
    }

    [Fact]
    public void Fill_InstanceVariablesListedTogether_LooksUpTheInstanceElementOncePerRun()
    {
        ComponentSave outer = CreateOuterWithChildren("A", "B");
        StateSave state = CreateState(outer, "A.X", "A.Y", "A.LookState", "B.X", "B.LookState", "A.Width");
        StateApplyOrder.InstanceElementLookups = 0;

        Fill(state, outer);

        // Runs: A (3 variables), B (2), A (1).
        StateApplyOrder.InstanceElementLookups.ShouldBe(3);
    }

    [Fact]
    public void Fill_MixedVariables_OrdersParentsByInstanceThenStatesThenPlainOnce()
    {
        ComponentSave outer = CreateOuterWithChildren("A", "B");
        StateSave state = CreateState(outer, "X", "B.Parent", "A.X", "LookState", "A.Parent", "B.LookState", "State", "A.LookState");
        VariableSave duplicate = state.Variables[2];
        state.Variables.Add(duplicate);
        state.Variables.Add(new VariableSave { Name = "A.Y", Value = 1f, SetsValue = false });

        List<string> ordered = Fill(state, outer);

        // "LookState" is not a state here: Outer has no Look category.
        ordered.ShouldBe(new[] { "A.Parent", "B.Parent", "B.LookState", "State", "A.LookState", "X", "A.X", "LookState" });
    }

    [Fact]
    public void Fill_InstanceVariableExposingAState_IsOrderedAsAState()
    {
        ComponentSave outer = CreateOuterWithChildren("A");
        ComponentSave child = ObjectFinder.Self.GetComponent("ChildComponent")!;
        child.Instances.Add(new InstanceSave { Name = "Inner", BaseType = "ChildComponent", ParentContainer = child });
        child.DefaultState!.Variables.Add(new VariableSave { Name = "Inner.LookState", ExposedAsName = "Look", SetsValue = true });
        StateSave state = CreateState(outer, "A.X", "A.Look");

        List<string> ordered = Fill(state, outer);

        ordered.ShouldBe(new[] { "A.Look", "A.X" });
    }

    [Fact]
    public void Fill_InstanceElementWithANullNamedCategory_EveryInstanceVariableIsAState()
    {
        // IsState looks a name not ending in "State" up as a null category name, which a null-named category matches.
        ComponentSave outer = CreateOuterWithChildren("A", "B");
        ComponentSave other = new() { Name = "OtherComponent" };
        other.States.Add(new StateSave { Name = "Default", ParentContainer = other });
        other.Categories.Add(new StateSaveCategory { Name = null! });
        ObjectFinder.Self.GumProjectSave!.Components.Add(other);
        outer.Instances[1].BaseType = "OtherComponent";
        StateSave state = CreateState(outer, "A.X", "B.X", "B.Y", "A.LookState", "B.Width");

        List<string> ordered = Fill(state, outer);

        // B's variables are states, A's X is not.
        ordered.ShouldBe(new[] { "B.X", "B.Y", "A.LookState", "B.Width", "A.X" });
    }
}
