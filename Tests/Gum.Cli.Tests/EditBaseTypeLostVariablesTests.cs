using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// #9599: after setBaseType nothing in the project keeps a value for a variable the component had only from its old
/// base. The tool's result for the same edit is in BaseTypeLostVariablesScenarioTests (Gum.Avalonia.Tests).
/// </summary>
public class EditBaseTypeLostVariablesTests : BaseTestClass
{
    // Root <- Card <- Derived <- Fancy. Outer exposes a Derived's BoxHeight again, and OuterDerived derives from Outer.
    private const string Scene = """
        { "op": "addComponent", "name": "Root" },
        { "op": "addInstance", "element": "Root", "name": "Box", "type": "Container" },
        { "op": "exposeVariable", "element": "Root", "instance": "Box", "variable": "Height", "name": "BoxHeight" },
        { "op": "addVariable", "element": "Root", "name": "Speed", "type": "float", "value": 1 },
        { "op": "addCategory", "element": "Root", "name": "Looks" },
        { "op": "addState", "element": "Root", "category": "Looks", "name": "Wide" },
        { "op": "addComponent", "name": "Card", "baseType": "Root" },
        { "op": "addInstance", "element": "Card", "name": "Pic", "type": "Sprite" },
        { "op": "exposeVariable", "element": "Card", "instance": "Pic", "variable": "Width", "name": "PicWidth" },
        { "op": "addComponent", "name": "Derived", "baseType": "Card" },
        { "op": "addVariable", "element": "Derived", "name": "Own", "type": "float", "value": 2 },
        { "op": "addComponent", "name": "Fancy", "baseType": "Derived" },
        { "op": "setVariable", "element": "Fancy", "name": "Speed", "value": 5 },
        { "op": "addComponent", "name": "Outer" },
        { "op": "addInstance", "element": "Outer", "name": "Inst", "type": "Derived" },
        { "op": "exposeVariable", "element": "Outer", "instance": "Inst", "variable": "BoxHeight", "name": "CardHeight" },
        { "op": "addComponent", "name": "OuterDerived", "baseType": "Outer" },
        { "op": "setVariable", "element": "OuterDerived", "name": "CardHeight", "value": 6 },
        { "op": "addComponent", "name": "Plain" },
        { "op": "addComponent", "name": "Same" },
        { "op": "addInstance", "element": "Same", "name": "Other", "type": "Container" },
        { "op": "exposeVariable", "element": "Same", "instance": "Other", "variable": "Height", "name": "BoxHeight" },
        { "op": "addComponent", "name": "OtherType" },
        { "op": "addVariable", "element": "OtherType", "name": "BoxHeight", "type": "string", "value": "tall" },
        { "op": "addScreen", "name": "Game" },
        { "op": "addInstance", "element": "Game", "name": "C", "type": "Card" },
        { "op": "addInstance", "element": "Game", "name": "D", "type": "Derived" },
        { "op": "addInstance", "element": "Game", "name": "F", "type": "Fancy" },
        { "op": "addInstance", "element": "Game", "name": "O", "type": "Outer" },
        { "op": "addInstance", "element": "Game", "name": "OD", "type": "OuterDerived" },
        { "op": "setVariable", "element": "Game", "name": "C.BoxHeight", "value": 40 },
        { "op": "setVariable", "element": "Game", "name": "D.BoxHeight", "value": 41 },
        { "op": "setVariable", "element": "Game", "name": "D.PicWidth", "value": 42 },
        { "op": "setVariable", "element": "Game", "name": "D.Speed", "value": 43 },
        { "op": "setVariable", "element": "Game", "name": "D.LooksState", "value": "Wide" },
        { "op": "setVariable", "element": "Game", "name": "D.Own", "value": 44 },
        { "op": "setVariable", "element": "Game", "name": "D.Width", "value": 45 },
        { "op": "setVariable", "element": "Game", "name": "F.BoxHeight", "value": 46 },
        { "op": "setVariable", "element": "Game", "name": "O.CardHeight", "value": 47 },
        { "op": "setVariable", "element": "Game", "name": "OD.CardHeight", "value": 48 },
        { "op": "addCategory", "element": "Game", "name": "Modes" },
        { "op": "addState", "element": "Game", "category": "Modes", "name": "Paused" },
        { "op": "setVariable", "element": "Game", "name": "D.BoxHeight", "value": 50, "category": "Modes", "state": "Paused" },
        { "op": "setVariable", "element": "Game", "name": "O.CardHeight", "value": 51, "category": "Modes", "state": "Paused" },
        { "op": "setVariable", "element": "Game", "name": "C.BoxHeight", "value": 52, "category": "Modes", "state": "Paused" }
        """;

