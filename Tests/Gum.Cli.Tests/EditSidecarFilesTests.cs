using Gum.DataTypes;
using Gum.StateAnimation.SaveClasses;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>What <c>gumcli edit</c> does with an element's animation file and code settings when the element or its instances go away.</summary>
public class EditSidecarFilesTests : BaseTestClass
{
    private const string PopupWithAnimation = """
        { "op": "addComponent", "name": "Popup" },
        { "op": "addState", "element": "Popup", "name": "Pressed" },
        { "op": "addAnimation", "element": "Popup", "name": "Press" },
        { "op": "addKeyframe", "element": "Popup", "animation": "Press", "state": "Pressed", "time": 0 }
        """;

    private string CreateProject(string projectFile = "MyProject.gumx")
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", projectFile);
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(projectPath, PopupWithAnimation);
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

    private static string FileOf(string projectPath, string relativePath) => Path.Combine(Path.GetDirectoryName(projectPath)!, relativePath);

    [Theory]
    [InlineData("MyProject.gumx", "ganx")]
    [InlineData("MyProject.gumj", "ganj")]
    public void RemoveComponent_DeletesItsAnimationsAndCodeSettings(string projectFile, string extension)
    {
        string projectPath = CreateProject(projectFile);
        string animations = FileOf(projectPath, $"Components/PopupAnimations.{extension}");
        string codeSettings = FileOf(projectPath, "Components/Popup.codsj");
        File.WriteAllText(codeSettings, "{ \"GenerationBehavior\": 2 }");
        File.Exists(animations).ShouldBeTrue();

        Edit(projectPath, """{ "op": "removeComponent", "name": "Popup" }""");

        File.Exists(animations).ShouldBeFalse();
        File.Exists(codeSettings).ShouldBeFalse();
    }

