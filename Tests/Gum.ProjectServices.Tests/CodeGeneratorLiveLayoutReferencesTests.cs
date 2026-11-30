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
/// #8635: a FullyInCode constructor re-evaluates references reading laid-out values after its final layout.
/// <c>GraphicalUiElement.ReevaluateLiveLayoutReferences</c> is public from syntax version 9 on, so codegen
/// omits the call below that.
/// </summary>
public class CodeGeneratorLiveLayoutReferencesTests : BaseTestClass
{
    private const string Call = "ReevaluateLiveLayoutReferences();";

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

    private string Generate(OutputLibrary outputLibrary, int syntaxVersion)
    {
        ComponentSave component = new ComponentSave { Name = "Card", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        Project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = Project;

        CodeOutputProjectSettings settings = new CodeOutputProjectSettings
        {
            OutputLibrary = outputLibrary,
            ObjectInstantiationType = ObjectInstantiationType.FullyInCode,
            RootNamespace = "MyGame",
            SyntaxVersion = syntaxVersion.ToString(),
        };
        return CreateCodeGenerator().GetGeneratedCodeForElement(component, new CodeOutputElementSettings(), settings);
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms, "this.Visual.")]
    [InlineData(OutputLibrary.MonoGame, "this.")]
    public void GetGeneratedCodeForElement_FullyInCode_ReevaluatesAfterTheFinalLayoutAtSyntaxVersion9(OutputLibrary outputLibrary, string rootVisual)
    {
        string code = Generate(outputLibrary, syntaxVersion: 9);

        code.ShouldContain(rootVisual + Call);
        code.IndexOf(rootVisual + Call).ShouldBeGreaterThan(code.IndexOf(rootVisual + "UpdateLayout();"));
    }

    [Fact]
    public void GetGeneratedCodeForElement_FullyInCode_OmitsTheCallBelowSyntaxVersion9()
    {
        Generate(OutputLibrary.GumForms, syntaxVersion: 8).ShouldNotContain(Call);
    }
}