    private static readonly string[] AlwaysKept = { "C.BoxHeight", "D.Own", "D.Width" };

    private string CreateScene(string moreOperations = "")
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        EditOk(projectPath, Scene + moreOperations);
        return projectPath;
    }

    private CliTestHelper Edit(string projectPath, string operations)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, "{ \"version\": 1, \"operations\": [" + operations + "] }");
        return CliTestHelper.Run("edit", projectPath, path);
    }

    private void EditOk(string projectPath, string operations)
    {
        CliTestHelper result = Edit(projectPath, operations);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }

    private static string SetBase(string baseType) =>
        $$"""{ "op": "setBaseType", "element": "Derived", "baseType": "{{baseType}}" }""";

    private static ElementSave Load(string projectPath, string element)
    {
        ObjectFinder.Self.GumProjectSave = new ProjectLoader().Load(projectPath).Project!;
        return ObjectFinder.Self.GetElementSave(element)!;
    }

    // Without the selectors a new element's default state gets.
    private static string[] Names(string projectPath, string element, string? state = null)
    {
        ElementSave loaded = Load(projectPath, element);
        StateSave stateSave = state == null ? loaded.DefaultState! : loaded.AllStates.Single(item => item.Name == state);
        return stateSave.Variables.Select(item => item.Name).Where(item => item is not ("State" or "ModesState")).ToArray();
    }

    private static Dictionary<string, string> Files(string projectPath) =>
        Directory.GetFiles(Path.GetDirectoryName(projectPath)!, "*", SearchOption.AllDirectories)
            .ToDictionary(file => file, File.ReadAllText);

    [Theory]
    [InlineData("Plain")]
    [InlineData("Container")]
    public void SetBaseType_RemovesEveryValueForAVariableOnlyTheOldBaseHad(string newBase)
    {
        string projectPath = CreateScene();

        EditOk(projectPath, SetBase(newBase));

        Names(projectPath, "Game").ShouldBe(AlwaysKept, ignoreOrder: true);
        Names(projectPath, "Game", "Paused").ShouldBe(new[] { "C.BoxHeight" });
        Names(projectPath, "Fancy").ShouldBeEmpty();
        Names(projectPath, "Outer").ShouldBeEmpty();
        Names(projectPath, "OuterDerived").ShouldBeEmpty();
        CliTestHelper.Run("check", projectPath).ExitCode.ShouldBe(0);
    }

    [Fact]
    public void SetBaseType_BackToTheOldBase_DoesNotBringTheValuesBack()
    {
        string projectPath = CreateScene();

        EditOk(projectPath, SetBase("Plain") + "," + SetBase("Card"));

        Names(projectPath, "Game").ShouldBe(AlwaysKept, ignoreOrder: true);
    }

    // An own value is stored on the old base's instance (Box.Height), which goes away.
    [Theory]
    [InlineData("")]
    [InlineData("""{ "op": "setVariable", "element": "Derived", "name": "BoxHeight", "value": 33 },""")]
    [InlineData("""{ "op": "setVariable", "element": "Fancy", "name": "BoxHeight", "value": 34 },""")]
    public void SetBaseType_KeepsTheValuesOfAVariableTheNewBaseAlsoHas(string ownValue)
    {
        string projectPath = CreateScene();

        EditOk(projectPath, ownValue + SetBase("Same"));

        Names(projectPath, "Game").ShouldBe(
            AlwaysKept.Concat(new[] { "D.BoxHeight", "F.BoxHeight", "O.CardHeight", "OD.CardHeight" }), ignoreOrder: true);
        Load(projectPath, "Game").DefaultState!.GetVariableSave("D.BoxHeight")!.Value.ShouldBe(41f);
        Load(projectPath, "Outer").DefaultState!.GetVariableSave("Inst.BoxHeight")!.ExposedAsName.ShouldBe("CardHeight");
    }

    [Theory]
    [InlineData("Derived", "Plain")]
    [InlineData("Fancy", "Plain")]
    [InlineData("Derived", "OtherType")]
    [InlineData("Fancy", "OtherType")]
    public void SetBaseType_RemovesTheValuesWhenAComponentStoresItsOwn(string storing, string newBase)
    {
        string projectPath = CreateScene();

        EditOk(projectPath, $$"""{ "op": "setVariable", "element": "{{storing}}", "name": "BoxHeight", "value": 33 },""" + SetBase(newBase));

        Names(projectPath, "Game").ShouldBe(AlwaysKept, ignoreOrder: true);
        Names(projectPath, "Outer").ShouldBeEmpty();
    }

    // The new type's BoxHeight is a string, which can't hold the number.
    [Theory]
    [InlineData("""{ "op": "setBaseType", "element": "Derived", "baseType": "OtherType" }""")]
    [InlineData("""{ "op": "setBaseType", "element": "Game", "instance": "D", "baseType": "OtherType" }""")]
    public void SetBaseType_RemovesAValueWhoseVariableNowHasAnotherType(string operation)
    {
        string projectPath = CreateScene();

        EditOk(projectPath, operation);

        Names(projectPath, "Game").ShouldNotContain("D.BoxHeight");
        Names(projectPath, "Game", "Paused").ShouldNotContain("D.BoxHeight");
    }

    [Fact]
    public void SetBaseType_RemovesAVariableExposedAgainUnderTheSameName()
    {
        string projectPath = CreateScene("""
            , { "op": "addComponent", "name": "Wrapper" }
            , { "op": "addInstance", "element": "Wrapper", "name": "Inst", "type": "Derived" }
            , { "op": "exposeVariable", "element": "Wrapper", "instance": "Inst", "variable": "BoxHeight", "name": "BoxHeight" }
            , { "op": "addInstance", "element": "Game", "name": "W", "type": "Wrapper" }
            , { "op": "setVariable", "element": "Game", "name": "W.BoxHeight", "value": 60 }
            """);

        EditOk(projectPath, SetBase("Plain"));

        Names(projectPath, "Wrapper").ShouldBeEmpty();
        Names(projectPath, "Game").ShouldNotContain("W.BoxHeight");
    }

    [Fact]
    public void SetBaseType_KeepsTheValuesOfAVariableAnInheritingComponentHasItself()
    {
        string projectPath = CreateScene("""
            , { "op": "addInstance", "element": "Fancy", "name": "Mine", "type": "Container" }
            , { "op": "setBaseType", "element": "Fancy", "baseType": "Plain" }
            , { "op": "exposeVariable", "element": "Fancy", "instance": "Mine", "variable": "Height", "name": "BoxHeight" }
            , { "op": "setVariable", "element": "Game", "name": "F.BoxHeight", "value": 46 }
            """);
        // An exposure under a name the base has too is refused, but a project can hold one.
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        project.Components.Single(item => item.Name == "Fancy").BaseType = "Derived";
        project.Save(projectPath, saveElements: true);

        EditOk(projectPath, SetBase("Plain"));

        Names(projectPath, "Game").ShouldBe(AlwaysKept.Append("F.BoxHeight"), ignoreOrder: true);
    }

    // As when the component's own exposed variable goes. Check names the line that reads it.
    [Fact]
    public void SetBaseType_KeepsReferenceLinesThatReadOrSetTheVariable()
    {
        const string Reads = "Width = Components/Derived.BoxHeight";
        const string Sets = "BoxHeight = D.Width";
        string projectPath = CreateScene($$"""
            , { "op": "addComponent", "name": "Reader" }
            , { "op": "setVariableReferences", "element": "Reader", "lines": ["{{Reads}}"] }
            , { "op": "setVariableReferences", "element": "Game", "instance": "D", "lines": ["{{Sets}}"] }
            """);

        EditOk(projectPath, SetBase("Plain"));

        Load(projectPath, "Reader").DefaultState!.GetVariableListSave("VariableReferences")!.ValueAsIList.ShouldBe(new[] { Reads });
        Load(projectPath, "Game").DefaultState!.GetVariableListSave("D.VariableReferences")!.ValueAsIList.ShouldBe(new[] { Sets });
        CliTestHelper.Run("check", projectPath).StandardOutput.ShouldContain("BoxHeight");
    }

    [Fact]
    public void ClearingAScreensBaseType_RemovesWhatAScreenDerivingFromItSets()
    {
        string projectPath = CreateScene("""
            , { "op": "addScreen", "name": "BaseScreen" }
            , { "op": "addVariable", "element": "BaseScreen", "name": "Speed", "type": "float", "value": 1 }
            , { "op": "addScreen", "name": "Middle" }
            , { "op": "setBaseType", "element": "Middle", "baseType": "BaseScreen" }
            , { "op": "addVariable", "element": "Middle", "name": "Own", "type": "float", "value": 2 }
            , { "op": "addScreen", "name": "Leaf" }
            , { "op": "setBaseType", "element": "Leaf", "baseType": "Middle" }
            , { "op": "setVariable", "element": "Leaf", "name": "Speed", "value": 3 }
            , { "op": "setVariable", "element": "Leaf", "name": "Own", "value": 4 }
            """);

        EditOk(projectPath, """{ "op": "setBaseType", "element": "Middle", "baseType": "" }""");

        Names(projectPath, "Leaf").ShouldBe(new[] { "Own" });
    }

    // What a behavior needs is the behavior's own data. Check then names the component that no longer has it.
    [Fact]
    public void SetBaseType_LeavesABehaviorThatNeedsALostVariable()
    {
        string projectPath = CreateScene();
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        BehaviorSave behavior = new BehaviorSave { Name = "Tall" };
        behavior.RequiredVariables.Variables.Add(new VariableSave { Name = "Speed", Type = "float" });
        project.BehaviorReferences.Add(new BehaviorReference { Name = "Tall" });
        project.Components.Single(item => item.Name == "Derived").Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Tall" });
        project.Save(projectPath, saveElements: true);
        string behaviorFile = Path.Combine(Path.GetDirectoryName(projectPath)!, "Behaviors", "Tall.behx");
        Directory.CreateDirectory(Path.GetDirectoryName(behaviorFile)!);
        behavior.Save(behaviorFile);
        string before = File.ReadAllText(behaviorFile);

        CliTestHelper result = Edit(projectPath, SetBase("Plain"));

        File.ReadAllText(behaviorFile).ShouldBe(before);
        (result.StandardOutput + result.StandardError).ShouldContain("Speed");
    }

    // The same cleanup when the exposed variable goes another way.
    [Theory]
    [InlineData("""{ "op": "removeInstance", "element": "Root", "name": "Box" }""")]
    [InlineData("""{ "op": "setBaseType", "element": "Root", "instance": "Box", "baseType": "Circle" }""")]
    public void LosingAnExposedVariable_RemovesTheVariableExposedFromItAgainAndItsValues(string operation)
    {
        // A Circle has no ClipsChildren.
        string projectPath = CreateScene("""
            , { "op": "exposeVariable", "element": "Root", "instance": "Box", "variable": "ClipsChildren", "name": "BoxClips" }
            , { "op": "exposeVariable", "element": "Outer", "instance": "Inst", "variable": "BoxClips", "name": "CardClips" }
            , { "op": "setVariable", "element": "Game", "name": "O.CardClips", "value": true }
            """);

        EditOk(projectPath, operation);

        Names(projectPath, "Game").ShouldNotContain("O.CardClips");
        Names(projectPath, "Outer").ShouldNotContain("Inst.BoxClips");
    }

    [Fact]
    public void SetBaseType_Refused_ChangesNoFile()
    {
        string projectPath = CreateScene();
        Dictionary<string, string> before = Files(projectPath);

        Edit(projectPath, SetBase("Fancy")).ExitCode.ShouldNotBe(0);

        Files(projectPath).ShouldBe(before);
    }

    // Values an earlier Gum left behind load and stay until the next base type change.
    [Fact]
    public void AnUnrelatedEdit_LeavesValuesLeftBehindByAnEarlierVersion()
    {
        string projectPath = CreateScene();
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        project.Components.Single(item => item.Name == "Derived").BaseType = "Plain";
        project.Save(projectPath, saveElements: true);
        string[] before = Names(projectPath, "Game");

        EditOk(projectPath, """{ "op": "setVariable", "element": "Game", "name": "D.Width", "value": 99 }""");

        Names(projectPath, "Game").ShouldBe(before, ignoreOrder: true);
        before.ShouldContain("D.BoxHeight");
    }
}
