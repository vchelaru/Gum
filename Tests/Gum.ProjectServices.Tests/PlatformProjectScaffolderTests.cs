using Gum.ProjectServices;
using Gum.ProjectServices.CodeGeneration;
using System.Xml.Linq;
using Shouldly;

namespace Gum.ProjectServices.Tests;

public class PlatformProjectScaffolderTests : IDisposable
{
    private readonly PlatformProjectScaffolder _sut;
    private readonly string _tempDirectory;

    public PlatformProjectScaffolderTests()
    {
        _sut = new PlatformProjectScaffolder();
        _tempDirectory = Path.Combine(Path.GetTempPath(), "GumPlatformScaffolderTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    [Theory]
    [InlineData(HostPlatform.MonoGame, "Gum.MonoGame", OutputLibrary.GumForms)]
    [InlineData(HostPlatform.Kni, "Gum.KNI", OutputLibrary.GumForms)]
    [InlineData(HostPlatform.Raylib, "Gum.raylib", OutputLibrary.GumForms)]
    [InlineData(HostPlatform.Stride, "Gum.Stride", OutputLibrary.GumForms)]
    [InlineData(HostPlatform.SilkNet, "Gum.SilkNet", OutputLibrary.GumForms)]
    [InlineData(HostPlatform.KniSkia, "Gum.KniSkia", OutputLibrary.GumForms)]
    public void Create_ShouldReferenceGumPackageAndPointCodegenAtHostProject(
        HostPlatform platform, string expectedPackage, OutputLibrary expectedLibrary)
    {
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");

        PlatformProjectResult result = _sut.Create(projectDirectory, platform, includeFormsTemplate: true);

        result.Success.ShouldBeTrue(result.ErrorMessage);
        result.CsprojPath.ShouldBe(Path.Combine(projectDirectory, "MyGame.csproj"));
        string csproj = File.ReadAllText(result.CsprojPath);
        csproj.ShouldContain($"<PackageReference Include=\"{expectedPackage}\"");
        csproj.ShouldNotContain("ProjectReference");

        string gumFolder = Path.Combine(projectDirectory, "Content", "GumProject");
        result.GumProjectPath.ShouldBe(Path.Combine(gumFolder, "GumProject.gumj"));
        File.Exists(result.GumProjectPath).ShouldBeTrue();
        File.Exists(Path.Combine(gumFolder, "Components", "Controls", "ButtonStandard.gucj")).ShouldBeTrue();

        CodeOutputProjectSettings? settings = new CodeOutputProjectSettingsManager(
            new NullCodeGenLogger(), new FixedProjectDirectoryProvider(gumFolder + Path.DirectorySeparatorChar))
            .TryLoadSettingsForProject();
        settings.ShouldNotBeNull();
        settings.OutputLibrary.ShouldBe(expectedLibrary);
        settings.RootNamespace.ShouldBe("MyGame");
        settings.CsprojPath.ShouldBe("../../MyGame.csproj");
    }

    [Theory]
    [InlineData("My-Game.Client", "My_Game_Client")]
    [InlineData("class", "@class")]
    public void Create_WhenProjectNameIsNotAnIdentifier_ShouldUseAValidRootNamespaceEverywhere(
        string projectName, string expectedNamespace)
    {
        string projectDirectory = Path.Combine(_tempDirectory, projectName);

        PlatformProjectResult result = _sut.Create(projectDirectory, HostPlatform.MonoGame, includeFormsTemplate: false);

        result.Success.ShouldBeTrue(result.ErrorMessage);
        File.ReadAllText(result.CsprojPath).ShouldContain($"<RootNamespace>{expectedNamespace}</RootNamespace>");
        File.ReadAllText(Path.Combine(projectDirectory, "Game1.cs")).ShouldContain($"namespace {expectedNamespace};");
        CodeOutputProjectSettings? settings = new CodeOutputProjectSettingsManager(
            new NullCodeGenLogger(),
            new FixedProjectDirectoryProvider(Path.Combine(projectDirectory, "Content", "GumProject") + Path.DirectorySeparatorChar))
            .TryLoadSettingsForProject();
        settings!.RootNamespace.ShouldBe(expectedNamespace);
    }

    [Theory]
    [InlineData(HostPlatform.MonoGame)]
    [InlineData(HostPlatform.Kni)]
    [InlineData(HostPlatform.KniSkia)]
    [InlineData(HostPlatform.Raylib)]
    [InlineData(HostPlatform.SilkNet)]
    [InlineData(HostPlatform.Stride)]
    public void Create_ShouldBuildAConsoleExeInDebugAndAWindowedExeInRelease(HostPlatform platform)
    {
        // A WinExe does not open a console window behind the game. Debug keeps Exe so console output shows.
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");

        PlatformProjectResult result = _sut.Create(projectDirectory, platform, includeFormsTemplate: true);

        XDocument csproj = XDocument.Load(result.CsprojPath);
        EvaluateOutputType(csproj, "Debug").ShouldBe("Exe");
        EvaluateOutputType(csproj, "Release").ShouldBe("WinExe");
    }

    [Theory]
    [InlineData(HostPlatform.MonoGame)]
    [InlineData(HostPlatform.Kni)]
    [InlineData(HostPlatform.KniWeb)]
    [InlineData(HostPlatform.KniSkia)]
    [InlineData(HostPlatform.Raylib)]
    [InlineData(HostPlatform.SilkNet)]
    [InlineData(HostPlatform.Stride)]
    [InlineData(HostPlatform.Brutal)]
    public void Create_ShouldEnableNullableAndImplicitUsingsLikeTheDotnetTemplates(HostPlatform platform)
    {
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");

        PlatformProjectResult result = _sut.Create(projectDirectory, platform, includeFormsTemplate: true);

        result.Success.ShouldBeTrue(result.ErrorMessage);
        XDocument csproj = XDocument.Load(result.CsprojPath);
        csproj.Descendants("Nullable").Select(element => element.Value).ShouldBe(new[] { "enable" });
        csproj.Descendants("ImplicitUsings").Select(element => element.Value).ShouldBe(new[] { "enable" });
    }

    [Theory]
    [InlineData(HostPlatform.MonoGame, "Game1.cs", "Window.AllowUserResizing = true;", "GumUI.EnableExpandToWindow();")]
    [InlineData(HostPlatform.Kni, "Game1.cs", "Window.AllowUserResizing = true;", "GumUI.EnableExpandToWindow();")]
    [InlineData(HostPlatform.KniWeb, "Game1.cs", "Window.AllowUserResizing = true;", "GumUI.EnableExpandToWindow();")]
    [InlineData(HostPlatform.KniSkia, "Game1.cs", "Window.AllowUserResizing = true;", "GumUI.EnableExpandToWindow();")]
    [InlineData(HostPlatform.Raylib, "Program.cs", "Raylib.SetConfigFlags(ConfigFlags.ResizableWindow);", "GumUI.EnableExpandToWindow();")]
    [InlineData(HostPlatform.Stride, "Program.cs", "game.Window.AllowUserResizing = true;", "GumUI.Initialize(")]
    [InlineData(HostPlatform.SilkNet, "Program.cs", "options.WindowBorder = WindowBorder.Resizable;", "GumUI.Initialize(")]
    public void Create_ShouldMakeTheWindowResizableAndTheCanvasFollowIt(
        HostPlatform platform, string hostFile, string resizableLine, string canvasFollowsLine)
    {
        // The Skia-backed hosts resize the canvas to the window by themselves; MonoGame, KNI and raylib need EnableExpandToWindow.
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");

        PlatformProjectResult result = _sut.Create(projectDirectory, platform, includeFormsTemplate: true);

        result.Success.ShouldBeTrue(result.ErrorMessage);
        string host = File.ReadAllText(Path.Combine(projectDirectory, hostFile));
        host.ShouldContain(resizableLine);
        host.ShouldContain(canvasFollowsLine);
    }

    [Theory]
    [InlineData(HostPlatform.Raylib)]
    [InlineData(HostPlatform.SilkNet)]
    [InlineData(HostPlatform.Brutal)]
    public void Create_ProgramShouldDeclareGumUIAsAPropertySoOtherFilesCanDeclareTheirOwn(HostPlatform platform)
    {
        // A top-level local named GumUI makes every other file's GumUI an error (CS8801).
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");

        PlatformProjectResult result = _sut.Create(projectDirectory, platform, includeFormsTemplate: true);

        result.Success.ShouldBeTrue(result.ErrorMessage);
        string program = File.ReadAllText(Path.Combine(projectDirectory, "Program.cs"));
        program.ShouldNotContain("GumService GumUI = ");
        program.ShouldContain("static GumService GumUI => GumService.Default;");
    }

    [Fact]
    public void Create_ForKniSkia_WritesAGame1WhoseOnlyGumCallsAreInitializeUpdateAndDraw()
    {
        // Same shape as the MonoGame host: the service owns the Skia render target, its resizing and its disposal.
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");

        _sut.Create(projectDirectory, HostPlatform.KniSkia, includeFormsTemplate: true);

        string game1 = File.ReadAllText(Path.Combine(projectDirectory, "Game1.cs"));
        game1.ShouldNotContain("SkiaRenderTarget2D");
        game1.ShouldNotContain("SkiaRenderer");
        game1.ShouldNotContain("SkiaGameRendering");
        game1.ShouldNotContain("SkiaSharp");
        game1.ShouldNotContain("SKCanvas");
        game1.ShouldNotContain("HandleResize");
        game1.ShouldNotContain("UnloadContent");
        game1.ShouldNotContain(".Begin()");
        game1.ShouldNotContain(".End()");
        game1.ShouldContain("GumUI.Draw();");
        game1.ShouldContain("GumUI.Update(gameTime);");
        game1.ShouldContain("Window.AllowUserResizing = true;");
    }

    [Fact]
    public void Create_ForKniSkia_ReadsTheGumProjectFromTheContentFolderOnDisk()
    {
        // Skia reads the project from disk instead of through the content pipeline, so the path starts at Content.
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");

        PlatformProjectResult result = _sut.Create(projectDirectory, HostPlatform.KniSkia, includeFormsTemplate: true);

        result.Success.ShouldBeTrue(result.ErrorMessage);
        File.ReadAllText(Path.Combine(projectDirectory, "Game1.cs")).ShouldContain("\"Content/GumProject/");
    }

    // Applies the OutputType elements in document order, honoring only the Release condition this template uses.
    private static string? EvaluateOutputType(XDocument csproj, string configuration)
    {
        string? value = null;
        foreach (XElement element in csproj.Descendants("OutputType"))
        {
            string? condition = element.Attribute("Condition")?.Value
                ?? element.Parent?.Attribute("Condition")?.Value;
            bool applies = condition == null
                || condition.Replace(" ", "") == $"'$(Configuration)'=='{configuration}'";
            if (applies)
            {
                value = element.Value;
            }
        }
        return value;
    }

    [Fact]
    public void Create_Stride_ShouldTargetWindowsSoTheDefaultDirect3D11GpuPathRuns()
    {
        // Gum.Stride has no CPU path. Direct3D11 and Direct3D12 exist only in its net10.0-windows7.0
        // build; the plain net10.0 build supports Vulkan only.
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");

        PlatformProjectResult result = _sut.Create(projectDirectory, HostPlatform.Stride, includeFormsTemplate: true);

        string csproj = File.ReadAllText(result.CsprojPath);
        csproj.ShouldContain("<TargetFramework>net10.0-windows7.0</TargetFramework>");
    }

    [Fact]
    public void Create_Brutal_ShouldCallGumInitializeUpdateAndDrawOnceAndNeverTouchSkia()
    {
        // Gum owns the Skia context, target, resize and presenting; the game is a window and three calls.
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");

        PlatformProjectResult result = _sut.Create(projectDirectory, HostPlatform.Brutal, includeFormsTemplate: true);

        string program = File.ReadAllText(Path.Combine(projectDirectory, "Program.cs"));
        System.Text.RegularExpressions.Regex.Matches(program, @"\.Initialize\(").Count.ShouldBe(1);
        System.Text.RegularExpressions.Regex.Matches(program, @"\.Update\(").Count.ShouldBe(1);
        System.Text.RegularExpressions.Regex.Matches(program, @"\.Draw\(\)").Count.ShouldBe(1);
        program.ShouldNotContain("SkiaRenderTarget2D");
        program.ShouldNotContain("SkiaGlContext");
        program.ShouldNotContain("SkiaVulkanContext");
        program.ShouldNotContain("Begin()");
        program.ShouldNotContain("Presenter");
        File.Exists(Path.Combine(projectDirectory, "Presenter.cs")).ShouldBeFalse();
        program.Split('\n').Length.ShouldBeLessThan(50);
        // Matches the shared docs samples: the per-frame value is gameTime, in seconds.
        program.ShouldContain("double gameTime = clock.Elapsed.TotalSeconds;");
        program.ShouldContain("GumUI.Update(gameTime);");

        string csproj = File.ReadAllText(result.CsprojPath);
        csproj.ShouldContain("<PackageReference Include=\"Gum.Brutal.OGL\"");
        csproj.ShouldNotContain("ShaderC");
        csproj.ShouldNotContain("SkiaGameRendering");
        csproj.ShouldNotContain("Brutal.Vulkan");
    }

    [Fact]
    public void Create_Brutal_ShouldSetForwardCompatHintOnMacOs()
    {
        // macOS creates a core profile OpenGL context only with GLFW_OPENGL_FORWARD_COMPAT (0x22006).
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");

        _sut.Create(projectDirectory, HostPlatform.Brutal, includeFormsTemplate: true);

        string program = File.ReadAllText(Path.Combine(projectDirectory, "Program.cs"));
        program.ShouldContain("if (System.OperatingSystem.IsMacOS())");
        program.ShouldContain("(GlfwWindowHint)0x22006");
    }

    [Fact]
    public void Create_SilkNet_ShouldReferenceSdlWindowingAndInputButNoAngleNatives()
    {
        // Desktop OpenGL needs no ANGLE natives, so the project restores and runs on Windows, macOS and
        // Linux from NuGet packages alone. Silk.NET.Input.Sdl is required or window.CreateInput() throws.
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");

        PlatformProjectResult result = _sut.Create(projectDirectory, HostPlatform.SilkNet, includeFormsTemplate: true);

        string csproj = File.ReadAllText(result.CsprojPath);
        csproj.ShouldContain("<PackageReference Include=\"Silk.NET.Windowing.Sdl\"");
        csproj.ShouldContain("<PackageReference Include=\"Silk.NET.Input.Sdl\"");
        csproj.ShouldNotContain("ANGLE", Case.Insensitive);
        csproj.ShouldNotContain("-windows");
        string program = File.ReadAllText(Path.Combine(projectDirectory, "Program.cs"));
        program.ShouldContain("MyGame");
    }

    [Fact]
    public void Create_SilkNet_ProgramShouldHaveTheShapeOfAMonoGameGame()
    {
        // One Initialize, one Update, one Draw. Skia, the GL interface, the surface, resize handling and
        // the flush all live inside GumService, the way MonoGame's Game1 never sees a SpriteBatch for Gum.
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");

        _sut.Create(projectDirectory, HostPlatform.SilkNet, includeFormsTemplate: true);

        string program = File.ReadAllText(Path.Combine(projectDirectory, "Program.cs"));
        foreach (string skiaType in new[] { "SKSurface", "SKCanvas", "GRContext", "GRGlInterface", "GRBackendRenderTarget", "SkiaSharp", "Flush", "ResetContext", "window.Resize", "HandleResize" })
        {
            program.ShouldNotContain(skiaType);
        }
        program.ShouldContain("GumUI.Initialize(window,");
        program.ShouldContain("GumUI.Draw();");
        program.ShouldNotContain("GumUI.Draw(canvas");
    }

    [Fact]
    public void Create_SilkNet_ProgramShouldNameTheSecondsValueGameTimeSoSharedDocSnippetsCompile()
    {
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");

        _sut.Create(projectDirectory, HostPlatform.SilkNet, includeFormsTemplate: true);

        string program = File.ReadAllText(Path.Combine(projectDirectory, "Program.cs"));
        program.ShouldContain("double gameTime = clock.Elapsed.TotalSeconds;");
        program.ShouldContain("GumUI.Update(gameTime);");
    }

    [Fact]
    public void Create_SilkNet_ShouldPinSdlNativeLibraryWithValidMacSignature()
    {
        // Ultz.Native.SDL 2.30.1, which Silk.NET.Windowing.Sdl 2.21.0 resolves on its own, ships a macOS
        // arm64 libSDL2 with an invalid code signature, so macOS kills the app at launch. 2.32.10 is signed.
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");

        PlatformProjectResult result = _sut.Create(projectDirectory, HostPlatform.SilkNet, includeFormsTemplate: true);

        string csproj = File.ReadAllText(result.CsprojPath);
        csproj.ShouldContain("<PackageReference Include=\"Ultz.Native.SDL\" Version=\"2.32.10\"");
    }

    [Fact]
    public void Create_WithoutFormsTemplate_ShouldCreateEmptyGumProject()
    {
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");

        PlatformProjectResult result = _sut.Create(projectDirectory, HostPlatform.MonoGame, includeFormsTemplate: false);

        result.Success.ShouldBeTrue(result.ErrorMessage);
        File.Exists(result.GumProjectPath).ShouldBeTrue();
        File.Exists(Path.Combine(projectDirectory, "Content", "GumProject", "Components", "Controls", "ButtonStandard.gucj")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("MonoGameGum")]
    [InlineData("KniGum")]
    [InlineData("RaylibGum")]
    [InlineData("SkiaGum")]
    [InlineData("SilkNetGum")]
    [InlineData("KniSkiaGum")]
    [InlineData("GumCommon")]
    public void Create_WhenNameCollidesWithRuntimeAssembly_ShouldFailWithoutWritingFiles(string name)
    {
        string projectDirectory = Path.Combine(_tempDirectory, name);

        PlatformProjectResult result = _sut.Create(projectDirectory, HostPlatform.MonoGame, includeFormsTemplate: true);

        result.Success.ShouldBeFalse();
        result.ErrorMessage.ShouldContain(name);
        Directory.Exists(projectDirectory).ShouldBeFalse();
    }

    [Theory]
    [InlineData(HostPlatform.MonoGame)]
    [InlineData(HostPlatform.Kni)]
    [InlineData(HostPlatform.KniWeb)]
    [InlineData(HostPlatform.KniSkia)]
    [InlineData(HostPlatform.Raylib)]
    [InlineData(HostPlatform.Stride)]
    [InlineData(HostPlatform.SilkNet)]
    public void Create_ShouldWriteASlnxListingOnlyTheGameProject(HostPlatform platform)
    {
        string projectDirectory = Path.Combine(_tempDirectory, "My.Game-1");

        PlatformProjectResult result = _sut.Create(projectDirectory, platform, includeFormsTemplate: false);

        result.Success.ShouldBeTrue(result.ErrorMessage);
        string slnxPath = Path.Combine(projectDirectory, "My.Game-1.slnx");
        File.Exists(slnxPath).ShouldBeTrue();
        Directory.GetFiles(projectDirectory, "*.sln*").ShouldBe(new[] { slnxPath });

        XElement solution = XDocument.Parse(File.ReadAllText(slnxPath)).Root!;
        solution.Name.LocalName.ShouldBe("Solution");
        XElement project = solution.Elements().ShouldHaveSingleItem();
        project.Name.LocalName.ShouldBe("Project");
        project.Attribute("Path")!.Value.ShouldBe("My.Game-1.csproj");
        File.Exists(Path.Combine(projectDirectory, project.Attribute("Path")!.Value)).ShouldBeTrue();
    }

    // Runs against this checkout, so every platform links its real runtime and add-ons.
    [Theory]
    [InlineData(HostPlatform.MonoGame)]
    [InlineData(HostPlatform.Kni)]
    [InlineData(HostPlatform.KniWeb)]
    [InlineData(HostPlatform.KniSkia)]
    [InlineData(HostPlatform.Raylib)]
    [InlineData(HostPlatform.Stride)]
    [InlineData(HostPlatform.SilkNet)]
    [InlineData(HostPlatform.Brutal)]
    public void Create_WhenSourceLinked_ShouldListTheGameFirstThenEveryLinkedProjectAndItsReferences(HostPlatform platform)
    {
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");

        PlatformProjectResult result = _sut.Create(
            projectDirectory, platform, includeFormsTemplate: false, gumSourceDirectory: FindRepoRoot(),
            linkedAddOns: RecommendedPackages.ForSourceLinked(platform));

        result.Success.ShouldBeTrue(result.ErrorMessage);
        string[] paths = XDocument.Parse(File.ReadAllText(Path.Combine(projectDirectory, "MyGame.slnx")))
            .Root!.Elements().Select(element => element.Attribute("Path")!.Value).ToArray();
        paths[0].ShouldBe("MyGame.csproj");
        paths.ShouldAllBe(path => !path.Contains('\\'));
        paths.ShouldBeUnique();

        string[] listed = paths.Select(path => Path.GetFullPath(Path.Combine(projectDirectory, path))).ToArray();
        listed.ShouldAllBe(path => File.Exists(path));
        foreach (string project in listed)
        {
            foreach (string reference in ReadProjectReferences(project))
            {
                listed.ShouldContain(reference, $"{project} references {reference}");
            }
        }
    }

    [Fact]
    public void Create_WhenSlnxAlreadyExists_ShouldFailLikeAnExistingCsprojAndWriteNothing()
    {
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");
        Directory.CreateDirectory(projectDirectory);
        string slnxPath = Path.Combine(projectDirectory, "MyGame.slnx");
        File.WriteAllText(slnxPath, "original");

        PlatformProjectResult result = _sut.Create(projectDirectory, HostPlatform.MonoGame, includeFormsTemplate: false);

        result.Success.ShouldBeFalse();
        result.ErrorMessage.ShouldContain("MyGame.slnx");
        File.ReadAllText(slnxPath).ShouldBe("original");
        Directory.GetFileSystemEntries(projectDirectory).ShouldBe(new[] { slnxPath });
    }

    [Fact]
    public void Create_WhenCsprojAlreadyExists_ShouldFailAndLeaveItUntouched()
    {
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");
        Directory.CreateDirectory(projectDirectory);
        string csprojPath = Path.Combine(projectDirectory, "MyGame.csproj");
        File.WriteAllText(csprojPath, "original");

        PlatformProjectResult result = _sut.Create(projectDirectory, HostPlatform.MonoGame, includeFormsTemplate: true);

        result.Success.ShouldBeFalse();
        File.ReadAllText(csprojPath).ShouldBe("original");
    }

    [Fact]
    public void Create_WhenNameIsNotAValidProjectName_ShouldFail()
    {
        string projectDirectory = Path.Combine(_tempDirectory, "my game!");

        PlatformProjectResult result = _sut.Create(projectDirectory, HostPlatform.MonoGame, includeFormsTemplate: true);

        result.Success.ShouldBeFalse();
        Directory.Exists(projectDirectory).ShouldBeFalse();
    }

    [Theory]
    [InlineData(HostPlatform.MonoGame, "MonoGameGum/MonoGameGum.csproj", "Gum.MonoGame")]
    [InlineData(HostPlatform.Kni, "MonoGameGum/KniGum/KniGum.csproj", "Gum.KNI")]
    [InlineData(HostPlatform.KniWeb, "MonoGameGum/KniGum/KniGum.csproj", "Gum.KNI")]
    [InlineData(HostPlatform.Raylib, "Runtimes/RaylibGum/RaylibGum.csproj", "Gum.raylib")]
    [InlineData(HostPlatform.Stride, "Runtimes/StrideGum/StrideGum.csproj", "Gum.Stride")]
    [InlineData(HostPlatform.SilkNet, "Runtimes/SilkNetGum/SilkNetGum.csproj", "Gum.SilkNet")]
    [InlineData(HostPlatform.KniSkia, "Runtimes/KniSkiaGum/KniSkiaGum.csproj", "Gum.KniSkia")]
    public void Create_WithGumSource_ShouldReferenceRuntimeProjectInsteadOfPackage(
        HostPlatform platform, string runtimeCsproj, string packageName)
    {
        string gumSource = CreateFakeGumSource(runtimeCsproj);
        string projectDirectory = Path.Combine(_tempDirectory, "work", "MyGame");

        PlatformProjectResult result = _sut.Create(projectDirectory, platform, includeFormsTemplate: true, gumSource);

        result.Success.ShouldBeTrue(result.ErrorMessage);
        string csproj = File.ReadAllText(result.CsprojPath);
        csproj.ShouldNotContain($"<PackageReference Include=\"{packageName}\"");
        csproj.ShouldNotContain("{{");

        string expectedInclude = Path.GetRelativePath(projectDirectory, Path.Combine(gumSource, runtimeCsproj))
            .Replace('/', '\\');
        csproj.ShouldContain($"<ProjectReference Include=\"{expectedInclude}\" />");
    }

    [Fact]
    public void Create_WithGumSource_ShouldLetCodegenDetectSyntaxVersionFromTheProjectReference()
    {
        string gumSource = CreateFakeGumSource("MonoGameGum/MonoGameGum.csproj");
        File.WriteAllText(
            Path.Combine(gumSource, "MonoGameGum", "AssemblyAttributes.cs"),
            "[assembly: GumSyntaxVersion(Version = 7)]");
        string projectDirectory = Path.Combine(_tempDirectory, "work", "MyGame");

        PlatformProjectResult result = _sut.Create(projectDirectory, HostPlatform.MonoGame, includeFormsTemplate: false, gumSource);

        result.Success.ShouldBeTrue(result.ErrorMessage);
        string gumFolder = Path.Combine(projectDirectory, "Content", "GumProject");
        CodeOutputProjectSettings? settings = new CodeOutputProjectSettingsManager(
            new NullCodeGenLogger(), new FixedProjectDirectoryProvider(gumFolder + Path.DirectorySeparatorChar))
            .TryLoadSettingsForProject();
        settings.ShouldNotBeNull();
        SyntaxVersionResult version = new SyntaxVersionDetectionService(new NullCodeGenLogger())
            .Detect(settings, gumFolder + Path.DirectorySeparatorChar);
        version.Source.ShouldBe(SyntaxVersionSource.ProjectReference);
        version.Version.ShouldBe(7);
    }

    [Fact]
    public void Create_WithGumSourceInAFolderNeedingEscapes_ShouldStillDetectSyntaxVersionFromTheProjectReference()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        string gumSource = Path.Combine(_tempDirectory, "R&D;100%41");
        Directory.CreateDirectory(Path.Combine(gumSource, "MonoGameGum"));
        File.WriteAllText(Path.Combine(gumSource, "MonoGameGum", "MonoGameGum.csproj"), "<Project />");
        File.WriteAllText(
            Path.Combine(gumSource, "MonoGameGum", "AssemblyAttributes.cs"),
            "[assembly: GumSyntaxVersion(Version = 7)]");
        string projectDirectory = Path.Combine(_tempDirectory, "work", "MyGame");

        PlatformProjectResult result = _sut.Create(projectDirectory, HostPlatform.MonoGame, includeFormsTemplate: false, gumSource);

        result.Success.ShouldBeTrue(result.ErrorMessage);
        string gumFolder = Path.Combine(projectDirectory, "Content", "GumProject");
        CodeOutputProjectSettings? settings = new CodeOutputProjectSettingsManager(
            new NullCodeGenLogger(), new FixedProjectDirectoryProvider(gumFolder + Path.DirectorySeparatorChar))
            .TryLoadSettingsForProject();
        SyntaxVersionResult version = new SyntaxVersionDetectionService(new NullCodeGenLogger())
            .Detect(settings!, gumFolder + Path.DirectorySeparatorChar);
        version.Source.ShouldBe(SyntaxVersionSource.ProjectReference);
        version.Version.ShouldBe(7);
    }

    [Fact]
    public void Create_WhenProjectIsNamedProgram_ShouldFailWithoutWritingFiles()
    {
        string projectDirectory = Path.Combine(_tempDirectory, "Program");

        PlatformProjectResult result = _sut.Create(projectDirectory, HostPlatform.Raylib, includeFormsTemplate: false);

        result.Success.ShouldBeFalse();
        result.ErrorMessage.ShouldContain("Program");
        Directory.Exists(projectDirectory).ShouldBeFalse();
    }

    [Fact]
    public void Create_WithGumSourceMissingTheRuntimeProject_ShouldFailWithoutWritingFiles()
    {
        string gumSource = Path.Combine(_tempDirectory, "NotGum");
        Directory.CreateDirectory(gumSource);
        string projectDirectory = Path.Combine(_tempDirectory, "MyGame");

        PlatformProjectResult result = _sut.Create(projectDirectory, HostPlatform.Raylib, includeFormsTemplate: true, gumSource);

        result.Success.ShouldBeFalse();
        result.ErrorMessage.ShouldContain("RaylibGum.csproj");
        Directory.Exists(projectDirectory).ShouldBeFalse();
    }

    private static IEnumerable<string> ReadProjectReferences(string csprojPath) =>
        XDocument.Load(csprojPath).Descendants()
            .Where(element => element.Name.LocalName == "ProjectReference")
            .Select(element => Path.GetFullPath(Path.Combine(
                Path.GetDirectoryName(csprojPath)!, element.Attribute("Include")!.Value.Replace('\\', Path.DirectorySeparatorChar))));

    private static string FindRepoRoot()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory != null && !File.Exists(Path.Combine(directory, "Gum.slnx")))
        {
            directory = Path.GetDirectoryName(directory);
        }

        return directory ?? throw new InvalidOperationException("Gum.slnx not found above " + AppContext.BaseDirectory);
    }

    private string CreateFakeGumSource(string runtimeCsproj)
    {
        string gumSource = Path.Combine(_tempDirectory, "GumSource");
        string csprojPath = Path.Combine(gumSource, runtimeCsproj);
        Directory.CreateDirectory(Path.GetDirectoryName(csprojPath)!);
        File.WriteAllText(csprojPath, "<Project />");
        return gumSource;
    }

    private class NullCodeGenLogger : ICodeGenLogger
    {
        public void PrintOutput(string message) { }
        public void PrintError(string message) { }
    }
}