    [Fact]
    public void RemoveScreen_DeletesItsAnimations()
    {
        string projectPath = CreateProject();
        Edit(projectPath, PopupWithAnimation.Replace("addComponent", "addScreen").Replace("Popup", "Menu"));
        File.Exists(FileOf(projectPath, "Screens/MenuAnimations.ganx")).ShouldBeTrue();

        Edit(projectPath, """{ "op": "removeScreen", "name": "Menu" }""");

        File.Exists(FileOf(projectPath, "Screens/MenuAnimations.ganx")).ShouldBeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ComponentAddedWithARemovedOnesName_HasNoAnimations(bool inOneFile)
    {
        string projectPath = CreateProject();
        const string remove = """{ "op": "removeComponent", "name": "Popup" }""";
        const string add = """{ "op": "addComponent", "name": "Popup" }""";

        if (inOneFile)
        {
            Edit(projectPath, remove + "," + add);
        }
        else
        {
            Edit(projectPath, remove);
            Edit(projectPath, add);
        }

        File.Exists(FileOf(projectPath, "Components/PopupAnimations.ganx")).ShouldBeFalse();
        File.ReadAllText(FileOf(projectPath, "Components/Popup.gucx")).ShouldNotContain("PopupAnimations");
        CliTestHelper.Run("check", projectPath).ExitCode.ShouldBe(0);
    }

    [Fact]
    public void RemoveThenAnimateANewComponentOfThatName_WritesOnlyTheNewAnimation()
    {
        string projectPath = CreateProject();

        Edit(projectPath, """{ "op": "removeComponent", "name": "Popup" },""" + PopupWithAnimation.Replace("Press\"", "Tap\""));

        ElementAnimationsSave.Load(FileOf(projectPath, "Components/PopupAnimations.ganx")).Animations.Select(item => item.Name).ShouldBe(new[] { "Tap" });
    }

    [Fact]
    public void RemoveComponent_KeepsCodeSettingsOfFilesKeptByHand()
    {
        string projectPath = CreateProject();
        string codeSettings = FileOf(projectPath, "Components/Popup.codsj");
        File.WriteAllText(codeSettings, "{ \"GenerationBehavior\": 0 }");

        Edit(projectPath, """{ "op": "removeComponent", "name": "Popup" }""");

        File.Exists(codeSettings).ShouldBeTrue();
    }

    [Fact]
    public void DuplicateThenRemoveTheOriginal_KeepsTheCopysAnimationsAndCodeSettings()
    {
        string projectPath = CreateProject();
        File.WriteAllText(FileOf(projectPath, "Components/Popup.codsj"), "{ \"GenerationBehavior\": 2, \"Namespace\": \"Mine\" }");

        Edit(projectPath, """
            { "op": "duplicateComponent", "name": "Popup", "newName": "Dialog" },
            { "op": "removeComponent", "name": "Popup" }
            """);

        File.Exists(FileOf(projectPath, "Components/PopupAnimations.ganx")).ShouldBeFalse();
        File.Exists(FileOf(projectPath, "Components/Popup.codsj")).ShouldBeFalse();
        ElementAnimationsSave.Load(FileOf(projectPath, "Components/DialogAnimations.ganx")).Animations.Single().Name.ShouldBe("Press");
        File.ReadAllText(FileOf(projectPath, "Components/Dialog.codsj")).ShouldContain("Mine");
    }

    [Fact]
    public void RemoveThenRenameAnotherToThatName_MovesTheOthersAnimations()
    {
        string projectPath = CreateProject();
        Edit(projectPath, PopupWithAnimation.Replace("Popup", "Dialog").Replace("Press\"", "Tap\""));

        Edit(projectPath, """
            { "op": "removeComponent", "name": "Popup" },
            { "op": "renameElement", "name": "Dialog", "newName": "Popup" }
            """);

        ElementAnimationsSave.Load(FileOf(projectPath, "Components/PopupAnimations.ganx")).Animations.Single().Name.ShouldBe("Tap");
        File.Exists(FileOf(projectPath, "Components/DialogAnimations.ganx")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("Popup")]
    [InlineData("Dialog")]
    public void RenameThenAddAndRemove_DeletesOnlyTheRemovedElementsAnimations(string removed)
    {
        string projectPath = CreateProject();

        Edit(projectPath, $$"""
            { "op": "renameElement", "name": "Popup", "newName": "Dialog" },
            { "op": "addComponent", "name": "Popup" },
            { "op": "removeComponent", "name": "{{removed}}" }
            """);

        File.Exists(FileOf(projectPath, "Components/DialogAnimations.ganx")).ShouldBe(removed == "Popup");
        File.Exists(FileOf(projectPath, "Components/PopupAnimations.ganx")).ShouldBeFalse();
    }

    [Fact]
    public void RemoveComponent_WithUnreadableCodeSettings_KeepsThemAndWarns()
    {
        string projectPath = CreateProject();
        string codeSettings = FileOf(projectPath, "Components/Popup.codsj");
        File.WriteAllText(codeSettings, "<<<<<<<");

        CliTestHelper result = Edit(projectPath, """{ "op": "removeComponent", "name": "Popup" }""");

        File.Exists(codeSettings).ShouldBeTrue();
        result.StandardError.ShouldContain("The code settings of \"Popup\" were not deleted.");
    }

    [Theory]
    [InlineData("")]
    [InlineData(""", { "op": "addAnimation", "element": "Menu", "name": "Close" }""")]
    public void ExtractToComponent_RemovesTheKeyframesThatPlayAMovedInstance(string otherOperation)
    {
        string projectPath = CreateProject();
        Edit(projectPath, """
            { "op": "addScreen", "name": "Menu" },
            { "op": "addInstance", "element": "Menu", "name": "Panel", "type": "Container" },
            { "op": "addInstance", "element": "Menu", "name": "Inner", "type": "Popup", "parent": "Panel" },
            { "op": "addInstance", "element": "Menu", "name": "Outer", "type": "Popup" },
            { "op": "addAnimation", "element": "Menu", "name": "Open" }
            """);
        string animationPath = FileOf(projectPath, "Screens/MenuAnimations.ganx");
        ElementAnimationsSave animations = ElementAnimationsSave.Load(animationPath);
        animations.Animations.Single().Animations.Add(new AnimationReferenceSave { Name = "Inner.Press", Time = 0 });
        animations.Animations.Single().Animations.Add(new AnimationReferenceSave { Name = "Outer.Press", Time = 1 });
        animations.Save(animationPath);
        CliTestHelper.Run("check", projectPath).ExitCode.ShouldBe(0);

        CliTestHelper result = Edit(projectPath,
            """{ "op": "extractToComponent", "element": "Menu", "instance": "Panel", "name": "Card", "replace": true }""" + otherOperation);

        ElementAnimationsSave.Load(animationPath).Animations.Single(item => item.Name == "Open").Animations.Select(item => item.Name).ShouldBe(new[] { "Outer.Press" });
        result.StandardOutput.ShouldContain("animation Open plays Inner.Press");
        CliTestHelper.Run("check", projectPath).ExitCode.ShouldBe(0);
    }
}
