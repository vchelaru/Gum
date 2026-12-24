using CodeOutputPlugin.Manager;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Gum.ProjectServices;
using Gum.Services;
using Gum.Services.Dialogs;
using Moq;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// The game still compiles after the tool renames an element that others inherit, when their custom code
/// declares the base class (#9722).
/// </summary>
public class RenamedBaseCodeCompilesTests : GeneratedGameFolderTestBase
{
    // InheritanceLocation: 0 = InCustomCode, 1 = InGeneratedCode.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void RenamingAndMovingABase_LeavesDerivedClassesCompiling(int inheritanceLocation)
    {
        string gumx = CreateGame(template: "forms", instantiationType: 0);
        SetCodeSetting(gumx, "InheritanceLocation", inheritanceLocation.ToString());
        EditProject(gumx, project =>
        {
            AddComponent(project, "Card", "Container", ("Title", "Text"));
            AddComponent(project, "Other/BigCard", "Card");
            AddComponent(project, "HugeCard", "Other/BigCard");
            AddScreen(project, "BaseScreen");
            AddScreen(project, "MainMenu").BaseType = "BaseScreen";
        });
        Codegen(gumx).ExitCode.ShouldBe(0);
        Compile().ShouldBeEmpty();
        GumProjectSave project = GumProjectSave.Load(gumx, out _)!;
        ObjectFinder.Self.GumProjectSave = project;
        project.Initialize();

        Rename(project, gumx, project.Components.Single(item => item.Name == "Card"), "Moved/Panel");
        Rename(project, gumx, project.Screens.Single(item => item.Name == "BaseScreen"), "RootScreen");

        Directory.GetFiles(TempDirectory, "Card*.cs", SearchOption.AllDirectories).ShouldBeEmpty();
        Compile().ShouldBeEmpty();
    }

    // Renames the element and what names it, then runs the code half of the tool's rename.
    private static void Rename(GumProjectSave project, string gumx, ElementSave element, string newName)
    {
        string oldName = element.Name;
        element.Name = newName;
        foreach (ElementSave derived in project.Screens.Cast<ElementSave>().Concat(project.Components).Where(item => item.BaseType == oldName))
        {
            derived.BaseType = newName;
        }

        FixedProjectDirectoryProvider directory = new FixedProjectDirectoryProvider(Path.GetDirectoryName(gumx)! + Path.DirectorySeparatorChar);
        ICodeGenLogger logger = Mock.Of<ICodeGenLogger>();
        CodeOutputProjectSettings settings = new CodeOutputProjectSettingsManager(logger, directory).CreateOrLoadSettingsForProject();
        CodeGenerationNameVerifier nameVerifier = new CodeGenerationNameVerifier(new NameRules());
        CodeGenerator codeGenerator = new CodeGenerator(nameVerifier, new LocalizationService(), new CodeOutputElementSettingsManager(directory), directory,
            syntaxVersionDetectionService: new SyntaxVersionDetectionService(logger), cSharpVersionDetectionService: new CSharpVersionDetectionService());
        CustomCodeGenerator customCodeGenerator = new CustomCodeGenerator(codeGenerator, nameVerifier);
        Mock<IRetryService> retry = new Mock<IRetryService>();
        retry.Setup(item => item.TryMultipleTimes(It.IsAny<Action>(), It.IsAny<int>())).Callback<Action, int>((action, _) => action());
        Mock<IDialogService> dialogs = new Mock<IDialogService>(MockBehavior.Strict);
        CodeGenerationService generationService = new CodeGenerationService(Mock.Of<IGuiCommands>(), codeGenerator, dialogs.Object,
            customCodeGenerator, nameVerifier, directory, retry.Object);

        new RenameService(generationService, codeGenerator, customCodeGenerator, nameVerifier, dialogs.Object, directory, Mock.Of<IFileCommands>())
            .HandleRename(element, oldName, settings, codeGenerator.GetVisualApiForElement(element));
    }
}
