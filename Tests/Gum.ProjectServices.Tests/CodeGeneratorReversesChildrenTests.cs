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
/// ReversesChildren is a standard variable on Container. <c>GraphicalUiElement.ReversesChildren</c> only compiles
/// against runtimes of syntax version 10 and up, so codegen omits it below that.
/// </summary>
public class CodeGeneratorReversesChildrenTests : BaseTestClass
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

    private string Generate(int syntaxVersion, bool? instanceReverses, bool? ownReverses = null, OutputLibrary library = OutputLibrary.MonoGame)
    {
        // BaseTestClass adds a bare Container standard; give it the real default variables.
        StandardElementSave standard = Project.StandardElements.Single(s => s.Name == "Container");
        StateSave standardState = StandardElementsManager.Self.GetDefaultStateFor("Container")!.Clone();
        standardState.Name = "Default";
        standardState.ParentContainer = standard;
        standard.States.Clear();
        standard.States.Add(standardState);

        ComponentSave component = new ComponentSave { Name = "List", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = "StackInstance", BaseType = "Container", ParentContainer = component });
        if (instanceReverses != null)
        {
            component.DefaultState!.Variables.Add(new VariableSave { Name = "StackInstance.ReversesChildren", Type = "bool", Value = instanceReverses.Value, SetsValue = true });
        }
        if (ownReverses != null)
        {
            component.DefaultState!.Variables.Add(new VariableSave { Name = "ReversesChildren", Type = "bool", Value = ownReverses.Value, SetsValue = true });
        }
        Project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = Project;

        CodeOutputProjectSettings settings = new CodeOutputProjectSettings
        {
            OutputLibrary = library,
            RootNamespace = "MyGame",
            SyntaxVersion = syntaxVersion.ToString(),
        };
        return CreateCodeGenerator().GetGeneratedCodeForElement(component, new CodeOutputElementSettings(), settings);
    }

    [Theory]
    [InlineData(OutputLibrary.MonoGame)]
    [InlineData(OutputLibrary.GumForms)]
    public void GetGeneratedCodeForElement_ReversesChildren_IsEmittedAtSyntaxVersion10(OutputLibrary library)
    {
        string code = Generate(syntaxVersion: 10, instanceReverses: true, ownReverses: true, library: library);

        code.ShouldContain("StackInstance.ReversesChildren = true;");
        code.Split('\n').Count(line => line.Contains("ReversesChildren = true;")).ShouldBe(2);
    }

    [Fact]
    public void GetGeneratedCodeForElement_ReversesChildren_IsOmittedBelowSyntaxVersion10()
    {
        Generate(syntaxVersion: 9, instanceReverses: true, ownReverses: true).ShouldNotContain("ReversesChildren");
    }
}
