using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Avalonia.Tests.Harness;
using Gum.Dialogs;
using Gum.Managers;
using Gum.Services;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// End-to-end scenarios on the Code tab (inventory area CODE): the preview, the settings grid and
/// Generate, driven through the head's own tab on a temp project, with the generated files read
/// back from disk. Assertions look for the declarations that decide whether the code compiles
/// (class, base type, namespace, members), not whole-file text.
/// </summary>
[Trait("Category", "EndToEnd")]
public class CodeGenScenarioTests
{
    [AvaloniaFact]
    [Trait("Feature", "CODE-001")]
    [Trait("Feature", "CODE-002")]
    [Trait("Feature", "CODE-004")]
    [Trait("Feature", "CODE-005")]
    [Trait("Feature", "CODE-006")]
    public void Generate_AfterSettingUpTheTab_WritesTheComponentsGeneratedAndCustomFiles()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = code.Project.AddComponent("Card");
        code.Project.AddInstance(card, "Title", "Text");
        code.Tree.SaveAll();
        code.Select(card);

        code.Preview.ShouldContain("partial class Card");
        File.Exists(code.CodeFile("Components/Card.Generated.cs")).ShouldBeFalse("nothing is written before a Code Project Root is set");

        code.SetUpManualGeneration();
        code.View.GenerateButton.IsEffectivelyVisible.ShouldBeTrue();
        code.ClickGenerate();

        string generated = File.ReadAllText(code.CodeFile("Components/Card.Generated.cs"));
        generated.ShouldContain("partial class Card : global::Gum.Forms.Controls.FrameworkElement");
        generated.ShouldContain("public TextRuntime Title");
        generated.ShouldContain("GetGraphicalUiElementByName(\"Title\")");
        string custom = File.ReadAllText(code.CodeFile("Components/Card.cs"));
        custom.ShouldContain("partial class Card");
        custom.ShouldContain("partial void CustomInitialize()");
        File.ReadAllText(Path.Combine(code.Project.ProjectFolder, "ProjectCodeSettings.codsj")).ShouldContain("\"CodeProjectRoot\": \"Code");
        code.Project.Dialogs.Messages.Last().ShouldContain("Card.Generated.cs");

        code.PickComboItem("Object Instantiation Type", "Fully in Code");
        // The Gum Forms files are left at paths SkiaSharp names differently, so the tool offers to
        // migrate them; this scenario is about generation, so it declines.
        code.Project.Dialogs.AnswerNextMessage(MessageDialogResult.Negative);
        int shown = code.Project.Dialogs.Messages.Count;
        code.PickComboItem("Output Library", "SkiaSharp (deprecated)");
        code.Tree.WaitUntil(() => code.Project.Dialogs.Messages.Count > shown, TimeSpan.FromSeconds(60), "the migration prompt");
        code.Preview.ShouldContain("partial class CardRuntime : global::Gum.GueDeriving.ContainerRuntime");
        code.ClickGenerate();

        generated = File.ReadAllText(code.CodeFile("Components/CardRuntime.Generated.cs"));
        generated.ShouldContain("partial class CardRuntime : global::Gum.GueDeriving.ContainerRuntime");
        generated.ShouldContain("Title = new global::Gum.GueDeriving.TextRuntime()");
        generated.ShouldNotContain("GetGraphicalUiElementByName");

