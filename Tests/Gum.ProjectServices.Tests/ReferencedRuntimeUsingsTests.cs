using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Moq;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// The Gum usings in the custom code stub and the generated file, for every runtime in <see cref="HostPlatformInfo"/>
/// and every way a game's csproj can reference it. Only a runtime that shipped before the namespace unification may
/// lead to the <c>MonoGameGum</c> namespaces.
/// </summary>
public class ReferencedRuntimeUsingsTests : BaseTestClass
{
    public enum ReferenceStyle
    {
        Package,
        CentrallyManagedPackage,
        ProjectReference,
        HintPath
    }

    private const string PackageVersion = "2026.11.2.1";

    // Runtimes with released builds that predate the syntax version stamp, so an unreadable one may be old.
    private static readonly string[] RuntimesWithLegacyBuilds = { "MonoGameGum", "KniGum", "FnaGum", "SkiaGum", "SkiaGum.Maui" };

    private static HostPlatformInfo SkiaGum => HostPlatformInfo.All.Single(info => info.AssemblyName == "SkiaGum");

    private readonly string _tempDirectory;

    public ReferencedRuntimeUsingsTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "GumReferencedRuntimeUsings_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    public override void Dispose()
    {
        Directory.Delete(_tempDirectory, recursive: true);
        base.Dispose();
    }

    public static TheoryData<ReferenceStyle, bool, bool> StylesAndPlacements()
    {
        TheoryData<ReferenceStyle, bool, bool> data = new();
        foreach (ReferenceStyle style in Enum.GetValues<ReferenceStyle>())
        {
            data.Add(style, false, false);
            data.Add(style, false, true);
            data.Add(style, true, false);
            data.Add(style, true, true);
        }
        return data;
    }

    // SkiaGum is a dependency of BRUTAL, Stride, Silk.NET and the other Skia hosts, so a project that references the
    // dlls or the source by path lists it beside the runtime.
    [Theory]
    [MemberData(nameof(StylesAndPlacements))]
    public void UnreadableRuntimeBesideSkiaGum_UsesLegacyNamespacesOnlyWhenEveryRuntimeHasLegacyBuilds(
        ReferenceStyle style, bool isRuntimeInLibrary, bool isSkiaInLibrary)
    {
        List<string> problems = new();
        foreach (HostPlatformInfo runtime in RuntimesFor(style))
        {
            string skiaReference = runtime == SkiaGum ? "" : Reference(SkiaGum, style);
            WriteGame(style,
                gameItems: (isRuntimeInLibrary ? "" : Reference(runtime, style)) + (isSkiaInLibrary ? "" : skiaReference),
                libraryItems: (isRuntimeInLibrary ? Reference(runtime, style) : "") + (isSkiaInLibrary ? skiaReference : ""));

            AddProblems(problems, runtime, expectLegacy: RuntimesWithLegacyBuilds.Contains(runtime.AssemblyName));
        }

        problems.ShouldBeEmpty(string.Join(Environment.NewLine, problems));
    }

    [Theory]
    [InlineData(ReferenceStyle.Package)]
    [InlineData(ReferenceStyle.CentrallyManagedPackage)]
    [InlineData(ReferenceStyle.ProjectReference)]
    [InlineData(ReferenceStyle.HintPath)]
    public void UnreadableRuntimeAlone_UsesLegacyNamespacesOnlyWhenItHasLegacyBuilds(ReferenceStyle style)
    {
        List<string> problems = new();
        foreach (HostPlatformInfo runtime in RuntimesFor(style))
        {
            WriteGame(style, gameItems: Reference(runtime, style), libraryItems: "");

            AddProblems(problems, runtime, expectLegacy: RuntimesWithLegacyBuilds.Contains(runtime.AssemblyName));
        }

        problems.ShouldBeEmpty(string.Join(Environment.NewLine, problems));
    }

