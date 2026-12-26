using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// The names, places, output and refusals of <c>copyInstance</c> and <c>moveInstanceToElement</c>. That they write what the
/// tool writes is tested against the tool, in <c>CopyInstanceParityScenarioTests</c>.
/// </summary>
public class EditCopyInstanceTests : BaseTestClass
{
    [Fact]
    public void CopyInstance_CopiesTheChildrenValuesAndReferencesUnderNewNames()
    {
        string projectPath = CreateProject();

        CliTestHelper result = Edit(projectPath, """
            { "op": "copyInstance", "element": "Card", "instance": "Panel", "newName": "Second", "values": { "X": 50 }, "add": { "Width": 5 } }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        result.StandardOutput.ShouldContain("Copied \"Panel\" as \"Second\", \"Label\" as \"Label1\", \"Follower\" as \"Follower1\" in \"Card\".");
        ComponentSave card = Component(projectPath, "Card");
        card.Instances.Select(item => item.Name).ShouldBe(new[] { "Loose", "Panel", "Label", "Second", "Label1", "Follower1", "Follower", "Host" }, ignoreOrder: true);
        StateSave state = card.DefaultState!;
        state.GetValue("Second.X").ShouldBe(50f);
        state.GetValue("Second.Width").ShouldBe(205f);
        state.GetValue("Label1.Parent").ShouldBe("Second");
        state.GetValue("Label1.X").ShouldBe(30f);
        state.VariableLists.Single(item => item.Name == "Follower1.VariableReferences").ValueAsIList.Cast<string>()
            .ShouldBe(new[] { "Width = Label1.X" });
        state.GetValue("Panel.X").ShouldBeNull();
        ShouldPassCheck(projectPath);
    }

    [Theory]
    [InlineData("Host", "Host.Slot")]
    [InlineData("Host.Inner", "Host.Inner")]
    [InlineData("", null)]
    public void CopyInstance_Parent_IsAnInstanceASlotOrNothing(string parent, string? expected)
    {
        string projectPath = CreateProject();

        EditOk(projectPath, $$"""{ "op": "copyInstance", "element": "Card", "instance": "Label", "parent": "{{parent}}" }""");

        Component(projectPath, "Card").DefaultState!.GetValue("Label1.Parent").ShouldBe(expected);
        ShouldPassCheck(projectPath);
    }

    [Fact]
    public void CopyInstance_SeveralNewNames_GoWithTheInstancesInOrder()
    {
        string projectPath = CreateProject();

        EditOk(projectPath, """
            { "op": "copyInstance", "element": "Card", "instance": ["Follower", "Panel"], "newName": ["Label1", "Second"] }
            """);

        StateSave state = Component(projectPath, "Card").DefaultState!;
        state.GetValue("Label1.Parent").ShouldBe("Second");
        // Label is copied first, and the name it would get is given to Follower.
        state.GetValue("Label2.Parent").ShouldBe("Second");
        state.GetValue("Label2.X").ShouldBe(30f);
        ShouldPassCheck(projectPath);
    }

    [Fact]
    public void CopyInstance_KeepsTheValuesOfEveryStateAndNamesWhatItLeavesOut()
    {
        string projectPath = CreateProject();

        string output = EditOk(projectPath, """{ "op": "copyInstance", "element": "Card", "instance": "Panel" }""");

        output.ShouldNotContain("state Size/");
        output.ShouldContain("Not copied: the exposed name \"LabelX\" of \"Label.X\". Use exposeVariable");
        output.ShouldContain("Not copied: IsSlot of \"Panel\". Use setInstanceProperty");
        output.ShouldNotContain("has no parent");
        ComponentSave card = Component(projectPath, "Card");
        card.Categories.Single().States.Select(state => state.GetValue("Panel1.Width")).ShouldBe(new object[] { 100f, 400f });
        card.DefaultState!.Variables.Single(item => item.Name == "Label1.X").ExposedAsName.ShouldBeNullOrEmpty();
    }

    [Fact]
    public void CopyInstance_InAState_CopiesItsValuesAndSetsTheGivenOnesThere()
    {
        string projectPath = CreateProject();

        string output = EditOk(projectPath, """
            { "op": "copyInstance", "element": "Card", "instance": "Panel", "category": "Size", "state": "Big", "values": { "Height": 70 } }
            """);

        output.ShouldNotContain("state Size/");
        ComponentSave card = Component(projectPath, "Card");
        StateSave big = card.Categories.Single().States.Single(item => item.Name == "Big");
        big.GetValue("Panel1.Width").ShouldBe(400f);
        big.GetValue("Panel1.Height").ShouldBe(70f);
        card.Categories.Single().States.Single(item => item.Name == "Small").GetValue("Panel1.Width").ShouldBe(100f);
        card.DefaultState!.GetValue("Panel1.Height").ShouldBeNull();
        card.DefaultState.GetValue("Panel1.Width").ShouldBe(200f);
    }

    [Theory]
    [InlineData("Card", 200f)]
    [InlineData("Hud", null)]
    public void CopyInstance_InAnUncategorizedState_TakesTheDefaultValuesOnlyInTheSameElement(string toElement, float? expected)
    {
        string projectPath = CreateProject();
        EditOk(projectPath, """{ "op": "addState", "element": "Card", "name": "Extra" }""");

        string output = EditOk(projectPath, $$"""
            { "op": "copyInstance", "element": "Card", "instance": "Panel", "newName": "Copy", "toElement": "{{toElement}}", "state": "Extra" }
            """);

        ElementSave target = toElement == "Card" ? Component(projectPath, "Card") : Screen(projectPath, "Hud");
        target.DefaultState!.GetValue("Copy.Width").ShouldBe(expected);
        output.Contains("Width of \"Panel\" in \"Card\" state Default").ShouldBe(expected == null);
    }

    [Theory]
    [InlineData("Card")]
    [InlineData("Hud")]
    public void CopyInstance_InACategoryStateNamedDefault_DoesNotPutItsValuesInTheDefaultState(string toElement)
    {
        string projectPath = CreateProject();
        EditOk(projectPath, """
            { "op": "addCategory", "element": "Card", "name": "One" },
            { "op": "addState", "element": "Card", "category": "One", "name": "Default" },
            { "op": "setVariable", "element": "Card", "category": "One", "state": "Default", "name": "Panel.Height", "value": 999 }
            """);

        string output = EditOk(projectPath, $$"""
            { "op": "copyInstance", "element": "Card", "instance": "Panel", "newName": "Copy", "toElement": "{{toElement}}", "category": "One", "state": "Default" }
            """);

        bool isSameElement = toElement == "Card";
        ElementSave target = isSameElement ? Component(projectPath, "Card") : Screen(projectPath, "Hud");
        target.DefaultState!.GetValue("Copy.Width").ShouldBe(200f);
        target.DefaultState.GetValue("Copy.Height").ShouldBeNull();
        output.Contains("Not copied: Height of \"Panel\" in \"Card\" state One/Default.").ShouldBe(!isSameElement);
        if (isSameElement)
        {
            target.Categories.Single(item => item.Name == "One").States.Single().GetValue("Copy.Height").ShouldBe(999f);
        }
    }

    [Fact]
    public void CopyInstance_OfAnInheritedInstance_NamesTheValuesInTheStatesOfTheBase()
    {
        string projectPath = CreateProject();
        EditOk(projectPath, """{ "op": "addComponent", "name": "BigCard", "baseType": "Card" }""");

        string output = EditOk(projectPath, """{ "op": "copyInstance", "element": "BigCard", "instance": "Panel" }""");

        output.ShouldContain("Not copied: Width of \"Panel\" in \"Card\" state Size/Small, Size/Big.");
        Component(projectPath, "BigCard").DefaultState!.GetValue("Panel1.Width").ShouldBe(200f);
    }

    [Fact]
    public void CopyInstance_ToAnotherElement_TakesTheDefaultValuesAndSaysWhatStays()
    {
        string projectPath = CreateProject();

        string output = EditOk(projectPath, """
            { "op": "copyInstance", "element": "Card", "instance": "Label", "toElement": "Hud", "category": "Size", "state": "Big", "values": { "Y": 8 } }
            """);

        output.ShouldContain("Copied \"Label\" in \"Hud\".");
        output.ShouldContain("Not copied: FontSize of \"Label\" in \"Card\" state Size/Small, Size/Big.");
        output.ShouldContain("\"Label\" has no parent, because \"Panel\" stays in \"Card\". Use \"parent\" to choose one.");
        StateSave state = Screen(projectPath, "Hud").DefaultState!;
        state.GetValue("Label.X").ShouldBe(30f);
        state.GetValue("Label.Y").ShouldBe(8f);
        state.GetValue("Label.FontSize").ShouldBeNull();
        state.GetValue("Label.Parent").ShouldBeNull();
        ShouldPassCheck(projectPath);
    }

    [Fact]
    public void MoveInstanceToElement_TakesTheInstanceAndItsChildrenOutOfTheOldOne()
    {
        string projectPath = CreateProject();
        EditOk(projectPath, """
            { "op": "addInstance", "element": "Hud", "name": "Player", "type": "Card", "values": { "LabelX": 77 } }
            """);

        string output = EditOk(projectPath, """
            { "op": "moveInstanceToElement", "element": "Card", "instance": "Panel", "toElement": "Hud", "newName": "Menu", "anchor": "Center" }
            """);

        output.ShouldContain("Moved \"Panel\" as \"Menu\", \"Label\", \"Follower\" from \"Card\" to \"Hud\".");
        output.ShouldContain("Not moved: Width of \"Panel\" in \"Card\" state Size/Small, Size/Big.");
        output.ShouldContain("Removed \"Player.LabelX\" from \"Hud\", which set a value on a moved instance.");
        ComponentSave card = Component(projectPath, "Card");
        card.Instances.Select(item => item.Name).ShouldBe(new[] { "Loose", "Host" });
        card.AllStates.SelectMany(state => state.Variables).ShouldNotContain(item => item.SourceObject == "Panel" || item.SourceObject == "Label");
        StateSave hud = Screen(projectPath, "Hud").DefaultState!;
        hud.GetValue("Label.Parent").ShouldBe("Menu");
        hud.GetValue("Menu.Width").ShouldBe(200f);
        hud.GetValue("Menu.XOrigin").ShouldBe(global::RenderingLibrary.Graphics.HorizontalAlignment.Center);
        ShouldPassCheck(projectPath);
    }

    [Fact]
    public void MoveInstanceToElement_LeavesAnInheritedChildAndSaysSo()
    {
        string projectPath = CreateProject();
        EditOk(projectPath, """
            { "op": "addComponent", "name": "BigCard", "baseType": "Card" },
            { "op": "addInstance", "element": "BigCard", "name": "Own", "type": "Container" },
            { "op": "setVariable", "element": "BigCard", "name": "Loose.Parent", "value": "Own" }
            """);

        string output = EditOk(projectPath, """{ "op": "moveInstanceToElement", "element": "BigCard", "instance": "Own", "toElement": "Hud" }""");

        output.ShouldContain("\"Loose\" stays in \"BigCard\", because a base defines it.");
        Component(projectPath, "BigCard").GetInstance("Loose").ShouldNotBeNull();
        Screen(projectPath, "Hud").Instances.Select(item => item.Name).ShouldBe(new[] { "Own" });
        ShouldPassCheck(projectPath);
    }

    [Theory]
    [InlineData("""{ "op": "copyInstance", "element": "Card", "instance": "Nope" }""", "\"Card\" has no instance named \"Nope\"")]
    [InlineData("""{ "op": "copyInstance", "element": "Card", "instance": "Panel", "toElement": "Nope" }""", "no Screen or Component named \"Nope\" for \"toElement\"")]
    [InlineData("""{ "op": "copyInstance", "element": "Card", "instance": "Panel", "toElement": "Container" }""", "it is a standard element. Use another Screen or Component as \"toElement\"")]
    [InlineData("""{ "op": "copyInstance", "element": "Hud", "instance": "Player", "toElement": "Card" }""", "circular reference. Use another Screen or Component as \"toElement\"")]
    [InlineData("""{ "op": "copyInstance", "element": "Card", "instance": "Panel", "parent": "Nope" }""", "\"Card\" has no instance named \"Nope\" for \"parent\". Name one it has")]
    [InlineData("""{ "op": "copyInstance", "element": "Card", "instance": "Panel", "parent": "Host.Nope" }""", "Host.Nope")]
    [InlineData("""{ "op": "copyInstance", "element": "Card", "instance": "Loose", "parent": "Picky" }""", "cannot be added as a child")]
    [InlineData("""{ "op": "copyInstance", "element": "Card", "instance": "Panel", "newName": "Loose" }""", "\"newName\" \"Loose\" can't be used")]
    [InlineData("""{ "op": "copyInstance", "element": "Card", "instance": ["Panel", "Loose"], "newName": "Other" }""", "1 names for 2 instances")]
    [InlineData("""{ "op": "copyInstance", "element": "Card", "instance": "Panel", "category": "Size" }""", "category needs state")]
    [InlineData("""{ "op": "moveInstanceToElement", "element": "Card", "instance": "Panel", "toElement": "Card" }""", "Use setVariable on Parent")]
    [InlineData("""{ "op": "moveInstanceToElement", "element": "PickyCard", "instance": "Panel", "toElement": "Hud" }""", "Use copyInstance to copy it")]
    [InlineData("""{ "op": "moveInstanceToElement", "element": "Hud", "instance": "Player", "toElement": "Card" }""", "circular reference")]
    public void ARefusedOperation_SavesNothingAndSaysWhy(string operation, string expected)
    {
        string projectPath = CreateProject();
        EditOk(projectPath, """
            { "op": "addInstance", "element": "Hud", "name": "Player", "type": "Card" },
            { "op": "addInstance", "element": "Card", "name": "Picky", "type": "Container", "values": { "ContainedType": "Sprite" } },
            { "op": "addComponent", "name": "PickyCard", "baseType": "Card" }
            """);
        Dictionary<string, string> before = Snapshot(projectPath);

        CliTestHelper result = Edit(projectPath, operation);

        result.ExitCode.ShouldBe(1);
        (result.StandardOutput + result.StandardError).ShouldContain(expected);
        Snapshot(projectPath).ShouldBe(before);
    }

    // Loose holds nothing. Panel holds Label, whose X is exposed, and Follower, which reads Label. Host has two slots.
    private string CreateProject()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        EditOk(projectPath, """
            { "op": "addComponent", "name": "Box" },
            { "op": "addInstance", "element": "Box", "name": "Slot", "type": "Container" },
            { "op": "addInstance", "element": "Box", "name": "Inner", "type": "Container" },
            { "op": "setInstanceProperty", "element": "Box", "instance": "Inner", "property": "IsSlot", "value": true },
            { "op": "setVariable", "element": "Box", "name": "DefaultChildContainer", "value": "Slot" },
            { "op": "addComponent", "name": "Card" },
            { "op": "addInstance", "element": "Card", "name": "Loose", "type": "Container" },
            { "op": "addInstance", "element": "Card", "name": "Panel", "type": "Container", "values": { "Width": 200 } },
            { "op": "setInstanceProperty", "element": "Card", "instance": "Panel", "property": "IsSlot", "value": true },
            { "op": "addInstance", "element": "Card", "name": "Label", "type": "Text", "parent": "Panel", "values": { "X": 30 } },
            { "op": "exposeVariable", "element": "Card", "instance": "Label", "variable": "X", "name": "LabelX" },
            { "op": "addInstance", "element": "Card", "name": "Follower", "type": "Container", "parent": "Panel" },
            { "op": "setVariableReferences", "element": "Card", "instance": "Follower", "lines": ["Width = Label.X"] },
            { "op": "addInstance", "element": "Card", "name": "Host", "type": "Box" },
            { "op": "addCategory", "element": "Card", "name": "Size" },
            { "op": "addState", "element": "Card", "category": "Size", "name": "Small" },
            { "op": "addState", "element": "Card", "category": "Size", "name": "Big" },
            { "op": "setVariable", "element": "Card", "category": "Size", "state": "Big", "name": "Panel.Width", "value": 400 },
            { "op": "setVariable", "element": "Card", "category": "Size", "state": "Small", "name": "Panel.Width", "value": 100 },
            { "op": "setVariable", "element": "Card", "category": "Size", "state": "Big", "name": "Label.FontSize", "value": 40 },
            { "op": "addScreen", "name": "Hud" }
            """);
        return projectPath;
    }

    private CliTestHelper Edit(string projectPath, string operations)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, "{ \"version\": 1, \"operations\": [" + operations + "] }");
        return CliTestHelper.Run("edit", projectPath, path);
    }

    private string EditOk(string projectPath, string operations)
    {
        CliTestHelper result = Edit(projectPath, operations);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        return result.StandardOutput;
    }

    private static void ShouldPassCheck(string projectPath)
    {
        CliTestHelper check = CliTestHelper.Run("check", projectPath);
        check.ExitCode.ShouldBe(0, check.StandardOutput + check.StandardError);
    }

    private static ComponentSave Component(string projectPath, string name) => Load(projectPath).Components.Single(item => item.Name == name);

    private static ScreenSave Screen(string projectPath, string name) => Load(projectPath).Screens.Single(item => item.Name == name);

    private static GumProjectSave Load(string projectPath)
    {
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ObjectFinder.Self.GumProjectSave = project;
        return project;
    }

    private static Dictionary<string, string> Snapshot(string projectPath) =>
        Directory.GetFiles(Path.GetDirectoryName(projectPath)!, "*", SearchOption.AllDirectories)
            .ToDictionary(file => file, File.ReadAllText);
}
