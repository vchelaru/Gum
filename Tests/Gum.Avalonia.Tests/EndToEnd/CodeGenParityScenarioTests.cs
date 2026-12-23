using Avalonia.Headless.XUnit;
using CommunityToolkit.Mvvm.Messaging;
using Gum.Avalonia.Tests.Harness;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Messages;
using Gum.ProjectServices;
using Gum.ProjectServices.CodeGeneration;
using Gum.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// The tool's code generation (<c>--generatecode</c> and automatic generation) and <c>gumcli codegen</c> write the
/// same files for the same project and .codsj.
/// </summary>
[Trait("Category", "EndToEnd")]
public class CodeGenParityScenarioTests
{
    private static IServiceProvider Services => TestAppBuilder.Services;

    [AvaloniaFact]
    public void GenerateCodeOption_OnTheByReferenceHarness_WritesTheCheckedInFiles()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumCodeGenParity");
        string repository = RepositoryRoot.Find();
        string harness = Path.Combine(repository, "Tests", "CodeGen_MonoGameForms_ByReference");
        string copy = Path.Combine(fixture.ProjectFolder, "Harness");
        foreach (string folder in new[] { "Content", "Components", "Screens" })
        {
            CopyFolder(Path.Combine(harness, folder), Path.Combine(copy, folder));
        }
        // The generator reads the runtime's syntax version through the csproj, whose references are relative to the checkout.
        File.WriteAllText(Path.Combine(copy, "CodeGenProject.csproj"),
            File.ReadAllText(Path.Combine(harness, "CodeGenProject.csproj")).Replace(@"..\..\", repository + Path.DirectorySeparatorChar));
        Dictionary<string, string> checkedIn = CodeFiles(copy);
        checkedIn["StandardElements.Generated.cs"] = ReadCode(Path.Combine(harness, "StandardElements.Generated.cs"));
        foreach (string generated in Directory.GetFiles(copy, "*.Generated.cs", SearchOption.AllDirectories))
        {
            File.Delete(generated);
        }

        GenerateAllWithTheTool(Path.Combine(copy, "Content", "GumProject", "CodeGenTestProject.gumx"));

        ShouldBeSameFiles(CodeFiles(copy), checkedIn);
    }

    [AvaloniaFact]
    public void ToolAndGumcli_WriteTheSameFiles_WithSeparateFoldersAndAJsonProject()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumCodeGenParity");
        string toolGame = Path.Combine(fixture.ProjectFolder, "Tool");
        string cliGame = Path.Combine(fixture.ProjectFolder, "Cli");
        WriteGame(toolGame);
        CopyFolder(toolGame, cliGame);
        string toolProject = Path.Combine(toolGame, "GumProject", "Project.gumj");
        string cliProject = Path.Combine(cliGame, "GumProject", "Project.gumj");

        GenerateAllWithTheTool(toolProject);
        GenerateWithGumcli(cliProject);

        Dictionary<string, string> toolFiles = CodeFiles(Path.Combine(toolGame, "Game"));
        toolFiles.Keys.ShouldContain("Gum/Gen/Screens/Menus/TitleScreen.Generated.cs");
        toolFiles.Keys.ShouldContain("Gum/Custom/Screens/Menus/TitleScreen.cs");
        toolFiles.Keys.ShouldContain("Gum/Gen/.editorconfig");
        ShouldBeSameBytes(Path.Combine(toolGame, "Game"), Path.Combine(cliGame, "Game"));

        // One edit in the tool regenerates the screen by itself; gumcli generates the same edited project's screen.
        ScreenSave screen = (ScreenSave)ObjectFinder.Self.GetElementSave("Menus/TitleScreen")!;
        fixture.SelectedState.SelectedElement = screen;
        fixture.AddInstance(screen, "AddedLater", "Text");
        Services.GetRequiredService<IFileCommands>().ForceSaveProject(forceSaveContainedElements: true);
        CopyFolder(Path.Combine(toolGame, "GumProject"), Path.Combine(cliGame, "GumProject"));
        GenerateWithGumcli(cliProject, "Menus/TitleScreen");

        const string screenFile = "Gum/Gen/Screens/Menus/TitleScreen.Generated.cs";
        toolFiles = CodeFiles(Path.Combine(toolGame, "Game"));
        toolFiles[screenFile].ShouldContain("AddedLater");
        ShouldBeSameBytes(Path.Combine(toolGame, "Game"), Path.Combine(cliGame, "Game"));
    }

