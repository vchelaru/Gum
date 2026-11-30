using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.DataTypes;

/// <summary>
/// IsState on a variable of an instance ("Child.Something") answers from the instance's element: its categories,
/// and the variables it exposes.
/// </summary>
public class VariableSaveIsStateTests : BaseTestClass
{
    private readonly ComponentSave _inner;
    private readonly ComponentSave _middle;
    private readonly ComponentSave _outer;

    public VariableSaveIsStateTests()
    {
        // Inner has the Look category; Middle holds an Inner and exposes its LookState as "Look";
        // Outer holds a Middle named Child.
        _inner = new ComponentSave { Name = "Inner" };
        _inner.States.Add(new StateSave { Name = "Default", ParentContainer = _inner });
        StateSaveCategory look = new() { Name = "Look" };
        look.States.Add(new StateSave { Name = "Moved", ParentContainer = _inner });
        _inner.Categories.Add(look);

        _middle = new ComponentSave { Name = "Middle" };
        StateSave middleDefault = new() { Name = "Default", ParentContainer = _middle };
        middleDefault.Variables.Add(new VariableSave { Name = "InnerInstance.LookState", Type = "LookState", ExposedAsName = "Look", SetsValue = true });
        _middle.States.Add(middleDefault);
        _middle.Instances.Add(new InstanceSave { Name = "InnerInstance", BaseType = "Inner", ParentContainer = _middle });

        _outer = new ComponentSave { Name = "Outer" };
        _outer.States.Add(new StateSave { Name = "Default", ParentContainer = _outer });
        _outer.Instances.Add(new InstanceSave { Name = "Child", BaseType = "Middle", ParentContainer = _outer });
        _outer.Instances.Add(new InstanceSave { Name = "Orphan", BaseType = "NotInProject", ParentContainer = _outer });

        ObjectFinder.Self.GumProjectSave = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave.Components.Add(_inner);
        ObjectFinder.Self.GumProjectSave.Components.Add(_middle);
        ObjectFinder.Self.GumProjectSave.Components.Add(_outer);
    }

    [Fact]
    public void IsState_ExposedVariableThatIsAStateOnTheInstancesElement_IsAState()
    {
        new VariableSave { Name = "Child.Look" }.IsState(_outer).ShouldBeTrue();
    }

    [Fact]
    public void IsState_InstanceCategoryState_IsAState()
    {
        new VariableSave { Name = "InnerInstance.LookState" }.IsState(_middle).ShouldBeTrue();
    }

    [Fact]
    public void IsState_InstanceUncategorizedState_IsAState()
    {
        new VariableSave { Name = "Child.State" }.IsState(_outer).ShouldBeTrue();
    }

    [Fact]
    public void IsState_InstanceElementHasANullNamedCategory_PlainInstanceVariableIsAState()
    {
        _middle.Categories.Add(new StateSaveCategory { Name = null! });

        new VariableSave { Name = "Child.X" }.IsState(_outer).ShouldBeTrue();
    }

    [Fact]
    public void IsState_InstancePlainOrUnknownVariables_AreNotStates()
    {
        new VariableSave { Name = "Child.X" }.IsState(_outer).ShouldBeFalse();
        new VariableSave { Name = "InnerInstance.OtherState" }.IsState(_middle).ShouldBeFalse();
        new VariableSave { Name = "Missing.LookState" }.IsState(_outer).ShouldBeFalse();
        new VariableSave { Name = "Orphan.LookState" }.IsState(_outer).ShouldBeFalse();
    }
}
