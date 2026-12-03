using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Moq;
using Shouldly;
using System.Linq;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #8605: <c>PolygonRuntime.FillRed</c> (and the other fill channels) only compile against runtimes
/// of syntax version 10 and up, so codegen omits a polygon's fill below that. Circle and Rectangle had
/// the channels long before, so their fill is never gated.
/// </summary>
public class CodeGeneratorPolygonFillTests : BaseTestClass
{
    private static CodeGenerator CreateCodeGenerator()
    {
        Mock<INameVerifier> mockNameVerifier = new Mock<INameVerifier>();
        string? whyNotValid;
        CommonValidationError error;
        mockNameVerifier
            .Setup(v => v.IsValidCSharpName(It.IsAny<string>(), out whyNotValid, out error))
            .Returns(true);
        FixedProjectDirectoryProvider directoryProvider = new FixedProjectDirectoryProvider(projectDirectory: null);
        return new CodeGenerator(
            new CodeGenerationNameVerifier(mockNameVerifier.Object),
            new LocalizationService(),
            new CodeOutputElementSettingsManager(directoryProvider),
            directoryProvider);
    }

    private string Generate(int syntaxVersion, string instanceBaseType)
    {
        StandardElementSave standard = new StandardElementSave { Name = instanceBaseType };
        StateSave standardState = StandardElementsManager.Self.GetDefaultStateFor(instanceBaseType)!.Clone();
        standardState.ParentContainer = standard;
        standard.States.Add(standardState);
        Project.StandardElements.Add(standard);

        ComponentSave component = new ComponentSave { Name = "Unit", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "Shape", BaseType = instanceBaseType, ParentContainer = component });
        component.DefaultState!.Variables.Add(new VariableSave { Name = "Shape.IsFilled", Type = "bool", Value = true, SetsValue = true });
        component.DefaultState!.Variables.Add(new VariableSave { Name = "Shape.FillRed", Type = "int", Value = 12, SetsValue = true });
        Project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = Project;

        CodeOutputProjectSettings settings = new CodeOutputProjectSettings
        {
            OutputLibrary = OutputLibrary.MonoGame,
            RootNamespace = "MyGame",
            SyntaxVersion = syntaxVersion.ToString(),
        };
        return CreateCodeGenerator().GetGeneratedCodeForElement(component, new CodeOutputElementSettings(), settings);
    }

    [Fact]
    public void GetGeneratedCodeForElement_PolygonFill_IsEmittedAtSyntaxVersion10()
    {
        string code = Generate(syntaxVersion: 10, instanceBaseType: "Polygon");

        code.ShouldContain("Shape.IsFilled = true;");
        code.ShouldContain("Shape.FillRed = 12;");
    }

    [Fact]
    public void GetGeneratedCodeForElement_PolygonFill_IsOmittedBelowSyntaxVersion10()
    {
        string code = Generate(syntaxVersion: 9, instanceBaseType: "Polygon");

        code.ShouldNotContain("Shape.IsFilled");
        code.ShouldNotContain("Shape.FillRed");
    }

    [Fact]
    public void GetGeneratedCodeForElement_CircleFill_IsEmittedBelowSyntaxVersion10()
    {
        Generate(syntaxVersion: 9, instanceBaseType: "Circle").ShouldContain("Shape.FillRed = 12;");
    }
}
