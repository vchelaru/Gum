using Gum.ProjectServices.CodeGeneration;
using Moq;
using Newtonsoft.Json.Linq;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// Path settings in ProjectCodeSettings.codsj are stored with '/' so a file saved on Windows resolves to the
/// same folders on macOS and Linux, where '\' is a file name character (#9443).
/// </summary>
public class CodeOutputProjectSettingsManagerTests : IDisposable
{
    private readonly string _projectDirectory;
    private readonly CodeOutputProjectSettingsManager _manager;

    public CodeOutputProjectSettingsManagerTests()
    {
        _projectDirectory = Path.Combine(Path.GetTempPath(), "GumProjectCodeSettingsTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_projectDirectory);
        _manager = new CodeOutputProjectSettingsManager(Mock.Of<ICodeGenLogger>(),
            new FixedProvider(_projectDirectory + Path.DirectorySeparatorChar));
    }

    public void Dispose()
    {
        if (Directory.Exists(_projectDirectory))
        {
            Directory.Delete(_projectDirectory, recursive: true);
        }
    }

    [Fact]
    public void WriteSettingsForProject_PathSettingsWithBackslashes_SavesThemWithForwardSlashes()
    {
        CodeOutputProjectSettings settings = new CodeOutputProjectSettings
        {
            CodeProjectRoot = "..\\",
            GeneratedCodeFolder = "Generated\\",
            CustomCodeFolder = "Custom\\Ui\\",
            GeneratedCodeFolderPrefix = "GumCodeGen\\",
            CsprojPath = "..\\MyGame.csproj",
        };

        _manager.WriteSettingsForProject(settings);

        JObject written = JObject.Parse(File.ReadAllText(Path.Combine(_projectDirectory, "ProjectCodeSettings.codsj")));
        ((string?)written["CodeProjectRoot"]).ShouldBe("../");
        ((string?)written["GeneratedCodeFolder"]).ShouldBe("Generated/");
        ((string?)written["CustomCodeFolder"]).ShouldBe("Custom/Ui/");
        ((string?)written["GeneratedCodeFolderPrefix"]).ShouldBe("GumCodeGen/");
        ((string?)written["CsprojPath"]).ShouldBe("../MyGame.csproj");
    }

    [Fact]
    public void TryLoadSettingsForProject_PathSettingsSavedWithBackslashes_LoadsThemWithForwardSlashes()
    {
        File.WriteAllText(Path.Combine(_projectDirectory, "ProjectCodeSettings.codsj"),
            """
            {
              "CodeProjectRoot": "..\\",
              "GeneratedCodeFolder": "Generated\\",
              "CustomCodeFolder": "Custom\\Ui\\",
              "GeneratedCodeFolderPrefix": "GumCodeGen\\",
              "CsprojPath": "..\\MyGame.csproj",
              "RootNamespace": "My\\Game"
            }
            """);

        CodeOutputProjectSettings loaded = _manager.TryLoadSettingsForProject()!;

        loaded.CodeProjectRoot.ShouldBe("../");
        loaded.GeneratedCodeFolder.ShouldBe("Generated/");
        loaded.CustomCodeFolder.ShouldBe("Custom/Ui/");
        loaded.GeneratedCodeFolderPrefix.ShouldBe("GumCodeGen/");
        loaded.CsprojPath.ShouldBe("../MyGame.csproj");
        // Not a path, so it is left as written.
        loaded.RootNamespace.ShouldBe("My\\Game");
    }

    private class FixedProvider : IProjectDirectoryProvider
    {
        public FixedProvider(string directory) => ProjectDirectory = directory;
        public string? ProjectDirectory { get; }
    }
}
