using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// An element's own Namespace setting (its .codsj) applies to that element's class only. Every reference
/// to another element (instance types, base types, usings, state enums) must use the referenced element's
/// own namespace, so the generated game still compiles (#9172).
/// </summary>
public class CodegenElementNamespaceTests : GeneratedGameFolderTestBase
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Codegen_ScreenWithItsOwnNamespaceContainingAFormsComponent_Compiles(int instantiationType)
    {
        string gumx = CreateGame(template: "forms", instantiationType: instantiationType);
        EditProject(gumx, project => AddScreen(project, "TitleScreen", ("StackPanelInstance", "Controls/StackPanel")));
        SetElementNamespace(gumx, "Screens/TitleScreen", "UI");

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        string generated = File.ReadAllText(Path.Combine(TempDirectory, "Screens", "TitleScreen.Generated.cs"));
        generated.ShouldContain("namespace UI");
        generated.ShouldNotContain("UI.StackPanel");
        Compile().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Codegen_FormsComponentsWithTheirOwnNamespaces_ScreenAndDerivedComponentCompile(int instantiationType)
    {
        string gumx = CreateGame(template: "forms", instantiationType: instantiationType);
        EditProject(gumx, project =>
        {
            AddComponent(project, "Cards/Card", "Container", ("Title", "Text"), ("Accept", "Controls/ButtonStandard"));
            AddComponent(project, "Cards/BigCard", "Cards/Card");
            AddScreen(project, "TitleScreen", ("CardInstance", "Cards/Card"), ("BigCardInstance", "Cards/BigCard"), ("Play", "Controls/ButtonStandard"));
        });
        SetElementNamespace(gumx, "Components/Cards/Card", "Widgets");
        SetElementNamespace(gumx, "Components/Cards/BigCard", "Widgets.Big");
        SetElementNamespace(gumx, "Components/Controls/ButtonStandard", "Theme");

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        Compile().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Codegen_PlainGumVisualsWithElementNamespaces_Compiles(int instantiationType)
    {
        string gumx = CreateGame(instantiationType: instantiationType);
        SetCodeSetting(gumx, "OutputLibrary", "4");
        EditProject(gumx, project =>
        {
            AddComponent(project, "Controls/Panel", "Container", ("Caption", "Text"));
            AddComponent(project, "Controls/BigPanel", "Controls/Panel");
            AddScreen(project, "TitleScreen", ("PanelInstance", "Controls/Panel"), ("BigPanelInstance", "Controls/BigPanel"));
        });
        SetElementNamespace(gumx, "Screens/TitleScreen", "UI");
        SetElementNamespace(gumx, "Components/Controls/Panel", "Widgets");

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        File.ReadAllText(Path.Combine(TempDirectory, "Screens", "TitleScreenRuntime.Generated.cs")).ShouldContain("namespace UI");
        Compile().ShouldBeEmpty();
    }

    [Fact]
    public void Codegen_BlockNamespacesWithElementNamespaces_Compiles()
    {
        string gumx = CreateGame(template: "forms", instantiationType: 0);
        string csproj = Path.Combine(TempDirectory, "MyGame.csproj");
        File.WriteAllText(csproj, File.ReadAllText(csproj).Replace("<RootNamespace>", "<LangVersion>9</LangVersion><RootNamespace>"));
        EditProject(gumx, project =>
        {
            AddComponent(project, "Cards/Card", "Container", ("Title", "Text"));
            AddScreen(project, "TitleScreen", ("CardInstance", "Cards/Card"), ("Stack", "Controls/StackPanel"));
        });
        SetElementNamespace(gumx, "Screens/TitleScreen", "UI");
        SetElementNamespace(gumx, "Components/Cards/Card", "Widgets");

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        File.ReadAllText(Path.Combine(TempDirectory, "Screens", "TitleScreen.Generated.cs")).ShouldNotContain("namespace UI;");
        File.ReadAllText(Path.Combine(TempDirectory, "Screens", "TitleScreen.cs")).ShouldNotContain("namespace UI;");
        Compile().ShouldBeEmpty();
    }

    [Fact]
    public void Codegen_ElementNamespacesWithFolderNamespacesOff_Compiles()
    {
        string gumx = CreateGame(template: "forms", instantiationType: 0);
        SetCodeSetting(gumx, "AppendFolderToNamespace", "false");
        EditProject(gumx, project =>
        {
            AddComponent(project, "Cards/Card", "Container", ("Title", "Text"));
            AddScreen(project, "Menus/TitleScreen", ("CardInstance", "Cards/Card"), ("Stack", "Controls/StackPanel"));
        });
        SetElementNamespace(gumx, "Screens/Menus/TitleScreen", "UI");

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        Compile().ShouldBeEmpty();
    }

    // FullyInCode only: FindByName leaves instance states to the loaded project.
    [Fact]
    public void Codegen_InstanceStateOfAComponentWithItsOwnNamespace_Compiles()
    {
        string gumx = CreateGame(template: "forms", instantiationType: 0);
        EditProject(gumx, project =>
        {
            ComponentSave card = AddComponent(project, "Cards/Card", "Container", ("Title", "Text"));
            AddCategory(card, "Size", "Small", "Big");
            ScreenSave screen = AddScreen(project, "TitleScreen", ("CardInstance", "Cards/Card"));
            screen.DefaultState!.Variables.Add(new VariableSave { Name = "CardInstance.SizeState", Type = "Size", Value = "Big", SetsValue = true });
        });
        SetElementNamespace(gumx, "Screens/TitleScreen", "UI");
        SetElementNamespace(gumx, "Components/Cards/Card", "Widgets");

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        File.ReadAllText(Path.Combine(TempDirectory, "Screens", "TitleScreen.Generated.cs")).ShouldContain("Widgets.Card.Size.Big");
        Compile().ShouldBeEmpty();
    }

    // Inside namespace MyGame.UI, a qualified UI.Cards.Card binds UI to MyGame.UI unless it starts with global::.
    [Fact]
    public void Codegen_ComponentNamespaceStartingLikeANamespaceInsideTheScreens_Compiles()
    {
        string gumx = CreateGame(template: "forms", instantiationType: 0);
        EditProject(gumx, project =>
        {
            AddComponent(project, "Cards/Card", "Container", ("Title", "Text"));
            AddScreen(project, "TitleScreen", ("CardInstance", "Cards/Card"));
        });
        SetElementNamespace(gumx, "Screens/TitleScreen", "MyGame.UI");
        SetElementNamespace(gumx, "Components/Cards/Card", "UI.Cards");

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        Compile().ShouldBeEmpty();
    }

    // With no root namespace, ComboBox's bare ListBox.SizingCategory bound to the inherited ComboBox.ListBox property (CS1061).
    [Fact]
    public void Codegen_DefaultFormsProjectWithNoRootNamespace_Compiles()
    {
        string gumx = CreateGame(template: "forms", instantiationType: 0);
        SetCodeSetting(gumx, "RootNamespace", "");

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        Compile().ShouldBeEmpty();
        File.ReadAllText(Path.Combine(TempDirectory, "Components", "Controls", "ComboBox.Generated.cs"))
            .ShouldContain("global::ListBox.SizingCategory.");
    }

    // The custom file is written once, so a later Namespace change leaves it declaring the old namespace (CS0759).
    [Fact]
    public void Codegen_AfterTheScreensNamespaceChanges_WarnsThatTheCustomFileStillDeclaresTheOldOne()
    {
        string gumx = CreateGame(template: "forms");
        EditProject(gumx, project => AddScreen(project, "TitleScreen", ("Stack", "Controls/StackPanel")));
        Codegen(gumx).ExitCode.ShouldBe(0);
        SetElementNamespace(gumx, "Screens/TitleScreen", "UI");

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        File.ReadAllText(Path.Combine(TempDirectory, "Screens", "TitleScreen.cs")).ShouldContain("namespace MyGame.Screens");
        File.ReadAllText(Path.Combine(TempDirectory, "Screens", "TitleScreen.Generated.cs")).ShouldContain("namespace UI");
        result.StandardError.ShouldContain(
            "warning: Screens/TitleScreen.cs declares namespace MyGame.Screens, but the generated code for \"TitleScreen\" is in namespace UI");
        result.StandardError.ShouldContain("Change the file's namespace to UI.");
    }

    [Fact]
    public void Codegen_CustomFileWithNoNamespace_WarnsThatItHasNoNamespaceDeclaration()
    {
        string gumx = CreateGame(template: "forms");
        EditProject(gumx, project => AddScreen(project, "TitleScreen"));
        Codegen(gumx).ExitCode.ShouldBe(0);
        string customFile = Path.Combine(TempDirectory, "Screens", "TitleScreen.cs");
        File.WriteAllText(customFile, "partial class TitleScreen\n{\n}\n");

        CliTestHelper result = Codegen(gumx);

        result.StandardError.ShouldContain(
            "warning: Screens/TitleScreen.cs has no namespace declaration, but the generated code for \"TitleScreen\" is in namespace MyGame.Screens");
    }

    // Which namespace applies depends on the build's symbols, so codegen cannot tell and says nothing.
    [Fact]
    public void Codegen_CustomFileWithNamespacesInsideAnIf_WarnsNothing()
    {
        string gumx = CreateGame(template: "forms");
        EditProject(gumx, project => AddScreen(project, "TitleScreen"));
        Codegen(gumx).ExitCode.ShouldBe(0);
        string customFile = Path.Combine(TempDirectory, "Screens", "TitleScreen.cs");
        File.WriteAllText(customFile, "#if X\nnamespace Old.Ns;\n#else\nnamespace MyGame.Screens;\n#endif\n\npartial class TitleScreen\n{\n}\n");

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardError.ShouldNotContain("TitleScreen.cs");
    }

    // A default namespace, a folder namespace (Controls/...) and an element's own namespace all match their
    // custom files when nothing changed between runs.
    [Fact]
    public void Codegen_RunAgainWithNoChange_WarnsAboutNoCustomFile()
    {
        string gumx = CreateGame(template: "forms");
        EditProject(gumx, project =>
        {
            AddScreen(project, "TitleScreen", ("Stack", "Controls/StackPanel"));
            AddScreen(project, "Menus/OptionsScreen");
        });
        SetElementNamespace(gumx, "Screens/Menus/OptionsScreen", "UI");
        Codegen(gumx).StandardError.ShouldNotContain("declares namespace");

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardError.ShouldNotContain("declares namespace");
    }

    // The user's fix for the warning (the custom file's namespace line) makes the game compile and silences it.
    [Fact]
    public void Codegen_AfterTheCustomFileIsMovedToTheNewNamespace_WarnsNothingAndCompiles()
    {
        string gumx = CreateGame(template: "forms");
        EditProject(gumx, project => AddScreen(project, "TitleScreen", ("Stack", "Controls/StackPanel")));
        Codegen(gumx).ExitCode.ShouldBe(0);
        SetElementNamespace(gumx, "Screens/TitleScreen", "UI");
        string customFile = Path.Combine(TempDirectory, "Screens", "TitleScreen.cs");
        File.WriteAllText(customFile, File.ReadAllText(customFile).Replace("namespace MyGame.Screens", "namespace UI"));

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardError.ShouldNotContain("declares namespace");
        Compile().ShouldBeEmpty();
    }
}
