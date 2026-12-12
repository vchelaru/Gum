using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Moq;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// Generated code that names another element (an instance's type, a base type, a state enum, a template) uses the
/// namespace that element's own settings give its class. The Namespace in the generating element's .codsj applies
/// only to that element's own class (#9172).
/// </summary>
public class CodeGeneratorReferencedElementNamespaceTests : BaseTestClass
{
    private readonly string _projectDirectory;
    private readonly CodeOutputElementSettingsManager _settingsManager;
    private readonly CodeGenerator _generator;

    public CodeGeneratorReferencedElementNamespaceTests()
    {
        _projectDirectory = Path.Combine(Path.GetTempPath(), "GumReferencedNamespaceTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_projectDirectory);

        Mock<INameVerifier> nameVerifier = new Mock<INameVerifier>();
        string? whyNotValid;
        CommonValidationError error;
        nameVerifier
            .Setup(v => v.IsValidCSharpName(It.IsAny<string>(), out whyNotValid, out error))
            .Returns(true);
        FixedProjectDirectoryProvider directoryProvider = new FixedProjectDirectoryProvider(_projectDirectory + Path.DirectorySeparatorChar);
        _settingsManager = new CodeOutputElementSettingsManager(directoryProvider);
        CodeGenerationNameVerifier codeGenNameVerifier = new CodeGenerationNameVerifier(nameVerifier.Object);
        _generator = new CodeGenerator(codeGenNameVerifier, new LocalizationService(), _settingsManager, directoryProvider);
        CustomGenerator = new CustomCodeGenerator(_generator, codeGenNameVerifier);
    }

    private CustomCodeGenerator CustomGenerator { get; }

    public override void Dispose()
    {
        try
        {
            Directory.Delete(_projectDirectory, recursive: true);
        }
        catch (IOException) { }
        base.Dispose();
    }

    #region Instances

    // expectedNamespace is the namespace the Controls/Panel component's own settings give its class.
    [Theory]
    // The reported case: the screen's own Namespace must not reach its instance's type.
    [InlineData("Screen", "UI", "", "MyGame", true, OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode, "MyGame.Components.Controls")]
    [InlineData("Screen", "UI", "", "MyGame", true, OutputLibrary.GumForms, ObjectInstantiationType.FindByName, "MyGame.Components.Controls")]
    [InlineData("Screen", "UI", "", "MyGame", true, OutputLibrary.MonoGame, ObjectInstantiationType.FullyInCode, "MyGame.Components.Controls")]
    [InlineData("Screen", "UI", "", "MyGame", true, OutputLibrary.MonoGame, ObjectInstantiationType.FindByName, "MyGame.Components.Controls")]
    [InlineData("Screen", "UI", "", "MyGame", false, OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode, "MyGame.Components")]
    [InlineData("Screen", "UI", "", "", true, OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode, "")]
    [InlineData("Screen", "UI", "", "", true, OutputLibrary.MonoGame, ObjectInstantiationType.FindByName, "")]
    [InlineData("Screen", "UI", "UI", "MyGame", true, OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode, "UI")]
    // The component's own Namespace wins over the project root, whatever the screen has.
    [InlineData("Screen", "", "Widgets", "MyGame", true, OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode, "Widgets")]
    [InlineData("Screen", "", "Widgets", "MyGame", true, OutputLibrary.GumForms, ObjectInstantiationType.FindByName, "Widgets")]
    [InlineData("Screen", "", "Widgets", "MyGame", true, OutputLibrary.MonoGame, ObjectInstantiationType.FullyInCode, "Widgets")]
    [InlineData("Screen", "UI", "Widgets", "MyGame", false, OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode, "Widgets")]
    [InlineData("Screen", "", "Widgets", "", true, OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode, "Widgets")]
    // A component holding a component behaves the same as a screen.
    [InlineData("Component", "UI", "", "MyGame", true, OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode, "MyGame.Components.Controls")]
    [InlineData("Component", "UI", "", "MyGame", true, OutputLibrary.MonoGame, ObjectInstantiationType.FindByName, "MyGame.Components.Controls")]
    [InlineData("Component", "", "Widgets", "MyGame", true, OutputLibrary.GumForms, ObjectInstantiationType.FindByName, "Widgets")]
    [InlineData("Component", "UI", "Widgets", "", false, OutputLibrary.MonoGame, ObjectInstantiationType.FullyInCode, "Widgets")]
    public void GetGeneratedCodeForElement_InstanceOfAComponent_UsesTheComponentsOwnNamespace(
        string outerKind, string outerNamespace, string componentNamespace, string rootNamespace, bool appendFolder,
        OutputLibrary library, ObjectInstantiationType instantiation, string expectedNamespace)
    {
        CodeOutputProjectSettings settings = CreateSettings(library, instantiation, rootNamespace, appendFolder);
        ComponentSave panel = AddComponent("Controls/Panel");
        SetNamespace(panel, componentNamespace);
        ElementSave outer = outerKind == "Screen" ? AddScreen("TitleScreen") : AddComponent("Cards/Card");
        AddInstance(outer, "PanelInstance", "Controls/Panel");
        SetNamespace(outer, outerNamespace);
        string className = library == OutputLibrary.GumForms ? "Panel" : "PanelRuntime";

        string code = Generate(outer, settings);

        AssertReferencesClassIn(code, className, expectedNamespace, outerNamespace);
        if (instantiation == ObjectInstantiationType.FullyInCode)
        {
            string qualified = expectedNamespace == "" ? "global::" + className : "global::" + expectedNamespace + "." + className;
            code.ShouldContain($"new {qualified}()");
        }
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms, "", "global::MyGame.Components.Controls.Panel")]
    [InlineData(OutputLibrary.GumForms, "Widgets", "global::Widgets.Panel")]
    [InlineData(OutputLibrary.MonoGame, "Widgets", "global::Widgets.PanelRuntime")]
    public void GetCodeForInstance_ScreenWithItsOwnNamespace_CreatesTheComponentFromItsOwnNamespace(
        OutputLibrary library, string componentNamespace, string expectedType)
    {
        CodeOutputProjectSettings settings = CreateSettings(library, ObjectInstantiationType.FullyInCode, "MyGame", appendFolder: true);
        ComponentSave panel = AddComponent("Controls/Panel");
        SetNamespace(panel, componentNamespace);
        ScreenSave screen = AddScreen("TitleScreen");
        InstanceSave instance = AddInstance(screen, "PanelInstance", "Controls/Panel");
        SetNamespace(screen, "UI");
        ObjectFinder.Self.GumProjectSave = Project;

        string code = _generator.GetCodeForInstance(instance, screen, settings);

        code.ShouldContain($"new {expectedType}()");
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void GetGeneratedCodeForElement_InstanceOfAStandardElement_IsNotQualifiedWithTheElementsNamespace(OutputLibrary library)
    {
        CodeOutputProjectSettings settings = CreateSettings(library, ObjectInstantiationType.FullyInCode, "MyGame", appendFolder: true);
        ScreenSave screen = AddScreen("TitleScreen");
        AddInstance(screen, "TitleText", "Text");
        SetNamespace(screen, "UI");

        string code = Generate(screen, settings);

        code.ShouldContain("namespace UI");
        code.ShouldNotContain("UI.Text");
        code.ShouldNotContain("MyGame.Standards");
        code.ShouldContain("TextRuntime()");
    }

    [Fact]
    public void GetGeneratedCodeForElement_InstancesOfComponentsInDifferentNamespaces_UsesEachComponentsOwn()
    {
        CodeOutputProjectSettings settings = CreateSettings(OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode, "MyGame", appendFolder: true);
        SetNamespace(AddComponent("Controls/Panel"), "Widgets");
        AddComponent("Menus/Header");
        ScreenSave screen = AddScreen("TitleScreen");
        AddInstance(screen, "PanelInstance", "Controls/Panel");
        AddInstance(screen, "HeaderInstance", "Menus/Header");
        SetNamespace(screen, "UI");

        string code = Generate(screen, settings);

        code.ShouldContain("using Widgets;");
        code.ShouldContain("using MyGame.Components.Menus;");
        code.ShouldContain("new global::Widgets.Panel()");
        code.ShouldContain("new global::MyGame.Components.Menus.Header()");
    }

    [Fact]
    public void GetGeneratedCodeForElement_FormsControlComponentWithItsOwnNamespace_ScreenUsesIt()
    {
        CodeOutputProjectSettings settings = CreateSettings(OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode, "MyGame", appendFolder: true);
        Project.Behaviors.Add(new BehaviorSave { Name = "ButtonBehavior" });
        ComponentSave button = AddComponent("Controls/ButtonStandard");
        button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ButtonBehavior" });
        SetNamespace(button, "Widgets");
        ScreenSave screen = AddScreen("TitleScreen");
        AddInstance(screen, "PlayButton", "Controls/ButtonStandard");
        SetNamespace(screen, "UI");

        string code = Generate(screen, settings);

        AssertReferencesClassIn(code, "ButtonStandard", "Widgets", "UI");
        code.ShouldContain("new global::Widgets.ButtonStandard()");
    }

    #endregion

    #region Base types

    [Theory]
    [InlineData("UI", "", "MyGame", OutputLibrary.GumForms, "MyGame.Components.Controls")]
    [InlineData("UI", "", "MyGame", OutputLibrary.MonoGame, "MyGame.Components.Controls")]
    [InlineData("", "Widgets", "MyGame", OutputLibrary.GumForms, "Widgets")]
    [InlineData("UI", "Widgets", "", OutputLibrary.MonoGame, "Widgets")]
    [InlineData("UI", "", "", OutputLibrary.GumForms, "")]
    public void GetGeneratedCodeForElement_ComponentDerivedFromAComponent_UsesTheBasesOwnNamespace(
        string derivedNamespace, string baseNamespace, string rootNamespace, OutputLibrary library, string expectedNamespace)
    {
        CodeOutputProjectSettings settings = CreateSettings(library, ObjectInstantiationType.FullyInCode, rootNamespace, appendFolder: true);
        SetNamespace(AddComponent("Controls/Panel"), baseNamespace);
        ComponentSave derived = AddComponent("Other/BigPanel", baseType: "Controls/Panel");
        SetNamespace(derived, derivedNamespace);
        string baseClass = library == OutputLibrary.GumForms ? "Panel" : "PanelRuntime";

        string code = Generate(derived, settings);

        AssertReferencesClassIn(code, baseClass, expectedNamespace, derivedNamespace);
        string qualifiedBase = expectedNamespace == "" ? $"global::{baseClass}" : $"global::{expectedNamespace}.{baseClass}";
        code.ShouldContain($" : {qualifiedBase}");
    }

    [Fact]
    public void GetGeneratedCodeForElement_ScreenDerivedFromAScreenWithItsOwnNamespace_UsesTheBasesNamespace()
    {
        CodeOutputProjectSettings settings = CreateSettings(OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode, "MyGame", appendFolder: true);
        SetNamespace(AddScreen("BaseScreen"), "Shared");
        ScreenSave derived = AddScreen("TitleScreen");
        derived.BaseType = "BaseScreen";
        SetNamespace(derived, "UI");

        string code = Generate(derived, settings);

        code.ShouldContain("using Shared;");
        code.ShouldContain(" : global::Shared.BaseScreen");
    }

    #endregion

    #region States and templates

    [Theory]
    [InlineData(OutputLibrary.GumForms, "", "MyGame.Components.Controls.Panel.Size.Big")]
    [InlineData(OutputLibrary.MonoGame, "", "MyGame.Components.Controls.PanelRuntime.Size.Big")]
    [InlineData(OutputLibrary.MonoGame, "Widgets", "Widgets.PanelRuntime.Size.Big")]
    [InlineData(OutputLibrary.GumForms, "Widgets", "Widgets.Panel.Size.Big")]
    public void GetGeneratedCodeForElement_InstanceStateOfAComponent_QualifiesTheEnumWithTheComponentsNamespace(
        OutputLibrary library, string componentNamespace, string expectedValue)
    {
        CodeOutputProjectSettings settings = CreateSettings(library, ObjectInstantiationType.FullyInCode, "MyGame", appendFolder: true);
        ComponentSave panel = AddComponent("Controls/Panel");
        StateSaveCategory category = new StateSaveCategory { Name = "Size" };
        category.States.Add(new StateSave { Name = "Big", ParentContainer = panel });
        panel.Categories.Add(category);
        panel.DefaultState!.Variables.Add(new VariableSave { Name = "SizeState", Type = "Size", SetsValue = false });
        SetNamespace(panel, componentNamespace);
        ScreenSave screen = AddScreen("TitleScreen");
        AddInstance(screen, "PanelInstance", "Controls/Panel");
        screen.DefaultState!.Variables.Add(new VariableSave { Name = "PanelInstance.SizeState", Type = "Size", Value = "Big", SetsValue = true });
        SetNamespace(screen, "UI");

        string code = Generate(screen, settings);

        code.ShouldContain(expectedValue);
        code.ShouldNotContain("UI.Panel");
    }

    [Theory]
    [InlineData("", "global::MyGame.Components.ItemRow")]
    [InlineData("Widgets", "global::Widgets.ItemRow")]
    public void GetGeneratedCodeForElement_ComponentTypedTemplate_UsesTheTemplateComponentsNamespace(
        string componentNamespace, string expectedType)
    {
        CodeOutputProjectSettings settings = CreateSettings(OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode, "MyGame", appendFolder: false);
        BehaviorSave listBoxBehavior = new BehaviorSave { Name = "ListBoxBehavior" };
        listBoxBehavior.FormsProperties.Add(new VariableSave { Name = "FrameworkElementTemplate", Type = "Component" });
        Project.Behaviors.Add(listBoxBehavior);
        ComponentSave listBox = AddComponent("Controls/ListBoxStandard");
        listBox.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ListBoxBehavior" });
        SetNamespace(AddComponent("Controls/ItemRow"), componentNamespace);
        ScreenSave screen = AddScreen("TitleScreen");
        AddInstance(screen, "Items", "Controls/ListBoxStandard");
        screen.DefaultState!.Variables.Add(new VariableSave { Name = "Items.FrameworkElementTemplate", Type = "Component", Value = "Controls/ItemRow", SetsValue = true });
        SetNamespace(screen, "UI");

        string code = Generate(screen, settings);

        code.ShouldContain($"typeof({expectedType})");
    }

    #endregion

    #region Own class and custom file

    [Theory]
    [InlineData("Screen", "UI", "MyGame", "UI")]
    [InlineData("Screen", "", "MyGame", "MyGame.Screens.Menus")]
    [InlineData("Component", "", "MyGame", "MyGame.Components.Menus")]
    [InlineData("Component", "UI", "", "UI")]
    public void GeneratedAndCustomFile_DeclareTheSameNamespace_FromTheElementsOwnSettings(
        string kind, string ownNamespace, string rootNamespace, string expectedNamespace)
    {
        CodeOutputProjectSettings settings = CreateSettings(OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode, rootNamespace, appendFolder: true);
        ElementSave element = kind == "Screen" ? AddScreen("Menus/Main") : AddComponent("Menus/Main");
        SetNamespace(element, ownNamespace);
        CodeOutputElementSettings elementSettings = _settingsManager.LoadOrCreateSettingsFor(element);

        string generated = Generate(element, settings);
        string custom = CustomGenerator.GetCustomCodeForElement(element, elementSettings, settings);

        generated.ShouldContain($"namespace {expectedNamespace};");
        custom.ShouldContain($"namespace {expectedNamespace};");
    }

    #endregion

    #region Harness

    private static CodeOutputProjectSettings CreateSettings(OutputLibrary library, ObjectInstantiationType instantiation,
        string rootNamespace, bool appendFolder) => new CodeOutputProjectSettings
    {
        OutputLibrary = library,
        ObjectInstantiationType = instantiation,
        RootNamespace = rootNamespace,
        AppendFolderToNamespace = appendFolder,
    };

    private ComponentSave AddComponent(string name, string baseType = "Container")
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        Project.Components.Add(component);
        return component;
    }