        code.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "CODE-004")]
    public void Generate_WithGeneratedCodeFolder_WritesUnderThatFolder_AndKeepsTheNamespace()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave toggle = code.Project.AddComponent("Controls/Toggle");
        code.Tree.SaveAll();
        code.Select(toggle);
        code.SetUpManualGeneration();
        code.TypeAndEnter("Root Namespace", "MyGame");

        code.TypeAndEnter("Generated Code Folder", "Gum/Generated");
        code.ClickGenerate();

        string generated = File.ReadAllText(code.CodeFile("Gum/Generated/Components/Controls/Toggle.Generated.cs"));
        generated.ShouldContain("namespace MyGame.Components", customMessage: "the folder moves files, not namespaces");
        generated.ShouldNotContain("namespace MyGame.Gum");
        File.Exists(code.CodeFile("Gum/Generated/Components/Controls/Toggle.cs")).ShouldBeTrue();
        File.Exists(code.CodeFile("Components/Controls/Toggle.Generated.cs")).ShouldBeFalse();
        string settings = File.ReadAllText(Path.Combine(code.Project.ProjectFolder, "ProjectCodeSettings.codsj"));
        settings.ShouldContain("\"CodeProjectRoot\": \"Code");
        settings.ShouldContain("\"GeneratedCodeFolder\": \"Gum/Generated\"");

        code.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "CODE-004")]
    public void Generate_WithGeneratedCodeFolderPrefix_WritesIntoThePrefixedFolders_AndKeepsTheNamespace()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave toggle = code.Project.AddComponent("Controls/Toggle");
        code.Tree.SaveAll();
        code.Select(toggle);
        code.SetUpManualGeneration();
        code.TypeAndEnter("Root Namespace", "MyGame");

        code.TypeAndEnter("Generated Code Folder Prefix", "GumCodeGen/");
        code.ClickGenerate();

        string generated = File.ReadAllText(code.CodeFile("GumCodeGen/Components/Controls/Toggle.Generated.cs"));
        generated.ShouldContain("namespace MyGame.Components", customMessage: "the prefix moves files, not namespaces");
        generated.ShouldNotContain("GumCodeGen");
        File.Exists(code.CodeFile("GumCodeGen/Components/Controls/Toggle.cs")).ShouldBeTrue();
        File.Exists(code.CodeFile("Components/Controls/Toggle.Generated.cs")).ShouldBeFalse();
        string settings = File.ReadAllText(Path.Combine(code.Project.ProjectFolder, "ProjectCodeSettings.codsj"));
        settings.ShouldContain("\"GeneratedCodeFolderPrefix\": \"GumCodeGen/\"");

        code.AssertOracles();
    }

    [AvaloniaFact]
    public void ChangingTheGeneratedCodeFolderPrefix_OffersToMigrate_MovesTheCustomCode_RemovesTheEmptiedFolder_AndChangingItBackPutsItBack()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = code.Project.AddComponent("Card");
        code.Tree.SaveAll();
        code.Select(card);
        code.SetUpManualGeneration();
        code.ClickGenerate();
        string oldGenerated = code.CodeFile("Components/Card.Generated.cs");
        string oldCustom = code.CodeFile("Components/Card.cs");
        string userCode = File.ReadAllText(oldCustom).Replace("partial void CustomInitialize()", "int userField;\n        partial void CustomInitialize()");
        File.WriteAllText(oldCustom, userCode);

        string? prompt = null;
        code.Project.Dialogs.AnswerNextMessageInWindow(window =>
        {
            prompt = window.Text();
            window.ClickButton("Migrate");
        });
        code.Project.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        int shown = code.Project.Dialogs.Messages.Count;
        code.TypeAndEnter("Generated Code Folder Prefix", "Gum");
        code.Tree.WaitUntil(() => code.Project.Dialogs.Messages.Count >= shown + 2, TimeSpan.FromSeconds(60), "the migration prompt and its result");

        prompt.ShouldNotBeNull().ShouldContain("You changed Generated Code Folder Prefix from (none) to Gum.");
        File.Exists(oldGenerated).ShouldBeFalse();
        File.Exists(oldCustom).ShouldBeFalse();
        Directory.Exists(Path.GetDirectoryName(oldCustom)!).ShouldBeFalse("the emptied Components folder is removed");
        File.ReadAllText(code.CodeFile("GumComponents/Card.cs")).ShouldContain("int userField;");
        File.Exists(code.CodeFile("GumComponents/Card.Generated.cs")).ShouldBeTrue("migrating regenerates the element at its new path");

        // Restoring only the files would leave them out of step with the setting (#9186).
        code.Project.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        code.Tree.PickMainMenu("Content", "Restore Last Code File Migration…");
        code.Project.Dialogs.Messages.Last().ShouldBe("This project has no code file migration to restore.");
        File.Exists(oldCustom).ShouldBeFalse();

        code.Project.Dialogs.AnswerNextMessageInWindow(window => window.ClickButton("Migrate"));
        code.Project.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        shown = code.Project.Dialogs.Messages.Count;
        code.TypeAndEnter("Generated Code Folder Prefix", "");
        code.Tree.WaitUntil(() => code.Project.Dialogs.Messages.Count >= shown + 2, TimeSpan.FromSeconds(60), "the migration back and its result");

        File.ReadAllText(oldCustom).ShouldBe(userCode);
        File.Exists(oldGenerated).ShouldBeTrue("migrating back regenerates the element at its old path");
        code.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "CODE-018")]
    public void RenamingAComponent_WithAPrefix_RenamesItsCodeFilesInThePrefixedFolder()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = code.Project.AddComponent("Card");
        code.Tree.SaveAll();
        code.Select(card);
        code.SetUpManualGeneration();
        code.TypeAndEnter("Generated Code Folder Prefix", "GumCodeGen/");
        code.ClickGenerate();

        code.Project.Dialogs.AnswerNext<RenameElementDialogViewModel>(dialog => { dialog.Value = "Panel"; return true; });
        code.Project.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        code.Tree.Click(code.Tree.NodeFor(card));
        code.Tree.Press(Key.F2, PhysicalKey.F2);

        card.Name.ShouldBe("Panel");
        File.Exists(code.CodeFile("GumCodeGen/Components/Card.Generated.cs")).ShouldBeFalse();
        File.Exists(code.CodeFile("GumCodeGen/Components/Card.cs")).ShouldBeFalse();
        File.ReadAllText(code.CodeFile("GumCodeGen/Components/Panel.Generated.cs")).ShouldContain("partial class Panel");
        File.ReadAllText(code.CodeFile("GumCodeGen/Components/Panel.cs")).ShouldContain("partial class Panel");
        File.Exists(code.CodeFile("Components/Panel.Generated.cs")).ShouldBeFalse();

        code.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "CODE-007")]
    [Trait("Feature", "CODE-008")]
    [Trait("Feature", "CODE-009")]
    public void ProjectWideSettings_ShapeEveryGeneratedFile_WhenGeneratingAllElements()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ScreenSave title = code.Project.AddScreen("TitleScreen");
        ComponentSave toggle = code.Project.AddComponent("Controls/Toggle");
        code.Tree.SaveAll();
        code.Select(toggle);
        code.SetUpManualGeneration();

        code.TypeAndLeave("Project-wide Using Statements", "using System.Text;");
        code.TypeAndEnter("Root Namespace", "MyGame");
        // New projects append the folder; the scenario reads the row rather than assuming it.
        if (!(bool)code.Member("Append Folder to Namespace").Value!)
        {
            code.ClickCheckBox("Append Folder to Namespace");
        }
        code.TypeAndEnter("Default Screen Base", "MyScreenBase");
        code.Select(title);
        code.PickComboItem("Generation Behavior", "GenerateManually");
        code.ClickButton("All");
        code.ClickGenerate();

        code.Project.Dialogs.Messages.Last().ShouldBe("Generated code for 2 element(s)");
        File.Exists(code.CodeFile("StandardElements.Generated.cs")).ShouldBeTrue("generating every element also writes the project-wide fallback file");
        string toggleCode = File.ReadAllText(code.CodeFile("Components/Controls/Toggle.Generated.cs"));
        toggleCode.ShouldContain("using System.Text;");
        toggleCode.ShouldContain("namespace MyGame.Components.Controls");
        string screenCode = File.ReadAllText(code.CodeFile("Screens/TitleScreen.Generated.cs"));
        screenCode.ShouldContain("using System.Text;");
        screenCode.ShouldContain("namespace MyGame.Screens");
        screenCode.ShouldContain("partial class TitleScreen : MyScreenBase");

        code.Select(toggle);
        // The custom files now declare a stale namespace, so the tool offers to update them; this
        // scenario is about what Generate writes, so it declines.
        code.Project.Dialogs.AnswerNextMessage(MessageDialogResult.Negative);
        code.ClickCheckBox("Append Folder to Namespace");
        File.ReadAllText(Path.Combine(code.Project.ProjectFolder, "ProjectCodeSettings.codsj")).ShouldContain("\"AppendFolderToNamespace\": false");
        code.ClickButton("Selected");
        File.WriteAllText(code.CodeFile("Screens/TitleScreen.Generated.cs"), "// not regenerated");
        code.ClickGenerate();

        toggleCode = File.ReadAllText(code.CodeFile("Components/Controls/Toggle.Generated.cs"));
        toggleCode.ShouldContain("namespace MyGame.Components");
        toggleCode.ShouldNotContain("namespace MyGame.Components.Controls");
        File.ReadAllText(code.CodeFile("Screens/TitleScreen.Generated.cs")).ShouldBe("// not regenerated", "\"This\" generates the selected element only");

        code.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "CODE-013")]
    [Trait("Feature", "CODE-014")]
    [Trait("Feature", "CODE-015")]
    public void ElementSettings_AreSavedPerElement_AndShapeOnlyThatElementsFile()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = code.Project.AddComponent("Card");
        ComponentSave badge = code.Project.AddComponent("Badge");
        code.Tree.SaveAll();
        code.Select(card);
        code.SetUpManualGeneration();

        code.TypeAndLeave("Using Statements", "using System.Numerics;");
        code.TypeAndEnter("Namespace", "Cards.Ui");
        code.TypeAndEnter("Generated File Name", "Special/CardView.Generated.cs");
        code.ClickGenerate();

        string cardCode = File.ReadAllText(Path.Combine(code.Project.ProjectFolder, "Special", "CardView.Generated.cs"));
        cardCode.ShouldContain("using System.Numerics;");
        cardCode.ShouldContain("namespace Cards.Ui");
        cardCode.ShouldContain("partial class Card");
        File.Exists(code.CodeFile("Components/Card.Generated.cs")).ShouldBeFalse();
        File.ReadAllText(Path.Combine(code.Project.ProjectFolder, "Components", "Card.codsj")).ShouldContain("Cards.Ui");

        code.Select(badge);
        code.PickComboItem("Generation Behavior", "NeverGenerate");
        code.Preview.ShouldContain("code generation disabled");
        code.View.GenerateButton.IsEffectivelyVisible.ShouldBeFalse();
        code.Member("Namespace").Value.ShouldBe("", "the Card's namespace belongs to the Card");

        code.Select(card);
        code.Member("Namespace").Value.ShouldBe("Cards.Ui");
        code.View.GenerateButton.IsEffectivelyVisible.ShouldBeTrue();

        code.AssertOracles();
    }

    [AvaloniaFact]
    public void ElementAndProjectSettings_WithAutoSaveOff_AreWrittenAtOnce_AndLeaveNothingUnsaved()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = code.Project.AddComponent("Card");
        code.Tree.SaveAll();
        code.Select(card);
        code.SetUpManualGeneration();
        Gum.Managers.IProjectManager projectManager = TestAppBuilder.Services.GetRequiredService<Gum.Managers.IProjectManager>();
        bool autoSave = projectManager.AutoSave;
        try
        {
            projectManager.AutoSave = false;

            code.TypeAndEnter("Namespace", "Cards.Ui");

            // Code settings are their own files (.codsj), written on every edit whatever the Auto Save setting.
            File.ReadAllText(Path.Combine(code.Project.ProjectFolder, "Components", "Card.codsj")).ShouldContain("Cards.Ui");
            TestAppBuilder.Services.GetRequiredService<Gum.Managers.IUnsavedChangesTracker>()
                .HasAnyUnsavedChanges(projectManager.GumProjectSave!).ShouldBeFalse();
        }
        finally
        {
            projectManager.AutoSave = autoSave;
        }
    }

    [AvaloniaFact]
    [Trait("Feature", "CODE-010")]
    [Trait("Feature", "CODE-011")]
    public void MauiOnlySettings_ShowForAMauiProject_AndChangeTheGeneratedCode()
    {
        // The Output Library list offers no Maui; a project set up for it before shows these rows.
        using CodeTabHarness code = new CodeTabHarness(beforeLoad: folder => File.WriteAllText(Path.Combine(folder, "ProjectCodeSettings.codsj"),
            """{ "CodeProjectRoot": "Code/", "OutputLibrary": 3, "ObjectInstantiationType": 0 }"""));
        ComponentSave baseCard = code.Project.AddComponent("BaseCard");
        ComponentSave card = code.Project.AddComponent("Card", baseType: "BaseCard");
        InstanceSave label = code.Project.AddInstance(card, "Label", "Text");
        code.Tree.SaveAll();
        code.Tree.Click(code.Tree.NodeFor(label));
        code.Tree.Grid.TypeAndEnter("X", "40");
        code.Select(card);
        code.PickComboItem("Generation Behavior", "GenerateManually");
        code.ClickGenerate();
        string before = GeneratedFileFor(code, "Card");
        before.ShouldContain("protected override void InitializeInstances()", customMessage: "BaseCard's class is generated too, so Card builds on it");

        code.ClickCheckBox("Adjust Pixel Values for Density");
        code.TypeAndLeave("Base types ignored in code generation", "BaseCard");
        code.ClickGenerate();

        // Density only changes Xamarin.Forms-visual instances, which a Gum project cannot add; the
        // row's effect here is the saved setting.
        string after = GeneratedFileFor(code, "Card");
        after.ShouldNotContain("protected override void InitializeInstances()");
        string settings = File.ReadAllText(Path.Combine(code.Project.ProjectFolder, "ProjectCodeSettings.codsj"));
        settings.ShouldContain("\"AdjustPixelValuesForDensity\": true");

        code.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "CODE-016")]
    public void LocalizeElement_OnAComponent_MakesElementsThatUseItLocalizeTheirInstances()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave label = code.Project.AddComponent("Label");
        ScreenSave menu = code.Project.AddScreen("Menu");
        code.Project.AddInstance(menu, "Greeting", "Label");
        code.Tree.SaveAll();
        code.Select(menu);
        code.SetUpManualGeneration(instantiation: "Fully in Code");
        code.ShownMemberNames().ShouldNotContain("Localize Element");
        code.ClickGenerate();
        File.ReadAllText(code.CodeFile("Screens/Menu.Generated.cs")).ShouldNotContain("Greeting.ApplyLocalization();");

        code.Select(label);
        code.ClickCheckBox("Localize Element");
        code.Select(menu);
        code.ClickGenerate();

        File.ReadAllText(code.CodeFile("Screens/Menu.Generated.cs")).ShouldContain("Greeting.ApplyLocalization();");
        File.ReadAllText(Path.Combine(code.Project.ProjectFolder, "Components", "Label.codsj")).ShouldContain("\"LocalizeElement\":true");

        code.AssertOracles();
    }

    [AvaloniaFact]
    public void DebugOnly_OnAComponent_WrapsItsFileAndTheScreensThatUseIt()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave label = code.Project.AddComponent("Label");
        ScreenSave menu = code.Project.AddScreen("Menu");
        code.Project.AddInstance(menu, "Greeting", "Label");
        code.Tree.SaveAll();
        code.Select(label);
        code.SetUpManualGeneration(instantiation: "Fully in Code");
        code.ClickCheckBox("Debug Only");
        code.ClickGenerate();
        code.Select(menu);
        code.ClickGenerate();

        File.ReadAllText(code.CodeFile("Components/Label.Generated.cs")).ShouldContain("#if DEBUG");
        File.ReadAllText(code.CodeFile("Screens/Menu.Generated.cs")).ShouldContain("#if DEBUG");
        File.ReadAllText(Path.Combine(code.Project.ProjectFolder, "Components", "Label.codsj")).ShouldContain("\"DebugOnly\":true");

        code.AssertOracles();
    }

    [AvaloniaFact]
    public void DuplicatingAComponent_CopiesItsCodeSettings_WithoutItsGeneratedFileName()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ProjectTreeHarness tree = code.Tree;
        ComponentSave card = code.Project.AddComponent("Card");
        tree.SaveAll();
        code.Select(card);
        code.SetUpManualGeneration();
        code.TypeAndLeave("Using Statements", "using System.Numerics;");
        code.TypeAndEnter("Generated File Name", "Special/CardView.Generated.cs");
        code.ClickGenerate();
        string cardFile = Path.Combine(code.Project.ProjectFolder, "Special", "CardView.Generated.cs");

        tree.Dialogs.AnswerNextUserString("CardCopy");
        tree.RightClick(tree.NodeFor(card));
        tree.PickMenu("Duplicate \"Card\"");

        ComponentSave copy = code.Project.Project.Components.Single(item => item.Name == "CardCopy");
        File.ReadAllText(cardFile).ShouldContain("partial class Card ", customMessage: "the copy must not generate into the Card's file");
        File.Exists(code.CodeFile("Components/CardCopy.Generated.cs")).ShouldBeFalse("a manually generated copy waits for Generate");
        code.Select(copy);
        code.Member("Using Statements").Value.ShouldBe("using System.Numerics;");
        code.Member("Generation Behavior").Value.ShouldNotBeNull().ToString().ShouldBe("GenerateManually");
        code.Member("Generated File Name").Value.ShouldBe("", "two elements must not share one generated file");

        code.AssertOracles();
    }

    [AvaloniaFact]
    public void PastingAComponentIntoAFolder_CopiesItsCodeSettingsNextToTheCopy()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ProjectTreeHarness tree = code.Tree;
        ComponentSave card = code.Project.AddComponent("Card");
        code.Project.AddComponent("Controls/Toggle");
        tree.SaveAll();
        code.Select(card);
        code.SetUpManualGeneration();
        code.TypeAndLeave("Using Statements", "using System.Numerics;");

        tree.Click(tree.NodeFor(card));
        tree.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control);
        tree.Click(tree.FolderNode("Components", "Controls"));
        tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);

        code.Project.Project.Components.ShouldContain(item => item.Name == "Controls/Card");
        File.ReadAllText(Path.Combine(code.Project.ProjectFolder, "Components", "Controls", "Card.codsj"))
            .ShouldContain("using System.Numerics;");

        code.AssertOracles();
    }

    private static string GeneratedFileFor(CodeTabHarness code, string className) =>
        File.ReadAllText(Directory.GetFiles(code.CodeFolder, className + "*.Generated.cs", SearchOption.AllDirectories).Single());

    [AvaloniaTheory]
    [Trait("Feature", "CODE-001")]
    [InlineData("Components/Controls/Card.Generated.cs")]
    [InlineData("Screens/Menus/Title.Generated.cs")]
    public void Preview_OfAnElement_IsTheFileGenerateWrites(string generatedFile)
    {
        using CodeTabHarness code = new CodeTabHarness();
        ElementSave element = generatedFile.StartsWith("Screens/", StringComparison.Ordinal)
            ? code.Project.AddScreen("Menus/Title")
            : code.Project.AddComponent("Controls/Card");
        if (element is ComponentSave)
        {
            element.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ButtonBehavior" });
        }
        InstanceSave caption = code.Project.AddInstance(element, "Caption", "Text");
        StateSaveCategory looks = code.Project.AddCategory(element, "Looks");
        code.Project.AddState(element, looks, "Calm");
        code.Project.AddState(element, looks, "Loud");
        TestAppBuilder.Services.GetRequiredService<IExposeVariableService>()
            .ExposeVariable(caption, "Text", "CaptionText").Succeeded.ShouldBeTrue();
        code.Tree.SaveAll();
        code.Select(element);

        code.SetUpManualGeneration();
        code.ClickGenerate();

        string written = File.ReadAllText(code.CodeFile(generatedFile));
        written.ShouldContain("CaptionText");
        written.ShouldContain("enum Looks");
        code.Preview.Replace("\r\n", "\n").ShouldBe(written.Replace("\r\n", "\n"));
    }

    [AvaloniaFact]
    [Trait("Feature", "CODE-003")]
    public void AutomaticGeneration_RewritesTheFileOnEachEdit_AndUndoRewritesItBack_WhileManualWaitsForGenerate()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = code.Project.AddComponent("Card");
        code.Tree.SaveAll();
        code.Select(card);
        code.SetUpManualGeneration(instantiation: "Fully in Code");
        code.PickComboItem("Generation Behavior", "GenerateAutomaticallyOnPropertyChange");
        string file = code.CodeFile("Components/Card.Generated.cs");

        code.Tree.Grid.TypeAndEnter("Width", "175");

        File.ReadAllText(file).ShouldContain("175");

        code.Undo();

        File.ReadAllText(file).ShouldNotContain("175", customMessage: "undo regenerates the file from the restored element");

        code.PickComboItem("Generation Behavior", "GenerateManually");
        code.Tree.Grid.TypeAndEnter("Width", "250");

        File.ReadAllText(file).ShouldNotContain("250", customMessage: "manual generation waits for Generate");
        code.ClickGenerate();
        File.ReadAllText(file).ShouldContain("250");

        code.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "CODE-003")]
    public void AutomaticGeneration_WhileTheFileIsReadOnly_KeepsTheEdit_AndGeneratesAgainOnceItIsWritable()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = code.Project.AddComponent("Card");
        code.Tree.SaveAll();
        code.Select(card);
        code.SetUpManualGeneration(instantiation: "Fully in Code");
        code.PickComboItem("Generation Behavior", "GenerateAutomaticallyOnPropertyChange");
        code.Tree.Grid.TypeAndEnter("Width", "175");
        string file = code.CodeFile("Components/Card.Generated.cs");
        MainOutputViewModel output = TestAppBuilder.Services.GetRequiredService<MainOutputViewModel>();
        int dialogs = code.Project.Dialogs.Messages.Count;

        File.SetAttributes(file, FileAttributes.ReadOnly);
        try
        {
            code.Tree.Grid.TypeAndEnter("Width", "250");
        }
        finally
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        card.DefaultState.GetValueOrDefault<float>("Width").ShouldBe(250);
        File.ReadAllText(file).ShouldContain("175");
        output.OutputText.ShouldContain($"Error writing \"{file}\": ");
        code.Project.Dialogs.Messages.Count.ShouldBe(dialogs);

        code.Tree.Grid.TypeAndEnter("Width", "300");
        File.ReadAllText(file).ShouldContain("300", customMessage: "a failed write must not turn code generation off");

        code.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "CODE-017")]
    public void AutoSetup_WithACsprojAboveTheProject_FillsTheSettingsFromIt()
    {
        using CodeTabHarness code = new CodeTabHarness(beforeLoad: folder => File.WriteAllText(Path.Combine(folder, "MyGame.csproj"),
            """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <RootNamespace>MyGame.Client</RootNamespace>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="MonoGame.Framework.DesktopGL" Version="3.8.*" />
              </ItemGroup>
            </Project>
            """));
        ComponentSave card = code.Project.AddComponent("Card");
        code.Tree.SaveAll();
        code.Select(card);

        code.ShowsButton("Auto").ShouldBeTrue("a project next to a .csproj is offered setup");
        code.Grid.IsEffectivelyVisible.ShouldBeFalse();
        code.ClickButton("Auto");

        code.Grid.IsEffectivelyVisible.ShouldBeTrue();
        code.Member("Root Namespace").Value.ShouldBe("MyGame.Client");
        code.Member("Output Library").Value.ShouldBe("Gum Forms (recommended)");
        code.PickComboItem("Generation Behavior", "GenerateManually");
        code.ClickGenerate();

        string generated = File.ReadAllText(Path.Combine(code.Project.ProjectFolder, "Components", "Card.Generated.cs"));
        generated.ShouldContain("namespace MyGame.Client.Components");
        generated.ShouldContain("partial class Card : global::Gum.Forms.Controls.FrameworkElement");

        code.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "CODE-017")]
    public void ManualSetup_IsForTheOpenProject_AndAProjectOpenedAfterItIsOfferedSetupAgain()
    {
        using CodeTabHarness code = new CodeTabHarness(beforeLoad: WriteMinimalCsproj);
        code.Select(code.Project.AddComponent("Card"));
        code.ClickButton("Manual");
        code.Grid.IsEffectivelyVisible.ShouldBeTrue();

        // Manual is not saved anywhere; the project still has no Code Project Root.
        code.Reopen();
        code.Select(code.Project.Project.Components.Single());

        code.ShowsButton("Auto").ShouldBeTrue("a project opened with no code settings is offered setup");
        code.Grid.IsEffectivelyVisible.ShouldBeFalse();
        code.AssertOracles();
    }

    [AvaloniaFact]
    public void CodeSettingsOfAFinishedScenario_DoNotReachTheNextTestsProject()
    {
        using (CodeTabHarness first = new CodeTabHarness())
        {
            first.Select(first.Project.AddComponent("Card"));
            first.SetUpManualGeneration();
        }

        using ToolProjectFixture next = new ToolProjectFixture("GumCodeTab");
        // A new component generates on add when the project has a Code Project Root.
        next.AddComponent("Panel");

        Directory.Exists(Path.Combine(next.ProjectFolder, CodeTabHarness.CodeFolderName)).ShouldBeFalse(
            "the next project has no code settings, so nothing is generated into it");
    }

    private static void WriteMinimalCsproj(string folder) =>
        File.WriteAllText(Path.Combine(folder, "Game.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />");

    [AvaloniaFact]
    [Trait("Feature", "CODE-018")]
    public void RenamingAComponent_RenamesItsCodeFiles_AndTheClassInside()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = code.Project.AddComponent("Card");
        code.Tree.SaveAll();
        code.Select(card);
        code.SetUpManualGeneration();
        code.ClickGenerate();

        code.Project.Dialogs.AnswerNext<RenameElementDialogViewModel>(dialog => { dialog.Value = "Panel"; return true; });
        // "This will change the file name for Card..."
        code.Project.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        code.Tree.Click(code.Tree.NodeFor(card));
        code.Tree.Press(Key.F2, PhysicalKey.F2);

        card.Name.ShouldBe("Panel");
        File.Exists(code.CodeFile("Components/Card.Generated.cs")).ShouldBeFalse();
        File.Exists(code.CodeFile("Components/Card.cs")).ShouldBeFalse();
        File.ReadAllText(code.CodeFile("Components/Panel.Generated.cs")).ShouldContain("partial class Panel");
        File.ReadAllText(code.CodeFile("Components/Panel.cs")).ShouldContain("partial class Panel");

        code.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "CODE-019")]
    public void DeletingAComponent_OffersToDeleteItsEditedCustomCode_AndRemovesTheGeneratedFile()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = code.Project.AddComponent("Card");
        code.Tree.SaveAll();
        code.Select(card);
        code.SetUpManualGeneration();
        code.ClickGenerate();
        string customFile = code.CodeFile("Components/Card.cs");
        File.WriteAllText(customFile, File.ReadAllText(customFile).Replace("partial void CustomInitialize()", "partial void CustomInitialize() { System.Console.WriteLine(); }"));
        List<string> offered = new List<string>();
        code.Project.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(dialog =>
        {
            offered.AddRange(dialog.CheckBoxes.Select(box => box.Label));
            dialog.CheckBoxes.Single(box => box.Label.Contains("custom code", StringComparison.Ordinal)).IsChecked = true;
            return true;
        });

        code.Tree.RightClick(code.Tree.NodeFor(card));
        code.Tree.PickMenu("Delete");

        offered.ShouldContain("Delete custom code file (contains your code)");
        code.Project.Project.Components.ShouldBeEmpty();
        File.Exists(code.CodeFile("Components/Card.Generated.cs")).ShouldBeFalse();
        File.Exists(customFile).ShouldBeFalse();
        File.Exists(Path.Combine(code.Project.ProjectFolder, "Components", "Card.codsj")).ShouldBeFalse();

        code.AssertOracles();
    }

    [AvaloniaFact]
    public void SwitchingOutputLibrary_OffersToMigrate_NamingTheChange_AndMigrateMovesTheCustomCode()
    {
        using CodeTabHarness code = new CodeTabHarness();
        (string oldGenerated, string oldCustom) = GenerateUnderMonoGameWithUserCode(code);

        string? prompt = null;
        code.Project.Dialogs.AnswerNextMessageInWindow(window =>
        {
            prompt = window.Text();
            if (PrScreenshot.OutputDirectory != null)
            {
                PrScreenshot.SaveWindow(window.Window, "migrate-after-library-switch");
            }
            window.ClickButton("Migrate");
        });
        code.Project.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        int shown = code.Project.Dialogs.Messages.Count;
        code.PickComboItem("Output Library", "Gum Forms (recommended)");
        code.Tree.WaitUntil(() => code.Project.Dialogs.Messages.Count >= shown + 2, TimeSpan.FromSeconds(60), "the migration prompt and its result");

        prompt.ShouldNotBeNull().ShouldContain("You changed Output Library from MonoGame (deprecated) to Gum Forms (recommended).");
        File.Exists(oldGenerated).ShouldBeFalse();
        File.Exists(oldCustom).ShouldBeFalse();
        File.ReadAllText(code.CodeFile("Components/Card.cs")).ShouldContain("int userField;");
        File.Exists(code.CodeFile("Components/Card.Generated.cs")).ShouldBeTrue("migrating regenerates the element at its new path");
        code.AssertOracles();
    }

    [AvaloniaFact]
    public void DecliningTheMigration_LeavesErrorRows_WhoseMigrateActionStillMovesTheCode()
    {
        using CodeTabHarness code = new CodeTabHarness();
        (string oldGenerated, string oldCustom) = GenerateUnderMonoGameWithUserCode(code);
        code.Project.Dialogs.AnswerNextMessage(MessageDialogResult.Negative);
        int shown = code.Project.Dialogs.Messages.Count;
        code.PickComboItem("Output Library", "Gum Forms (recommended)");
        code.Tree.WaitUntil(() => code.Project.Dialogs.Messages.Count > shown, TimeSpan.FromSeconds(60), "the migration prompt");
        File.Exists(oldCustom).ShouldBeTrue("Cancel changes nothing");

        Gum.Plugins.Errors.AllErrorsViewModel errors = (Gum.Plugins.Errors.AllErrorsViewModel)((global::Avalonia.Controls.Control)code.TabManager.AllTabs
            .Single(tab => tab.Title == "Errors").Content).DataContext!;
        code.Tree.WaitUntil(() => errors.Errors.Any(error => error.ActionName == "Migrate Code Files"), TimeSpan.FromSeconds(60), "the orphan rows");
        Gum.Managers.ErrorViewModel row = errors.Errors.First(error => error.ActionName == "Migrate Code Files");
        code.Project.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        code.Project.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        shown = code.Project.Dialogs.Messages.Count;
        row.ActionCommand!.Execute(null);
        code.Tree.WaitUntil(() => code.Project.Dialogs.Messages.Count >= shown + 2, TimeSpan.FromSeconds(60), "the migration and its result");

        File.Exists(oldGenerated).ShouldBeFalse();
        File.ReadAllText(code.CodeFile("Components/Card.cs")).ShouldContain("int userField;");
        code.AssertOracles();
    }

    [AvaloniaFact]
    public void ChangingRootNamespace_OffersToUpdateCustomCode_AndChangingItBackPutsItBack()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave card = code.Project.AddComponent("Card");
        code.Tree.SaveAll();
        code.Select(card);
        code.SetUpManualGeneration();
        code.TypeAndEnter("Root Namespace", "OldGame");
        code.ClickGenerate();
        string custom = code.CodeFile("Components/Card.cs");
        string oldCustom = File.ReadAllText(custom).Replace("partial void CustomInitialize()", "int userField;\n        partial void CustomInitialize()");
        File.WriteAllText(custom, oldCustom);

        string? prompt = null;
        code.Project.Dialogs.AnswerNextMessageInWindow(window =>
        {
            prompt = window.Text();
            window.ClickButton("Update");
        });
        code.Project.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        int shown = code.Project.Dialogs.Messages.Count;
        code.TypeAndEnter("Root Namespace", "NewGame");
        code.Tree.WaitUntil(() => code.Project.Dialogs.Messages.Count >= shown + 2, TimeSpan.FromSeconds(60), "the update prompt and its result");

        prompt.ShouldNotBeNull().ShouldContain("You changed Root Namespace from OldGame to NewGame.");
        prompt.ShouldContain("Components/Card.cs");
        string updated = File.ReadAllText(custom);
        updated.ShouldContain("namespace NewGame.Components");
        updated.ShouldContain("int userField;");
        File.ReadAllText(code.CodeFile("Components/Card.Generated.cs")).ShouldContain("namespace NewGame.Components",
            customMessage: "updating regenerates the element, so both halves stay one class");

        // Restoring only the custom file would leave it out of step with the setting (#9186).
        code.Project.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        code.Tree.PickMainMenu("Content", "Restore Last Code File Migration…");
        code.Project.Dialogs.Messages.Last().ShouldBe("This project has no code file migration to restore.");
        File.ReadAllText(custom).ShouldBe(updated);

        code.Project.Dialogs.AnswerNextMessageInWindow(window => window.ClickButton("Update"));
        code.Project.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        shown = code.Project.Dialogs.Messages.Count;
        code.TypeAndEnter("Root Namespace", "OldGame");
        code.Tree.WaitUntil(() => code.Project.Dialogs.Messages.Count >= shown + 2, TimeSpan.FromSeconds(60), "the update back and its result");

        File.ReadAllText(custom).ShouldBe(oldCustom);
        File.ReadAllText(code.CodeFile("Components/Card.Generated.cs")).ShouldContain("namespace OldGame.Components");
        code.AssertOracles();
    }

    // Generates Card under MonoGame (CardRuntime) and adds a field to its custom file.
    private static (string OldGenerated, string OldCustom) GenerateUnderMonoGameWithUserCode(CodeTabHarness code)
    {
        ComponentSave card = code.Project.AddComponent("Card");
        code.Tree.SaveAll();
        code.Select(card);
        code.SetUpManualGeneration(library: "MonoGame (deprecated)");
        code.ClickGenerate();
        string oldGenerated = code.CodeFile("Components/CardRuntime.Generated.cs");
        string oldCustom = code.CodeFile("Components/CardRuntime.cs");
        File.WriteAllText(oldCustom, File.ReadAllText(oldCustom).Replace("partial void CustomInitialize()", "int userField;\n        partial void CustomInitialize()"));
        return (oldGenerated, oldCustom);
    }
}