    // GumProject/ with the Forms template, a component derived from a control and a screen in a folder, next to a Game/
    // folder whose generated and custom code go to separate folders. Paths are stored with the backslashes Windows saves.
    private static void WriteGame(string root)
    {
        string projectFolder = Path.Combine(root, "GumProject");
        string projectFile = Path.Combine(projectFolder, "Project.gumj");
        new FormsTemplateCreator().Create(projectFile);
        GumProjectSave project = GumProjectSave.Load(projectFile, out _)!;

        ComponentSave derived = new ComponentSave { Name = "Controls/ButtonFancy", BaseType = "Controls/ButtonStandard" };
        derived.States.Add(new StateSave { Name = "Default", ParentContainer = derived });
        foreach (InstanceSave inherited in project.Components.Single(item => item.Name == "Controls/ButtonStandard").Instances)
        {
            derived.Instances.Add(new InstanceSave { Name = inherited.Name, BaseType = inherited.BaseType, DefinedByBase = true, ParentContainer = derived });
        }
        derived.Instances.Add(new InstanceSave { Name = "Badge", BaseType = "Container", ParentContainer = derived });
        project.Components.Add(derived);
        project.ComponentReferences.Add(new ElementReference { Name = derived.Name, ElementType = ElementType.Component });

        ScreenSave screen = new ScreenSave { Name = "Menus/TitleScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        foreach ((string name, string type) in new[] { ("Dialog", "Controls/Window"), ("StartButton", "Controls/ButtonFancy"), ("Caption", "Text") })
        {
            screen.Instances.Add(new InstanceSave { Name = name, BaseType = type, ParentContainer = screen });
        }
        screen.DefaultState!.Variables.Add(new VariableSave { Name = "StartButton.Parent", Type = "string", Value = "Dialog.InnerPanelInstance", SetsValue = true });
        screen.DefaultState.Variables.Add(new VariableSave { Name = "Caption.Text", Type = "string", Value = "Welcome", SetsValue = true, ExposedAsName = "CaptionText" });
        StateSaveCategory looks = new StateSaveCategory { Name = "Looks" };
        foreach (string stateName in new[] { "Calm", "Loud" })
        {
            StateSave state = new StateSave { Name = stateName, ParentContainer = screen };
            state.Variables.Add(new VariableSave { Name = "Caption.X", Type = "float", Value = 5f, SetsValue = true });
            looks.States.Add(state);
        }
        screen.Categories.Add(looks);
        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference { Name = screen.Name, ElementType = ElementType.Screen });
        project.Save(projectFile, saveElements: true);

        File.WriteAllText(Path.Combine(projectFolder, "ProjectCodeSettings.codsj"), """
            {
              "CodeProjectRoot": "..\\Game\\", "GeneratedCodeFolder": "Gum\\Gen\\", "CustomCodeFolder": "Gum\\Custom\\",
              "MarkGeneratedCodeFolder": true, "RootNamespace": "MyGame", "AppendFolderToNamespace": true,
              "InheritanceLocation": 1, "ObjectInstantiationType": 1, "OutputLibrary": 5, "SyntaxVersion": "*"
            }
            """);
        File.WriteAllText(Path.Combine(projectFolder, "Screens", "Menus", "TitleScreen.codsj"),
            """{ "GenerationBehavior": "GenerateAutomaticallyOnPropertyChange" }""");
        Directory.CreateDirectory(Path.Combine(root, "Game"));
        File.WriteAllText(Path.Combine(root, "Game", "Game.csproj"),
            """<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="Gum.MonoGame" Version="2026.12.16.1-preview.5" /></ItemGroup></Project>""");
    }

    // What ProjectManager.Initialize does for --generatecode.
    private static void GenerateAllWithTheTool(string projectFile)
    {
        TaskPump.Run(Services.GetRequiredService<IFileCommands>().LoadProjectAsync(projectFile));
        TaskPump.Run(Services.GetRequiredService<IMessenger>().SendAsync(new RequestCodeGenerationMessage()));
    }

    private static void GenerateWithGumcli(string projectFile, params string[] elementNames)
    {
        using StringWriter output = new StringWriter();
        using StringWriter error = new StringWriter();
        new HeadlessCodegenRunner().Run(projectFile, elementNames, prune: false, output, error).ShouldBe(0, error.ToString());
    }

    private static void CopyFolder(string from, string to)
    {
        foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    // Every .cs and .editorconfig under the folder, by its relative path with '/'.
    private static Dictionary<string, string> CodeFiles(string folder) =>
        Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .Where(file => file.EndsWith(".cs", StringComparison.Ordinal) || Path.GetFileName(file) == ".editorconfig")
            .ToDictionary(file => Path.GetRelativePath(folder, file).Replace('\\', '/'), ReadCode);

    // Checked-in files have the checkout's line endings, so those are not compared.
    private static string ReadCode(string file) => File.ReadAllText(file).Replace("\r\n", "\n");

    private static void ShouldBeSameBytes(string actualFolder, string expectedFolder)
    {
        // Text first, for a readable difference.
        Dictionary<string, string> expected = CodeFiles(expectedFolder);
        ShouldBeSameFiles(CodeFiles(actualFolder), expected);
        foreach (string file in expected.Keys)
        {
            File.ReadAllBytes(Path.Combine(actualFolder, file)).SequenceEqual(File.ReadAllBytes(Path.Combine(expectedFolder, file)))
                .ShouldBeTrue($"{file} differs in line endings or byte order mark");
        }
    }

    private static void ShouldBeSameFiles(Dictionary<string, string> actual, Dictionary<string, string> expected)
    {
        actual.Keys.Order(StringComparer.Ordinal).ShouldBe(expected.Keys.Order(StringComparer.Ordinal));
        foreach ((string file, string text) in expected)
        {
            actual[file].ShouldBe(text, file);
        }
    }
}
