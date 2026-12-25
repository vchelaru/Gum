using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.ProjectServices.Editing;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

/// <summary>
/// The check of typed lines and the error list agree on lines with a leading <c>!</c> and on element names that are not
/// identifiers (#9862).
/// </summary>
public class ReferenceNegationAndElementNameCheckTests : BaseTestClass
{
    private readonly Func<StateSave, string, string?, GraphicalUiElement?, object?>? _previousEvaluate;
    private readonly Func<StateSave, string, string?, GraphicalUiElement?, IEnumerable<object>>? _previousEvaluateAll;

    public ReferenceNegationAndElementNameCheckTests()
    {
        _previousEvaluate = ElementSaveExtensions.CustomEvaluateExpression;
        _previousEvaluateAll = ElementSaveExtensions.CustomEvaluateExpressionAllBranches;
        GumExpressionService.Initialize();
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = _previousEvaluate;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = _previousEvaluateAll;
        base.Dispose();
    }

    private (string? Typed, ErrorResult? Error) Check(string line)
    {
        foreach (string name in new[] { "my-card", "My Card", "2nd" })
        {
            AddVariables(EditingTestProject.AddComponent(Project, name));
        }
        ComponentSave reader = EditingTestProject.AddComponent(Project, "Reader");
        AddVariables(reader);

        string? typed = new VariableReferenceValidator().GetFailures(reader, null, new[] { line }, liveRoot: null)
            .Select(item => item.Response.Message).SingleOrDefault();
        reader.DefaultState!.VariableLists.Add(new VariableListSave<string> { Name = "VariableReferences", Type = "string", Value = { line } });
        ErrorResult? error = new HeadlessErrorChecker(new DefaultTypeResolver()).GetErrorsFor(reader, Project)
            .SingleOrDefault(item => item.Code is "GUM0009" or "GUM0047");
        return (typed, error);
    }

    private static void AddVariables(ComponentSave component)
    {
        component.DefaultState!.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 10f, SetsValue = true });
        component.DefaultState.Variables.Add(new VariableSave { Name = "Height", Type = "float", Value = 20f, SetsValue = true });
        component.DefaultState.Variables.Add(new VariableSave { Name = "Visible", Type = "bool", Value = true, SetsValue = true });
    }

    [Theory]
    [InlineData("Width = !Visible ? 1 : 2")]
    [InlineData("Width = Components/my-card.Width")]
    [InlineData("Width = Components/My Card.Width")]
    [InlineData("Width = Components/2nd.Width - Components/my-card.Height")]
    public void LineWithAValue_IsNotReported(string line)
    {
        (string? typed, ErrorResult? error) = Check(line);

        typed.ShouldBeNull();
        error.ShouldBeNull();
    }

    [Theory]
    [InlineData("Width = Components/no-card.Width", "\"Components/no-card\"")]
    [InlineData("Width = Components/No Card.Width", "\"Components/No Card\"")]
    [InlineData("Width = Components/3rd.Width", "\"Components/3rd\"")]
    [InlineData("Width = Components/my-card.Nope", "\"Nope\" from \"Components/my-card\"")]
    [InlineData("Width = !Nope ? 1 : 2", "\"Nope\"")]
    public void MissingName_IsReportedAsWritten(string line, string expected)
    {
        (string? typed, ErrorResult? error) = Check(line);

        typed.ShouldNotBeNull().ShouldContain(expected);
        error.ShouldNotBeNull().Code.ShouldBe("GUM0009");
        error.Message.ShouldContain(expected);
    }

    [Theory]
    [InlineData("Visible = !Width")]
    [InlineData("Width = !Height ? 1 : 2")]
    [InlineData("Visible = !Height && Visible")]
    public void NegatedNumber_IsReported(string line)
    {
        (string? typed, ErrorResult? error) = Check(line);

        typed.ShouldNotBeNull();
        error.ShouldNotBeNull().Code.ShouldBe("GUM0047");
    }
}