    [Theory]
    [MemberData(nameof(StylesAndPlacements))]
    public void ReadableRuntimeBesideSkiaGum_UsesCurrentNamespaces(
        ReferenceStyle style, bool isRuntimeInLibrary, bool isSkiaInLibrary)
    {
        List<string> problems = new();
        foreach (HostPlatformInfo runtime in RuntimesFor(style))
        {
            MakeReadable(runtime, style);
            string skiaReference = runtime == SkiaGum ? "" : Reference(SkiaGum, style);
            WriteGame(style,
                gameItems: (isRuntimeInLibrary ? "" : Reference(runtime, style)) + (isSkiaInLibrary ? "" : skiaReference),
                libraryItems: (isRuntimeInLibrary ? Reference(runtime, style) : "") + (isSkiaInLibrary ? skiaReference : ""));

            AddProblems(problems, runtime, expectLegacy: false);
        }

        problems.ShouldBeEmpty(string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void RuntimeProjectInThisRepo_UsesCurrentNamespaces()
    {
        List<string> problems = new();
        foreach (HostPlatformInfo runtime in HostPlatformInfo.All)
        {
            WriteGame(ReferenceStyle.ProjectReference,
                gameItems: $"<ProjectReference Include=\"{Path.Combine(RepoPaths.Root, runtime.ProjectPath)}\" />",
                libraryItems: "");

            AddProblems(problems, runtime, expectLegacy: false);
        }

        problems.ShouldBeEmpty(string.Join(Environment.NewLine, problems));
    }

    // An MSBuild property in the path is not evaluated, so the version stays unreadable however valid the path is.
    [Fact]
    public void PathsBuiltFromAnMSBuildProperty_UseCurrentNamespaces_ForBrutalBesideSkiaGum()
    {
        WriteGame(ReferenceStyle.HintPath,
            gameItems: "<Reference Include=\"BrutalGum.Vulkan\"><HintPath>$(GumLibs)\\BrutalGum.Vulkan.dll</HintPath></Reference>" +
                "<Reference Include=\"SkiaGum\"><HintPath>$(GumLibs)\\SkiaGum.dll</HintPath></Reference>",
            libraryItems: "");

        (List<string> stubUsings, List<string> generatedUsings) = GenerateUsings();

        stubUsings.ShouldContain("Gum");
        stubUsings.ShouldNotContain("MonoGameGum");
        generatedUsings.ShouldNotContain("MonoGameGum");
    }

    [Fact]
    public void SavedLegacyUsings_AreTranslated_ForUnreadableBrutalBesideSkiaGum()
    {
        HostPlatformInfo brutal = HostPlatformInfo.For(HostPlatform.Brutal);
        WriteGame(ReferenceStyle.Package,
            gameItems: Reference(brutal, ReferenceStyle.Package) + Reference(SkiaGum, ReferenceStyle.Package),
            libraryItems: "");

        (List<string> stubUsings, List<string> generatedUsings) = GenerateUsings(
            projectUsings: "using MonoGameGum;\n", elementUsings: "using MonoGameGum.GueDeriving;");

        stubUsings.Count(item => item == "Gum").ShouldBe(1);
        stubUsings.ShouldContain("Gum.GueDeriving");
        stubUsings.ShouldNotContain(item => item.StartsWith("MonoGameGum"));
        generatedUsings.ShouldNotContain(item => item.StartsWith("MonoGameGum"));
    }

    // A game moved to BRUTAL with its old MonoGame reference left commented out.
    [Fact]
    public void CommentedOutLegacyReference_IsIgnored()
    {
        File.WriteAllText(Path.Combine(CreateFolder("gumsource", "MonoGameGum"), "AssemblyAttributes.cs"),
            "[assembly: GumSyntaxVersion(Version = 2)]");
        HostPlatformInfo monoGame = HostPlatformInfo.For(HostPlatform.MonoGame);
        HostPlatformInfo brutal = HostPlatformInfo.For(HostPlatform.Brutal);
        MakeReadable(brutal, ReferenceStyle.Package);
        WriteGame(ReferenceStyle.Package,
            gameItems: $"<!-- {Reference(monoGame, ReferenceStyle.ProjectReference)}\n -->" + Reference(brutal, ReferenceStyle.Package),
            libraryItems: "");

        GenerateUsings().StubUsings.ShouldNotContain("MonoGameGum");
    }

    [Fact]
    public void CommentedOutCentralPackageVersion_IsIgnored()
    {
        HostPlatformInfo monoGame = HostPlatformInfo.For(HostPlatform.MonoGame);
        MakeReadable(monoGame, ReferenceStyle.Package);
        WriteGame(ReferenceStyle.Package, gameItems: Reference(monoGame, ReferenceStyle.CentrallyManagedPackage), libraryItems: "");
        File.WriteAllText(Path.Combine(_tempDirectory, "Directory.Packages.props"),
            "<Project><ItemGroup><!-- <PackageVersion Include=\"Gum.MonoGame\" Version=\"2025.1.1\" /> -->" +
            $"<PackageVersion Include=\"Gum.MonoGame\" Version=\"{PackageVersion}\" /></ItemGroup></Project>");

        GenerateUsings().StubUsings.ShouldNotContain("MonoGameGum");
    }

    [Fact]
    public void ExplicitSyntaxVersion_WinsOverTheReferencedRuntime()
    {
        HostPlatformInfo brutal = HostPlatformInfo.For(HostPlatform.Brutal);
        WriteGame(ReferenceStyle.Package, gameItems: Reference(brutal, ReferenceStyle.Package), libraryItems: "");

        GenerateUsings(syntaxVersion: "2").StubUsings.ShouldContain("MonoGameGum");
        GenerateUsings(syntaxVersion: "3").StubUsings.ShouldContain("Gum");
    }

    private static IEnumerable<HostPlatformInfo> RuntimesFor(ReferenceStyle style) =>
        HostPlatformInfo.All.Where(info => info.PackageId != null
            || style is ReferenceStyle.ProjectReference or ReferenceStyle.HintPath);

    private static string Reference(HostPlatformInfo runtime, ReferenceStyle style) => style switch
    {
        ReferenceStyle.Package => $"<PackageReference Include=\"{runtime.PackageId}\" Version=\"{PackageVersion}\" />",
        ReferenceStyle.CentrallyManagedPackage => $"<PackageReference Include=\"{runtime.PackageId}\" />",
        ReferenceStyle.ProjectReference =>
            $"<ProjectReference Include=\"..\\gumsource\\{runtime.AssemblyName}\\{runtime.AssemblyName}.csproj\" />",
        _ => $"<Reference Include=\"{runtime.AssemblyName}\"><HintPath>..\\dlls\\{runtime.AssemblyName}.dll</HintPath></Reference>",
    };

    // GumCommon.dll carries the same version stamp as the runtimes, so it stands in for their dlls.
    private void MakeReadable(HostPlatformInfo runtime, ReferenceStyle style)
    {
        string gumCommonDll = Path.Combine(AppContext.BaseDirectory, "GumCommon.dll");
        switch (style)
        {
            case ReferenceStyle.Package:
            case ReferenceStyle.CentrallyManagedPackage:
                string libFolder = CreateFolder("nuget-cache", runtime.PackageId!.ToLowerInvariant(), PackageVersion, "lib", "net8.0");
                File.Copy(gumCommonDll, Path.Combine(libFolder, runtime.AssemblyName + ".dll"));
                break;
            case ReferenceStyle.ProjectReference:
                File.WriteAllText(Path.Combine(CreateFolder("gumsource", runtime.AssemblyName), "AssemblyAttributes.cs"),
                    "[assembly: GumSyntaxVersion(Version = 11)]");
                break;
            default:
                File.Copy(gumCommonDll, Path.Combine(CreateFolder("dlls"), runtime.AssemblyName + ".dll"));
                break;
        }
    }

    private void WriteGame(ReferenceStyle style, string gameItems, string libraryItems)
    {
        File.WriteAllText(Path.Combine(CreateFolder("game"), "Game.csproj"),
            ToCsproj(gameItems + "<ProjectReference Include=\"..\\library\\Library.csproj\" />"));
        File.WriteAllText(Path.Combine(CreateFolder("library"), "Library.csproj"), ToCsproj(libraryItems));

        if (style == ReferenceStyle.CentrallyManagedPackage)
        {
            string versions = string.Concat(HostPlatformInfo.PackageIds.Select(id =>
                $"<PackageVersion Include=\"{id}\" Version=\"{PackageVersion}\" />"));
            File.WriteAllText(Path.Combine(_tempDirectory, "Directory.Packages.props"),
                $"<Project><ItemGroup>{versions}</ItemGroup></Project>");
        }
    }

    private static string ToCsproj(string items) =>
        $"<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup>{items}</ItemGroup></Project>";

    private string CreateFolder(params string[] names) =>
        Directory.CreateDirectory(Path.Combine(names.Prepend(_tempDirectory).ToArray())).FullName;

    private void AddProblems(List<string> problems, HostPlatformInfo runtime, bool expectLegacy)
    {
        (List<string> stubUsings, List<string> generatedUsings) = GenerateUsings();
        foreach ((string file, List<string> usings) in new[] { ("custom", stubUsings), ("generated", generatedUsings) })
        {
            bool hasLegacy = usings.Any(item => item.StartsWith("MonoGameGum"));
            bool hasCurrent = usings.Contains("Gum");
            if (hasLegacy != expectLegacy || hasCurrent == expectLegacy)
            {
                problems.Add($"{runtime.AssemblyName}, {file} file: {string.Join(", ", usings)}");
            }
        }
    }

    private (List<string> StubUsings, List<string> GeneratedUsings) GenerateUsings(
        string projectUsings = "", string elementUsings = "", string syntaxVersion = "*")
    {
        ComponentSave component = new ComponentSave { Name = "Host", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });

        CodeOutputProjectSettings projectSettings = new CodeOutputProjectSettings
        {
            OutputLibrary = OutputLibrary.GumForms,
            RootNamespace = "MyGame",
            CodeProjectRoot = "./",
            CommonUsingStatements = projectUsings,
            SyntaxVersion = syntaxVersion
        };
        CodeOutputElementSettings elementSettings = new CodeOutputElementSettings { UsingStatements = elementUsings };

        Mock<INameVerifier> mockNameVerifier = new Mock<INameVerifier>();
        string whyNotValid;
        CommonValidationError error;
        mockNameVerifier
            .Setup(v => v.IsValidCSharpName(It.IsAny<string>(), out whyNotValid, out error))
            .Returns(true);
        CodeGenerationNameVerifier nameVerifier = new CodeGenerationNameVerifier(mockNameVerifier.Object);
        FixedProjectDirectoryProvider directoryProvider =
            new FixedProjectDirectoryProvider(Path.Combine(_tempDirectory, "game") + Path.DirectorySeparatorChar);
        CodeGenerator generator = new CodeGenerator(
            nameVerifier,
            new LocalizationService(),
            new CodeOutputElementSettingsManager(directoryProvider),
            directoryProvider,
            syntaxVersionDetectionService: new SyntaxVersionDetectionService(
                new Mock<ICodeGenLogger>().Object, Path.Combine(_tempDirectory, "nuget-cache")));

        string stub = new CustomCodeGenerator(generator, nameVerifier)
            .GetCustomCodeForElement(component, elementSettings, projectSettings);
        List<string> stubUsings = stub.Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.StartsWith("using ") && line.EndsWith(';'))
            .Select(line => line.Substring("using ".Length).TrimEnd(';'))
            .ToList();

        List<string> generatedUsings = generator.CollectUsingNamespaces(
            component, elementSettings, projectSettings, generator.ResolveSyntaxVersion(projectSettings)).ToList();

        return (stubUsings, generatedUsings);
    }
}
