using System.Xml.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// #8365: edit keeps components that derive from another component in sync with it, as the tool's
/// InheritanceLogic does. Instances are read from the saved files: the loader repairs missing DefinedByBase
/// instances in memory, which would hide what edit wrote.
/// </summary>
public class EditInheritanceSyncTests : BaseTestClass
{
    private string CreateEmptyProject()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        return projectPath;
    }

    private CliTestHelper Edit(string projectPath, string json)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, json);
        return CliTestHelper.Run("edit", projectPath, path);
    }

    private static List<(string Name, string BaseType, bool DefinedByBase)> SavedInstances(string projectPath, string component) =>
        XDocument.Load(Path.Combine(Path.GetDirectoryName(projectPath)!, "Components", component + ".gucx"))
            .Descendants("Instance")
            .Select(item => (item.Attribute("Name")!.Value, item.Attribute("BaseType")!.Value,
                item.Attribute("DefinedByBase")?.Value == "true"))
            .ToList();

    private static string[] InheritedNames(string projectPath, string component) =>
        SavedInstances(projectPath, component).Where(item => item.DefinedByBase).Select(item => item.Name).ToArray();

    private const string BaseWithTwoInstances = """
        { "op": "addComponent", "name": "Base" },
        { "op": "addInstance", "element": "Base", "name": "Background", "type": "NineSlice" },
        { "op": "addInstance", "element": "Base", "name": "Label", "type": "Text" }
        """;

    [Fact]
    public void AddComponent_WithComponentBase_CopiesTheBaseInstancesAsDefinedByBase()
    {
        string projectPath = CreateEmptyProject();

        CliTestHelper result = Edit(projectPath, $$"""
            { "version": 1, "operations": [
              {{BaseWithTwoInstances}},
              { "op": "addComponent", "name": "Derived", "baseType": "Base" }
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        SavedInstances(projectPath, "Derived").ShouldBe(new[]
        {
            ("Background", "NineSlice", true),
            ("Label", "Text", true),
        });
        CliTestHelper.Run("check", projectPath).ExitCode.ShouldBe(0);
    }

    [Fact]
    public void SetAndClearVariable_OnInheritedInstance_Apply()
    {
        string projectPath = CreateEmptyProject();

        CliTestHelper result = Edit(projectPath, $$"""
            { "version": 1, "operations": [
              {{BaseWithTwoInstances}},
              { "op": "addComponent", "name": "Derived", "baseType": "Base" },
              { "op": "setVariable", "element": "Derived", "name": "Background.Width", "value": 77 },
              { "op": "setVariable", "element": "Derived", "name": "Label.Text", "value": "Hi" },
              { "op": "clearVariable", "element": "Derived", "name": "Label.Text" }
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ObjectFinder.Self.GumProjectSave = project;
        ComponentSave derived = project.GetComponentSave("Derived")!;
        derived.DefaultState.GetValue("Background.Width").ShouldBe(77f);
        derived.DefaultState.GetVariableSave("Label.Text").ShouldBeNull();
        CliTestHelper.Run("check", projectPath).ExitCode.ShouldBe(0);
    }

    [Fact]
    public void ExposeVariable_OfAnInheritedInstance_IsSettableOnInstancesOfTheDerived()
    {
        string projectPath = CreateEmptyProject();

        CliTestHelper result = Edit(projectPath, $$"""
            { "version": 1, "operations": [
              {{BaseWithTwoInstances}},
              { "op": "addComponent", "name": "Derived", "baseType": "Base" },
              { "op": "exposeVariable", "element": "Derived", "instance": "Background", "variable": "Visible", "name": "BackgroundVisible" },
              { "op": "addScreen", "name": "Game" },
              { "op": "addInstance", "element": "Game", "name": "D", "type": "Derived" },
              { "op": "setVariable", "element": "Game", "name": "D.BackgroundVisible", "value": false }
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project.ShouldNotBeNull();
        project.GetComponentSave("Derived").ShouldNotBeNull().GetDefaultStateOrThrow()
            .GetVariableSave("Background.Visible").ShouldNotBeNull().ExposedAsName.ShouldBe("BackgroundVisible");
        project.GetComponentSave("Base").ShouldNotBeNull().GetDefaultStateOrThrow()
            .Variables.ShouldNotContain(variable => variable.ExposedAsName == "BackgroundVisible");
        project.Screens.Single().GetDefaultStateOrThrow().GetVariableSave("D.BackgroundVisible").ShouldNotBeNull().Value.ShouldBe(false);
        CliTestHelper.Run("check", projectPath).ExitCode.ShouldBe(0);
    }

    [Fact]
    public void AddInstance_ToBase_AddsItToEveryDerivedComponentInOrder()
    {
        string projectPath = CreateEmptyProject();

        CliTestHelper result = Edit(projectPath, $$"""
            { "version": 1, "operations": [
              {{BaseWithTwoInstances}},
              { "op": "addComponent", "name": "Derived", "baseType": "Base" },
              { "op": "addComponent", "name": "GrandChild", "baseType": "Derived" },
              { "op": "addInstance", "element": "Base", "name": "Kid", "type": "Sprite" }
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        InheritedNames(projectPath, "Derived").ShouldBe(new[] { "Background", "Label", "Kid" });
        InheritedNames(projectPath, "GrandChild").ShouldBe(new[] { "Background", "Label", "Kid" });
        CliTestHelper.Run("check", projectPath).ExitCode.ShouldBe(0);
    }

    [Fact]
    public void RemoveInstance_FromBase_RemovesItFromDerivedComponents()
    {
        string projectPath = CreateEmptyProject();

        CliTestHelper result = Edit(projectPath, $$"""
            { "version": 1, "operations": [
              {{BaseWithTwoInstances}},
              { "op": "addComponent", "name": "Derived", "baseType": "Base" },
              { "op": "removeInstance", "element": "Base", "name": "Background" }
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        InheritedNames(projectPath, "Derived").ShouldBe(new[] { "Label" });
        CliTestHelper.Run("check", projectPath).ExitCode.ShouldBe(0);
    }

    [Fact]
    public void RemoveInstance_InheritedInstanceOnDerived_IsRefusedLikeTheTool()
    {
        string projectPath = CreateEmptyProject();

        CliTestHelper result = Edit(projectPath, $$"""
            { "version": 1, "operations": [
              {{BaseWithTwoInstances}},
              { "op": "addComponent", "name": "Derived", "baseType": "Base" },
              { "op": "removeInstance", "element": "Derived", "name": "Background" }
            ] }
            """);

        result.ExitCode.ShouldBe(1);
        (result.StandardOutput + result.StandardError).ShouldContain("defined in a base object");
    }

    [Fact]
    public void ExtractToComponent_Replace_KeepsDerivedComponentsOfTheSourceInSync()
    {
        string projectPath = CreateEmptyProject();

        CliTestHelper result = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Panel" },
              { "op": "addInstance", "element": "Panel", "name": "Box", "type": "Container" },
              { "op": "addInstance", "element": "Panel", "name": "Inside", "type": "Text", "parent": "Box" },
              { "op": "addComponent", "name": "DerivedPanel", "baseType": "Panel" },
              { "op": "extractToComponent", "element": "Panel", "instance": "Box", "name": "BoxPart", "replace": true }
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        SavedInstances(projectPath, "DerivedPanel").ShouldBe(new[] { ("Box", "BoxPart", true) });
        CliTestHelper.Run("check", projectPath).ExitCode.ShouldBe(0);
    }

    [Fact]
    public void ExtractToComponent_Replace_RepointsReferencesAndDerivedValuesOfAnExposedVariable()
    {
        string projectPath = CreateEmptyProject();

        CliTestHelper result = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Panel" },
              { "op": "addInstance", "element": "Panel", "name": "Box", "type": "Container" },
              { "op": "addInstance", "element": "Panel", "name": "Inside", "type": "Text", "parent": "Box" },
              { "op": "addInstance", "element": "Panel", "name": "Caption", "type": "Text" },
              { "op": "exposeVariable", "element": "Panel", "instance": "Inside", "variable": "Text", "name": "InsideText" },
              { "op": "setVariableReferences", "element": "Panel", "instance": "Caption", "lines": [ "Text = Inside.Text" ] },
              { "op": "addComponent", "name": "DerivedPanel", "baseType": "Panel" },
              { "op": "setVariable", "element": "DerivedPanel", "name": "Inside.Text", "value": "Derived" },
              { "op": "extractToComponent", "element": "Panel", "instance": "Box", "name": "BoxPart", "replace": true }
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project.ShouldNotBeNull();
        ElementSave panel = project.Components.Single(item => item.Name == "Panel");
        panel.DefaultState.ShouldNotBeNull();
        panel.DefaultState.VariableLists.Single(item => item.Name == "Caption.VariableReferences").ValueAsIList
            .ShouldBe(new object[] { "Text = Box.InsideText" });
        ElementSave derived = project.Components.Single(item => item.Name == "DerivedPanel");
        derived.DefaultState.ShouldNotBeNull();
        derived.DefaultState.GetValue("Box.InsideText").ShouldBe("Derived");
        derived.DefaultState.GetVariableSave("Inside.Text").ShouldBeNull();
    }

    // The tool's result for the same edits is in RemoveFromBaseScenarioTests (Gum.Avalonia.Tests).
    [Theory]
    [InlineData("""{ "op": "removeInstance", "element": "Card", "name": "Box" }""")]
    [InlineData("""{ "op": "setBaseType", "element": "Derived", "baseType": "Other" }""")]
    public void ABaseLosingAContainer_MovesTheDerivedComponentsOwnChildrenUp_AndDropsTheirValuesForIt(string operation)
    {
        string projectPath = CreateEmptyProject();

        CliTestHelper result = Edit(projectPath, $$"""
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Card" },
              { "op": "addInstance", "element": "Card", "name": "Outer", "type": "Container" },
              { "op": "addInstance", "element": "Card", "name": "Box", "type": "Container", "parent": "Outer" },
              { "op": "addComponent", "name": "Other" },
              { "op": "addInstance", "element": "Other", "name": "Outer", "type": "Container" },
              { "op": "addComponent", "name": "Derived", "baseType": "Card" },
              { "op": "addInstance", "element": "Derived", "name": "Icon", "type": "Sprite", "parent": "Box" },
              { "op": "setVariable", "element": "Derived", "name": "Box.X", "value": 12 },
              { "op": "exposeVariable", "element": "Derived", "instance": "Box", "variable": "Height", "name": "BoxHeight" },
              { "op": "addComponent", "name": "Deep", "baseType": "Derived" },
              { "op": "addInstance", "element": "Deep", "name": "Leaf", "type": "Sprite", "parent": "Box" },
              { "op": "setVariable", "element": "Deep", "name": "Box.Y", "value": 9 },
              { "op": "addScreen", "name": "Game" },
              { "op": "addInstance", "element": "Game", "name": "DerivedInstance", "type": "Derived" },
              { "op": "setVariable", "element": "Game", "name": "DerivedInstance.BoxHeight", "value": 44 },
              {{operation}}
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        string folder = Path.GetDirectoryName(projectPath)!;
        SavedInstances(projectPath, "Derived").Select(item => item.Name).ShouldBe(new[] { "Outer", "Icon" }, ignoreOrder: true);
        SavedInstances(projectPath, "Deep").Select(item => item.Name).ShouldBe(new[] { "Outer", "Icon", "Leaf" }, ignoreOrder: true);
        File.ReadAllText(Path.Combine(folder, "Components", "Derived.gucx")).ShouldNotContain("Box");
        File.ReadAllText(Path.Combine(folder, "Components", "Deep.gucx")).ShouldNotContain("Box");
        File.ReadAllText(Path.Combine(folder, "Screens", "Game.gusx")).ShouldNotContain("BoxHeight");
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project.ShouldNotBeNull();
        SavedParent(project, "Derived", "Icon").ShouldBe("Outer");
        SavedParent(project, "Deep", "Leaf").ShouldBe("Outer");
        CliTestHelper.Run("check", projectPath).ExitCode.ShouldBe(0);
    }

    private static object? SavedParent(GumProjectSave project, string component, string instance) =>
        project.GetComponentSave(component)?.DefaultState?.GetVariableSave(instance + ".Parent")?.Value;

    [Fact]
    public void ExtractToComponent_Replace_KeepsWhatADerivedComponentHasInTheReplacedInstance()
    {
        string projectPath = CreateEmptyProject();

        CliTestHelper result = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Panel" },
              { "op": "addInstance", "element": "Panel", "name": "Box", "type": "Container" },
              { "op": "addInstance", "element": "Panel", "name": "Inside", "type": "Container", "parent": "Box" },
              { "op": "addComponent", "name": "DerivedPanel", "baseType": "Panel" },
              { "op": "addInstance", "element": "DerivedPanel", "name": "Icon", "type": "Sprite", "parent": "Box" },
              { "op": "addInstance", "element": "DerivedPanel", "name": "Leaf", "type": "Sprite", "parent": "Inside" },
              { "op": "setVariable", "element": "DerivedPanel", "name": "Box.X", "value": 12 },
              { "op": "extractToComponent", "element": "Panel", "instance": "Box", "name": "BoxPart", "replace": true }
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project.ShouldNotBeNull();
        project.GetComponentSave("DerivedPanel")?.DefaultState?.GetVariableSave("Box.X")?.Value.ShouldBe(12f);
        SavedParent(project, "DerivedPanel", "Icon").ShouldBe("Box");
        SavedParent(project, "DerivedPanel", "Leaf").ShouldBe("Box");
    }

    // The tool's result for the same edit is in CreateComponentReplaceScenarioTests (Gum.Avalonia.Tests).
    [Fact]
    public void ExtractToComponent_Replace_KeepsValuesOtherElementsSetOnTheReplacedInstance()
    {
        string projectPath = CreateEmptyProject();

        CliTestHelper result = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Panel" },
              { "op": "addInstance", "element": "Panel", "name": "Box", "type": "Container" },
              { "op": "addInstance", "element": "Panel", "name": "Inside", "type": "Container", "parent": "Box" },
              { "op": "addComponent", "name": "DerivedPanel", "baseType": "Panel" },
              { "op": "addScreen", "name": "Game" },
              { "op": "addInstance", "element": "Game", "name": "Used", "type": "DerivedPanel" }
            ] }
            """);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        // edit has no operation that sets a value through an instance.
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project.ShouldNotBeNull();
        project.Screens.Single().DefaultState.ShouldNotBeNull().SetValue("Used.Box.Y", 44f, "float");
        project.Screens.Single().DefaultState.ShouldNotBeNull().SetValue("Used.Inside.Y", 45f, "float");
        project.Save(projectPath, saveElements: true);

        result = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "extractToComponent", "element": "Panel", "instance": "Box", "name": "BoxPart", "replace": true }
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        StateSave game = new ProjectLoader().Load(projectPath).Project.ShouldNotBeNull().Screens.Single().DefaultState.ShouldNotBeNull();
        game.GetValue("Used.Box.Y").ShouldBe(44f);
        game.GetVariableSave("Used.Inside.Y").ShouldBeNull("Inside moved into the new component");
    }

    // The tool's result for the same edit is in RemoveFromBaseScenarioTests (Gum.Avalonia.Tests).
    [Fact]
    public void ExtractToComponent_Replace_LeavesInheritedInstancesInTheReplacement()
    {
        string projectPath = CreateEmptyProject();

        CliTestHelper result = Edit(projectPath, InheritedKidInOwnBox("OwnBox"));

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        SavedInstances(projectPath, "Derived").Select(item => item.Name).ShouldBe(new[] { "Kid", "Kid2", "Outer", "OwnBox", "InKid" });
        SavedInstances(projectPath, "BoxPart").Select(item => item.Name).ShouldBe(new[] { "Inside" });
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project.ShouldNotBeNull();
        SavedParent(project, "Derived", "Kid").ShouldBe("OwnBox");
        SavedParent(project, "Derived", "Kid2").ShouldBe("OwnBox");
        SavedParent(project, "Derived", "InKid").ShouldBe("Kid");
        SavedParent(project, "Derived", "OwnBox").ShouldBe("Outer");
        CliTestHelper.Run("check", projectPath).ExitCode.ShouldBe(0);
    }

    [Fact]
    public void ExtractToComponent_Replace_RefusesAnInheritedInstance()
    {
        CliTestHelper result = Edit(CreateEmptyProject(), InheritedKidInOwnBox("Kid"));

        result.ExitCode.ShouldBe(1);
        (result.StandardOutput + result.StandardError).ShouldContain("defined in a base object");
    }

    // The tool's result for the same edit is in CreateComponentReplaceScenarioTests (Gum.Avalonia.Tests).
    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public void ExtractToComponent_KeepsTheMovedInstancesInTheOrderOfTheSource(string replace)
    {
        string projectPath = CreateEmptyProject();
        CliTestHelper result = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Card" },
              { "op": "addInstance", "element": "Card", "name": "Box", "type": "Container" },
              { "op": "addInstance", "element": "Card", "name": "Panel", "type": "Container", "parent": "Box" },
              { "op": "addInstance", "element": "Card", "name": "Icon", "type": "Rectangle", "parent": "Box" },
              { "op": "addInstance", "element": "Card", "name": "Zed", "type": "Rectangle", "parent": "Panel" },
              { "op": "addInstance", "element": "Card", "name": "Badge", "type": "Rectangle", "parent": "Panel" }
            ] }
            """);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);

        // A second edit, because a loaded element has its variables sorted by name, the Parent ones included.
        result = Edit(projectPath, $$"""
            { "version": 1, "operations": [
              { "op": "extractToComponent", "element": "Card", "instance": "Box", "name": "BoxPart", "replace": {{replace}} }
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        SavedInstances(projectPath, "BoxPart").Select(item => item.Name).ShouldBe(new[] { "Panel", "Icon", "Zed", "Badge" });
    }

    // The order is the draw order. The tool's result is in CreateComponentReplaceScenarioTests (Gum.Avalonia.Tests).
    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public void ExtractToComponent_PutsInheritedInstancesBeforeTheMovedOnes(string replace)
    {
        string projectPath = CreateEmptyProject();

        CliTestHelper result = Edit(projectPath, $$"""
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Frame" },
              { "op": "addInstance", "element": "Frame", "name": "Back", "type": "Rectangle" },
              { "op": "addInstance", "element": "Frame", "name": "Slot", "type": "Container" },
              { "op": "addComponent", "name": "Card" },
              { "op": "addInstance", "element": "Card", "name": "Box", "type": "Frame" },
              { "op": "addInstance", "element": "Card", "name": "Kid", "type": "Rectangle", "parent": "Box" },
              { "op": "extractToComponent", "element": "Card", "instance": "Box", "name": "BoxPart", "replace": {{replace}} }
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        SavedInstances(projectPath, "BoxPart").Select(item => item.Name).ShouldBe(new[] { "Back", "Slot", "Kid" });
    }

    // The tool's result for the same edit is in CreateComponentReplaceScenarioTests (Gum.Avalonia.Tests).
    [Theory]
    [InlineData("Slot", "Box", "true")]
    [InlineData("Slot", "Box", "false")]
    [InlineData("Slot", "Holder", "true")]
    [InlineData("slot", "Box", "true")]
    public void ExtractToComponent_RefusesAMovedInstanceNamedLikeAnInheritedOne_AndWritesNothing(string clashing, string parent, string replace)
    {
        string projectPath = CreateEmptyProject();
        CliTestHelper result = Edit(projectPath, $$"""
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Frame" },
              { "op": "addInstance", "element": "Frame", "name": "Slot", "type": "Container" },
              { "op": "addComponent", "name": "Card" },
              { "op": "addInstance", "element": "Card", "name": "Box", "type": "Frame" },
              { "op": "addInstance", "element": "Card", "name": "Holder", "type": "Container", "parent": "Box" },
              { "op": "addInstance", "element": "Card", "name": "{{clashing}}", "type": "Sprite", "parent": "{{parent}}" }
            ] }
            """);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        Dictionary<string, string> before = ProjectFiles(projectPath);

        result = Edit(projectPath, $$"""
            { "version": 1, "operations": [
              { "op": "extractToComponent", "element": "Card", "instance": "Box", "name": "BoxPart", "replace": {{replace}} }
            ] }
            """);

        result.ExitCode.ShouldBe(1);
        (result.StandardOutput + result.StandardError)
            .ShouldContain($"\"{clashing}\" has the name of an instance the new component inherits from \"Frame\". Rename it first.");
        ProjectFiles(projectPath).ShouldBe(before);
    }

    private static Dictionary<string, string> ProjectFiles(string projectPath) =>
        Directory.GetFiles(Path.GetDirectoryName(projectPath)!, "*", SearchOption.AllDirectories)
            .ToDictionary(file => file, File.ReadAllText);

    private static string InheritedKidInOwnBox(string promoted) => $$"""
        { "version": 1, "operations": [
          { "op": "addComponent", "name": "Card" },
          { "op": "addInstance", "element": "Card", "name": "Kid", "type": "Container" },
          { "op": "addInstance", "element": "Card", "name": "Kid2", "type": "Container" },
          { "op": "addComponent", "name": "Derived", "baseType": "Card" },
          { "op": "addInstance", "element": "Derived", "name": "Outer", "type": "Container" },
          { "op": "addInstance", "element": "Derived", "name": "OwnBox", "type": "Container", "parent": "Outer" },
          { "op": "addInstance", "element": "Derived", "name": "Inside", "type": "Container", "parent": "OwnBox" },
          { "op": "addInstance", "element": "Derived", "name": "InKid", "type": "Sprite", "parent": "Kid" },
          { "op": "setVariable", "element": "Derived", "name": "Kid.Parent", "value": "OwnBox" },
          { "op": "setVariable", "element": "Derived", "name": "Kid2.Parent", "value": "Inside" },
          { "op": "extractToComponent", "element": "Derived", "instance": "{{promoted}}", "name": "BoxPart", "replace": true }
        ] }
        """;
}
