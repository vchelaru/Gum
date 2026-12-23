using System.Text.Json;
using Gum;
using Gum.Bundle;
using Gum.DataTypes;
using Gum.StateAnimation.SaveClasses;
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
    public void Edit_SetProjectPropertyVersion_OnJsonProjectFrom6ToNative_BackFillsEveryStandardAndLeavesOtherFilesAlone()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumj");
        CliTestHelper.Run("new", projectPath, "--template", "forms").ExitCode.ShouldBe(0);
        ProjectFiles.LowerToVersion6(projectPath);
        GumProjectSave lowered = GumProjectSave.Load(projectPath, out _)!;
        lowered.StandardElements.Single(element => element.Name == "Text").DefaultState
            .SetValue("LineHeightMultiplier", 0.9f, "float");
        lowered.Save(projectPath, saveElements: true);
        string directory = Path.GetDirectoryName(projectPath)!;
        Dictionary<string, byte[]> before = ProjectFiles.Read(directory);

        CliTestHelper result = Edit(projectPath, SetVersion(GumProjectSave.NativeVersion.ToString()));

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        // Read without the load's back-fill, so a variable only counts when the file holds it.
        GumProjectSave saved = GumProjectSave.Load(projectPath, out _)!;
        saved.Version.ShouldBe(GumProjectSave.NativeVersion);
        string[] missing = saved.StandardElements.SelectMany(standard => ProjectFiles.BuiltInVariables(standard)
            .Where(item => item.MinimumGumxVersion <= GumProjectSave.NativeVersion)
            .Where(item => standard.DefaultState.Variables.All(own => own.Name != item.Name))
            .Select(item => standard.Name + "." + item.Name)).ToArray();
        missing.ShouldBeEmpty();
        saved.StandardElements.ShouldContain(standard => standard.DefaultState.Variables.Any(item => item.Name == "ClipMode"));
        saved.StandardElements.ShouldContain(standard => standard.DefaultState.Variables.Any(item => item.Name == "ReversesChildren"));
        saved.StandardElements.Single(element => element.Name == "Text").DefaultState.GetValue("LineHeightMultiplier").ShouldBe(0.9f);
        string[] changed = ProjectFiles.ChangedSince(directory, before);
        changed.ShouldContain("MyProject.gumj");
        changed.Where(path => path != "MyProject.gumj" && !path.StartsWith("Standards/")).ShouldBeEmpty();
        changed.ShouldNotContain("Standards/Component.gutj");
        // The back-filled values are this release's too: the kept one is the only difference.
        using JsonDocument drift = JsonDocument.Parse(CliTestHelper.Run("diff-standards", projectPath, "--json").StandardOutput);
        drift.RootElement.GetProperty("differences").EnumerateArray()
            .Select(item => item.GetProperty("standard").GetString() + "." + item.GetProperty("variable").GetString())
            .ShouldBe(new[] { "Text.LineHeightMultiplier" });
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

    // A project as version 10 saved it: a component whose animations live in PopupAnimations.ganx beside it, found
    // by name, so the component does not list the file.
    private string CreateVersion10ProjectWithAnimatedComponent()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        GumProjectSave project = GumProjectSave.Load(projectPath, out _)!;
        project.Version = (int)GumProjectSave.GumxVersions.PolygonFillExpansion;
        project.Save(projectPath, saveElements: true);
        Edit(projectPath, "{ \"op\": \"addComponent\", \"name\": \"Popup\" }").ExitCode.ShouldBe(0);

        ElementAnimationsSave animations = new ElementAnimationsSave();
        animations.Animations.Add(new AnimationSave { Name = "FadeIn" });
        animations.Save(Path.Combine(TempDirectory, "MyProject", "Components", "PopupAnimations.ganx"));
        return projectPath;
    }

    // What a game sees: the saved project's listed animation files, loaded the way the runtime loads them.
    private static void ShouldListAndLoadPopupAnimations(string projectPath)
    {
        GumProjectSave saved = GumProjectSave.Load(projectPath, out _)!;
        saved.Version.ShouldBe(GumProjectSave.NativeVersion);
        saved.Components.Single(component => component.Name == "Popup").AnimationFiles
            .ShouldBe(new[] { "Components/PopupAnimations.ganx" });

        int loaded = GumAnimationLoader.LoadAnimationsFromProvider(saved,
            new LooseFileGumFileProvider(Path.GetDirectoryName(projectPath)!));

        loaded.ShouldBe(1);
        saved.ElementAnimations.Single().Animations.Single().Name.ShouldBe("FadeIn");
    }

    [Fact]
    public void Edit_SetProjectPropertyVersion_To11_ListsEachElementsAnimationFile()
    {
        string projectPath = CreateVersion10ProjectWithAnimatedComponent();

        CliTestHelper result = Edit(projectPath, SetVersion(GumProjectSave.NativeVersion.ToString()));

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        ShouldListAndLoadPopupAnimations(projectPath);
    }

    [Fact]
    public void Resave_AProjectWhoseVersionWasRaisedTo11ByHand_ListsEachElementsAnimationFile()
    {
        string projectPath = CreateVersion10ProjectWithAnimatedComponent();
        GumProjectSave handEdited = GumProjectSave.Load(projectPath, out _)!;
        handEdited.Version = GumProjectSave.NativeVersion;
        handEdited.Save(projectPath, saveElements: false);

        CliTestHelper result = CliTestHelper.Run("resave", projectPath);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        ShouldListAndLoadPopupAnimations(projectPath);
    }

    [Fact]
    public void Edit_SetProjectPropertyVersion_WarnsWhatItChanges_WithEveryName()
    {
        string projectPath = CreateVersion6Project();
        string[] addTexts = Enumerable.Range(1, 7).SelectMany(i => new[]
        {
            "{ \"op\": \"addInstance\", \"element\": \"MyScreen\", \"name\": \"Title" + i + "\", \"type\": \"Text\" }",
            "{ \"op\": \"setVariable\", \"element\": \"MyScreen\", \"name\": \"Title" + i + ".Text\", \"value\": \"[Wave]Hi[/Wave]\" }",
        }).ToArray();
        Edit(projectPath, addTexts).StandardError.ShouldNotContain("warning:");

        CliTestHelper result = Edit(projectPath, SetVersion("9"));

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        result.StandardError.ShouldContain("warning: These texts use [Wave], which will start animating: MyScreen.Title1");
        result.StandardError.ShouldContain("MyScreen.Title7");
        result.StandardError.ShouldContain("note: Gum can't check text set in your game's code.");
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
