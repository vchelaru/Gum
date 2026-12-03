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
/// #8587: <c>TextRuntime.LetterSpacing</c> only compiles against runtimes of syntax version 10 and up, so
/// codegen omits it below that.
/// </summary>
public class CodeGeneratorTextLetterSpacingTests : BaseTestClass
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

    private string Generate(int syntaxVersion, float? instanceLetterSpacing, float standardLetterSpacing = 0)
    {
        // BaseTestClass adds a bare Text standard; give it the real default variables.
        StandardElementSave standard = Project.StandardElements.Single(s => s.Name == "Text");
        StateSave standardState = StandardElementsManager.Self.GetDefaultStateFor("Text")!.Clone();
        standardState.Name = "Default";
        standardState.ParentContainer = standard;
        standard.States.Clear();
        standard.States.Add(standardState);
        standardState.GetVariableSave("LetterSpacing")!.Value = standardLetterSpacing;

        ComponentSave component = new ComponentSave { Name = "Unit", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = component });
        if (instanceLetterSpacing != null)
        {
            component.DefaultState!.Variables.Add(new VariableSave { Name = "Label.LetterSpacing", Type = "float", Value = instanceLetterSpacing.Value, SetsValue = true });
        }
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
    public void GetGeneratedCodeForElement_LetterSpacing_IsEmittedAtSyntaxVersion10()
    {
        Generate(syntaxVersion: 10, instanceLetterSpacing: 3).ShouldContain("Label.LetterSpacing = 3f;");
    }

    [Fact]
    public void GetGeneratedCodeForElement_StockLetterSpacing_IsLeftToTheConstructor()
    {
        Generate(syntaxVersion: 10, instanceLetterSpacing: null).ShouldNotContain("LetterSpacing");
    }

    [Theory]
    [InlineData(3f, 0f)]
    [InlineData(null, 2f)]
    public void GetGeneratedCodeForElement_LetterSpacing_IsOmittedBelowSyntaxVersion10(float? instanceLetterSpacing, float standardLetterSpacing)
    {
        Generate(syntaxVersion: 9, instanceLetterSpacing, standardLetterSpacing).ShouldNotContain("LetterSpacing");
    }
}
