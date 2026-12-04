using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Moq;
using RenderingLibrary;
using Shouldly;
using System.Linq;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #8797: ClipMode is a standard variable on Container. <c>GraphicalUiElement.ClipMode</c> only compiles against
/// runtimes of syntax version 10 and up, so codegen omits it below that.
/// </summary>
public class CodeGeneratorClipModeTests : BaseTestClass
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

    private string Generate(int syntaxVersion, ClipMode? instanceClipMode, ClipMode? ownClipMode = null, OutputLibrary library = OutputLibrary.MonoGame)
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
        component.Instances.Add(new InstanceSave { Name = "ClipContainerInstance", BaseType = "Container", ParentContainer = component });
        if (instanceClipMode != null)
        {
            component.DefaultState!.Variables.Add(new VariableSave { Name = "ClipContainerInstance.ClipMode", Type = "ClipMode", Value = instanceClipMode.Value, SetsValue = true });
        }
        if (ownClipMode != null)
        {
            component.DefaultState!.Variables.Add(new VariableSave { Name = "ClipMode", Type = "ClipMode", Value = ownClipMode.Value, SetsValue = true });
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

    [Fact]
    public void GetGeneratedCodeForElement_ClipMode_IsEmittedAsEnumAtSyntaxVersion10()
    {
        Generate(syntaxVersion: 10, instanceClipMode: ClipMode.Bounds)
            .ShouldContain("ClipContainerInstance.ClipMode = global::RenderingLibrary.ClipMode.Bounds;");
    }

    [Fact]
    public void GetGeneratedCodeForElement_ClipMode_IsOmittedBelowSyntaxVersion10()
    {
        Generate(syntaxVersion: 9, instanceClipMode: ClipMode.Bounds).ShouldNotContain("ClipMode");
    }

    [Fact]
    public void GetGeneratedCodeForElement_OwnClipModeOnFormsVisual_IsSetThroughContainerRuntime()
    {
        // A Forms component's Visual is typed InteractiveGue; ClipMode is public only on ContainerRuntime.
        string line = Generate(syntaxVersion: 10, instanceClipMode: null, ownClipMode: ClipMode.Bounds, library: OutputLibrary.GumForms)
            .Split('\n').Single(l => l.Contains("ClipMode = global::RenderingLibrary.ClipMode.Bounds;"));
        line.ShouldContain("ContainerRuntime");
    }

    [Fact]
    public void GetGeneratedCodeForElement_StockClipMode_IsLeftToTheConstructor()
    {
        Generate(syntaxVersion: 10, instanceClipMode: null).ShouldNotContain("ClipMode");
    }
}
