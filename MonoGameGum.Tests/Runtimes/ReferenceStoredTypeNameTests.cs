using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.Managers;
using GumRuntime;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// One project can hold a type under two names, since older tools stored the full .NET name (#9470). Without
/// Gum.Expressions a reference applies only between variables of the same type, so both names have to count as one.
/// </summary>
public class ReferenceStoredTypeNameTests : BaseTestClass
{
    [Theory]
    [InlineData("System.Double", "double", 1.0, 5.0)]
    [InlineData("double", "System.Double", 1.0, 5.0)]
    [InlineData("Gum.Forms.Controls.Orientation", "Orientation", Orientation.Vertical, Orientation.Horizontal)]
    [InlineData("Orientation?", "Gum.Forms.Controls.Orientation", Orientation.Vertical, Orientation.Horizontal)]
    public void ApplyVariableReferences_WithoutExpressions_TakesAValueStoredUnderTheOtherNameOfItsType(
        string leftType, string rightType, object leftValue, object rightValue)
    {
        StandardElementsManager.Self.Initialize();
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        ComponentSave component = new ComponentSave { Name = "Owner", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        state.Variables.Add(new VariableSave { Name = "Target", Type = leftType, Value = leftValue, SetsValue = true, IsCustomVariable = true });
        state.Variables.Add(new VariableSave { Name = "Source", Type = rightType, Value = rightValue, SetsValue = true, IsCustomVariable = true });
        VariableListSave<string> references = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
        references.Value.Add("Target = Source");
        state.VariableLists.Add(references);
        GumProjectSave project = new GumProjectSave();
        project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = project;

        component.ApplyVariableReferences(state);

        state.GetValue("Target").ShouldBe(rightValue);
    }
}
