using System.Text.Json;
using Gum.DataTypes;
using Shouldly;

namespace Gum.Cli.Tests;

public class RaiseProjectVersionTests : BaseTestClass
{
    private static readonly string[] PerSideFrameVariables =
    {
        "CustomFrameTextureCoordinateLeft",
        "CustomFrameTextureCoordinateTop",
        "CustomFrameTextureCoordinateRight",
        "CustomFrameTextureCoordinateBottom",
    };

    // A project as an older Gum saved it: version 6, and a NineSlice standard without the version 9 variables.
    private string CreateVersion6Project()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);

        GumProjectSave project = GumProjectSave.Load(projectPath, out _)!;
        project.Version = (int)GumProjectSave.GumxVersions.FontCachePathHash;
        StandardElementSave nineSlice = project.StandardElements.Single(element => element.Name == "NineSlice");
        foreach (var state in nineSlice.AllStates)
        {
            state.Variables.RemoveAll(variable => PerSideFrameVariables.Contains(variable.Name));
        }
        // A version 10 variable, which raising to 9 must still leave out.
        project.StandardElements.Single(element => element.Name == "Polygon").DefaultState
            .Variables.RemoveAll(variable => variable.Name == "IsFilled");
        project.Save(projectPath, saveElements: true);

        Edit(projectPath,
            "{ \"op\": \"addScreen\", \"name\": \"MyScreen\" }",
            "{ \"op\": \"addInstance\", \"element\": \"MyScreen\", \"name\": \"NineSliceInstance\", \"type\": \"NineSlice\" }")
            .ExitCode.ShouldBe(0);
        return projectPath;
    }

    private CliTestHelper Edit(string projectPath, params string[] operations)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, "{ \"version\": 1, \"operations\": [ " + string.Join(", ", operations) + " ] }");
        return CliTestHelper.Run("edit", projectPath, path);
    }

    private static string SetVersion(string valueJson) =>
        "{ \"op\": \"setProjectProperty\", \"name\": \"Version\", \"value\": " + valueJson + " }";

    private const string SetPerSideLeft =
        "{ \"op\": \"setVariable\", \"element\": \"MyScreen\", \"name\": \"NineSliceInstance.CustomFrameTextureCoordinateLeft\", \"value\": 4 }";

    [Fact]
    public void Edit_SetProjectPropertyVersion_RaisesTheVersionAndBackFillsTheStandardVariablesItAdds()
    {
        string projectPath = CreateVersion6Project();

        CliTestHelper result = Edit(projectPath, SetVersion("9"));

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        GumProjectSave saved = GumProjectSave.Load(projectPath, out _)!;
        saved.Version.ShouldBe(9);
        StandardElementSave nineSlice = saved.StandardElements.Single(element => element.Name == "NineSlice");
        string[] names = nineSlice.DefaultState.Variables.Select(variable => variable.Name).ToArray();
        foreach (string perSide in PerSideFrameVariables)
        {
            names.ShouldContain(perSide);
        }
    }

    [Fact]
    public void Edit_SetProjectPropertyVersion_ThenSetVariable_SetsAVariableTheNewVersionAdds()
    {
        string projectPath = CreateVersion6Project();

        CliTestHelper result = Edit(projectPath, SetVersion("9"), SetPerSideLeft);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }

    [Fact]
    public void Edit_SetProjectPropertyVersion_DoesNotBackFillVariablesOfALaterVersion()
    {
        string projectPath = CreateVersion6Project();

        Edit(projectPath, SetVersion("9")).ExitCode.ShouldBe(0);

        GumProjectSave saved = GumProjectSave.Load(projectPath, out _)!;
        StandardElementSave polygon = saved.StandardElements.Single(element => element.Name == "Polygon");
        polygon.DefaultState.Variables.ShouldNotContain(variable => variable.Name == "IsFilled");
    }

    [Theory]
    [InlineData("5", "below")]
    [InlineData("999", "newest")]
    [InlineData("9.5", "whole number")]
    [InlineData("\"9\"", "whole number")]
    public void Edit_SetProjectPropertyVersion_AVersionItCannotRaiseTo_ExitsWith1AndWritesNothing(string valueJson, string expectedInMessage)
    {
        string projectPath = CreateVersion6Project();
        string before = File.ReadAllText(projectPath);

        CliTestHelper result = Edit(projectPath, SetVersion(valueJson));

        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("Version");
        result.StandardError.ShouldContain(expectedInMessage);
        File.ReadAllText(projectPath).ShouldBe(before);
    }

    [Fact]
    public void Describe_AVariableTheProjectVersionHides_IsNotListed()
    {
        string projectPath = CreateVersion6Project();

        CliTestHelper result = CliTestHelper.Run("describe", projectPath, "NineSlice", "--json");

        result.ExitCode.ShouldBe(0, result.StandardError);
        using JsonDocument document = JsonDocument.Parse(result.StandardOutput);
        string[] names = document.RootElement.GetProperty("variables").EnumerateArray()
            .Select(item => item.GetProperty("name").GetString()!).ToArray();
        names.ShouldContain("CustomFrameTextureCoordinateWidth");
        names.ShouldNotContain("CustomFrameTextureCoordinateLeft");
    }

    [Fact]
    public void Edit_SetVariable_AVariableTheProjectVersionHides_SaysWhichVersionAddsIt()
    {
        string projectPath = CreateVersion6Project();

        CliTestHelper result = Edit(projectPath, SetPerSideLeft);

        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("version 9");
        result.StandardError.ShouldContain("setProjectProperty");
    }
}
