using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// Ops that change a value another row reads leave the project propagation-consistent, like the tool's
/// Variables tab does (#8383).
/// </summary>
public class EditReferenceCascadeTests : BaseTestClass
{
    private string CreateEmptyProject()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        return projectPath;
    }

    private void Edit(string projectPath, string json)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, json);
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, path);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }

    private static GumProjectSave Load(string projectPath) => new ProjectLoader().Load(projectPath).Project!;

    private void AssertConsistent(string projectPath)
    {
        CliTestHelper.Run("check", projectPath).ExitCode.ShouldBe(0);
        CliTestHelper.Run("check-references", projectPath).ExitCode.ShouldBe(0);

        Dictionary<string, string> before = ReadFiles(projectPath);
        CliTestHelper.Run("resave", projectPath).ExitCode.ShouldBe(0);
        ReadFiles(projectPath).ShouldBe(before);
    }

    private static Dictionary<string, string> ReadFiles(string projectPath) =>
        Directory.GetFiles(Path.GetDirectoryName(projectPath)!, "*", SearchOption.AllDirectories)
            .ToDictionary(file => file, File.ReadAllText);

    private const string MainMenuSetup = """
        { "version": 1, "operations": [
          { "op": "addScreen", "name": "MainMenu" },
          { "op": "addInstance", "element": "MainMenu", "name": "PlayButton", "type": "Container" },
          { "op": "addInstance", "element": "MainMenu", "name": "QuitButton", "type": "Container" },
          { "op": "setVariable", "element": "MainMenu", "name": "PlayButton.Width", "value": 300 },
          { "op": "setVariableReferences", "element": "MainMenu", "instance": "QuitButton", "lines": [ "Width = PlayButton.Width / 2" ] }
        ] }
        """;

    [Fact]
    public void SetVariable_UpdatesAnInstanceRowInTheSameStateThatReadsIt()
    {
        string projectPath = CreateEmptyProject();
        Edit(projectPath, MainMenuSetup);
        Load(projectPath).Screens.Single().DefaultState!.GetValue("QuitButton.Width").ShouldBe(150f);

        Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "setVariable", "element": "MainMenu", "name": "PlayButton.Width", "value": 100 }
            ] }
            """);

        Load(projectPath).Screens.Single().DefaultState!.GetValue("QuitButton.Width").ShouldBe(50f);
        AssertConsistent(projectPath);
    }

    [Fact]
    public void SetVariable_InTheSameBatchAsTheReferenceRow_UpdatesTheReader()
    {
        string projectPath = CreateEmptyProject();
        Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addScreen", "name": "MainMenu" },
              { "op": "addInstance", "element": "MainMenu", "name": "PlayButton", "type": "Container" },
              { "op": "addInstance", "element": "MainMenu", "name": "QuitButton", "type": "Container" },
              { "op": "setVariable", "element": "MainMenu", "name": "PlayButton.Width", "value": 300 },
              { "op": "setVariableReferences", "element": "MainMenu", "instance": "QuitButton", "lines": [ "Width = PlayButton.Width / 2" ] },
              { "op": "setVariable", "element": "MainMenu", "name": "PlayButton.Width", "value": 100 }
            ] }
            """);

        Load(projectPath).Screens.Single().DefaultState!.GetValue("QuitButton.Width").ShouldBe(50f);
        AssertConsistent(projectPath);
    }

    [Fact]
    public void SetVariable_UpdatesAnotherStateOfTheSameElementThatReadsIt()
    {
        string projectPath = CreateEmptyProject();
        Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Panel", "baseType": "Container" },
              { "op": "addInstance", "element": "Panel", "name": "PlayButton", "type": "Container" },
              { "op": "addCategory", "element": "Panel", "name": "Size" },
              { "op": "addState", "element": "Panel", "category": "Size", "name": "Big" },
              { "op": "setVariableReferences", "element": "Panel", "category": "Size", "state": "Big", "lines": [ "Height = PlayButton.Width * 2" ] },
              { "op": "setVariable", "element": "Panel", "name": "PlayButton.Width", "value": 40 }
            ] }
            """);

        Load(projectPath).Components.Single().Categories.Single().States.Single().GetValue("Height").ShouldBe(80f);
        AssertConsistent(projectPath);
    }

    [Fact]
    public void SetVariable_UpdatesAnotherElementThatReadsIt()
    {
        string projectPath = CreateEmptyProject();
        Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Bar" },
              { "op": "addInstance", "element": "Bar", "name": "Total", "type": "Container" },
              { "op": "addComponent", "name": "Hud" },
              { "op": "setVariable", "element": "Bar", "name": "Total.Width", "value": 10 },
              { "op": "setVariableReferences", "element": "Hud", "lines": [ "Width = Components/Bar.Total.Width + 1" ] },
              { "op": "setVariable", "element": "Bar", "name": "Total.Width", "value": 70 }
            ] }
            """);

        Load(projectPath).Components.Single(item => item.Name == "Hud").DefaultState!.GetValue("Width").ShouldBe(71f);
        AssertConsistent(projectPath);
    }

    [Fact]
    public void ClearVariable_UpdatesTheRowsThatReadIt()
    {
        string projectPath = CreateEmptyProject();
        Edit(projectPath, MainMenuSetup);

        Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "clearVariable", "element": "MainMenu", "name": "PlayButton.Width" }
            ] }
            """);

        GumProjectSave project = Load(projectPath);
        StateSave state = project.Screens.Single().DefaultState!;
        state.GetVariableSave("PlayButton.Width").ShouldBeNull();
        state.GetValue("QuitButton.Width").ShouldBe(75f);
        AssertConsistent(projectPath);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"Width = Src.Width\"")]
    public void SetVariableReferences_RemovingARowWithANestedTarget_RemovesTheValueItWrote(string newLines)
    {
        string projectPath = CreateEmptyProject();
        Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Inner" },
              { "op": "addInstance", "element": "Inner", "name": "Box", "type": "Container" },
              { "op": "addScreen", "name": "Main" },
              { "op": "addInstance", "element": "Main", "name": "InnerInst", "type": "Inner" },
              { "op": "addInstance", "element": "Main", "name": "Src", "type": "Container" },
              { "op": "setVariable", "element": "Main", "name": "Src.Width", "value": 30 }
            ] }
            """);
        // A row with a nested target and the value it stored, as a project file can hold them.
        GumProjectSave project = Load(projectPath);
        StateSave main = project.Screens.Single().DefaultState!;
        main.VariableLists.Add(new VariableListSave<string>
        {
            Name = "InnerInst.VariableReferences",
            Type = "string",
            Value = new List<string> { "Box.Width = Src.Width" },
        });
        main.Variables.Add(new VariableSave { Name = "InnerInst.Box.Width", Type = "float", Value = 30f, SetsValue = true });
        project.Save(projectPath, saveElements: true);
        CliTestHelper.Run("check", projectPath).ExitCode.ShouldBe(0, "a stored nested value is not an error");

        Edit(projectPath, $$"""
            { "version": 1, "operations": [
              { "op": "setVariableReferences", "element": "Main", "instance": "InnerInst", "lines": [ {{newLines}} ] }
            ] }
            """);

        Load(projectPath).Screens.Single().DefaultState!.GetVariableSave("InnerInst.Box.Width").ShouldBeNull();
    }

    [Theory]
    [InlineData("""{ "op": "clearVariable", "element": "Main", "name": "InnerInst.Width" }""")]
    [InlineData("""{ "op": "setVariableReferences", "element": "Inner", "instance": "Box", "lines": [ ] }""")]
    [InlineData("""{ "op": "setVariableReferences", "element": "Inner", "instance": "Box", "lines": [ "Width = 10" ] }""")]
    public void RemovingWhatCarriedAValueIntoAnInstance_RemovesTheCarriedValue(string removingOperation)
    {
        // Box.Width follows Inner.Width, so setting InnerInst.Width on Main also stores InnerInst.Box.Width there.
        string projectPath = CreateEmptyProject();
        Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Inner" },
              { "op": "addInstance", "element": "Inner", "name": "Box", "type": "Container" },
              { "op": "setVariableReferences", "element": "Inner", "instance": "Box", "lines": [ "Width = Components/Inner.Width" ] },
              { "op": "addScreen", "name": "Main" },
              { "op": "addInstance", "element": "Main", "name": "InnerInst", "type": "Inner" },
              { "op": "setVariable", "element": "Main", "name": "InnerInst.Width", "value": 77 }
            ] }
            """);
        Load(projectPath).Screens.Single().DefaultState!.GetValue("InnerInst.Box.Width").ShouldBe(77f);

        Edit(projectPath, $$"""{ "version": 1, "operations": [ {{removingOperation}} ] }""");

        Load(projectPath).Screens.Single().DefaultState!.GetVariableSave("InnerInst.Box.Width").ShouldBeNull();
    }

    private const string PanelWithStateReader = """
        { "version": 1, "operations": [
          { "op": "addComponent", "name": "Panel", "baseType": "Container" },
          { "op": "addInstance", "element": "Panel", "name": "C", "type": "Container" },
          { "op": "addCategory", "element": "Panel", "name": "Size" },
          { "op": "addState", "element": "Panel", "category": "Size", "name": "Big" },
          { "op": "setVariable", "element": "Panel", "name": "C.Width", "value": 500 },
          { "op": "setVariableReferences", "element": "Panel", "category": "Size", "state": "Big", "lines": [ "Height = C.Width * 2" ] }
        ] }
        """;

    [Fact]
    public void SetVariable_UpdatesAStateRowThatReadsAnInstanceVariable()
    {
        string projectPath = CreateEmptyProject();
        Edit(projectPath, PanelWithStateReader);

        Edit(projectPath, """
            { "version": 1, "operations": [ { "op": "setVariable", "element": "Panel", "name": "C.Width", "value": 40 } ] }
            """);

        Load(projectPath).Components.Single().Categories.Single().States.Single().GetValue("Height").ShouldBe(80f);
        AssertConsistent(projectPath);
    }

    [Fact]
    public void ClearVariable_UpdatesAnotherElementThatReadsIt()
    {
        string projectPath = CreateEmptyProject();
        Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Bar" },
              { "op": "addInstance", "element": "Bar", "name": "Total", "type": "Container" },
              { "op": "addComponent", "name": "Hud" },
              { "op": "setVariable", "element": "Bar", "name": "Total.Width", "value": 10 },
              { "op": "setVariableReferences", "element": "Hud", "lines": [ "Width = Components/Bar.Total.Width + 1" ] },
              { "op": "clearVariable", "element": "Bar", "name": "Total.Width" }
            ] }
            """);

        Load(projectPath).Components.Single(item => item.Name == "Hud").DefaultState!.GetValue("Width").ShouldBe(151f);
        AssertConsistent(projectPath);
    }

    // Hud's Cap is a Label with the Big state picked, and its height follows its width (#9569).
    [Theory]
    [InlineData("""{ "op": "removeState", "element": "Label", "category": "Size", "name": "Big" }""", 77f)]
    [InlineData("""{ "op": "removeCategory", "element": "Label", "name": "Size" }""", 77f)]
    [InlineData("""{ "op": "setBaseType", "element": "Hud", "instance": "Cap", "baseType": "Other" }""", 30f)]
    [InlineData("""{ "op": "setBaseType", "element": "Plain", "baseType": "Other" }""", 30f)]
    public void RemovingAPickedStateOrChangingABaseType_UpdatesTheLinesThatReadTheOldValue(string operation, float expected)
    {
        string projectPath = CreateEmptyProject();
        Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Label" },
              { "op": "setVariable", "element": "Label", "name": "Width", "value": 77 },
              { "op": "addCategory", "element": "Label", "name": "Size" },
              { "op": "addState", "element": "Label", "category": "Size", "name": "Big" },
              { "op": "setVariable", "element": "Label", "category": "Size", "state": "Big", "name": "Width", "value": 200 },
              { "op": "addComponent", "name": "Other" },
              { "op": "setVariable", "element": "Other", "name": "Width", "value": 30 },
              { "op": "addComponent", "name": "Plain", "baseType": "Label" },
              { "op": "setVariableReferences", "element": "Plain", "lines": [ "Height = Width" ] },
              { "op": "addScreen", "name": "Hud" },
              { "op": "addInstance", "element": "Hud", "name": "Cap", "type": "Label" },
              { "op": "setVariable", "element": "Hud", "name": "Cap.SizeState", "value": "Big" },
              { "op": "setVariableReferences", "element": "Hud", "instance": "Cap", "lines": [ "Height = @Width" ] }
            ] }
            """);
        bool isPlain = operation.Contains("Plain");
        object? Height()
        {
            GumProjectSave project = Load(projectPath);
            return isPlain
                ? project.Components.Single(item => item.Name == "Plain").DefaultState!.GetValue("Height")
                : project.Screens.Single().DefaultState!.GetValue("Cap.Height");
        }
        Height().ShouldBe(isPlain ? 77f : 200f);

        Edit(projectPath, """{ "version": 1, "operations": [ """ + operation + " ] }");

        Height().ShouldBe(expected);
        AssertConsistent(projectPath);
    }

    // Big inherits Card's line Cap.Height = @Width, and Huge inherits it through Big (#9608).
    private const string InheritedLineSetup = """
        { "version": 1, "operations": [
          { "op": "addComponent", "name": "Card" },
          { "op": "addInstance", "element": "Card", "name": "Cap", "type": "Container" },
          { "op": "setVariable", "element": "Card", "name": "Cap.Width", "value": 60 },
          { "op": "setVariableReferences", "element": "Card", "instance": "Cap", "lines": [ "Height = @Width" ] },
          { "op": "addComponent", "name": "Big", "baseType": "Card" },
          { "op": "addComponent", "name": "Huge", "baseType": "Big" },
          { "op": "setVariable", "element": "Big", "name": "Cap.Width", "value": 200 },
          { "op": "setVariable", "element": "Huge", "name": "Cap.Width", "value": 300 }
        ] }
        """;

    [Theory]
    [InlineData("""{ "op": "setVariable", "element": "Card", "name": "Cap.X", "value": 1 }""", 60f, 200f, 300f)]
    [InlineData("""{ "op": "clearVariable", "element": "Big", "name": "Cap.Width" }""", 60f, null, 300f)]
    [InlineData("""{ "op": "setVariable", "element": "Big", "name": "Cap.Width", "value": 300 }""", 60f, 300f, null)]
    [InlineData("""{ "op": "setVariable", "element": "Card", "name": "Cap.Width", "value": 200 }""", 200f, null, 300f)]
    [InlineData("""{ "op": "setVariableReferences", "element": "Card", "instance": "Cap", "lines": [ "Height = @Width * 2" ] }""", 120f, 400f, 600f)]
    [InlineData("""{ "op": "setVariableReferences", "element": "Card", "instance": "Cap", "lines": [ ] }""", 60f, null, null)]
    [InlineData("""{ "op": "removeInstance", "element": "Card", "name": "Cap" }""", null, null, null)]
    [InlineData("""{ "op": "setBaseType", "element": "Big", "baseType": "Container" }""", 60f, null, null)]
    public void AnInheritedLine_StoresItsResultOnlyWhereItDiffers(string operation, float? card, float? big, float? huge)
    {
        string projectPath = CreateEmptyProject();
        Edit(projectPath, InheritedLineSetup);

        Edit(projectPath, """{ "version": 1, "operations": [ """ + operation + " ] }");

        GumProjectSave project = Load(projectPath);
        new[] { "Card", "Big", "Huge" }
            .Select(name => (float?)project.Components.Single(item => item.Name == name).DefaultState!.GetValue("Cap.Height"))
            .ShouldBe(new[] { card, big, huge });
        AssertConsistent(projectPath);
    }

    [Fact]
    public void Check_ReportsAnInheritedLineWhoseResultIsNotStored()
    {
        string projectPath = CreateEmptyProject();
        Edit(projectPath, InheritedLineSetup);
        GumProjectSave project = Load(projectPath);
        project.Components.Single(item => item.Name == "Big").DefaultState!.Variables.RemoveAll(item => item.Name == "Cap.Height");
        project.Save(projectPath, saveElements: true);

        string output = CliTestHelper.Run("check", projectPath).StandardOutput;

        output.ShouldContain("\"Cap.Height\" is inherited as 60");
    }
}
