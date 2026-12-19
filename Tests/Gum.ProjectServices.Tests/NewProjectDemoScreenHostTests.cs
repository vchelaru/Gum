#pragma warning disable xUnit1031 // The helpers create the project synchronously; nothing here can deadlock (no synchronization context).
using Gum.ProjectServices;
using Gum.ProjectServices.CodeGeneration;
using System.Text.RegularExpressions;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// The scaffolded host shows the project's demo screen (#7268): generated class, runtime load, or nothing, and
/// initializes the packages that were added.
/// </summary>
public class NewProjectDemoScreenHostTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly List<string> _calls = new();

    public NewProjectDemoScreenHostTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "GumDemoHostTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private static string HostFileName(HostPlatform platform) =>
        NewProjectLayout.WritesGame1(platform) ? NewProjectLayout.Game1FileName : NewProjectLayout.ProgramFileName;

    private NewProjectService CreateService(FakeCodegen? codegen = null, FakePackageAdd? add = null) =>
        new NewProjectService(
            new FakeThemes(), new FakeRestore(_calls), add ?? new FakePackageAdd(_calls), new[] { _tempDirectory, FindRepoRoot() },
            codegen ?? new FakeCodegen(_calls));

    private (NewProjectService Service, ResolvedNewProject Resolved, NewProjectFilesResult Files) Create(
        HostPlatform platform, string template = "forms", bool packages = false, bool generate = false,
        string? theme = null, FakeCodegen? codegen = null, string name = "MyGame")
    {
        NewProjectService service = CreateService(codegen);
        NewProjectValidation validation = service.Validate(new NewProjectRequest
        {
            Path = Path.Combine(_tempDirectory, name),
            Platform = platform.ToString().ToLowerInvariant(),
            Template = template,
            Theme = theme,
            IncludeRecommendedPackages = packages,
            GenerateCode = generate,
            Restore = false,
            PackageChannel = platform == HostPlatform.KniSkia ? NewProjectPackageChannel.LocalSource
                : NewProjectPlatforms.HasStablePackage(platform) ? NewProjectPackageChannel.Stable : NewProjectPackageChannel.Preview,
        });
        validation.Error.ShouldBeNull(validation.Error?.Message);
        NewProjectFilesResult files = service.CreateFilesAsync(validation.Resolved!, CancellationToken.None).GetAwaiter().GetResult();
        files.Success.ShouldBeTrue(files.ErrorMessage);
        return (service, validation.Resolved!, files);
    }

    private string ReadHost(HostPlatform platform, string name = "MyGame") =>
        File.ReadAllText(Path.Combine(_tempDirectory, name, HostFileName(platform)));

    [Theory]
    [InlineData(HostPlatform.MonoGame)]
    [InlineData(HostPlatform.Kni)]
    [InlineData(HostPlatform.KniSkia)]
    [InlineData(HostPlatform.Raylib)]
    [InlineData(HostPlatform.SilkNet)]
    [InlineData(HostPlatform.Stride)]
    public void Host_WithTheDemoScreen_LoadsItFromTheProjectAtRuntime(HostPlatform platform)
    {
        Create(platform);

        string host = ReadHost(platform);
        host.ShouldNotContain("new Button()");
        host.ShouldNotContain("Clicked at");
        host.ShouldContain("ObjectFinder.Self.GetElementSave(\"DemoScreenGum\")");
        host.ShouldContain(".ToGraphicalUiElement(");
        host.ShouldContain(".SystemManagers, addToManagers: false)");
        host.ShouldContain(".AddToRoot()");
        host.ShouldContain("using Gum.Managers;");
        host.ShouldContain("using GumRuntime;");
        // The core overload (systemManagers, addToManagers) exists on every runtime, stable and source; the no-argument one is MonoGameGum only.
    }

    // A snippet pasted from the docs (new Button(), Anchor.Center, new RectangleRuntime()) compiles in the generated host.
    [Theory]
    [InlineData(HostPlatform.MonoGame, false)]
    [InlineData(HostPlatform.MonoGame, true)]
    [InlineData(HostPlatform.Kni, false)]
    [InlineData(HostPlatform.KniSkia, false)]
    [InlineData(HostPlatform.Raylib, false)]
    [InlineData(HostPlatform.Raylib, true)]
    [InlineData(HostPlatform.SilkNet, false)]
    [InlineData(HostPlatform.SilkNet, true)]
    [InlineData(HostPlatform.Stride, false)]
    [InlineData(HostPlatform.Brutal, false)]
    public void Host_HasTheUsingsDocsSnippetsNeed_OnceEach(HostPlatform platform, bool generated)
    {
        (NewProjectService service, ResolvedNewProject resolved, NewProjectFilesResult files) = Create(platform);
        if (generated)
        {
            service.UpdateHost(resolved, files, packagesAdded: false, screenCodeGenerated: true);
        }

        string host = ReadHost(platform);
        foreach (string expected in new[] { "using Gum;", "using Gum.Forms.Controls;", "using Gum.Wireframe;", "using Gum.GueDeriving;" })
        {
            Regex.Matches(host, "^\\s*" + Regex.Escape(expected) + "\\s*$", RegexOptions.Multiline).Count.ShouldBe(1, expected);
        }
    }

    // The host's own Gum handle: GumUI on every platform (#7671, #7788).
    [Theory]
    [InlineData(HostPlatform.MonoGame, "GumUI")]
    [InlineData(HostPlatform.Kni, "GumUI")]
    [InlineData(HostPlatform.Raylib, "GumUI")]
    [InlineData(HostPlatform.SilkNet, "GumUI")]
    [InlineData(HostPlatform.Stride, "GumUI")]
    public void Host_UsesItsOwnGumHandleForGeneratedLines(HostPlatform platform, string receiver)
    {
        (NewProjectService service, ResolvedNewProject resolved, NewProjectFilesResult files) = Create(platform, packages: true);

        service.UpdateHost(resolved, files, packagesAdded: true, screenCodeGenerated: false);

        string host = ReadHost(platform);
        host.ShouldContain($"{receiver}.UseExpressions();", Case.Sensitive);
        host.ShouldContain($".ToGraphicalUiElement({receiver}.SystemManagers, addToManagers: false)", Case.Sensitive);
        host.ShouldNotContain("GumService.Default.UseExpressions");
        host.ShouldNotContain("ToGraphicalUiElement(GumService.Default");
    }

    [Fact]
    public void Host_KniSkia_UsesGumUiForTheScreenLine()
    {
        Create(HostPlatform.KniSkia);

        ReadHost(HostPlatform.KniSkia).ShouldContain(".ToGraphicalUiElement(GumUI.SystemManagers, addToManagers: false)");
    }

    [Theory]
    [InlineData(HostPlatform.MonoGame)]
    [InlineData(HostPlatform.Raylib)]
    public void Host_WithoutAScreen_ExplainsHowToAddOne(HostPlatform platform)
    {
        Create(platform, template: "empty");

        string host = ReadHost(platform);
        host.ShouldNotContain("new Button()");
        host.ShouldNotContain("ToGraphicalUiElement");
        host.ShouldContain("new MyScreen().AddToRoot();");
    }

    [Fact]
    public void Host_WithTheDemoLeftOut_ShowsNothing()
    {
        (NewProjectService service, ResolvedNewProject resolved, NewProjectFilesResult files) = Create(HostPlatform.MonoGame);
        // The dialog removes the demo screen after the project loads, then asks for the host to be rewritten.
        NewProjectFilesResult withoutDemo = new NewProjectFilesResult
        {
            Success = true, GumProjectPath = files.GumProjectPath, CsprojPath = files.CsprojPath
        };
        service.UpdateHost(resolved, withoutDemo, packagesAdded: false, screenCodeGenerated: false);

        string host = ReadHost(HostPlatform.MonoGame);
        host.ShouldNotContain("DemoScreenGum");
        host.ShouldContain("new MyScreen().AddToRoot();");
    }

    [Fact]
    public void Host_WithAThemedDemoScreen_UsesTheFolderName()
    {
        string theme = Path.Combine(FindRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", "FormsThemes", "Bubblegum");
        NewProjectService service = new NewProjectService(
            new FakeThemes { Directory = theme }, new FakeRestore(_calls), new FakePackageAdd(_calls), new[] { _tempDirectory },
            new FakeCodegen(_calls));

        NewProjectValidation validation = service.Validate(new NewProjectRequest
        {
            Path = Path.Combine(_tempDirectory, "Themed"), Platform = "monogame", Theme = "Bubblegum", Restore = false
        });
        validation.Error.ShouldBeNull(validation.Error?.Message);
        NewProjectFilesResult files = service.CreateFilesAsync(validation.Resolved!, CancellationToken.None).GetAwaiter().GetResult();
        files.Success.ShouldBeTrue(files.ErrorMessage);

        files.DemoScreen.ShouldNotBeNull();
        files.DemoScreen!.Name.ShouldBe("Bubblegum/DemoScreenGum");
        files.DemoScreen.ClassName.ShouldBe("DemoScreenGum");
        files.DemoScreen.Namespace.ShouldBe("Themed.Screens.Bubblegum");
        ReadHost(HostPlatform.MonoGame, "Themed").ShouldContain("GetElementSave(\"Bubblegum/DemoScreenGum\")");
    }

    [Theory]
    [InlineData(HostPlatform.MonoGame)]
    [InlineData(HostPlatform.Raylib)]
    [InlineData(HostPlatform.SilkNet)]
    [InlineData(HostPlatform.Stride)]
    public void UpdateHost_AfterCodeIsGenerated_CreatesTheScreenClass(HostPlatform platform)
    {
        (NewProjectService service, ResolvedNewProject resolved, NewProjectFilesResult files) = Create(platform, generate: true);

        service.UpdateHost(resolved, files, packagesAdded: false, screenCodeGenerated: true);

        string host = ReadHost(platform);
        host.ShouldContain("new DemoScreenGum().AddToRoot();");
        host.ShouldContain("using MyGame.Screens;");
        host.ShouldContain("using Gum.Forms.Controls;");
        host.ShouldNotContain("ToGraphicalUiElement");
    }

    [Fact]
    public void Host_BeforeCodeIsGenerated_DoesNotReferenceTheGeneratedClass()
    {
        Create(HostPlatform.MonoGame, generate: true);

        // Continue after a failed restore must still leave a project that builds.
        ReadHost(HostPlatform.MonoGame).ShouldNotContain("new DemoScreenGum()");
    }

    [Theory]
    [InlineData(HostPlatform.MonoGame, new[]
    {
        "GumUI.UseKernSmith();",
        "GumUI.UseExpressions();"
    })]
    [InlineData(HostPlatform.Kni, new[]
    {
        "GumUI.UseKernSmith();",
        "GumUI.UseExpressions();"
    })]
    [InlineData(HostPlatform.Raylib, new[]
    {
        "GumUI.UseKernSmith();",
        "GumUI.UseExpressions();"
    })]
    [InlineData(HostPlatform.SilkNet, new[] { "GumUI.UseExpressions();" })]
    [InlineData(HostPlatform.Stride, new[] { "GumUI.UseExpressions();" })]
    public void UpdateHost_AfterThePackagesAreAdded_InitializesEachOfThem(HostPlatform platform, string[] expectedLines)
    {
        (NewProjectService service, ResolvedNewProject resolved, NewProjectFilesResult files) = Create(platform, packages: true);

        service.UpdateHost(resolved, files, packagesAdded: true, screenCodeGenerated: false);

        string host = ReadHost(platform);
        foreach (string line in expectedLines)
        {
            host.ShouldContain(line);
        }
        // In the order the setup docs give, after Gum's own Initialize.
        int previous = host.IndexOf(".Initialize(", StringComparison.Ordinal);
        foreach (string line in expectedLines)
        {
            int index = host.IndexOf(line, StringComparison.Ordinal);
            index.ShouldBeGreaterThan(previous);
            previous = index;
        }
    }

    [Theory]
    [InlineData(HostPlatform.MonoGame)]
    [InlineData(HostPlatform.Raylib)]
    public void Host_WithoutThePackagesAdded_InitializesNone(HostPlatform platform)
    {
        (NewProjectService service, ResolvedNewProject resolved, NewProjectFilesResult files) = Create(platform, packages: false);

        service.UpdateHost(resolved, files, packagesAdded: true, screenCodeGenerated: false);

        string host = ReadHost(platform);
        host.ShouldNotContain("GumExpressionService");
        host.ShouldNotContain("ShapeRenderer");
        host.ShouldNotContain("InMemoryFontCreator");
    }

    [Theory]
    [InlineData(HostPlatform.MonoGame)]
    [InlineData(HostPlatform.Kni)]
    [InlineData(HostPlatform.Raylib)]
    [InlineData(HostPlatform.SilkNet)]
    [InlineData(HostPlatform.Stride)]
    public void TablePackages_AllHaveAnInitLine(HostPlatform platform)
    {
        (NewProjectService service, ResolvedNewProject resolved, NewProjectFilesResult files) = Create(platform, packages: true);

        service.UpdateHost(resolved, files, packagesAdded: true, screenCodeGenerated: false);

        string host = ReadHost(platform);
        foreach (string package in resolved.RecommendedPackages)
        {
            IReadOnlyList<string> lines = PlatformHostContent.GetInitLines(new[] { package }, PlatformHostContent.GetGumReceiver(platform));
            if (RecommendedPackages.GetSourceImport(package) != null)
            {
                // Sets itself up through its buildTransitive targets, so the host makes no call (#9367).
                lines.ShouldBeEmpty(package);
                continue;
            }

            host.ShouldContain(lines.Single(), customMessage: package);
        }
    }

    [Fact]
    public void Host_BeforeThePackagesAreAdded_InitializesNone()
    {
        Create(HostPlatform.MonoGame, packages: true);

        ReadHost(HostPlatform.MonoGame).ShouldNotContain("UseExpressions");
    }

    #region Service steps

    [Fact]
    public async Task ExecuteAsync_RunsAddRestoreThenCodegen_AndRewritesTheHost()
    {
        NewProjectService service = CreateService();
        NewProjectResult result = await service.ExecuteAsync(
            new NewProjectRequest
            {
                Path = Path.Combine(_tempDirectory, "MyGame"), Platform = "monogame", IncludeRecommendedPackages = true,
                GenerateCode = true, Restore = true
            },
            progress: null, CancellationToken.None);

        string[] adds = RecommendedPackages.For(HostPlatform.MonoGame).Select(_ => "add").ToArray();
        _calls.Select(call => call.Split(' ')[0]).ToArray()
            .ShouldBe(adds.Concat(new[] { "restore", "codegen" }).ToArray());
        result.Codegen.ShouldNotBeNull();
        result.Codegen!.Success.ShouldBeTrue();

        string host = ReadHost(HostPlatform.MonoGame);
        host.ShouldContain("new DemoScreenGum().AddToRoot();");
        host.ShouldContain("GumUI.UseExpressions();");
    }

    [Fact]
    public async Task ExecuteAsync_WithoutRestore_SkipsCodegen()
    {
        NewProjectService service = CreateService();
        await service.ExecuteAsync(
            new NewProjectRequest
            {
                Path = Path.Combine(_tempDirectory, "MyGame"), Platform = "monogame", IncludeRecommendedPackages = true,
                GenerateCode = true, Restore = false
            },
            progress: null, CancellationToken.None);

        _calls.Select(call => call.Split(' ')[0]).ToArray()
            .ShouldBe(RecommendedPackages.For(HostPlatform.MonoGame).Select(_ => "add").ToArray());
    }

    [Fact]
    public async Task ExecuteAsync_AFailedCodegen_KeepsTheFilesAndTheRuntimeLoadHost()
    {
        NewProjectService service = CreateService(new FakeCodegen(_calls) { Fail = true });
        NewProjectResult result = await service.ExecuteAsync(
            new NewProjectRequest
            {
                Path = Path.Combine(_tempDirectory, "MyGame"), Platform = "monogame", GenerateCode = true, Restore = true
            },
            progress: null, CancellationToken.None);

        result.Codegen!.Success.ShouldBeFalse();
        result.Codegen.OutputTail.ShouldContain("boom");
        File.Exists(result.Files.CsprojPath!).ShouldBeTrue();
        ReadHost(HostPlatform.MonoGame).ShouldNotContain("new DemoScreenGum()");
    }

    [Fact]
    public async Task ExecuteAsync_ARestoreFailure_SkipsCodegen()
    {
        NewProjectService service = new NewProjectService(
            new FakeThemes(), new FailingRestore(), new FakePackageAdd(_calls), new[] { _tempDirectory }, new FakeCodegen(_calls));
        NewProjectResult result = await service.ExecuteAsync(
            new NewProjectRequest
            {
                Path = Path.Combine(_tempDirectory, "MyGame"), Platform = "monogame", GenerateCode = true, Restore = true
            },
            progress: null, CancellationToken.None);

        result.Codegen.ShouldBeNull();
        _calls.ShouldNotContain(call => call.StartsWith("codegen"));
    }

    [Fact]
    public async Task ExecuteAsync_WithNoDemoScreen_RunsNoCodegen()
    {
        NewProjectService service = CreateService();
        NewProjectResult result = await service.ExecuteAsync(
            new NewProjectRequest
            {
                Path = Path.Combine(_tempDirectory, "MyGame"), Platform = "monogame", Template = "empty",
                GenerateCode = true, Restore = false
            },
            progress: null, CancellationToken.None);

        result.Codegen.ShouldBeNull();
        _calls.ShouldNotContain(call => call.StartsWith("codegen"));
    }

    [Fact]
    public void Validate_DemoScreenCodeWithoutAPlatform_IsRefused()
    {
        NewProjectValidation validation = CreateService().Validate(new NewProjectRequest
        {
            Path = Path.Combine(_tempDirectory, "Proj"), GenerateCode = true
        });

        validation.Error!.Kind.ShouldBe(NewProjectErrorKind.GenerateCodeNeedsPlatform);
    }

    #endregion

    #region Runtime sources the host lines rely on

    // The host builds against whatever the NuGet runtime offers, which a unit test cannot restore. This pins that the members the runtime-load
    // line uses are still declared in the runtime sources, so a signature change fails here and not in a user's build (the zero-argument
    // ToGraphicalUiElement is MonoGameGum only and was the CS1501 on the Skia runtimes).
    [Fact]
    public void TheRuntimeLoadLine_UsesMembersEveryRuntimeDeclares()
    {
        string root = FindRepoRoot();
        string extensions = File.ReadAllText(Path.Combine(root, "GumRuntime", "ElementSaveExtensions.GumRuntime.cs"));
        Regex.IsMatch(extensions, @"public static GraphicalUiElement ToGraphicalUiElement\(this ElementSave elementSave,\s+ISystemManagers systemManagers,\s+bool addToManagers")
            .ShouldBeTrue("the core overload the host calls");

        // GumService.Default.SystemManagers: the MonoGame-family service and the Skia base (Silk.NET, Stride, KNI Skia) both declare it.
        File.ReadAllText(Path.Combine(root, "MonoGameGum", "GumService.cs")).ShouldContain("public SystemManagers SystemManagers");
        File.ReadAllText(Path.Combine(root, "Runtimes", "SkiaGum", "GumServiceSkiaBase.cs")).ShouldContain("public SystemManagers SystemManagers");
        File.ReadAllText(Path.Combine(root, "GumRuntime", "GraphicalUiElement.Hierarchy.cs")).ShouldContain("public void AddToRoot()");
        File.ReadAllText(Path.Combine(root, "Gum", "Managers", "ObjectFinder.cs")).ShouldContain("public ElementSave? GetElementSave(string? elementName)");
    }

    #endregion

    #region Real code generation

    [Fact]
    public void RealCodegen_GeneratesTheClassTheHostNames()
    {
        NewProjectService service = new NewProjectService(
            new FakeThemes(), new FakeRestore(_calls), new FakePackageAdd(_calls), new[] { _tempDirectory },
            new HeadlessCodegenRunnerAdapter());
        NewProjectValidation validation = service.Validate(new NewProjectRequest
        {
            Path = Path.Combine(_tempDirectory, "RealGame"), Platform = "monogame", GenerateCode = true, Restore = false
        });
        NewProjectFilesResult files = service.CreateFilesAsync(validation.Resolved!, CancellationToken.None).GetAwaiter().GetResult();

        GenerateCodeResult result = service.GenerateCodeAsync(validation.Resolved!, files, null, CancellationToken.None)
            .GetAwaiter().GetResult();

        result.Success.ShouldBeTrue(result.OutputTail);
        string generated = File.ReadAllText(
            Directory.GetFiles(Path.Combine(_tempDirectory, "RealGame"), "DemoScreenGum.Generated.cs", SearchOption.AllDirectories).Single());
        generated.ShouldContain($"namespace {files.DemoScreen!.Namespace}");
        generated.ShouldContain($"partial class {files.DemoScreen.ClassName} :");
        // Everything the screen references is generated too, and the other screens/components are not required.
        Directory.GetFiles(Path.Combine(_tempDirectory, "RealGame"), "*.Generated.cs", SearchOption.AllDirectories)
            .Length.ShouldBeGreaterThan(1);
    }

    // Every platform's generated host has the same Gum block (MonoGame is the reference): the GumUI alias, Initialize, the
    // add-on and Use... calls once each in one order, then Update and Draw, with no implementation type in game code.
    [Theory]
    [InlineData(HostPlatform.MonoGame, false)]
    [InlineData(HostPlatform.MonoGame, true)]
    [InlineData(HostPlatform.Kni, false)]
    [InlineData(HostPlatform.Kni, true)]
    [InlineData(HostPlatform.KniSkia, false)]
    [InlineData(HostPlatform.KniSkia, true)]
    [InlineData(HostPlatform.Raylib, false)]
    [InlineData(HostPlatform.Raylib, true)]
    [InlineData(HostPlatform.SilkNet, false)]
    [InlineData(HostPlatform.SilkNet, true)]
    [InlineData(HostPlatform.Stride, false)]
    [InlineData(HostPlatform.Stride, true)]
    [InlineData(HostPlatform.Brutal, false)]
    [InlineData(HostPlatform.Brutal, true)]
    public void Host_HasTheSameGumInitBlockOnEveryPlatform(HostPlatform platform, bool packages)
    {
        (NewProjectService service, ResolvedNewProject resolved, NewProjectFilesResult files) = Create(platform, packages: packages);
        if (packages)
        {
            service.UpdateHost(resolved, files, packagesAdded: true, screenCodeGenerated: false);
        }

        string host = ReadHost(platform);

        Regex.Matches(host, @"GumService GumUI (=>|=) GumService\.Default;").Count.ShouldBe(1, "the GumUI alias");
        Regex.Matches(host, @"GumService\.Default").Count.ShouldBe(1, "GumService.Default only in the alias");
        foreach (string forbidden in new[] { @"\bSK[A-Z]\w*", "SkiaSharp", @"\bGR[A-Z]\w*", @"GumUI\.ClearColor", @"\.ClearColor\s*=", "CanvasWidth", "CanvasHeight", "GamePadsForUiControl" })
        {
            Regex.IsMatch(host, forbidden).ShouldBeFalse($"'{forbidden}' in game code");
        }

        // The old static add-on setup is never emitted, with or without the packages.
        foreach (string oldStatic in new[] { "ShapeRenderer", "InMemoryFontCreator", "GumExpressionService" })
        {
            host.ShouldNotContain(oldStatic);
        }

        List<string> expected = new() { "Initialize", "UseKeyboardDefaults", "UseGamepadDefaults" };
        IReadOnlyList<string> added = packages ? RecommendedPackages.For(platform) : Array.Empty<string>();
        // The MonoGame and KNI ShadowDusk packages set themselves up (#9367); the others still need the call.
        if (added.Any(package => package.Contains("ShadowDusk") && package is not ("Gum.MonoGame.ShadowDusk" or "Gum.KNI.ShadowDusk")))
        {
            expected.Add("UseShadowDusk");
        }
        if (added.Any(package => package.StartsWith("Gum.Shapes.")))
        {
            expected.Add("UseShapes");
        }
        if (added.Any(package => package.StartsWith("KernSmith.")))
        {
            expected.Add("UseKernSmith");
        }
        if (added.Contains("Gum.Expressions"))
        {
            expected.Add("UseExpressions");
        }
        if (platform != HostPlatform.Stride)
        {
            // Stride drives Update and Draw itself, so its host calls neither.
            expected.AddRange(new[] { "Update", "Draw" });
        }
        List<string> actual = Regex.Matches(host, @"GumUI\.(Initialize|Use\w+|Update|Draw)\(")
            .Select(match => match.Groups[1].Value).ToList();
        actual.ShouldBe(expected, string.Join(", ", actual));
    }

    #endregion

    #region Fakes

    private static string FindRepoRoot()
    {
        string current = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(current, "Tools", "Gum.ProjectServices", "Templates")))
        {
            current = Path.GetDirectoryName(current) ?? throw new InvalidOperationException("Gum checkout not found.");
        }

        return current;
    }

    // The product runner as the service's runner, without GumExpressions (the Gum.ProjectServices tests do not reference it).
    private class HeadlessCodegenRunnerAdapter : IHeadlessCodegenRunner
    {
        private readonly HeadlessCodegenRunner _inner = new HeadlessCodegenRunner();

        public int Run(string projectPath, IReadOnlyList<string>? elementNames, bool prune, TextWriter output, TextWriter error) =>
            _inner.Run(projectPath, elementNames, prune, output, error);
    }

    private class FakeCodegen : IHeadlessCodegenRunner
    {
        private readonly List<string> _calls;

        public FakeCodegen(List<string> calls) => _calls = calls;

        public bool Fail { get; set; }

        public int Run(string projectPath, IReadOnlyList<string>? elementNames, bool prune, TextWriter output, TextWriter error)
        {
            _calls.Add($"codegen {Path.GetFileName(projectPath)} {string.Join(",", elementNames ?? Array.Empty<string>())}");
            if (Fail)
            {
                error.WriteLine("boom");
                return 1;
            }
            return 0;
        }
    }

    private class FakeRestore : IRestoreRunner
    {
        private readonly List<string> _calls;

        public FakeRestore(List<string> calls) => _calls = calls;

        public Task<RestoreResult> RestoreAsync(string csprojPath, Action<string>? onOutputLine, CancellationToken cancellationToken)
        {
            _calls.Add($"restore {csprojPath}");
            return Task.FromResult(new RestoreResult { Status = RestoreStatus.Succeeded, ExitCode = 0 });
        }
    }

    private class FailingRestore : IRestoreRunner
    {
        public Task<RestoreResult> RestoreAsync(string csprojPath, Action<string>? onOutputLine, CancellationToken cancellationToken) =>
            Task.FromResult(new RestoreResult { Status = RestoreStatus.Failed, ExitCode = 1, OutputTail = "offline" });
    }

    private class FakePackageAdd : IPackageAddRunner
    {
        private readonly List<string> _calls;

        public FakePackageAdd(List<string> calls) => _calls = calls;

        public Task<RestoreResult> AddAsync(string csprojPath, string packageId, Action<string>? onOutputLine, CancellationToken cancellationToken)
        {
            _calls.Add($"add {packageId}");
            return Task.FromResult(new RestoreResult { Status = RestoreStatus.Succeeded, ExitCode = 0 });
        }
    }

    private class FakeThemes : IFormsThemeLocator
    {
        public string? Directory { get; init; }

        public string? FindThemeDirectory(string themeName) => Directory;

        public IReadOnlyList<string> GetAvailableThemes() => Array.Empty<string>();
    }

    #endregion
}
