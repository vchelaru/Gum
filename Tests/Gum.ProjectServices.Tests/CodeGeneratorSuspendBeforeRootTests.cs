using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Moq;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// #8615: a FullyInCode constructor suspends layout before its root visual is created, so creating the root
/// runs no layout. The public constructor records the previous state in its constructor initializer, which
/// runs before the base constructor, and hands it to the constructor that builds.
/// </summary>
public class CodeGeneratorSuspendBeforeRootTests : BaseTestClass
{
    private const string Suspend = "SuspendLayoutForBuild()";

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

    [Theory]
    [InlineData(OutputLibrary.GumForms, "Container", "public Card() : this(" + Suspend + ")", "private Card(bool wasSuspended) : base(new ContainerRuntime())")]
    [InlineData(OutputLibrary.MonoGame, "Container",
        "public CardRuntime(bool fullInstantiation = true, bool tryCreateFormsObject = true) : this(fullInstantiation, tryCreateFormsObject, " + Suspend + ")",
        "private CardRuntime(bool fullInstantiation, bool tryCreateFormsObject, bool wasSuspended)")]
    [InlineData(OutputLibrary.Skia, "Container",
        "public CardRuntime(bool fullInstantiation = true) : this(fullInstantiation, " + Suspend + ")",
        "private CardRuntime(bool fullInstantiation, bool wasSuspended)")]
    public void GetGeneratedCodeForElement_Root_SuspendsBeforeTheRootIsCreated(
        OutputLibrary outputLibrary, string baseType, string publicConstructor, string buildingConstructor)
    {
        string code = Generate(AddComponent("Card", baseType), outputLibrary);

        code.ShouldContain(publicConstructor);
        code.ShouldContain(buildingConstructor);
        code.ShouldContain("private static bool SuspendLayoutForBuild()");
        // Only the helper suspends; the building constructor must not read the flag it already set.
        code.Split("IsAllLayoutSuspended = true;").Length.ShouldBe(2);
        code.Split("var wasSuspended").Length.ShouldBe(2);
        code.ShouldContain("IsAllLayoutSuspended = wasSuspended;");
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void GetGeneratedCodeForElement_Screen_SuspendsBeforeTheRootIsCreated(OutputLibrary outputLibrary)
    {
        ScreenSave screen = new ScreenSave { Name = "Title" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        Project.Screens.Add(screen);

        Generate(screen, outputLibrary).ShouldContain(": this(" + (outputLibrary == OutputLibrary.MonoGame
            ? "fullInstantiation, tryCreateFormsObject, " : "") + Suspend + ")");
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void GetGeneratedCodeForElement_DerivedFromGeneratedElement_LeavesSuspensionToTheRootClass(OutputLibrary outputLibrary)
    {
        AddComponent("Card", "Container");
        string code = Generate(AddComponent("FancyCard", "Card"), outputLibrary);

        code.ShouldNotContain(Suspend);
        code.ShouldNotContain("wasSuspended");
    }
}
