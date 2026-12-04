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
/// Generated code matches the runtime's rule for null state values (#7662): a variable that sets a value with a null
/// value and a nullable type ("float?") is assigned null; every other null (a non-nullable type, a state-typed
/// variable, a variable that does not set a value) is left out.
/// </summary>
public class CodeGeneratorNullableNullTests : BaseTestClass
{
    private static CodeGenerator CreateCodeGenerator()
    {
        Mock<INameVerifier> mockNameVerifier = new Mock<INameVerifier>();
        string? whyNotValid;
        CommonValidationError error;
        mockNameVerifier
            .Setup(v => v.IsValidCSharpName(It.IsAny<string>(), out whyNotValid, out error))
            .Returns(true);
        CodeGenerationNameVerifier codeGenNameVerifier = new CodeGenerationNameVerifier(mockNameVerifier.Object);
        FixedProjectDirectoryProvider directoryProvider = new FixedProjectDirectoryProvider(projectDirectory: null);

        return new CodeGenerator(
            codeGenNameVerifier,
            new LocalizationService(),
            new CodeOutputElementSettingsManager(directoryProvider),
            directoryProvider);
    }

    private void DeclareContainerVariables()
    {
        StandardElementSave container = Project.StandardElements.First(item => item.Name == "Container");
        container.DefaultState!.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = 0f, SetsValue = true });
        container.DefaultState!.Variables.Add(new VariableSave { Name = "MaxHeight", Type = "float?", Value = null, SetsValue = true });
    }

    private static VariableSave Var(string name, string type, object? value, bool setsValue = true) =>
        new VariableSave { Name = name, Type = type, Value = value, SetsValue = setsValue };

    // MainComponent (Container) holds Instance (a Container) and a Modes category with one state, Dim.
    private string Generate(OutputLibrary outputLibrary, VariableSave? defaultVariable = null, VariableSave? dimVariable = null)
    {
        DeclareContainerVariables();
        ComponentSave main = new ComponentSave { Name = "MainComponent", BaseType = "Container" };
        main.States.Add(new StateSave { Name = "Default", ParentContainer = main });
        main.Instances.Add(new InstanceSave { Name = "Instance", BaseType = "Container", ParentContainer = main });
        if (defaultVariable != null)
        {
            main.DefaultState!.Variables.Add(defaultVariable);
        }
        StateSaveCategory category = new StateSaveCategory { Name = "Modes" };
        StateSave dim = new StateSave { Name = "Dim", ParentContainer = main };
        if (dimVariable != null)
        {
            dim.Variables.Add(dimVariable);
        }
        category.States.Add(dim);
        main.Categories.Add(category);
        Project.Components.Add(main);
        ObjectFinder.Self.GumProjectSave = Project;

        CodeOutputProjectSettings settings = new CodeOutputProjectSettings
        {
            OutputLibrary = outputLibrary,
            RootNamespace = "MyGame",
        };
        return CreateCodeGenerator().GetGeneratedCodeForElement(main, new CodeOutputElementSettings(), settings);
    }

    #region Left out (pinning)

    [Theory]
    [InlineData(OutputLibrary.MonoGame)]
    [InlineData(OutputLibrary.GumForms)]
    public void CategoryState_NonNullableNull_IsLeftOut(OutputLibrary outputLibrary)
    {
        string code = Generate(outputLibrary, dimVariable: Var("Instance.X", "float", null));

        code.ShouldNotContain("X = ");
    }

    [Fact]
    public void CategoryState_NullableNullNotSettingValue_IsLeftOut()
    {
        string code = Generate(OutputLibrary.MonoGame, dimVariable: Var("Instance.MaxHeight", "float?", null, setsValue: false));

        code.ShouldNotContain("MaxHeight = ");
    }

    [Fact]
    public void DefaultState_NonNullableNull_IsLeftOut()
    {
        string code = Generate(OutputLibrary.MonoGame, defaultVariable: Var("Instance.X", "float", null));

        code.ShouldNotContain("X = ");
    }

    [Fact]
    public void DefaultState_StateTypedNull_IsLeftOut()
    {
        string code = Generate(OutputLibrary.MonoGame, defaultVariable: Var("ModesState", "Modes", null));

        code.ShouldNotContain("ModesState = null");
    }

    // The standard's own MaxHeight = null is the constructed runtime's value, not an override.
    [Theory]
    [InlineData(OutputLibrary.MonoGame)]
    [InlineData(OutputLibrary.GumForms)]
    public void StandardDefaultNullableNull_IsLeftOut(OutputLibrary outputLibrary)
    {
        string code = Generate(outputLibrary);

        code.ShouldNotContain("MaxHeight = null");
    }

    [Fact]
    public void CategoryState_NonNullValue_IsAssigned()
    {
        string code = Generate(OutputLibrary.MonoGame, dimVariable: Var("Instance.MaxHeight", "float?", 40f));

        code.ShouldContain("Instance.MaxHeight = 40f;");
    }

    #endregion

    #region Assigned null (#7662)

    [Theory]
    [InlineData(OutputLibrary.MonoGame)]
    [InlineData(OutputLibrary.GumForms)]
    public void CategoryState_NullableNull_AssignsNull(OutputLibrary outputLibrary)
    {
        string code = Generate(outputLibrary, dimVariable: Var("Instance.MaxHeight", "float?", null));

        code.ShouldContain("Instance.MaxHeight = null;");
    }

    [Fact]
    public void DefaultState_InstanceNullableNull_AssignsNull()
    {
        string code = Generate(OutputLibrary.MonoGame, defaultVariable: Var("Instance.MaxHeight", "float?", null));

        code.ShouldContain("Instance.MaxHeight = null;");
    }

    [Fact]
    public void DerivedDefault_RootNullableNull_AssignsNull()
    {
        DeclareContainerVariables();
        ComponentSave baseComponent = new ComponentSave { Name = "BaseComponent", BaseType = "Container" };
        baseComponent.States.Add(new StateSave { Name = "Default", ParentContainer = baseComponent });
        baseComponent.DefaultState!.Variables.Add(Var("MaxHeight", "float?", 100f));
        ComponentSave derived = new ComponentSave { Name = "DerivedComponent", BaseType = "BaseComponent" };
        derived.States.Add(new StateSave { Name = "Default", ParentContainer = derived });
        derived.DefaultState!.Variables.Add(Var("MaxHeight", "float?", null));
        Project.Components.Add(baseComponent);
        Project.Components.Add(derived);
        ObjectFinder.Self.GumProjectSave = Project;
        CodeOutputProjectSettings settings = new CodeOutputProjectSettings
        {
            OutputLibrary = OutputLibrary.MonoGame,
            RootNamespace = "MyGame",
        };

        string code = CreateCodeGenerator().GetGeneratedCodeForElement(derived, new CodeOutputElementSettings(), settings);

        code.ShouldContain("MaxHeight = null;");
    }

    #endregion
}
