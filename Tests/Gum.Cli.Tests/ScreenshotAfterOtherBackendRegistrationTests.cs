using System.Reflection;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using RenderingLibrary.Content;
using Shouldly;
using SkiaSharp;

namespace Gum.Cli.Tests;

/// <summary>
/// One process that renders with skia, then registers MonoGame's standard runtimes, then renders with skia
/// again. The second skia SystemManagers.Initialize must put skia's runtimes back.
/// </summary>
public class ScreenshotAfterOtherBackendRegistrationTests : BaseTestClass
{
    [Fact]
    public void Screenshot_Skia_AfterMonoGameRegisteredStandardRuntimes_RendersWithSkiaRuntimes()
    {
        string projectPath = CreateRectangleProject();
        string outputPath = Path.Combine(TempDirectory, "Panel.png");
        string[] args =
        {
            "screenshot", projectPath, "Panel", "--output", outputPath, "--backend", "skia",
            "--background", "000000", "--width", "16", "--height", "16",
        };
        CliTestHelper.Run(args).ExitCode.ShouldBe(0);

        RegisterMonoGameStandardRuntimes();
        CliTestHelper result = CliTestHelper.Run(args);

        result.ExitCode.ShouldBe(0, result.StandardError);
        using SKBitmap bitmap = SKBitmap.Decode(outputPath);
        bitmap.GetPixel(0, 0).ShouldBe(SKColors.White);
    }

    // MonoGame's loader can't load skia's images, and a missing image draws nothing instead of failing.
    [Theory]
    [InlineData("screenshot", "Panel.png")]
    [InlineData("svg", "Panel.svg")]
    public void Render_WithSkia_AfterMonoGameAssignedItsContentLoader_DrawsTheSprite(string command, string outputName)
    {
        string projectPath = CreateSpriteProject();
        string outputPath = Path.Combine(TempDirectory, outputName);
        List<string> args = new List<string> { command, projectPath, "Panel", "--output", outputPath, "--width", "16", "--height", "16" };
        if (command == "screenshot")
        {
            args.AddRange(new[] { "--backend", "skia" });
        }
        IContentLoader? previousLoader = LoaderManager.Self.ContentLoader;
        IContentLoader monoGameLoader = (IContentLoader)Activator.CreateInstance(
            Assembly.Load("MonoGameGum").GetType("RenderingLibrary.Content.ContentLoader", throwOnError: true)!)!;

        try
        {
            LoaderManager.Self.ContentLoader = monoGameLoader;
            CliTestHelper result = CliTestHelper.Run(args.ToArray());

            result.ExitCode.ShouldBe(0, result.StandardError);
            LoaderManager.Self.ContentLoader.ShouldBeSameAs(monoGameLoader);
        }
        finally
        {
            LoaderManager.Self.ContentLoader = previousLoader!;
        }

        if (command == "svg")
        {
            File.ReadAllText(outputPath).ShouldContain("data:image");
            return;
        }
        using SKBitmap bitmap = SKBitmap.Decode(outputPath);
        bitmap.GetPixel(1, 1).ShouldBe(SKColors.Red);
    }

    private string CreateSpriteProject()
    {
        string projectPath = CreateRectangleProject();
        using (SKBitmap image = new SKBitmap(16, 16))
        {
            image.Erase(SKColors.Red);
            using FileStream file = File.Create(Path.Combine(TempDirectory, "Red.png"));
            image.Encode(file, SKEncodedImageFormat.Png, 100);
        }

        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ComponentSave panel = project.Components.Single();
        panel.Instances.Single().BaseType = "Sprite";
        panel.DefaultState!.Variables.RemoveAll(variable => variable.Name == "Fill.IsFilled");
        panel.DefaultState!.SetValue("Fill.SourceFile", "Red.png", "string");
        project.Save(projectPath, saveElements: true);
        return projectPath;
    }

    // What MonoGame's SystemManagers.Initialize registers, without a graphics device.
    private static void RegisterMonoGameStandardRuntimes()
    {
        Type systemManagersType = Assembly.Load("MonoGameGum").GetType("RenderingLibrary.SystemManagers", throwOnError: true)!;
        object systemManagers = Activator.CreateInstance(systemManagersType)!;
        systemManagersType.GetMethod("RegisterComponentRuntimeInstantiations", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(systemManagers, new object[] { true });
    }

    private string CreateRectangleProject()
    {
        string projectPath = Path.Combine(TempDirectory, "Project.gumx");
        GumProjectSave project = new ProjectCreator().Create(projectPath);

        ComponentSave panel = new ComponentSave { Name = "Panel", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = panel };
        panel.States.Add(state);
        panel.Instances.Add(new InstanceSave { Name = "Fill", BaseType = "Rectangle", ParentContainer = panel });
        state.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 16f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Height", Type = "float", Value = 16f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Fill.Width", Type = "float", Value = 16f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Fill.Height", Type = "float", Value = 16f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Fill.IsFilled", Type = "bool", Value = true, SetsValue = true });

        project.Components.Add(panel);
        project.ComponentReferences.Add(new ElementReference { Name = panel.Name, ElementType = ElementType.Component });
        project.Save(projectPath, saveElements: true);
        return projectPath;
    }
}