    private ScreenSave AddScreen(string name)
    {
        ScreenSave screen = new ScreenSave { Name = name };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        Project.Screens.Add(screen);
        return screen;
    }

    private static InstanceSave AddInstance(ElementSave container, string name, string baseType)
    {
        InstanceSave instance = new InstanceSave { Name = name, BaseType = baseType, ParentContainer = container };
        container.Instances.Add(instance);
        return instance;
    }

    /// <summary>Saves <paramref name="namespaceName"/> in the element's .codsj, where codegen reads it from.</summary>
    private void SetNamespace(ElementSave element, string namespaceName)
    {
        string path = _settingsManager.GetCodeSettingsFilePath(element)!.FullPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _settingsManager.WriteSettingsForElement(element, new CodeOutputElementSettings { Namespace = namespaceName });
    }

    /// <summary>Generates the element with its own saved settings, the way the tool and gumcli do.</summary>
    private string Generate(ElementSave element, CodeOutputProjectSettings settings)
    {
        ObjectFinder.Self.GumProjectSave = Project;
        return _generator.GetGeneratedCodeForElement(element, _settingsManager.LoadOrCreateSettingsFor(element), settings);
    }

    private static void AssertReferencesClassIn(string code, string className, string expectedNamespace, string outerNamespace)
    {
        if (expectedNamespace != "")
        {
            code.ShouldContain($"using {expectedNamespace};");
        }
        if (outerNamespace != "" && outerNamespace != expectedNamespace)
        {
            code.ShouldNotContain($"using {outerNamespace};");
            code.ShouldNotContain($"{outerNamespace}.{className}");
        }
    }

    #endregion
}
