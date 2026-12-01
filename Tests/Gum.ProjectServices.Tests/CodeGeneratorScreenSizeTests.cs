using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Moq;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// Regression: GenerateApplyDefaultVariables has a "October 5, 2025 - Generate the screen size"
/// block that makes a FullyInCode Screen fill its parent (Width/HeightUnits = RelativeToParent),
/// but it only emitted that for OutputLibrary.GumForms ("this.Visual.Width = ..."). Every
/// other Gum-API output library (plain MonoGame - which KNI/FNA projects also select, Raylib,
/// Skia) fell into an empty else branch, so a Screen with no explicit Width/Height in its .gusx
/// kept Gum.Wireframe.GraphicalUiElement's hardcoded 32x32 constructor default instead of filling
/// the window.
/// </summary>
public class CodeGeneratorScreenSizeTests : BaseTestClass
{
    private static CodeGenerator CreateCodeGenerator()
    {
        Mock<INameVerifier> mockNameVerifier = new Mock<INameVerifier>();
        string whyNotValid;
        CommonValidationError error;
        mockNameVerifier
            .Setup(v => v.IsValidCSharpName(It.IsAny<string>(), out whyNotValid, out error))
            .Returns(true);
        CodeGenerationNameVerifier codeGenNameVerifier = new CodeGenerationNameVerifier(mockNameVerifier.Object);
        FixedProjectDirectoryProvider directoryProvider = new FixedProjectDirectoryProvider(projectDirectory: null);
        CodeOutputElementSettingsManager elementSettingsManager = new CodeOutputElementSettingsManager(directoryProvider);
        LocalizationService localizationService = new LocalizationService();

        return new CodeGenerator(
            codeGenNameVerifier,
            localizationService,
            elementSettingsManager,
            directoryProvider);
    }

    private static ScreenSave CreateScreenWithNoSize(GumProjectSave project)
    {
        ScreenSave screen = new ScreenSave { Name = "MainMenuUI" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);
        project.Screens.Add(screen);
        return screen;
    }

    [Fact]
    public void FullyInCode_MonoGame_ScreenWithNoExplicitSize_FillsParent()
    {
        GumProjectSave project = Project;
        ScreenSave screen = CreateScreenWithNoSize(project);

        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            string code = CreateCodeGenerator().GetGeneratedCodeForElement(
                screen,
                elementSettings: null!,
                new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.MonoGame, RootNamespace = "MyGame" });

            code.ShouldContain("this.Width = 0f;");
            code.ShouldContain("this.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;");
            code.ShouldContain("this.Height = 0f;");
            code.ShouldContain("this.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;");
            // Not Forms-wrapped, so it must not emit the ".Visual." variant.
            code.ShouldNotContain("this.Visual.Width");
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void FullyInCode_Skia_ScreenWithNoExplicitSize_FillsParent()
    {
        // Skia Screens with no BaseType also resolve to bare GraphicalUiElement (same fallback as
        // MonoGame/Raylib - see CodeGenerator.GetInheritance), so they need the same fill-in.
        GumProjectSave project = Project;
        ScreenSave screen = CreateScreenWithNoSize(project);

        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            string code = CreateCodeGenerator().GetGeneratedCodeForElement(
                screen,
                elementSettings: null!,
                new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.Skia, RootNamespace = "MyGame" });

            code.ShouldContain("this.Width = 0f;");
            code.ShouldContain("this.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;");
            code.ShouldContain("this.Height = 0f;");
            code.ShouldContain("this.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;");
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void FullyInCode_GumForms_ScreenWithNoExplicitSize_StillFillsParentThroughVisual()
    {
        // Pin the pre-existing GumForms behavior so the fix above doesn't regress it.
        GumProjectSave project = Project;
        ScreenSave screen = CreateScreenWithNoSize(project);

        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            string code = CreateCodeGenerator().GetGeneratedCodeForElement(
                screen,
                elementSettings: null!,
                new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.GumForms, RootNamespace = "MyGame" });

            code.ShouldContain("this.Visual.Width = 0f;");
            code.ShouldContain("this.Visual.WidthUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;");
            code.ShouldContain("this.Visual.Height = 0f;");
            code.ShouldContain("this.Visual.HeightUnits = global::Gum.DataTypes.DimensionUnitType.RelativeToParent;");
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    // #8682: a screen holds its children and must not claim the cursor over its empty area, so the Forms
    // template that builds the screen's visual (either instantiation type) turns HasEvents off with its sizing.
    [Theory]
    [InlineData(ObjectInstantiationType.FullyInCode)]
    [InlineData(ObjectInstantiationType.FindByName)]
    public void GumForms_Screen_TemplateTurnsOffHasEvents(ObjectInstantiationType instantiationType)
    {
        string code = GenerateScreen(OutputLibrary.GumForms, instantiationType);

        code.ShouldContain(" visual.HasEvents = false;", Case.Sensitive);
    }

    [Fact]
    public void FullyInCode_GumForms_Screen_DefaultVariablesTurnOffHasEvents()
    {
        string code = GenerateScreen(OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode);

        code.ShouldContain("this.Visual.HasEvents = false;", Case.Sensitive);
    }

    [Fact]
    public void FullyInCode_MonoGame_Screen_DoesNotSetHasEvents()
    {
        // The legacy screen derives from GraphicalUiElement, which has no HasEvents and never claims the cursor.
        string code = GenerateScreen(OutputLibrary.MonoGame, ObjectInstantiationType.FullyInCode);

        code.ShouldNotContain("HasEvents");
    }

    private string GenerateScreen(OutputLibrary outputLibrary, ObjectInstantiationType instantiationType)
    {
        GumProjectSave project = Project;
        ScreenSave screen = CreateScreenWithNoSize(project);

        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            return CreateCodeGenerator().GetGeneratedCodeForElement(
                screen,
                elementSettings: null!,
                new CodeOutputProjectSettings
                {
                    OutputLibrary = outputLibrary,
                    ObjectInstantiationType = instantiationType,
                    RootNamespace = "MyGame",
                });
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }
}
