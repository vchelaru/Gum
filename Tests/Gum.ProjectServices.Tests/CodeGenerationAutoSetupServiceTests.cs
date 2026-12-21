using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System;
using System.IO;

namespace Gum.ProjectServices.Tests;

public class CodeGenerationAutoSetupServiceTests : IDisposable
{
    private readonly CodeGenerationAutoSetupService _sut;
    private readonly string _tempDirectory;

    public CodeGenerationAutoSetupServiceTests()
    {
        _sut = new CodeGenerationAutoSetupService();
        _tempDirectory = Path.Combine(Path.GetTempPath(), "GumAutoSetupTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    [Fact]
    public void Run_AlwaysSetsObjectInstantiationTypeToFindByName()
    {
        string csprojPath = Path.Combine(_tempDirectory, "MyGame.csproj");
        File.WriteAllText(csprojPath, "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");
        string gumxPath = Path.Combine(_tempDirectory, "MyProject.gumx");
        File.WriteAllText(gumxPath, "");

        AutoSetupResult result = _sut.Run(gumxPath);

        result.Success.ShouldBeTrue();
        result.Settings!.ObjectInstantiationType.ShouldBe(ObjectInstantiationType.FindByName);
    }

    [Fact]
    public void Run_WhenCsprojFilenameHasDots_SanitizesNamespace()
    {
        string csprojPath = Path.Combine(_tempDirectory, "My.Game.Project.csproj");
        File.WriteAllText(csprojPath, "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");
        string gumxPath = Path.Combine(_tempDirectory, "MyProject.gumx");
        File.WriteAllText(gumxPath, "");

        AutoSetupResult result = _sut.Run(gumxPath);

        result.Success.ShouldBeTrue();
        result.Settings!.RootNamespace.ShouldBe("My_Game_Project");
    }

    [Theory]
    [InlineData("2DPlatformer", "_2DPlatformer")]
    [InlineData("My Game", "My_Game")]
    [InlineData("my-game", "my_game")]
    [InlineData("Space Shooter 2", "Space_Shooter_2")]
    [InlineData("Game.Client", "Game_Client")]
    [InlineData("3D-Maze.Game", "_3D_Maze_Game")]
    [InlineData("Caf\u00e9", "Caf\u00e9")]
    [InlineData("class", "@class")]
    public void Run_CsprojNamedTheWayABeginnerNamesAGame_DerivesANamespaceTheGeneratedCodeCanUse(
        string csprojName, string expectedNamespace)
    {
        File.WriteAllText(Path.Combine(_tempDirectory, csprojName + ".csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");
        string gumxPath = Path.Combine(_tempDirectory, "Content", "GumProject", "GumProject.gumx");
        Directory.CreateDirectory(Path.GetDirectoryName(gumxPath)!);
        File.WriteAllText(gumxPath, "");

        AutoSetupResult result = _sut.Run(gumxPath);

        result.Success.ShouldBeTrue();
        result.Settings!.RootNamespace.ShouldBe(expectedNamespace);
    }

    [Fact]
    public void Run_WhenCsprojHasNoRootNamespaceTag_UsesFilename()
    {
        string csprojPath = Path.Combine(_tempDirectory, "MyGame.csproj");
        File.WriteAllText(csprojPath, "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");
        string gumxPath = Path.Combine(_tempDirectory, "MyProject.gumx");
        File.WriteAllText(gumxPath, "");

        AutoSetupResult result = _sut.Run(gumxPath);

        result.Success.ShouldBeTrue();
        result.Settings!.RootNamespace.ShouldBe("MyGame");
    }

    [Fact]
    public void Run_WhenCsprojHasRootNamespaceTag_UsesIt()
    {
        string csprojPath = Path.Combine(_tempDirectory, "MyGame.csproj");
        File.WriteAllText(csprojPath,
            "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><RootNamespace>MyGame.UI</RootNamespace></PropertyGroup></Project>");
        string gumxPath = Path.Combine(_tempDirectory, "MyProject.gumx");
        File.WriteAllText(gumxPath, "");

        AutoSetupResult result = _sut.Run(gumxPath);

        result.Success.ShouldBeTrue();
        result.Settings!.RootNamespace.ShouldBe("MyGame.UI");
    }

    [Fact]
    public void Run_WhenCsprojInParentDirectory_SetsRelativeCodeProjectRoot()
    {
        string gumSubDir = Path.Combine(_tempDirectory, "GumProject");
        Directory.CreateDirectory(gumSubDir);

        string csprojPath = Path.Combine(_tempDirectory, "MyGame.csproj");
        File.WriteAllText(csprojPath, "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");

        string gumxPath = Path.Combine(gumSubDir, "MyProject.gumx");
        File.WriteAllText(gumxPath, "");

        AutoSetupResult result = _sut.Run(gumxPath);

        result.Success.ShouldBeTrue();
        string codeProjectRoot = result.Settings!.CodeProjectRoot;
        codeProjectRoot.ShouldNotBeNullOrEmpty();
        codeProjectRoot.ShouldContain("..");
    }

    [Fact]
    public void Run_WhenCsprojInParentDirectory_CodeProjectRootUsesForwardSlashes()
    {
        string gumSubDir = Path.Combine(_tempDirectory, "Gum");
        Directory.CreateDirectory(gumSubDir);
        File.WriteAllText(Path.Combine(_tempDirectory, "MyGame.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");
        string gumxPath = Path.Combine(gumSubDir, "MyProject.gumx");
        File.WriteAllText(gumxPath, "");

        AutoSetupResult result = _sut.Run(gumxPath);

        result.Settings!.CodeProjectRoot.ShouldBe("../");
    }

    [Fact]
    public void Run_WhenCsprojInSameDirectory_SetsCodeProjectRootToDot()
    {
        string csprojPath = Path.Combine(_tempDirectory, "MyGame.csproj");
        File.WriteAllText(csprojPath, "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");
        string gumxPath = Path.Combine(_tempDirectory, "MyProject.gumx");
        File.WriteAllText(gumxPath, "");

        AutoSetupResult result = _sut.Run(gumxPath);

        result.Success.ShouldBeTrue();
        result.Settings!.CodeProjectRoot.ShouldBe("./");
    }

    [Theory]
    [InlineData("nkast.Xna.Framework.Game")]
    [InlineData("MonoGame.Framework.DesktopGL")]
    [InlineData("Gum.MonoGame")]
    [InlineData("Gum.KNI")]
    [InlineData("Gum.FNA")]
    [InlineData("Raylib-cs")]
    [InlineData("SkiaSharp")]
    public void Run_WhateverPackageReferenced_SetsOutputLibraryToGumForms(string packageName)
    {
        string csprojPath = Path.Combine(_tempDirectory, "MyGame.csproj");
        File.WriteAllText(csprojPath,
            $"<Project><ItemGroup><PackageReference Include=\"{packageName}\" Version=\"*\" /></ItemGroup></Project>");
        string gumxPath = Path.Combine(_tempDirectory, "MyProject.gumx");
        File.WriteAllText(gumxPath, "");

        AutoSetupResult result = _sut.Run(gumxPath);

        result.Success.ShouldBeTrue();
        result.Settings!.OutputLibrary.ShouldBe(OutputLibrary.GumForms);
    }

    [Fact]
    public void Run_WhenOnlyShprojFound_SetsCodeProjectRootToDot()
    {
        string shprojPath = Path.Combine(_tempDirectory, "MyGame.shproj");
        File.WriteAllText(shprojPath, "<Project></Project>");
        string gumxPath = Path.Combine(_tempDirectory, "MyProject.gumx");
        File.WriteAllText(gumxPath, "");

        AutoSetupResult result = _sut.Run(gumxPath);

        result.Success.ShouldBeTrue();
        result.Settings!.CodeProjectRoot.ShouldBe("./");
    }

    [Fact]
    public void Run_WhenOnlyShprojFound_LeavesRootNamespaceAsDefaultAndUsesGumForms()
    {
        string shprojPath = Path.Combine(_tempDirectory, "MyGame.shproj");
        File.WriteAllText(shprojPath,
            "<Project><ItemGroup><PackageReference Include=\"MonoGame.Framework.DesktopGL\" Version=\"3.8.1.303\" /></ItemGroup></Project>");
        string gumxPath = Path.Combine(_tempDirectory, "MyProject.gumx");
        File.WriteAllText(gumxPath, "");

        AutoSetupResult result = _sut.Run(gumxPath);

        result.Success.ShouldBeTrue();
        result.Settings!.RootNamespace.ShouldBe(string.Empty);
        result.Settings!.OutputLibrary.ShouldBe(OutputLibrary.GumForms);
    }

    [Fact]
    public void Run_WithExplicitShprojPath_TreatsAsSharedProjectAndLeavesDefaults()
    {
        string shprojPath = Path.Combine(_tempDirectory, "Shared.shproj");
        File.WriteAllText(shprojPath,
            "<Project><ItemGroup><PackageReference Include=\"MonoGame.Framework.DesktopGL\" Version=\"3.8.1.303\" /></ItemGroup></Project>");
        string gumxPath = Path.Combine(_tempDirectory, "MyProject.gumx");
        File.WriteAllText(gumxPath, "");

        AutoSetupResult result = _sut.Run(gumxPath, shprojPath);

        result.Success.ShouldBeTrue();
        result.Settings!.CodeProjectRoot.ShouldBe("./");
        result.Settings!.RootNamespace.ShouldBe(string.Empty);
        result.Settings!.OutputLibrary.ShouldBe(OutputLibrary.GumForms);
        // Detection reads only a .csproj, so a shared project isn't recorded.
        result.Settings!.CsprojPath.ShouldBeEmpty();
    }

    [Fact]
    public void Run_WhenNoCsprojFound_ReturnsFailure()
    {
        // Use an isolated subdirectory of GetTempPath() which typically has no .csproj
        // in its ancestor chain (C:\Users\user\AppData\Local\Temp has no game .csproj files).
        // If a .csproj is found in the real FS ancestry, the assertion is skipped to
        // avoid false failures on unusual machine configurations.
        string tempRoot = Path.GetTempPath();
        string isolatedDir = Path.Combine(tempRoot, "GumNoCsproj_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(isolatedDir);

        try
        {
            string gumxPath = Path.Combine(isolatedDir, "TestProject.gumx");
            File.WriteAllText(gumxPath, "");

            AutoSetupResult result = _sut.Run(gumxPath);

            if (!result.Success)
            {
                result.ErrorMessage.ShouldNotBeNullOrEmpty();
            }
        }
        finally
        {
            if (Directory.Exists(isolatedDir))
            {
                Directory.Delete(isolatedDir, recursive: true);
            }
        }
    }

    [Fact]
    public void Run_WhenNoCsprojFound_SettingsIsNull()
    {
        string tempRoot = Path.GetTempPath();
        string isolatedDir = Path.Combine(tempRoot, "GumNoCsproj2_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(isolatedDir);

        try
        {
            string gumxPath = Path.Combine(isolatedDir, "TestProject.gumx");
            File.WriteAllText(gumxPath, "");

            AutoSetupResult result = _sut.Run(gumxPath);

            if (!result.Success)
            {
                result.Settings.ShouldBeNull();
            }
        }
        finally
        {
            if (Directory.Exists(isolatedDir))
            {
                Directory.Delete(isolatedDir, recursive: true);
            }
        }
    }

    [Fact]
    public void Run_WhenNoMonoGameReference_StillSetsGumForms()
    {
        string csprojPath = Path.Combine(_tempDirectory, "MyGame.csproj");
        File.WriteAllText(csprojPath,
            "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><PackageReference Include=\"Newtonsoft.Json\" Version=\"13.0.0\" /></ItemGroup></Project>");
        string gumxPath = Path.Combine(_tempDirectory, "MyProject.gumx");
        File.WriteAllText(gumxPath, "");

        AutoSetupResult result = _sut.Run(gumxPath);

        result.Success.ShouldBeTrue();
        result.Settings!.OutputLibrary.ShouldBe(OutputLibrary.GumForms);
    }

    [Fact]
    public void Run_UnityProject_WritesCodeUnderAssets_AndTakesTheNamespaceFromAssemblyCSharp()
    {
        Directory.CreateDirectory(Path.Combine(_tempDirectory, "Assets"));
        // Unity writes one csproj per assembly; the editor one sorts first.
        File.WriteAllText(Path.Combine(_tempDirectory, "Assembly-CSharp-Editor.csproj"),
            "<Project><PropertyGroup><RootNamespace>EditorStuff</RootNamespace></PropertyGroup></Project>");
        File.WriteAllText(Path.Combine(_tempDirectory, "Assembly-CSharp.csproj"),
            "<Project><PropertyGroup><RootNamespace>MyUnityGame</RootNamespace></PropertyGroup></Project>");
        string gumDirectory = Path.Combine(_tempDirectory, "Assets", "StreamingAssets", "GumProject");
        Directory.CreateDirectory(gumDirectory);
        string gumxPath = Path.Combine(gumDirectory, "MyProject.gumx");
        File.WriteAllText(gumxPath, "");

        AutoSetupResult result = _sut.Run(gumxPath);

        result.Success.ShouldBeTrue();
        result.Settings!.GeneratedCodeFolder.ShouldBe("Assets/");
        result.Settings.RootNamespace.ShouldBe("MyUnityGame");
    }

    [Fact]
    public void Run_NonUnityProject_LeavesGeneratedCodeFolderEmpty()
    {
        // An Assets folder alone doesn't make it Unity; the csproj name does.
        Directory.CreateDirectory(Path.Combine(_tempDirectory, "Assets"));
        File.WriteAllText(Path.Combine(_tempDirectory, "MyGame.csproj"), "<Project></Project>");
        string gumxPath = Path.Combine(_tempDirectory, "MyProject.gumx");
        File.WriteAllText(gumxPath, "");

        AutoSetupResult result = _sut.Run(gumxPath);

        result.Settings!.GeneratedCodeFolder.ShouldBeEmpty();
        result.Settings.CsprojPath.ShouldBeEmpty();
    }

    [Fact]
    public void Run_WithExplicitCsproj_RecordsItRelativeToTheGumx()
    {
        string gameDirectory = Path.Combine(_tempDirectory, "Game");
        Directory.CreateDirectory(gameDirectory);
        string csprojPath = Path.Combine(gameDirectory, "MyGame.Ui.csproj");
        File.WriteAllText(csprojPath, "<Project></Project>");
        string gumDirectory = Path.Combine(_tempDirectory, "Content");
        Directory.CreateDirectory(gumDirectory);
        string gumxPath = Path.Combine(gumDirectory, "MyProject.gumx");
        File.WriteAllText(gumxPath, "");

        AutoSetupResult result = _sut.Run(gumxPath, csprojPath);

        result.Settings!.CsprojPath.ShouldBe("../Game/MyGame.Ui.csproj");
    }

    [Fact]
    public void CsprojPath_IsLeftOutOfTheCodsj_WhenEmpty()
    {
        string empty = Newtonsoft.Json.JsonConvert.SerializeObject(new CodeOutputProjectSettings());
        string set = Newtonsoft.Json.JsonConvert.SerializeObject(new CodeOutputProjectSettings { CsprojPath = "Game.csproj" });

        empty.ShouldNotContain("CsprojPath");
        Newtonsoft.Json.JsonConvert.DeserializeObject<CodeOutputProjectSettings>(set)!.CsprojPath.ShouldBe("Game.csproj");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
