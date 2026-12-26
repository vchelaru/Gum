using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Shouldly;
using SkiaSharp;

namespace Gum.Cli.Tests;

/// <summary>
/// What the tool also does when a file, a font or a texture address is set, which <c>gumcli edit</c> does too.
/// </summary>
public class EditFollowingValuesTests : BaseTestClass
{
    private static readonly string[] Coordinates = { "TextureLeft", "TextureTop", "TextureWidth", "TextureHeight" };

    private string CreateProject()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        string folder = Path.GetDirectoryName(projectPath)!;
        using (SKBitmap bitmap = new SKBitmap(48, 20))
        using (SKData png = bitmap.Encode(SKEncodedImageFormat.Png, 100))
        {
            File.WriteAllBytes(Path.Combine(folder, "Hero.png"), png.ToArray());
        }
        File.WriteAllText(Path.Combine(folder, "Walk.achx"),
            "<AnimationChainArraySave><AnimationChain><Name>Walk</Name></AnimationChain></AnimationChainArraySave>");
        Edit(projectPath, """
            { "op": "addScreen", "name": "Menu" },
            { "op": "addInstance", "element": "Menu", "name": "Pic", "type": "Sprite" },
            { "op": "addInstance", "element": "Menu", "name": "Label", "type": "Text" },
            { "op": "addCategory", "element": "Menu", "name": "Mood" },
            { "op": "addState", "element": "Menu", "category": "Mood", "name": "Happy" },
            { "op": "addState", "element": "Menu", "category": "Mood", "name": "Sad" }
            """);
        return projectPath;
    }

    private CliTestHelper Edit(string projectPath, string operations, int expectedExitCode = 0)
    {
        string operationsPath = Path.Combine(TempDirectory, "operations.json");
        File.WriteAllText(operationsPath, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, operationsPath);
        result.ExitCode.ShouldBe(expectedExitCode, result.StandardOutput + result.StandardError);
        return result;
    }

    private static ScreenSave LoadMenu(string projectPath)
    {
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ObjectFinder.Self.GumProjectSave = project;
        return project.Screens.Single(item => item.Name == "Menu");
    }

    private static object?[] GetCoordinates(StateSave state) =>
        Coordinates.Select(name => state.GetVariableSave("Pic." + name)?.Value).ToArray();

    [Fact]
    public void SourceFile_AnimationChain_SetsTheTextureAddressToCustom()
    {
        string projectPath = CreateProject();

        CliTestHelper result = Edit(projectPath, """
            { "op": "setVariable", "element": "Menu", "category": "Mood", "state": "Happy", "name": "Pic.SourceFile", "value": "Walk.achx" }
            """);

        StateSaveCategory mood = LoadMenu(projectPath).Categories.Single(item => item.Name == "Mood");
        mood.States.Single(item => item.Name == "Happy").GetValue("Pic.TextureAddress").ShouldBe(TextureAddress.Custom);
        mood.States.Single(item => item.Name == "Sad").GetValue("Pic.TextureAddress").ShouldBe(TextureAddress.EntireTexture);
        result.StandardOutput.ShouldContain("Menu [Mood/Happy]: Pic.SourceFile = Walk.achx also set TextureAddress = Custom");
    }

    [Fact]
    public void SourceFile_BehindAnExposedName_SetsTheExposedTextureAddress()
    {
        string projectPath = CreateProject();

        Edit(projectPath, """
            { "op": "addComponent", "name": "Card" },
            { "op": "addInstance", "element": "Card", "name": "Art", "type": "Sprite" },
            { "op": "exposeVariable", "element": "Card", "instance": "Art", "variable": "SourceFile", "name": "File" },
            { "op": "exposeVariable", "element": "Card", "instance": "Art", "variable": "TextureAddress", "name": "Address" },
            { "op": "addInstance", "element": "Menu", "name": "Main", "type": "Card" },
            { "op": "setVariable", "element": "Menu", "name": "Main.File", "value": "Walk.achx" }
            """);

        LoadMenu(projectPath).DefaultState!.GetValue("Main.Address").ShouldBe(TextureAddress.Custom);
    }

    [Fact]
    public void TextureAddress_Custom_StartsWithTheWholeTexture()
    {
        string projectPath = CreateProject();

        CliTestHelper result = Edit(projectPath, """
            { "op": "setVariable", "element": "Menu", "name": "Pic.SourceFile", "value": "Hero.png" },
            { "op": "setVariable", "element": "Menu", "name": "Pic.TextureAddress", "value": "Custom" }
            """);

        GetCoordinates(LoadMenu(projectPath).DefaultState!).ShouldBe(new object?[] { 0, 0, 48, 20 });
        result.StandardOutput.ShouldContain(
            "Menu: Pic.TextureAddress = Custom also set TextureTop = 0, TextureLeft = 0, TextureWidth = 48, TextureHeight = 20");
    }

    // The coordinates come first here, and must not be replaced by the ones that follow from the address.
    [Fact]
    public void TextureAddress_Custom_KeepsTheCoordinatesOfTheSameOperation()
    {
        string projectPath = CreateProject();

        Edit(projectPath, """
            { "op": "setVariables", "element": "Menu", "instance": "Pic",
              "values": { "TextureLeft": 8, "TextureWidth": 16, "TextureAddress": "Custom", "SourceFile": "Hero.png" } }
            """);

        GetCoordinates(LoadMenu(projectPath).DefaultState!).ShouldBe(new object?[] { 8, 0, 16, 20 });
    }

    [Fact]
    public void TextureAddress_CustomInTheValuesOfCopyInstance_GivesTheCopyItsCoordinates()
    {
        string projectPath = CreateProject();

        Edit(projectPath, """
            { "op": "setVariable", "element": "Menu", "name": "Pic.SourceFile", "value": "Hero.png" },
            { "op": "copyInstance", "element": "Menu", "instance": "Pic", "newName": "Copy", "values": { "TextureAddress": "Custom" } }
            """);

        StateSave state = LoadMenu(projectPath).DefaultState!;
        Coordinates.Select(name => state.GetVariableSave("Copy." + name)?.Value).ShouldBe(new object?[] { 0, 0, 48, 20 });
        GetCoordinates(state).ShouldAllBe(value => value == null);
    }

    [Fact]
    public void TextureAddress_EntireTexture_SetsNoCoordinates()
    {
        string projectPath = CreateProject();

        Edit(projectPath, """
            { "op": "setVariables", "element": "Menu", "instance": "Pic", "values": { "SourceFile": "Hero.png", "TextureAddress": "EntireTexture" } }
            """);

        GetCoordinates(LoadMenu(projectPath).DefaultState!).ShouldBe(new object?[] { null, null, null, null });
    }

    [Theory]
    [InlineData("Notes.txt", "The extension txt is not supported. Use one of: png, ")]
    [InlineData("Walk.lottie", "Please use a .json Lottie file instead.")]
    public void SourceFile_OfAnUnsupportedType_IsRefused(string file, string expected)
    {
        string projectPath = CreateProject();
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(projectPath)!, file), "text");

        CliTestHelper result = Edit(projectPath,
            $$"""{ "op": "setVariable", "element": "Menu", "name": "Pic.SourceFile", "value": "{{file}}" }""", expectedExitCode: 1);

        result.StandardError.ShouldContain($"\"Pic.SourceFile\" cannot be \"{file}\". ");
        result.StandardError.ShouldContain(expected);
        LoadMenu(projectPath).DefaultState!.GetVariableSave("Pic.SourceFile").ShouldBeNull();
    }

    [Fact]
    public void Font_GivenAsAFullPath_IsStoredRelativeToTheProject()
    {
        string projectPath = CreateProject();
        string fontPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "Fonts", "My Font.ttf");
        Directory.CreateDirectory(Path.GetDirectoryName(fontPath)!);
        File.WriteAllText(fontPath, "");

        Edit(projectPath, $$"""
            { "op": "setVariable", "element": "Menu", "name": "Label.Font", "value": {{System.Text.Json.JsonSerializer.Serialize(fontPath)}} }
            """);

        LoadMenu(projectPath).DefaultState!.GetValue("Label.Font").ShouldBe("Fonts/My Font.ttf");
    }
}
