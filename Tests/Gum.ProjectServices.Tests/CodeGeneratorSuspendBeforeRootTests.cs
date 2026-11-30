using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Moq;
using Shouldly;
using System.Text.RegularExpressions;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #8615: a Gum Forms FullyInCode constructor creates its root visual with layout suspended, so creating the
/// root runs no layout. The base constructor argument is a helper that suspends, creates the root and restores
/// the flag even when creation throws. Legacy roots are the runtime, so they have no argument to do this in.
/// </summary>
public class CodeGeneratorSuspendBeforeRootTests : BaseTestClass
{
    private const string Create = "CreateRootVisual()";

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

    private string Generate(ElementSave element, OutputLibrary outputLibrary)
    {
        ObjectFinder.Self.GumProjectSave = Project;
        CodeOutputProjectSettings settings = new CodeOutputProjectSettings
        {
            OutputLibrary = outputLibrary,
            ObjectInstantiationType = ObjectInstantiationType.FullyInCode,
            RootNamespace = "MyGame",
        };
        return CreateCodeGenerator().GetGeneratedCodeForElement(element, new CodeOutputElementSettings(), settings);
    }

    private ComponentSave AddComponent(string name, string baseType)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        Project.Components.Add(component);
        return component;
    }

    [Fact]
    public void GetGeneratedCodeForElement_GumFormsRoot_CreatesTheRootWithLayoutSuspended()
    {
        string code = Generate(AddComponent("Card", "Container"), OutputLibrary.GumForms);

        code.ShouldContain("public Card() : base(" + Create + ")");
        code.ShouldContain("private static ContainerRuntime " + Create);
        string helper = code.Substring(code.IndexOf("private static ContainerRuntime " + Create));
        helper = helper.Substring(0, helper.IndexOf("public Card()"));
        helper.IndexOf("IsAllLayoutSuspended = true;").ShouldBeLessThan(helper.IndexOf("return new ContainerRuntime();"));
        helper.IndexOf("finally").ShouldBeGreaterThan(helper.IndexOf("return new ContainerRuntime();"));
        helper.ShouldContain("IsAllLayoutSuspended = wasSuspended;");
    }

    [Fact]
    public void GetGeneratedCodeForElement_GumFormsScreen_CreatesTheRootWithLayoutSuspended()
    {
        ScreenSave screen = new ScreenSave { Name = "Title" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        Project.Screens.Add(screen);

        Generate(screen, OutputLibrary.GumForms).ShouldContain("public Title() : base(" + Create + ")");
    }

    // The root renderable a legacy Skia container sets is inside the try that restores the flag.
    [Fact]
    public void GetGeneratedCodeForElement_SkiaRoot_SetsItsRenderableInsideTheTry()
    {
        string code = Generate(AddComponent("Card", "Container"), OutputLibrary.Skia);

        code.ShouldNotContain(Create);
        int tryIndex = Regex.Match(code, @"\btry\b").Index;
        code.IndexOf("SetContainedObject(new InvisibleRenderable());").ShouldBeGreaterThan(tryIndex);
        code.IndexOf("IsAllLayoutSuspended = true;").ShouldBeLessThan(tryIndex);
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void GetGeneratedCodeForElement_DerivedFromGeneratedElement_LeavesSuspensionToTheRootClass(OutputLibrary outputLibrary)
    {
        AddComponent("Card", "Container");
        string code = Generate(AddComponent("FancyCard", "Card"), outputLibrary);

        code.ShouldNotContain(Create);
        code.ShouldNotContain("wasSuspended");
    }
}
