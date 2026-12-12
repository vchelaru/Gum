using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Shouldly;
using System.Text.RegularExpressions;

namespace Gum.Cli.Tests;

/// <summary>
/// A game folder the tool would leave (<c>MyGame.csproj</c> and <c>Content/GumProject/</c>), with helpers to edit
/// the Gum project, run <c>gumcli codegen</c> and compile every generated file against the real MonoGame runtime.
/// </summary>
public abstract class GeneratedGameFolderTestBase : BaseTestClass
{

    protected string CreateGame(string template = "empty", string projectFolder = "GumProject", int instantiationType = 1, string csprojName = "MyGame")
    {
        File.WriteAllText(Path.Combine(TempDirectory, csprojName + ".csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><RootNamespace>MyGame</RootNamespace></PropertyGroup>" +
            "<ItemGroup><PackageReference Include=\"MonoGame.Framework.DesktopGL\" Version=\"3.8.4\" /></ItemGroup></Project>");
        string gumx = Path.Combine(TempDirectory, "Content", projectFolder, "GumProject.gumx");
        CliTestHelper.Run("new", gumx, "--template", template).ExitCode.ShouldBe(0);
        CliTestHelper.Run("codegen-init", gumx).ExitCode.ShouldBe(0);
        if (instantiationType != 1)
        {
            SetCodeSetting(gumx, "ObjectInstantiationType", instantiationType.ToString());
        }
        return gumx;
    }

    protected CliTestHelper Codegen(string gumx, params string[] extra) =>
        CliTestHelper.Run(new[] { "codegen", gumx }.Concat(extra).ToArray());

    protected static void SetCodeSetting(string gumx, string key, string value)
    {
        string path = Path.Combine(Path.GetDirectoryName(gumx)!, "ProjectCodeSettings.codsj");
        string json = File.ReadAllText(path);
        string literal = int.TryParse(value, out int number) ? number.ToString() : "\"" + value.Replace("\\", "\\\\") + "\"";
        Regex existing = new Regex("\"" + key + "\"\\s*:\\s*(\"(?:[^\"\\\\]|\\\\.)*\"|\\d+|true|false)");
        json = existing.IsMatch(json)
            ? existing.Replace(json, "\"" + key + "\": " + literal.Replace("$", "$$"), 1)
            : json.Replace("{", "{\n  \"" + key + "\": " + literal + ",", StringComparison.Ordinal);
        File.WriteAllText(path, json);
    }

    /// <summary>Writes the element's .codsj with <paramref name="namespaceName"/> set and generation on.</summary>
    protected static void SetElementNamespace(string gumx, string elementPathWithoutExtension, string namespaceName)
    {
        string path = Path.Combine(Path.GetDirectoryName(gumx)!, elementPathWithoutExtension.Replace('/', Path.DirectorySeparatorChar) + ".codsj");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{\"Namespace\":\"" + namespaceName + "\",\"GenerationBehavior\":2}");
    }

    protected static void EditProject(string gumx, Action<GumProjectSave> edit)
    {
        GumProjectSave project = GumProjectSave.Load(gumx, out _)!;
        edit(project);
        project.Save(gumx, saveElements: true);
    }

    protected static void RenameComponent(string gumx, string oldName, string newName)
    {
        string folder = Path.GetDirectoryName(gumx)!;
        EditProject(gumx, project =>
        {
            ComponentSave component = project.GetComponentSave(oldName)!;
            component.Name = newName;
            project.ComponentReferences.Single(reference => reference.Name == oldName).Name = newName;
        });
        File.Delete(Path.Combine(folder, "Components", oldName + ".gucx"));
    }

    protected static ScreenSave AddScreen(GumProjectSave project, string name, params (string Name, string BaseType)[] instances)
    {
        ScreenSave screen = new ScreenSave { Name = name };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        foreach ((string instanceName, string baseType) in instances)
        {
            screen.Instances.Add(new InstanceSave { Name = instanceName, BaseType = baseType, ParentContainer = screen });
        }
        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference { Name = name, ElementType = ElementType.Screen });
        return screen;
    }

    protected static ComponentSave AddComponent(GumProjectSave project, string name, string baseType, params (string Name, string BaseType)[] instances)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        ComponentSave? baseComponent = project.Components.SingleOrDefault(item => item.Name == baseType);
        foreach (InstanceSave baseInstance in baseComponent?.Instances ?? new List<InstanceSave>())
        {
            component.Instances.Add(new InstanceSave { Name = baseInstance.Name, BaseType = baseInstance.BaseType, DefinedByBase = true, ParentContainer = component });
        }
        foreach ((string instanceName, string instanceBaseType) in instances)
        {
            component.Instances.Add(new InstanceSave { Name = instanceName, BaseType = instanceBaseType, ParentContainer = component });
        }
        project.Components.Add(component);
        project.ComponentReferences.Add(new ElementReference { Name = name, ElementType = ElementType.Component });
        return component;
    }

    protected static void AddCategory(ElementSave element, string categoryName, params string[] stateNames)
    {
        StateSaveCategory category = new StateSaveCategory { Name = categoryName };
        foreach (string stateName in stateNames)
        {
            category.States.Add(new StateSave { Name = stateName, ParentContainer = element });
        }
        element.Categories.Add(category);
    }

    protected static Dictionary<string, byte[]> Snapshot(string folder) =>
        Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(file => Path.GetRelativePath(folder, file).Replace('\\', '/'), File.ReadAllBytes);

    /// <summary>Compiles every .cs under the game folder the way the game's build would; returns the errors.</summary>
    protected List<string> Compile()
    {
        CSharpParseOptions parseOptions = new CSharpParseOptions(LanguageVersion.Latest);
        List<SyntaxTree> trees = Directory.GetFiles(TempDirectory, "*.cs", SearchOption.AllDirectories)
            .Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), parseOptions, path))
            .ToList();

        CSharpCompilation compilation = CSharpCompilation.Create(
            "BeginnerGame_" + Guid.NewGuid().ToString("N"),
            trees,
            GeneratedCodeReferences.MonoGame,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Annotations));

        using MemoryStream stream = new MemoryStream();
        EmitResult result = compilation.Emit(stream);
        return result.Diagnostics
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(diagnostic => diagnostic.ToString())
            .Take(10)
            .ToList();
    }

}
