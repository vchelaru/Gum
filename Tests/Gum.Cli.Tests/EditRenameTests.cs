using System.Security.Cryptography;
using System.Xml.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.StateAnimation.SaveClasses;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// #8358: the rename ops run the tool's rename, so nothing that names the old name is left behind. Each test renames
/// something and then expects <c>check</c> to stay clean, which fails when a reference of that kind dangles.
/// </summary>
public class EditRenameTests : BaseTestClass
{
    private string CreateEmptyProject()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        return projectPath;
    }

    private CliTestHelper Edit(string projectPath, string operations, params string[] options)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, "{ \"version\": 1, \"operations\": [" + operations + "] }");
        return CliTestHelper.Run(["edit", projectPath, path, .. options]);
    }

    private CliTestHelper EditOk(string projectPath, string operations, params string[] options)
    {
        CliTestHelper result = Edit(projectPath, operations, options);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        return result;
    }

    [Fact]
    public void RenameInstance_NamedSecondInAReferenceLine_UpdatesTheLine()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Card" },
            { "op": "addInstance", "element": "Card", "name": "Own", "type": "Text" },
            { "op": "addInstance", "element": "Card", "name": "Front", "type": "Text" },
            { "op": "addInstance", "element": "Card", "name": "Target", "type": "Text" },
            { "op": "setVariable", "element": "Card", "name": "Own.X", "value": 3 },
            { "op": "setVariable", "element": "Card", "name": "Front.X", "value": 4 },
            { "op": "setVariableReferences", "element": "Card", "instance": "Target", "lines": [ "Width = Own.X + Front.X" ] }
            """);

        EditOk(projectPath, """{ "op": "renameInstance", "element": "Card", "name": "Front", "newName": "Face" }""");

        string saved = File.ReadAllText(Path.Combine(Folder(projectPath), "Components", "Card.gucx"));
        saved.ShouldContain("Width = Own.X + Face.X");
        saved.ShouldNotContain("Front");
        CliTestHelper.Run("check", projectPath).ExitCode.ShouldBe(0);
    }

    [Fact]
    public void RenameCategory_ALineThatSetsAState_KeepsApplying()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Card" },
            { "op": "addCategory", "element": "Card", "name": "Mode" },
            { "op": "addState", "element": "Card", "category": "Mode", "name": "On" },
            { "op": "addComponent", "name": "User" },
            { "op": "addInstance", "element": "User", "name": "Shown", "type": "Card" },
            { "op": "setVariableReferences", "element": "User", "instance": "Shown", "lines": [ "ModeState = \"On\"" ] }
            """);

        EditOk(projectPath, """{ "op": "renameCategory", "element": "Card", "name": "Mode", "newName": "Kind" }""");

        string saved = File.ReadAllText(Path.Combine(Folder(projectPath), "Components", "User.gucx"));
        saved.ShouldContain("Shown.KindState");
        saved.ShouldNotContain("ModeState");
        CliTestHelper.Run("check-references", projectPath).ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("Width = Front.X + Own.X", 10, false)]
    [InlineData("Width = Own.X + Front.X", 10, false)]
    [InlineData("Width = Front.X", 7, false)]
    [InlineData("Width = Front.X", 7, true)]
    public void ExtractToComponent_NamesTheLinesItDropped(string line, int kept, bool json)
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Card" },
            { "op": "addInstance", "element": "Card", "name": "Box", "type": "Container" },
            { "op": "addInstance", "element": "Card", "name": "Front", "type": "Text" },
            { "op": "addInstance", "element": "Card", "name": "Target", "type": "Text" },
            { "op": "addInstance", "element": "Card", "name": "Own", "type": "Text" },
            { "op": "setVariable", "element": "Card", "name": "Front.Parent", "value": "Box" },
            { "op": "setVariable", "element": "Card", "name": "Target.Parent", "value": "Box" },
            { "op": "setVariable", "element": "Card", "name": "Front.X", "value": 7 },
            { "op": "setVariable", "element": "Card", "name": "Own.X", "value": 3 },
            { "op": "setVariableReferences", "element": "Card", "instance": "Target", "lines": [ "LINE" ] },
            { "op": "setVariableReferences", "element": "Card", "instance": "Own", "lines": [ "Height = Own.X + Front.X" ] }
            """.Replace("LINE", line));

        CliTestHelper result = EditOk(projectPath, """{ "op": "extractToComponent", "element": "Card", "instance": "Box", "name": "Part", "replace": true }""",
            json ? ["--json"] : []);

        string notes = json ? result.StandardError : result.StandardOutput;
        if (json)
        {
            result.StandardOutput.ShouldBe("[]");
        }
        notes.ShouldContain($"Card (Default): Target.VariableReferences line \"{line}\", kept Target.Width = {kept}");
        notes.ShouldContain("Card (Default): Own.VariableReferences line \"Height = Own.X + Front.X\", kept Own.Height = 10");
    }

    private static string Folder(string projectPath) => Path.GetDirectoryName(projectPath)!;

    private static GumProjectSave Load(string projectPath)
    {
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ObjectFinder.Self.GumProjectSave = project;
        return project;
    }

    private void ShouldBeCleanAndStable(string projectPath)
    {
        CliTestHelper check = CliTestHelper.Run("check", projectPath);
        check.ExitCode.ShouldBe(0, check.StandardOutput + check.StandardError);

        Dictionary<string, string> before = Snapshot(projectPath);
        CliTestHelper.Run("resave", projectPath).ExitCode.ShouldBe(0);
        Snapshot(projectPath).ShouldBe(before);
    }

    private static Dictionary<string, string> Snapshot(string projectPath) =>
        Directory.GetFiles(Folder(projectPath), "*", SearchOption.AllDirectories)
            .ToDictionary(file => file, file => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))));

    private static void WriteAnimations(string projectPath, string subfolder, string elementName, params AnimationSave[] animations)
    {
        ElementAnimationsSave save = new ElementAnimationsSave();
        save.Animations.AddRange(animations);
        string path = Path.Combine(Folder(projectPath), subfolder, elementName + "Animations.ganx");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        save.Save(path);
    }

    #region Element

    [Fact]
    public void RenameElement_MovesToFolder_UpdatesBaseTypeInstanceTypeAndFile()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Card" },
            { "op": "addComponent", "name": "FancyCard", "baseType": "Card" },
            { "op": "addScreen", "name": "Menu" },
            { "op": "addInstance", "element": "Menu", "name": "Main", "type": "Card" }
            """);

        EditOk(projectPath, """{ "op": "renameElement", "name": "Card", "newName": "Cards/Panel" }""");

        GumProjectSave project = Load(projectPath);
        project.GetComponentSave("Card").ShouldBeNull();
        project.GetComponentSave("Cards/Panel").ShouldNotBeNull();
        project.GetComponentSave("FancyCard")!.BaseType.ShouldBe("Cards/Panel");
        project.GetScreenSave("Menu")!.GetInstance("Main")!.BaseType.ShouldBe("Cards/Panel");
        File.Exists(Path.Combine(Folder(projectPath), "Components", "Card.gucx")).ShouldBeFalse();
        File.Exists(Path.Combine(Folder(projectPath), "Components", "Cards", "Panel.gucx")).ShouldBeTrue();
        project.ComponentReferences.Select(item => item.Name).ShouldContain("Cards/Panel");
        project.ComponentReferences.Select(item => item.Name).ShouldNotContain("Card");
        ShouldBeCleanAndStable(projectPath);
    }

    [Fact]
    public void RenameElement_FollowsFavoritesAndAnimationAndCodeSettingsFiles()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """{ "op": "addComponent", "name": "Card" }""");
        GumProjectSave project = Load(projectPath);
        project.FavoriteComponents.Add("Card");
        project.Save(projectPath, saveElements: true);
        WriteAnimations(projectPath, "Components", "Card", new AnimationSave { Name = "Intro" });
        File.WriteAllText(Path.Combine(Folder(projectPath), "Components", "Card.codsj"), "{}");

        EditOk(projectPath, """{ "op": "renameElement", "name": "Card", "newName": "Panel" }""");

        Load(projectPath).FavoriteComponents.ShouldBe(new[] { "Panel" });
        string components = Path.Combine(Folder(projectPath), "Components");
        File.Exists(Path.Combine(components, "CardAnimations.ganx")).ShouldBeFalse();
        File.Exists(Path.Combine(components, "PanelAnimations.ganx")).ShouldBeTrue();
        File.Exists(Path.Combine(components, "Card.codsj")).ShouldBeFalse();
        File.Exists(Path.Combine(components, "Panel.codsj")).ShouldBeTrue();
        ShouldBeCleanAndStable(projectPath);
    }

    [Fact]
    public void RenameElement_ReferencesInVariableReferenceLines_AreRewritten()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Card" },
            { "op": "addComponent", "name": "Hud" },
            { "op": "setVariableReferences", "element": "Hud", "lines": ["Width = Components/Card.Width"] }
            """);

        EditOk(projectPath, """{ "op": "renameElement", "name": "Card", "newName": "Panel" }""");

        Load(projectPath).GetComponentSave("Hud")!.GetDefaultStateOrThrow().VariableLists
            .SelectMany(list => list.ValueAsIList.Cast<string>())
            .ShouldContain(line => line.Contains("Components/Panel.Width"));
        ShouldBeCleanAndStable(projectPath);
    }

    [Fact]
    public void RenameElement_ToANameWithAnAnimationFile_IsRefusedNamingTheFile()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """{ "op": "addComponent", "name": "Card" }""");
        WriteAnimations(projectPath, "Components", "Card", new AnimationSave { Name = "Intro" });
        WriteAnimations(projectPath, "Components", "Cards/Panel", new AnimationSave { Name = "LeftBehind" });
        Dictionary<string, string> before = Snapshot(projectPath);

        CliTestHelper result = Edit(projectPath, """{ "op": "renameElement", "name": "Card", "newName": "Cards/Panel" }""");

        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("\"Components/Cards/PanelAnimations.ganx\" already exists");
        Snapshot(projectPath).ShouldBe(before);
    }

    [Fact]
    public void RenameElement_ToANameAnEarlierRenameFreed_MovesBothAnimationFiles()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Card" },
            { "op": "addComponent", "name": "Other" }
            """);
        WriteAnimations(projectPath, "Components", "Card", new AnimationSave { Name = "CardIntro" });
        WriteAnimations(projectPath, "Components", "Other", new AnimationSave { Name = "OtherIntro" });

        EditOk(projectPath, """
            { "op": "renameElement", "name": "Card", "newName": "Panel" },
            { "op": "renameElement", "name": "Other", "newName": "Card" }
            """);

        string components = Path.Combine(Folder(projectPath), "Components");
        ElementAnimationsSave.Load(Path.Combine(components, "PanelAnimations.ganx")).Animations.Single().Name.ShouldBe("CardIntro");
        ElementAnimationsSave.Load(Path.Combine(components, "CardAnimations.ganx")).Animations.Single().Name.ShouldBe("OtherIntro");
        File.Exists(Path.Combine(components, "OtherAnimations.ganx")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("""{ "op": "renameElement", "name": "Text", "newName": "Words" }""", "standard element")]
    [InlineData("""{ "op": "renameElement", "name": "Card", "newName": "card" }""", "letter case")]
    [InlineData("""{ "op": "renameElement", "name": "Card", "newName": "Other" }""", "Other")]
    public void RenameElement_Refusals_SayWhatToChange(string operation, string expected)
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Card" },
            { "op": "addComponent", "name": "Other" }
            """);
        Dictionary<string, string> before = Snapshot(projectPath);

        CliTestHelper result = Edit(projectPath, operation);

        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain(expected);
        Snapshot(projectPath).ShouldBe(before);
    }

    #endregion

    #region Instance

    [Fact]
    public void RenameInstance_RenamesVariablesParentsAnimationsAndInheritedCopies()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Panel" },
            { "op": "addComponent", "name": "Base" },
            { "op": "addInstance", "element": "Base", "name": "Holder", "type": "Panel" },
            { "op": "addInstance", "element": "Base", "name": "Label", "type": "Text", "parent": "Holder" },
            { "op": "setVariable", "element": "Base", "name": "Label.Text", "value": "Hi" },
            { "op": "addComponent", "name": "Derived", "baseType": "Base" }
            """);
        WriteAnimations(projectPath, "Components", "Panel", new AnimationSave { Name = "Fade" });
        WriteAnimations(projectPath, "Components", "Base",
            new AnimationSave { Name = "Intro", Animations = { new AnimationReferenceSave { Name = "Holder.Fade" } } });

        // Lists the animation files written above, which loading would add to elements the edit leaves alone.
        CliTestHelper.Run("resave", projectPath).ExitCode.ShouldBe(0);
        EditOk(projectPath, """{ "op": "renameInstance", "element": "Base", "name": "Holder", "newName": "Frame" }""");

        GumProjectSave project = Load(projectPath);
        ComponentSave baseComponent = project.GetComponentSave("Base")!;
        baseComponent.GetInstance("Frame").ShouldNotBeNull();
        baseComponent.GetInstance("Holder").ShouldBeNull();
        baseComponent.GetDefaultStateOrThrow().GetValue("Label.Parent").ShouldBe("Frame");
        project.GetComponentSave("Derived")!.GetInstance("Frame").ShouldNotBeNull();
        ElementAnimationsSave.Load(Path.Combine(Folder(projectPath), "Components", "BaseAnimations.ganx"))
            .Animations[0].Animations[0].Name.ShouldBe("Frame.Fade");
        ShouldBeCleanAndStable(projectPath);
    }

    [Fact]
    public void RenameInstance_RewritesVariableReferencesAndExposedVariables()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Card" },
            { "op": "addInstance", "element": "Card", "name": "Title", "type": "Text" },
            { "op": "exposeVariable", "element": "Card", "instance": "Title", "variable": "Text", "name": "Caption" },
            { "op": "setVariableReferences", "element": "Card", "lines": ["Height = Title.Width"] }
            """);

        EditOk(projectPath, """{ "op": "renameInstance", "element": "Card", "name": "Title", "newName": "Heading" }""");

        ComponentSave card = Load(projectPath).GetComponentSave("Card")!;
        card.GetDefaultStateOrThrow().GetVariableSave("Heading.Text")!.ExposedAsName.ShouldBe("Caption");
        card.GetDefaultStateOrThrow().VariableLists.SelectMany(list => list.ValueAsIList.Cast<string>())
            .ShouldContain(line => line.Contains("Heading.Width"));
        ShouldBeCleanAndStable(projectPath);
    }

    [Fact]
    public void RenameInstance_InheritedOrDuplicateName_IsRefused()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Base" },
            { "op": "addInstance", "element": "Base", "name": "A", "type": "Container" },
            { "op": "addInstance", "element": "Base", "name": "B", "type": "Container" },
            { "op": "addComponent", "name": "Derived", "baseType": "Base" }
            """);

        Edit(projectPath, """{ "op": "renameInstance", "element": "Base", "name": "A", "newName": "B" }""").ExitCode.ShouldBe(1);
        CliTestHelper inherited = Edit(projectPath, """{ "op": "renameInstance", "element": "Derived", "name": "A", "newName": "C" }""");
        inherited.ExitCode.ShouldBe(1);
        inherited.StandardError.ShouldContain("Rename it there");
    }

    #endregion

    #region State and category

    [Fact]
    public void RenameState_UpdatesStateSelectorsOnOtherElementsAndKeyframes()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Toggle" },
            { "op": "addCategory", "element": "Toggle", "name": "OnOff" },
            { "op": "addState", "element": "Toggle", "category": "OnOff", "name": "Off" },
            { "op": "addState", "element": "Toggle", "category": "OnOff", "name": "On" },
            { "op": "addScreen", "name": "Menu" },
            { "op": "addInstance", "element": "Menu", "name": "Switch", "type": "Toggle" },
            { "op": "setVariable", "element": "Menu", "name": "Switch.OnOffState", "value": "On" }
            """);
        WriteAnimations(projectPath, "Components", "Toggle", new AnimationSave
        {
            Name = "Flip",
            States = { new AnimatedStateSave { StateName = "OnOff/On" }, new AnimatedStateSave { StateName = "OnOff/Off" } }
        });

        EditOk(projectPath, """{ "op": "renameState", "element": "Toggle", "category": "OnOff", "name": "On", "newName": "Enabled" }""");

        GumProjectSave project = Load(projectPath);
        project.GetScreenSave("Menu")!.GetDefaultStateOrThrow().GetValue("Switch.OnOffState").ShouldBe("Enabled");
        project.GetComponentSave("Toggle")!.Categories[0].States.Select(item => item.Name).ShouldContain("Enabled");
        ElementAnimationsSave.Load(Path.Combine(Folder(projectPath), "Components", "ToggleAnimations.ganx"))
            .Animations[0].States.Select(item => item.StateName).ShouldBe(new[] { "OnOff/Enabled", "OnOff/Off" });
        ShouldBeCleanAndStable(projectPath);
    }

    [Fact]
    public void RenameCategory_RenamesStateVariablesOnInstancesAndKeyframes()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Toggle" },
            { "op": "addCategory", "element": "Toggle", "name": "OnOff" },
            { "op": "addState", "element": "Toggle", "category": "OnOff", "name": "On" },
            { "op": "addScreen", "name": "Menu" },
            { "op": "addInstance", "element": "Menu", "name": "Switch", "type": "Toggle" },
            { "op": "setVariable", "element": "Menu", "name": "Switch.OnOffState", "value": "On" }
            """);
        WriteAnimations(projectPath, "Components", "Toggle", new AnimationSave
        {
            Name = "Flip",
            States = { new AnimatedStateSave { StateName = "OnOff/On" } }
        });

        EditOk(projectPath, """{ "op": "renameCategory", "element": "Toggle", "name": "OnOff", "newName": "Power" }""");

        GumProjectSave project = Load(projectPath);
        VariableSave variable = project.GetScreenSave("Menu")!.GetDefaultStateOrThrow().GetVariableSave("Switch.PowerState")!;
        variable.Type.ShouldBe("Power");
        variable.Value.ShouldBe("On");
        project.GetComponentSave("Toggle")!.GetDefaultStateOrThrow().GetVariableSave("PowerState").ShouldNotBeNull();
        ElementAnimationsSave.Load(Path.Combine(Folder(projectPath), "Components", "ToggleAnimations.ganx"))
            .Animations[0].States[0].StateName.ShouldBe("Power/On");
        ShouldBeCleanAndStable(projectPath);
    }

    [Fact]
    public void RenameState_InBase_UpdatesDerivedSelectorsAndTheDerivedKeepsItsOwnCopy()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Toggle" },
            { "op": "addCategory", "element": "Toggle", "name": "OnOff" },
            { "op": "addState", "element": "Toggle", "category": "OnOff", "name": "On" },
            { "op": "addComponent", "name": "Fancy", "baseType": "Toggle" },
            { "op": "setVariable", "element": "Fancy", "name": "OnOffState", "value": "On" }
            """);

        EditOk(projectPath, """{ "op": "renameState", "element": "Toggle", "category": "OnOff", "name": "On", "newName": "Enabled" }""");

        Load(projectPath).GetComponentSave("Fancy")!.GetDefaultStateOrThrow().GetValue("OnOffState").ShouldBe("Enabled");
        ShouldBeCleanAndStable(projectPath);
    }

    [Fact]
    public void RenameCategory_InBase_RenamesTheVariableDerivedComponentsSet()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Toggle" },
            { "op": "addCategory", "element": "Toggle", "name": "OnOff" },
            { "op": "addState", "element": "Toggle", "category": "OnOff", "name": "On" },
            { "op": "addComponent", "name": "Fancy", "baseType": "Toggle" },
            { "op": "setVariable", "element": "Fancy", "name": "OnOffState", "value": "On" }
            """);

        EditOk(projectPath, """{ "op": "renameCategory", "element": "Toggle", "name": "OnOff", "newName": "Power" }""");

        VariableSave variable = Load(projectPath).GetComponentSave("Fancy")!.GetDefaultStateOrThrow().GetVariableSave("PowerState")!;
        variable.Value.ShouldBe("On");
        ShouldBeCleanAndStable(projectPath);
    }

    [Fact]
    public void RenameInstance_InBase_RenamesTheValuesDerivedComponentsSetOnIt()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Base" },
            { "op": "addInstance", "element": "Base", "name": "Label", "type": "Text" },
            { "op": "addComponent", "name": "Derived", "baseType": "Base" },
            { "op": "setVariable", "element": "Derived", "name": "Label.Text", "value": "Hi" }
            """);

        EditOk(projectPath, """{ "op": "renameInstance", "element": "Base", "name": "Label", "newName": "Caption" }""");

        ComponentSave derived = Load(projectPath).GetComponentSave("Derived")!;
        derived.GetInstance("Caption")!.DefinedByBase.ShouldBeTrue();
        derived.GetInstance("Label").ShouldBeNull();
        derived.GetDefaultStateOrThrow().GetVariableSave("Caption.Text")!.Value.ShouldBe("Hi");
        ShouldBeCleanAndStable(projectPath);
    }

    // Game holds Outer1 (Outer), which holds Inner (Inner), which holds Pic. Game stores values through that chain.
    private string CreateNestedProjectWithValuesThroughInstances()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Inner" },
            { "op": "addInstance", "element": "Inner", "name": "Pic", "type": "Sprite" },
            { "op": "addComponent", "name": "Outer" },
            { "op": "addInstance", "element": "Outer", "name": "Inner", "type": "Inner" },
            { "op": "addScreen", "name": "Game" },
            { "op": "addInstance", "element": "Game", "name": "Outer1", "type": "Outer" }
            """);
        // setVariable refuses a nested target, so the values are written as a file holds them.
        GumProjectSave project = Load(projectPath);
        StateSave state = project.GetScreenSave("Game")!.GetDefaultStateOrThrow();
        state.Variables.Add(new VariableSave { Name = "Outer1.Inner.Pic.X", Type = "float", SetsValue = true, Value = 25f });
        state.Variables.Add(new VariableSave { Name = "Outer1.Inner.X", Type = "float", SetsValue = true, Value = 10f });
        project.Save(projectPath, saveElements: true);
        return projectPath;
    }

    private static string[] GameVariableNames(string projectPath) =>
        Load(projectPath).GetScreenSave("Game")!.GetDefaultStateOrThrow().Variables.Select(item => item.Name).ToArray();

    [Fact]
    public void RenameInstance_InNestedComponent_RenamesTheValuesOtherElementsStoreThroughIt()
    {
        string projectPath = CreateNestedProjectWithValuesThroughInstances();

        CliTestHelper result = EditOk(projectPath, """{ "op": "renameInstance", "element": "Inner", "name": "Pic", "newName": "Picture" }""");

        result.StandardOutput.ShouldNotContain("warning");
        GameVariableNames(projectPath).ShouldContain("Outer1.Inner.Picture.X");
        GameVariableNames(projectPath).ShouldNotContain("Outer1.Inner.Pic.X");
        ShouldBeCleanAndStable(projectPath);
    }

    [Fact]
    public void RenameInstance_MiddleOfChain_RenamesEveryValueStoredThroughIt()
    {
        string projectPath = CreateNestedProjectWithValuesThroughInstances();

        CliTestHelper result = EditOk(projectPath, """{ "op": "renameInstance", "element": "Outer", "name": "Inner", "newName": "Badge" }""");

        result.StandardOutput.ShouldNotContain("warning");
        string[] names = GameVariableNames(projectPath);
        names.ShouldContain("Outer1.Badge.Pic.X");
        names.ShouldContain("Outer1.Badge.X");
        names.ShouldNotContain("Outer1.Inner.Pic.X");
        names.ShouldNotContain("Outer1.Inner.X");
        ShouldBeCleanAndStable(projectPath);
    }

    [Fact]
    public void RemoveInstance_InNestedComponent_RemovesTheValuesOtherElementsStoreThroughIt()
    {
        string projectPath = CreateNestedProjectWithValuesThroughInstances();

        CliTestHelper result = EditOk(projectPath, """{ "op": "removeInstance", "element": "Inner", "name": "Pic" }""");

        result.StandardOutput.ShouldNotContain("warning");
        string[] names = GameVariableNames(projectPath);
        names.ShouldNotContain("Outer1.Inner.Pic.X");
        names.ShouldContain("Outer1.Inner.X");
        ShouldBeCleanAndStable(projectPath);
    }

    private static string[] VariableReferenceLines(string projectPath, string screenName) =>
        Load(projectPath).GetScreenSave(screenName)!.GetDefaultStateOrThrow().VariableLists
            .SelectMany(list => list.ValueAsIList.Cast<string>()).ToArray();

    [Fact]
    public void RenameInstance_InNestedComponent_RewritesVariableReferencesThatReadThroughIt()
    {
        string projectPath = CreateNestedProjectWithValuesThroughInstances();
        EditOk(projectPath, """
            { "op": "addInstance", "element": "Game", "name": "Box", "type": "Container" },
            { "op": "setVariableReferences", "element": "Game", "instance": "Box", "lines": ["X = Outer1.Inner.Pic.X"] }
            """);

        EditOk(projectPath, """{ "op": "renameInstance", "element": "Inner", "name": "Pic", "newName": "Picture" }""");

        VariableReferenceLines(projectPath, "Game").ShouldContain("X = Outer1.Inner.Picture.X");
        ShouldBeCleanAndStable(projectPath);
    }

    [Fact]
    public void RenameInstance_InBase_RewritesVariableReferencesThatReadThroughDerivedInstances()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Window" },
            { "op": "addInstance", "element": "Window", "name": "Body", "type": "Container" },
            { "op": "addComponent", "name": "Dialog", "baseType": "Window" },
            { "op": "addScreen", "name": "MainScreen" },
            { "op": "addInstance", "element": "MainScreen", "name": "MyDialog", "type": "Dialog" },
            { "op": "addInstance", "element": "MainScreen", "name": "Box", "type": "Container" },
            { "op": "setVariableReferences", "element": "MainScreen", "instance": "Box", "lines": ["Width = MyDialog.Body.Width"] }
            """);

        EditOk(projectPath, """{ "op": "renameInstance", "element": "Window", "name": "Body", "newName": "Content" }""");

        VariableReferenceLines(projectPath, "MainScreen").ShouldContain("Width = MyDialog.Content.Width");
        ShouldBeCleanAndStable(projectPath);
    }

    [Fact]
    public void RenameInstance_InBase_RenamesParentsSetThroughInstancesOfDerivedComponents()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Window" },
            { "op": "addInstance", "element": "Window", "name": "Body", "type": "Container" },
            { "op": "addComponent", "name": "Dialog", "baseType": "Window" },
            { "op": "addScreen", "name": "MainScreen" },
            { "op": "addInstance", "element": "MainScreen", "name": "MyDialog", "type": "Dialog" },
            { "op": "addInstance", "element": "MainScreen", "name": "Label", "type": "Text", "parent": "MyDialog.Body" }
            """);

        EditOk(projectPath, """{ "op": "renameInstance", "element": "Window", "name": "Body", "newName": "Content" }""");

        Load(projectPath).GetScreenSave("MainScreen")!.GetDefaultStateOrThrow().GetValue("Label.Parent").ShouldBe("MyDialog.Content");
        ShouldBeCleanAndStable(projectPath);
    }

    // Two components each define an instance named Body; renaming A's Body leaves paths through B's Body alone.
    [Fact]
    public void RenameInstance_SameNameInUnrelatedComponent_LeavesPathsThroughItAlone()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "A" },
            { "op": "addInstance", "element": "A", "name": "Body", "type": "Container" },
            { "op": "addComponent", "name": "B" },
            { "op": "addInstance", "element": "B", "name": "Body", "type": "Container" },
            { "op": "addScreen", "name": "Game" },
            { "op": "addInstance", "element": "Game", "name": "a1", "type": "A" },
            { "op": "addInstance", "element": "Game", "name": "b1", "type": "B" },
            { "op": "addInstance", "element": "Game", "name": "Label", "type": "Text", "parent": "b1.Body" },
            { "op": "addInstance", "element": "Game", "name": "Box", "type": "Container" },
            { "op": "setVariableReferences", "element": "Game", "instance": "Box", "lines": ["X = b1.Body.X", "Y = a1.Body.Y"] },
            { "op": "addCategory", "element": "Game", "name": "Modes" },
            { "op": "addState", "element": "Game", "category": "Modes", "name": "Wide" }
            """);
        GumProjectSave project = Load(projectPath);
        ScreenSave game = project.GetScreenSave("Game")!;
        StateSave state = game.GetDefaultStateOrThrow();
        state.Variables.Add(new VariableSave { Name = "a1.Body.X", Type = "float", SetsValue = true, Value = 1f });
        state.Variables.Add(new VariableSave { Name = "b1.Body.X", Type = "float", SetsValue = true, Value = 2f });
        StateSave wide = game.Categories.Single(item => item.Name == "Modes").States.Single(item => item.Name == "Wide");
        wide.Variables.Add(new VariableSave { Name = "a1.Body.Width", Type = "float", SetsValue = true, Value = 3f });
        wide.Variables.Add(new VariableSave { Name = "b1.Body.Width", Type = "float", SetsValue = true, Value = 4f });
        project.Save(projectPath, saveElements: true);

        EditOk(projectPath, """{ "op": "renameInstance", "element": "A", "name": "Body", "newName": "Content" }""");

        GumProjectSave after = Load(projectPath);
        ScreenSave gameAfter = after.GetScreenSave("Game")!;
        string[] names = gameAfter.GetDefaultStateOrThrow().Variables.Select(item => item.Name).ToArray();
        names.ShouldContain("a1.Content.X");
        names.ShouldContain("b1.Body.X");
        names.ShouldNotContain("b1.Content.X");
        string[] wideNames = gameAfter.Categories.Single(item => item.Name == "Modes").States.Single().Variables.Select(item => item.Name).ToArray();
        wideNames.ShouldContain("a1.Content.Width");
        wideNames.ShouldContain("b1.Body.Width");
        gameAfter.GetDefaultStateOrThrow().GetValue("Label.Parent").ShouldBe("b1.Body");
        string[] lines = VariableReferenceLines(projectPath, "Game");
        lines.ShouldContain("X = b1.Body.X");
        lines.ShouldContain("Y = a1.Content.Y");
        ShouldBeCleanAndStable(projectPath);
    }

    [Fact]
    public void RenameCategory_NeededByBehavior_IsRefused()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Card" },
            { "op": "addCategory", "element": "Card", "name": "Look" }
            """);
        GumProjectSave project = Load(projectPath);
        BehaviorSave behavior = new BehaviorSave { Name = "Styled" };
        behavior.Categories.Add(new StateSaveCategory { Name = "Look" });
        string behaviorFolder = Path.Combine(Folder(projectPath), "Behaviors");
        Directory.CreateDirectory(behaviorFolder);
        behavior.Save(Path.Combine(behaviorFolder, "Styled.behx"));
        project.BehaviorReferences.Add(new BehaviorReference { Name = "Styled" });
        project.GetComponentSave("Card")!.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Styled" });
        project.Save(projectPath, saveElements: true);
        Dictionary<string, string> before = Snapshot(projectPath);

        CliTestHelper result = Edit(projectPath, """{ "op": "renameCategory", "element": "Card", "name": "Look", "newName": "Style" }""");

        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("needed by the behavior \"Styled\"");
        Snapshot(projectPath).ShouldBe(before);
    }

    [Theory]
    [InlineData("""{ "op": "addAnimation", "element": "Card", "name": "Hide" }""", "renameElement")]
    [InlineData("""{ "op": "addKeyframe", "element": "Card", "animation": "Show", "state": "Default", "time": 1 }""", "renameInstance")]
    public void Rename_MixedWithAnimationOps_IsRefusedAndWritesNothing(string animationOp, string renameOp)
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Card" },
            { "op": "addInstance", "element": "Card", "name": "Box", "type": "Container" }
            """);
        WriteAnimations(projectPath, "Components", "Card", new AnimationSave { Name = "Show" });
        Dictionary<string, string> before = Snapshot(projectPath);
        string rename = renameOp == "renameElement"
            ? """{ "op": "renameElement", "name": "Card", "newName": "Panel" }"""
            : """{ "op": "renameInstance", "element": "Card", "name": "Box", "newName": "Crate" }""";

        CliTestHelper first = Edit(projectPath, animationOp + "," + rename);
        CliTestHelper second = Edit(projectPath, rename + "," + animationOp);

        first.ExitCode.ShouldBe(1);
        first.StandardError.ShouldContain("two runs");
        second.ExitCode.ShouldBe(1);
        second.StandardError.ShouldContain("two runs");
        Snapshot(projectPath).ShouldBe(before);
    }

    [Theory]
    [InlineData("""{ "op": "renameState", "element": "Text", "name": "A", "newName": "B" }""")]
    [InlineData("""{ "op": "renameCategory", "element": "Text", "name": "A", "newName": "B" }""")]
    [InlineData("""{ "op": "renameVariable", "element": "Text", "name": "A", "newName": "B" }""")]
    [InlineData("""{ "op": "renameInstance", "element": "Text", "name": "A", "newName": "B" }""")]
    public void Rename_OnStandardElement_IsRefused(string operation)
    {
        string projectPath = CreateEmptyProject();

        CliTestHelper result = Edit(projectPath, operation);

        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("standard element");
    }

    [Fact]
    public void RenameState_OfDefaultState_IsRefused()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """{ "op": "addComponent", "name": "Card" }""");

        CliTestHelper result = Edit(projectPath, """{ "op": "renameState", "element": "Card", "name": "Default", "newName": "Start" }""");

        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("default state");
    }

    #endregion

    #region Variable

    [Fact]
    public void RenameVariable_Custom_RenamesOnDerivedAndOnInstances()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Card" },
            { "op": "addVariable", "element": "Card", "name": "Score", "type": "int", "value": 3 },
            { "op": "addComponent", "name": "Fancy", "baseType": "Card" },
            { "op": "setVariable", "element": "Fancy", "name": "Score", "value": 9 },
            { "op": "addScreen", "name": "Menu" },
            { "op": "addInstance", "element": "Menu", "name": "Main", "type": "Card" },
            { "op": "setVariable", "element": "Menu", "name": "Main.Score", "value": 5 }
            """);

        EditOk(projectPath, """{ "op": "renameVariable", "element": "Card", "name": "Score", "newName": "Points" }""");

        GumProjectSave project = Load(projectPath);
        project.GetComponentSave("Card")!.GetDefaultStateOrThrow().GetVariableSave("Points").ShouldNotBeNull();
        project.GetComponentSave("Card")!.GetDefaultStateOrThrow().GetVariableSave("Score").ShouldBeNull();
        project.GetComponentSave("Fancy")!.GetDefaultStateOrThrow().GetVariableSave("Points")!.Value.ShouldBe(9);
        project.GetScreenSave("Menu")!.GetDefaultStateOrThrow().GetVariableSave("Main.Points")!.Value.ShouldBe(5);
        ShouldBeCleanAndStable(projectPath);
    }

    [Fact]
    public void RenameVariable_Exposed_RenamesTheExposedNameWhereItIsSet()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Card" },
            { "op": "addInstance", "element": "Card", "name": "Title", "type": "Text" },
            { "op": "exposeVariable", "element": "Card", "instance": "Title", "variable": "Text", "name": "Caption" },
            { "op": "addScreen", "name": "Menu" },
            { "op": "addInstance", "element": "Menu", "name": "Main", "type": "Card" },
            { "op": "setVariable", "element": "Menu", "name": "Main.Caption", "value": "Hello" }
            """);

        EditOk(projectPath, """{ "op": "renameVariable", "element": "Card", "name": "Caption", "newName": "Heading" }""");

        GumProjectSave project = Load(projectPath);
        project.GetComponentSave("Card")!.GetDefaultStateOrThrow().GetVariableSave("Title.Text")!.ExposedAsName.ShouldBe("Heading");
        project.GetScreenSave("Menu")!.GetDefaultStateOrThrow().GetVariableSave("Main.Heading")!.Value.ShouldBe("Hello");
        ShouldBeCleanAndStable(projectPath);
    }

    #endregion

    #region Behavior

    /// <summary>The default follows in the behavior file and in the project's override; a linked file is shared, so only the override changes (#9469).</summary>
    [Fact]
    public void RenameElement_UpdatesTheBehaviorsItIsTheDefaultOf()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """{ "op": "addComponent", "name": "Toggle" }""");
        GumProjectSave project = Load(projectPath);
        string behaviorFolder = Path.Combine(Folder(projectPath), "Behaviors");
        string sharedFolder = Path.Combine(TempDirectory, "Shared");
        Directory.CreateDirectory(behaviorFolder);
        Directory.CreateDirectory(sharedFolder);
        new BehaviorSave { Name = "Own", DefaultImplementation = "Toggle" }.Save(Path.Combine(behaviorFolder, "Own.behx"));
        new BehaviorSave { Name = "Overridden", DefaultImplementation = "Other" }.Save(Path.Combine(behaviorFolder, "Overridden.behx"));
        string sharedFile = Path.Combine(sharedFolder, "Linked.behx");
        new BehaviorSave { Name = "Linked", DefaultImplementation = "Toggle" }.Save(sharedFile);
        string sharedBefore = File.ReadAllText(sharedFile);
        project.BehaviorReferences.Add(new BehaviorReference { Name = "Own" });
        project.BehaviorReferences.Add(new BehaviorReference { Name = "Overridden", DefaultImplementationOverride = "Toggle" });
        project.BehaviorReferences.Add(new BehaviorReference { Name = "Linked", SourcePath = "../Shared/Linked.behx" });
        foreach (string behaviorName in new[] { "Own", "Overridden", "Linked" })
        {
            project.GetComponentSave("Toggle")!.Behaviors.Add(new ElementBehaviorReference { BehaviorName = behaviorName });
        }
        project.Save(projectPath, saveElements: true);

        EditOk(projectPath, """{ "op": "renameElement", "name": "Toggle", "newName": "Controls/Switch" }""");

        project = Load(projectPath);
        project.Behaviors.Select(item => item.DefaultImplementation).ShouldBe(new[] { "Controls/Switch", "Controls/Switch", "Controls/Switch" });
        File.ReadAllText(Path.Combine(behaviorFolder, "Own.behx")).ShouldContain("Controls/Switch");
        project.BehaviorReferences.Single(item => item.Name == "Own").DefaultImplementationOverride.ShouldBeNull();
        File.ReadAllText(sharedFile).ShouldBe(sharedBefore);
        CliTestHelper.Run("check", projectPath, "--json").StandardOutput.ShouldNotContain("GUM0054");
    }

    [Fact]
    public void RenameBehavior_UpdatesComponentReferencesProjectReferenceAndFile()
    {
        string projectPath = CreateEmptyProject();
        EditOk(projectPath, """{ "op": "addComponent", "name": "Card" }""");
        GumProjectSave project = Load(projectPath);
        BehaviorSave behavior = new BehaviorSave { Name = "Selectable" };
        string behaviorFolder = Path.Combine(Folder(projectPath), "Behaviors");
        Directory.CreateDirectory(behaviorFolder);
        behavior.Save(Path.Combine(behaviorFolder, "Selectable.behx"));
        project.BehaviorReferences.Add(new BehaviorReference { Name = "Selectable" });
        project.GetComponentSave("Card")!.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Selectable" });
        project.Save(projectPath, saveElements: true);

        EditOk(projectPath, """{ "op": "renameBehavior", "name": "Selectable", "newName": "Pickable" }""");

        project = Load(projectPath);
        project.Behaviors.Select(item => item.Name).ShouldBe(new[] { "Pickable" });
        project.BehaviorReferences.Select(item => item.Name).ShouldBe(new[] { "Pickable" });
        project.GetComponentSave("Card")!.Behaviors.Select(item => item.BehaviorName).ShouldBe(new[] { "Pickable" });
        File.Exists(Path.Combine(behaviorFolder, "Selectable.behx")).ShouldBeFalse();
        File.Exists(Path.Combine(behaviorFolder, "Pickable.behx")).ShouldBeTrue();
        ShouldBeCleanAndStable(projectPath);
    }

    [Fact]
    public void RenameBehavior_StandardFormsBehavior_IsRefused()
    {
        string projectPath = Path.Combine(TempDirectory, "Forms", "Forms.gumx");
        CliTestHelper.Run("new", projectPath).ExitCode.ShouldBe(0);

        CliTestHelper result = Edit(projectPath, """{ "op": "renameBehavior", "name": "ButtonBehavior", "newName": "Tappable" }""");

        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain("standard Gum Forms behavior");
    }

    #endregion

    [Fact]
    public void Schema_ListsTheRenameOps()
    {
        string schema = CliTestHelper.Run("edit", "--schema").StandardOutput;

        foreach (string op in new[] { "renameElement", "renameInstance", "renameState", "renameCategory", "renameVariable", "renameBehavior" })
        {
            schema.ShouldContain(op);
        }
    }
}
