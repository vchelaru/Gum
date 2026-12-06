using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// GUM0009 accepts what a reference reads through Parent (the parent object) and Instance.Name, and still flags a
/// member the parent does not have.
/// </summary>
public class ParentReferenceResolutionTests : BaseTestClass
{
    private readonly ComponentSave _component;

    public ParentReferenceResolutionTests()
    {
        ObjectFinder.Self.GumProjectSave = Project;
        _component = new ComponentSave { Name = "Comp", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = _component };
        _component.States.Add(state);
        _component.Instances.Add(new InstanceSave { Name = "Holder", BaseType = "Container", ParentContainer = _component });
        _component.Instances.Add(new InstanceSave { Name = "InTxt", BaseType = "Text", ParentContainer = _component });
        state.Variables.Add(new VariableSave { Name = "InTxt.Parent", Type = "string", Value = "Holder", SetsValue = true });
        Project.Components.Add(_component);
    }

    [Theory]
    [InlineData("InTxt", "X = @Parent.X")]
    [InlineData("InTxt", "Text = @Parent.Name")]
    [InlineData("InTxt", "X = Parent.X")]
    [InlineData(null, "Width = Parent.Width")]
    [InlineData("InTxt", "Text = Holder.Name")]
    public void ParentAndNameReads_AreResolvable(string? owner, string line)
    {
        HeadlessErrorChecker.FindUnresolvableReference(_component, owner, line).ShouldBeNull();
    }

    [Fact]
    public void AtParentMember_ParentDoesNotHave_IsReported()
    {
        HeadlessErrorChecker.FindUnresolvableReference(_component, "InTxt", "X = @Parent.Ghost").ShouldNotBeNull();
    }
}
