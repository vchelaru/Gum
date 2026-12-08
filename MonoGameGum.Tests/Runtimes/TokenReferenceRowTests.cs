using Gum.DataTypes;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A row whose right side reads a design token (<c>Width = {Brand:spacing.md}</c>) is resolved and baked by the tool.
/// The runtime skips it silently and keeps the baked value, with or without Gum.Expressions.
/// </summary>
public class TokenReferenceRowTests : BaseTestClass
{
    private readonly List<string> _errors = new List<string>();

    public TokenReferenceRowTests()
    {
        CustomSetPropertyOnRenderable.PropertyAssignmentError += Record;
    }

    private void Record(string message)
    {
        if (message.StartsWith("Variable reference"))
        {
            _errors.Add(message);
        }
    }

    public override void Dispose()
    {
        CustomSetPropertyOnRenderable.PropertyAssignmentError -= Record;
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
        base.Dispose();
    }

    private static (GumProjectSave Project, ComponentSave Component) Build(bool useExpressions, string row)
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(useExpressions);
        ComponentSave component = VariableReferenceLiveReadTests.NewComponent(project, "Lay", "Container", true, row);
        VariableReferenceLiveReadTests.Store(component.DefaultState!, "Source.Width", 50f);
        VariableReferenceLiveReadTests.Store(component.DefaultState!, "Target.Width", 33f);
        return (project, component);
    }

    [Theory]
    [InlineData(false, "Width = {Brand:spacing.md}")]
    [InlineData(true, "Width = {Brand:spacing.md}")]
    [InlineData(false, "Width = {Brand:spacing.md} * 2")]
    [InlineData(true, "Width = {Brand:spacing.md} * 2")]
    [InlineData(false, "Width = {Brand:spacing.md} + Source.Width")]
    [InlineData(true, "Width = {Brand:spacing.md} + Source.Width")]
    public void Create_TokenRow_KeepsTheBakedValueAndReportsNothing(bool useExpressions, string row)
    {
        (_, ComponentSave component) = Build(useExpressions, row);

        GraphicalUiElement root = component.ToGraphicalUiElement();

        root.GetGraphicalUiElementByName("Target")!.Width.ShouldBe(33f);
        _errors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false, "Width = {Brand:spacing.md}")]
    [InlineData(true, "Width = {Brand:spacing.md}")]
    [InlineData(false, "Width = {Brand:spacing.md} * 2")]
    [InlineData(true, "Width = {Brand:spacing.md} * 2")]
    public void ApplyAllVariableReferences_TokenRow_KeepsTheBakedValueAndReportsNothing(bool useExpressions, string row)
    {
        (GumProjectSave project, ComponentSave component) = Build(useExpressions, row);

        project.ApplyAllVariableReferences();

        VariableReferenceLiveReadTests.StoredValue(component, "Target.Width").ShouldBe(33f);
        _errors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LiveUpdate_SourceOfMixedTokenRowChanged_KeepsTheBakedValueAndReportsNothing(bool useExpressions)
    {
        (_, ComponentSave component) = Build(useExpressions, "Width = {Brand:spacing.md} + Source.Width");
        GraphicalUiElement root = component.ToGraphicalUiElement();

        root.GetGraphicalUiElementByName("Source")!.Width = 80;

        root.GetGraphicalUiElementByName("Target")!.Width.ShouldBe(33f);
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void Graph_TokenRow_HasNoRowAndNoReads()
    {
        (_, ComponentSave component) = Build(useExpressions: false, "Width = {Brand:spacing.md} * 2");

        VariableReferenceGraph graph = VariableReferenceGraph.GetForState(component, component.DefaultState!);

        graph.HasRows.ShouldBeFalse();
    }

    [Fact]
    public void FindEvaluationProblem_TokenRightSide_ReturnsNull()
    {
        (_, ComponentSave component) = Build(useExpressions: true, "Width = {Brand:spacing.md}");

        ElementSaveExtensions.FindEvaluationProblem(component.DefaultState!, "{Brand:spacing.md} * 2").ShouldBeNull();
    }
}
