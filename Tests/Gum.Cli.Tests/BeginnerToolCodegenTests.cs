using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// What a beginner does after adding a Gum project to an existing MonoGame game: names things the way
/// people name things, turns on code generation, generates, edits in the tool and generates again.
/// Each test builds the game folder the tool would leave (<c>MyGame.csproj</c> and
/// <c>Content/GumProject/</c>), runs <c>gumcli codegen</c> and compiles the output against the real
/// MonoGame runtime, so a generated class that does not build fails here instead of in the game.
/// </summary>
public class BeginnerToolCodegenTests : GeneratedGameFolderTestBase
{
    #region Naming

    [Theory]
    [InlineData("Main Menu")]
    [InlineData("2PlayerScreen")]
    [InlineData("event")]
    [InlineData("MyGame")]
    [InlineData("Screen")]
    public void Codegen_ScreenNamedTheWayABeginnerNamesIt_GeneratesCompilableClass(string screenName)
    {
        string gumx = CreateGame();
        EditProject(gumx, project => AddScreen(project, screenName, ("Title", "Text")));

        Codegen(gumx).ExitCode.ShouldBe(0);

        Compile().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Score Panel")]
    [InlineData("3DView")]
    [InlineData("object")]
    [InlineData("Menus/Main Menu")]
    [InlineData("Menus/2Player")]
    public void Codegen_ComponentNamedTheWayABeginnerNamesIt_GeneratesCompilableClass(string componentName)
    {
        string gumx = CreateGame();
        EditProject(gumx, project =>
        {
            AddComponent(project, componentName, "Container", ("Title", "Text"));
            AddScreen(project, "Hud", ("PanelInstance", componentName));
        });

        Codegen(gumx).ExitCode.ShouldBe(0);

        Compile().ShouldBeEmpty();
    }

    [Fact]
    public void Codegen_InstancesNamedLikeMembersOfTheFormsBaseClass_GeneratesCompilableClass()
    {
        // The tool rejects names of standard variables (Width, Visible, Parent, Name); these it accepts.
        string gumx = CreateGame();
        EditProject(gumx, project => AddComponent(project, "Header", "Container",
            ("Visual", "Container"), ("IsEnabled", "Text"), ("IsFocused", "Text"), ("Dispose", "Text"),
            ("ToString", "Text"), ("GetHashCode", "Text"), ("Tag", "Text"), ("Children", "Container")));

        Codegen(gumx).ExitCode.ShouldBe(0);

        Compile().ShouldBeEmpty();
    }

    [Fact]
    public void Codegen_ScreenAndComponentShareAName_InstanceOfTheComponentGetsTheComponentType()
    {
        string gumx = CreateGame();
        EditProject(gumx, project =>
        {
            AddComponent(project, "Inventory", "Container", ("Slot", "Text"));
            AddScreen(project, "Inventory", ("InventoryInstance", "Inventory"));
        });

        Codegen(gumx).ExitCode.ShouldBe(0);

        Compile().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Button")]
    [InlineData("Label")]
    [InlineData("TextBox")]
    public void Codegen_ComponentNamedLikeAFormsControl_InstanceOfItCompiles(string componentName)
    {
        string gumx = CreateGame();
        EditProject(gumx, project =>
        {
            AddComponent(project, componentName, "Container", ("Caption", "Text"));
            AddScreen(project, "Menu", ("First", componentName), ("Second", "Text"));
        });

        Codegen(gumx).ExitCode.ShouldBe(0);

        Compile().ShouldBeEmpty();
    }

    // An instance stores only its type's name, so a Component named after a Standard element could not be told apart
    // from the Standard. Adding or renaming one is refused with a message that says to choose a different name.
    [Theory]
    [InlineData("addComponent", "Text")]
    [InlineData("addComponent", "sprite")]
    [InlineData("renameElement", "Container")]
    public void Edit_ComponentNamedLikeAStandardElement_IsRefusedWithAHintToChooseAnotherName(string op, string componentName)
    {
        string gumx = CreateGame();
        string operations = Path.Combine(TempDirectory, "ops.json");
        string operation = op == "addComponent"
            ? $$"""{ "op": "addComponent", "name": "{{componentName}}" }"""
            : $$"""{ "op": "addComponent", "name": "Card" }, { "op": "renameElement", "name": "Card", "newName": "{{componentName}}" }""";
        File.WriteAllText(operations, $$"""{ "version": 1, "operations": [ {{operation}} ] }""");

        CliTestHelper result = CliTestHelper.Run("edit", gumx, operations);

        result.ExitCode.ShouldNotBe(0);
        result.StandardError.ShouldContain("standard element named", Case.Insensitive);
        result.StandardError.ShouldContain("Choose a different name");
    }

    [Fact]
    public void Codegen_StateNamedLikeAnInstance_GeneratesCompilableClass()
    {
        string gumx = CreateGame();
        EditProject(gumx, project =>
        {
            ComponentSave component = AddComponent(project, "Card", "Container", ("Label", "Text"), ("Icon", "Sprite"));
            AddCategory(component, "Mode", "Label", "Icon", "Default2");
        });

        Codegen(gumx).ExitCode.ShouldBe(0);

        Compile().ShouldBeEmpty();
    }

    #endregion

    #region Empty and minimal elements

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Codegen_EmptyScreenAndComponentWithNoChildren_GenerateCompilableClasses(int instantiationType)
    {
        string gumx = CreateGame(instantiationType: instantiationType);
        EditProject(gumx, project =>
        {
            AddScreen(project, "Blank");
            AddComponent(project, "Spacer", "Container");
        });

        Codegen(gumx).ExitCode.ShouldBe(0);

        Compile().ShouldBeEmpty();
        File.Exists(Path.Combine(TempDirectory, "Screens", "Blank.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(TempDirectory, "Components", "Spacer.Generated.cs")).ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Codegen_ElementInASubfolderWithStates_GeneratesCompilableClassInTheFolderNamespace(int instantiationType)
    {
        string gumx = CreateGame(instantiationType: instantiationType);
        EditProject(gumx, project =>
        {
            ComponentSave panel = AddComponent(project, "Menus/Panel", "Container", ("Title", "Text"));
            AddCategory(panel, "Size", "Small", "Big");
            AddScreen(project, "Menus/Pause", ("PanelInstance", "Menus/Panel"));
        });

        Codegen(gumx).ExitCode.ShouldBe(0);

        Compile().ShouldBeEmpty();
        File.ReadAllText(Path.Combine(TempDirectory, "Components", "Menus", "Panel.Generated.cs"))
            .ShouldContain("namespace MyGame.Components.Menus");
        File.ReadAllText(Path.Combine(TempDirectory, "Screens", "Menus", "Pause.Generated.cs"))
            .ShouldContain("namespace MyGame.Screens.Menus");
    }

    #endregion

    #region Regenerating

    [Fact]
    public void Codegen_RunTwice_RewritesNoGeneratedFileAndNeverTouchesTheHandWrittenHalf()
    {
        string gumx = CreateGame();
        EditProject(gumx, project => AddScreen(project, "MainMenu", ("PlayText", "Text")));
        Codegen(gumx).ExitCode.ShouldBe(0);
        string custom = Path.Combine(TempDirectory, "Screens", "MainMenu.cs");
        File.WriteAllText(custom, "namespace MyGame.Screens\n{\n    partial class MainMenu\n    {\n        partial void CustomInitialize()\n        {\n            System.Console.WriteLine(\"mine\");\n        }\n    }\n}\n");
        Dictionary<string, byte[]> before = Snapshot(TempDirectory);

        CliTestHelper second = Codegen(gumx);

        second.ExitCode.ShouldBe(0);
        Dictionary<string, byte[]> after = Snapshot(TempDirectory);
        after.Keys.OrderBy(key => key).ShouldBe(before.Keys.OrderBy(key => key));
        foreach (string path in before.Keys)
        {
            after[path].ShouldBe(before[path], $"{path} changed on the second run");
        }
        Compile().ShouldBeEmpty();
    }

    [Fact]
    public void Codegen_AfterAddingAnInstance_GeneratedFileHasItAndTheHandWrittenHalfIsUntouched()
    {
        string gumx = CreateGame();
        EditProject(gumx, project => AddScreen(project, "MainMenu", ("PlayText", "Text")));
        Codegen(gumx).ExitCode.ShouldBe(0);
        string custom = Path.Combine(TempDirectory, "Screens", "MainMenu.cs");
        string handWritten = "namespace MyGame.Screens\n{\n    partial class MainMenu\n    {\n        partial void CustomInitialize()\n        {\n            var x = PlayText;\n        }\n    }\n}\n";
        File.WriteAllText(custom, handWritten);

        EditProject(gumx, project => project.GetScreenSave("MainMenu")!.Instances.Add(
            new InstanceSave { Name = "QuitText", BaseType = "Text", ParentContainer = project.GetScreenSave("MainMenu")! }));
        Codegen(gumx).ExitCode.ShouldBe(0);

        File.ReadAllText(Path.Combine(TempDirectory, "Screens", "MainMenu.Generated.cs")).ShouldContain("QuitText");
        File.ReadAllText(custom).ShouldBe(handWritten);
        Compile().ShouldBeEmpty();
    }

    [Fact]
    public void Codegen_AfterRenamingAnInstance_GeneratedFileUsesTheNewNameOnly()
    {
        string gumx = CreateGame();
        EditProject(gumx, project => AddScreen(project, "MainMenu", ("ButtonInstance", "Text")));
        Codegen(gumx).ExitCode.ShouldBe(0);

        EditProject(gumx, project =>
        {
            InstanceSave instance = project.GetScreenSave("MainMenu")!.Instances.Single();
            instance.Name = "PlayButton";
        });
        Codegen(gumx).ExitCode.ShouldBe(0);

        string generated = File.ReadAllText(Path.Combine(TempDirectory, "Screens", "MainMenu.Generated.cs"));
        generated.ShouldContain("PlayButton");
        generated.ShouldNotContain("ButtonInstance");
        Compile().ShouldBeEmpty();
    }

    [Fact]
    public void Codegen_AfterRenamingAnElementInTheTool_NewClassIsGeneratedAndTheGameStillBuilds()
    {
        string gumx = CreateGame();
        EditProject(gumx, project => AddComponent(project, "ScorePanel", "Container", ("Value", "Text")));
        Codegen(gumx).ExitCode.ShouldBe(0);

        RenameComponent(gumx, "ScorePanel", "ScoreBox");
        CliTestHelper second = Codegen(gumx);

        second.ExitCode.ShouldBe(0, second.StandardError);
        File.Exists(Path.Combine(TempDirectory, "Components", "ScoreBox.Generated.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(TempDirectory, "Components", "ScoreBox.cs")).ShouldBeTrue();
        Compile().ShouldBeEmpty("the stale ScorePanel files are still in the game and must not stop it from building");
    }

    [Fact]
    public void Codegen_AfterRenamingAnElementWithPrune_DeletesTheStaleGeneratedFileAndUntouchedStub_AndTheGameBuilds()
    {
        string gumx = CreateGame();
        EditProject(gumx, project => AddComponent(project, "ScorePanel", "Container", ("Value", "Text")));
        Codegen(gumx).ExitCode.ShouldBe(0);

        RenameComponent(gumx, "ScorePanel", "ScoreBox");
        CliTestHelper pruned = Codegen(gumx, "--prune");

        pruned.ExitCode.ShouldBe(0, pruned.StandardError);
        File.Exists(Path.Combine(TempDirectory, "Components", "ScorePanel.Generated.cs")).ShouldBeFalse();
        File.Exists(Path.Combine(TempDirectory, "Components", "ScorePanel.cs")).ShouldBeFalse(
            "the untouched stub alone fails the build with CS0759 and holds nothing to lose");
        File.Exists(Path.Combine(TempDirectory, "Components", "ScoreBox.cs")).ShouldBeTrue();
        Compile().ShouldBeEmpty();
    }

    [Fact]
    public void Codegen_AfterDeletingAVariableTheCustomCodeUsedNothingFrom_StillBuilds()
    {
        string gumx = CreateGame();
        EditProject(gumx, project =>
        {
            ComponentSave component = AddComponent(project, "Card", "Container", ("Title", "Text"));
            component.DefaultState!.Variables.Add(new VariableSave { Name = "Title.Width", Type = "float", Value = 80f, SetsValue = true });
        });
        Codegen(gumx).ExitCode.ShouldBe(0);

        EditProject(gumx, project => project.GetComponentSave("Card")!.DefaultState!.Variables.RemoveAll(variable => variable.Name == "Title.Width"));
        Codegen(gumx).ExitCode.ShouldBe(0);

        File.ReadAllText(Path.Combine(TempDirectory, "Components", "Card.Generated.cs")).ShouldNotContain("Width = 80");
        Compile().ShouldBeEmpty();
    }

    [Fact]
    public void Codegen_HandWrittenHalfStillUsesARenamedInstance_BuildFailsOnTheOldName()
    {
        string gumx = CreateGame();
        EditProject(gumx, project => AddScreen(project, "MainMenu", ("ButtonInstance", "Text")));
        Codegen(gumx).ExitCode.ShouldBe(0);
        File.WriteAllText(Path.Combine(TempDirectory, "Screens", "MainMenu.cs"),
            "namespace MyGame.Screens\n{\n    partial class MainMenu\n    {\n        partial void CustomInitialize()\n        {\n            var text = ButtonInstance;\n        }\n    }\n}\n");
        EditProject(gumx, project => project.GetScreenSave("MainMenu")!.Instances.Single().Name = "PlayButton");
        Codegen(gumx).ExitCode.ShouldBe(0);

        List<string> errors = Compile();

        errors.Count.ShouldBe(1, string.Join("\n", errors));
        errors[0].ShouldContain("ButtonInstance", Case.Sensitive, "the error names the instance the beginner renamed");
    }

    #endregion

    #region Paths and files

    [Fact]
    public void Codegen_GumProjectFolderWithASpace_WritesCodeNextToTheGameProject()
    {
        string gumx = CreateGame(projectFolder: "Gum Project");
        EditProject(gumx, project => AddScreen(project, "MainMenu", ("PlayText", "Text")));

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        File.Exists(Path.Combine(TempDirectory, "Screens", "MainMenu.Generated.cs")).ShouldBeTrue();
        Compile().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("GeneratedCodeFolder", "Gum\\Generated", "Gum/Generated/Screens/MainMenu.Generated.cs")]
    [InlineData("CustomCodeFolder", "Gum\\Mine", "Gum/Mine/Screens/MainMenu.cs")]
    [InlineData("GeneratedCodeFolderPrefix", "Gum\\", "Gum/Screens/MainMenu.Generated.cs")]
    public void Codegen_FolderSettingSavedWithWindowsBackslashes_WritesIntoTheNestedFolder(string setting, string value, string expectedFile)
    {
        string gumx = CreateGame();
        EditProject(gumx, project => AddScreen(project, "MainMenu", ("PlayText", "Text")));
        SetCodeSetting(gumx, setting, value);

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        File.Exists(Path.Combine(TempDirectory, expectedFile.Replace('/', Path.DirectorySeparatorChar)))
            .ShouldBeTrue($"{setting} = {value}; files: {string.Join(", ", Directory.GetFiles(TempDirectory, "MainMenu*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(TempDirectory, path)))}");
    }

    [Fact]
    public void Codegen_CodeProjectRootSavedWithBackslashes_WritesCodeNextToTheGameProject()
    {
        string gumx = CreateGame();
        EditProject(gumx, project => AddScreen(project, "MainMenu", ("PlayText", "Text")));
        SetCodeSetting(gumx, "CodeProjectRoot", "..\\..\\");

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        File.Exists(Path.Combine(TempDirectory, "Screens", "MainMenu.Generated.cs")).ShouldBeTrue();
    }

    [Fact]
    public void Codegen_CodeProjectRootSavedAsAnAbsolutePath_WritesThereAndNotUnderTheGumProject()
    {
        string gumx = CreateGame();
        EditProject(gumx, project => AddScreen(project, "MainMenu", ("PlayText", "Text")));
        SetCodeSetting(gumx, "CodeProjectRoot", TempDirectory.Replace('\\', '/') + "/");

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        File.Exists(Path.Combine(TempDirectory, "Screens", "MainMenu.Generated.cs")).ShouldBeTrue();
    }

    [Fact]
    public void Resave_ProjectWithCodeSettings_KeepsTheSettingsFileByteForByte()
    {
        string gumx = CreateGame();
        SetCodeSetting(gumx, "GeneratedCodeFolder", "Gum/Generated");
        string settings = Path.Combine(Path.GetDirectoryName(gumx)!, "ProjectCodeSettings.codsj");
        byte[] before = File.ReadAllBytes(settings);

        CliTestHelper.Run("resave", gumx).ExitCode.ShouldBe(0);

        File.ReadAllBytes(settings).ShouldBe(before);
    }

    #endregion

    #region Forms template

    [Fact]
    public void Codegen_FormsTemplateWithABeginnersScreenAndDerivedComponent_BuildsInBothInstantiationModes()
    {
        string gumx = CreateGame(template: "forms");
        EditProject(gumx, project =>
        {
            ComponentSave derived = AddComponent(project, "Controls/ButtonBig", "Controls/ButtonStandard");
            derived.DefaultState!.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 300f, SetsValue = true });
            ComponentSave panel = AddComponent(project, "Controls/StartPanel", "Container",
                ("StartButton", "Controls/ButtonStandard"), ("NameBox", "Controls/TextBox"), ("Hint", "Text"), ("Big", "Controls/ButtonBig"));
            AddCategory(panel, "Look", "Plain", "Fancy");
            AddScreen(project, "MainMenu", ("StartPanelInstance", "Controls/StartPanel"), ("QuitButton", "Controls/ButtonStandard"));
        });

        foreach (int instantiationType in new[] { 1, 0 })
        {
            SetCodeSetting(gumx, "ObjectInstantiationType", instantiationType.ToString());
            CliTestHelper result = Codegen(gumx);
            result.ExitCode.ShouldBe(0, result.StandardError);
            Compile().ShouldBeEmpty($"ObjectInstantiationType {instantiationType}");
        }
        File.ReadAllText(Path.Combine(TempDirectory, "Components", "Controls", "ButtonBig.Generated.cs"))
            .ShouldContain("ButtonBig");
    }

    // Inside namespace Gum.*, a name like RenderingLibrary.SystemManagers binds to Gum.RenderingLibrary first (#8647).
    [Fact]
    public void Codegen_RootNamespaceStartingWithGum_BuildsInBothInstantiationModes()
    {
        string gumx = CreateGame(template: "forms");
        SetCodeSetting(gumx, "RootNamespace", "Gum.ByName.Benchmarks");
        EditProject(gumx, project =>
        {
            AddComponent(project, "Controls/StartPanel", "Container", ("StartButton", "Controls/ButtonStandard"), ("Hint", "Text"));
            AddScreen(project, "MainMenu", ("StartPanelInstance", "Controls/StartPanel"));
        });

        foreach (int instantiationType in new[] { 1, 0 })
        {
            SetCodeSetting(gumx, "ObjectInstantiationType", instantiationType.ToString());
            CliTestHelper result = Codegen(gumx);
            result.ExitCode.ShouldBe(0, result.StandardError);
            Compile().ShouldBeEmpty($"ObjectInstantiationType {instantiationType}");
        }
    }

    [Fact]
    public void AddForms_RunTwiceOnAnEmptyProject_SecondRunAddsNothingAndStillExitsZero()
    {
        string gumx = CreateGame(template: "empty");
        CliTestHelper.Run("add-forms", gumx).ExitCode.ShouldBe(0);
        Dictionary<string, byte[]> before = Snapshot(Path.GetDirectoryName(gumx)!);

        CliTestHelper second = CliTestHelper.Run("add-forms", gumx);

        second.ExitCode.ShouldBe(0, second.StandardError);
        second.StandardOutput.ShouldContain("0 component(s)");
        Snapshot(Path.GetDirectoryName(gumx)!).Keys.OrderBy(key => key).ShouldBe(before.Keys.OrderBy(key => key));
    }

    [Fact]
    public void AddForms_ProjectWithABeginnersOwnButtonComponent_KeepsTheirComponentUntouched()
    {
        string gumx = CreateGame(template: "empty");
        EditProject(gumx, project => AddComponent(project, "Controls/ButtonStandard", "Container", ("Mine", "Text")));
        string theirs = Path.Combine(Path.GetDirectoryName(gumx)!, "Components", "Controls", "ButtonStandard.gucx");
        byte[] before = File.ReadAllBytes(theirs);

        CliTestHelper result = CliTestHelper.Run("add-forms", gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        File.ReadAllBytes(theirs).ShouldBe(before);
    }

    [Fact]
    public void Check_FormsProjectAfterAddingABeginnersScreen_ReportsNoErrors()
    {
        string gumx = CreateGame(template: "forms");
        EditProject(gumx, project => AddScreen(project, "MainMenu", ("StartButton", "Controls/ButtonStandard"), ("NameBox", "Controls/TextBox")));

        CliTestHelper result = CliTestHelper.Run("check", gumx);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }

    #endregion
}
