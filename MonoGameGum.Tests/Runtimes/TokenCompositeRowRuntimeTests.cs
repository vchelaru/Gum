using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using Shouldly;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Composite design token rows (<c>Color = {Brand:c}</c>, <c>Typography = {Brand:t}</c>) on a Text: the runtime keeps the
/// values the tool baked and reports nothing, with or without Gum.Expressions (#8975).
/// </summary>
public class TokenCompositeRowRuntimeTests : BaseTestClass
{
    private readonly List<string> _errors = new List<string>();

    public TokenCompositeRowRuntimeTests()
    {
        CustomSetPropertyOnRenderable.PropertyAssignmentError += Record;
    }

    // The font fallback message (no FontCache in a test) is not about the rows.
    private void Record(string message)
    {
        if (!message.StartsWith("No usable font"))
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ToGraphicalUiElement_ColorAndTypographyTokenRows_KeepBakedValues(bool useExpressions)
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(useExpressions);
        ComponentSave component = new ComponentSave { Name = "Card", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        component.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = component });
        state.Variables.Add(new VariableSave { Name = "Label.Red", Type = "int", Value = 10, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Label.Green", Type = "int", Value = 20, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Label.Blue", Type = "int", Value = 30, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Label.Alpha", Type = "int", Value = 40, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Label.FontSize", Type = "int", Value = 31, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Label.LineHeightMultiplier", Type = "float", Value = 1.7f, SetsValue = true });
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = "Label.VariableReferences" };
        list.Value.Add("Color = {Brand:color.primary}");
        list.Value.Add("Typography = {Brand:type.body}");
        state.VariableLists.Add(list);
        project.Components.Add(component);

        GraphicalUiElement root = component.ToGraphicalUiElement();
        project.ApplyAllVariableReferences();

        GraphicalUiElement label = root.GetGraphicalUiElementByName("Label")!;
        Text text = (Text)label.RenderableComponent;
        text.Red.ShouldBe(10);
        text.Green.ShouldBe(20);
        text.Blue.ShouldBe(30);
        text.Alpha.ShouldBe(40);
        state.GetValue("Label.FontSize").ShouldBe(31);
        state.GetValue("Label.LineHeightMultiplier").ShouldBe(1.7f);
        _errors.ShouldBeEmpty();
    }

    // A row naming a channel wins over a composite row that also sets it, in either order, in a built game too.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ApplyVariableReferences_NamedChannelAndPlainColorRow_TheNamedRowWins(bool namedRowFirst)
    {
        GumProjectSave project = VariableReferenceLiveReadTests.NewProject(useExpressions: true);
        ComponentSave component = new ComponentSave { Name = "Card", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        component.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "Other", BaseType = "Text", ParentContainer = component });
        state.Variables.Add(new VariableSave { Name = "Other.Red", Type = "int", Value = 200, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Other.Green", Type = "int", Value = 100, SetsValue = true });
        VariableListSave<string> list = new VariableListSave<string> { Type = "string", Name = "Label.VariableReferences" };
        list.Value.AddRange(namedRowFirst ? new[] { "Red = 5", "Color = Other.Color" } : new[] { "Color = Other.Color", "Red = 5" });
        state.VariableLists.Add(list);
        project.Components.Add(component);
        GraphicalUiElement root = component.ToGraphicalUiElement();

        root.ApplyVariableReferences(state);

        Text text = (Text)root.GetGraphicalUiElementByName("Label")!.RenderableComponent;
        text.Red.ShouldBe(5);
        text.Green.ShouldBe(100);
    }
}
