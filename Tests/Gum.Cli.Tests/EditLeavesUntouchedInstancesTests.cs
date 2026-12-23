using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// An <c>edit</c> that names one instance leaves every other instance's saved variables as they were, including
/// the visual variables a Forms behavior line derives (a StackPanel's <c>ChildrenLayout</c> from its
/// <c>Orientation</c>), in a later run that reads them back from disk (#8753).
/// </summary>
public class EditLeavesUntouchedInstancesTests : BaseTestClass
{
    private CliTestHelper Edit(string projectPath, string operationsJson)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, operationsJson);
        return CliTestHelper.Run("edit", projectPath, path);
    }

    private string CreateProjectWithStackPanel(string extension)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject" + extension);
        CliTestHelper.Run("new", projectPath).ExitCode.ShouldBe(0);
        CliTestHelper setup = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addScreen", "name": "MyScreen" },
              { "op": "addInstance", "element": "MyScreen", "name": "StackPanelInstance", "type": "Controls/StackPanel" },
              { "op": "addInstance", "element": "MyScreen", "name": "ButtonA", "type": "Controls/ButtonStandard", "parent": "StackPanelInstance" }
            ] }
            """);
        setup.ExitCode.ShouldBe(0, setup.StandardOutput + setup.StandardError);
        return projectPath;
    }

    private static StateSave LoadScreenDefault(string projectPath)
    {
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        return project.Screens.Single(item => item.Name == "MyScreen").GetDefaultStateOrThrow();
    }

    private static string[] Describe(StateSave state, string instanceName) =>
        state.Variables
            .Where(item => item.Name.StartsWith(instanceName + "."))
            .Select(item => $"{item.Name}={item.Value}")
            .OrderBy(item => item)
            .ToArray();

    private void EditAnotherInstance(string projectPath)
    {
        CliTestHelper result = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addInstance", "element": "MyScreen", "name": "UnrelatedText", "type": "Text" },
              { "op": "setVariable", "element": "MyScreen", "name": "UnrelatedText.Text", "value": "Hi" }
            ] }
            """);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }

    [Theory]
    [InlineData(".gumj")]
    [InlineData(".gumx")]
    public void Edit_OfAnotherInstance_KeepsOrientationAndChildrenLayoutSavedByAnEarlierEdit(string extension)
    {
        string projectPath = CreateProjectWithStackPanel(extension);
        Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "setVariable", "element": "MyScreen", "name": "StackPanelInstance.Orientation", "value": "Horizontal" }
            ] }
            """).ExitCode.ShouldBe(0);
        string[] before = Describe(LoadScreenDefault(projectPath), "StackPanelInstance");
        before.ShouldContain(item => item.StartsWith("StackPanelInstance.ChildrenLayout="));

        EditAnotherInstance(projectPath);

        Describe(LoadScreenDefault(projectPath), "StackPanelInstance").ShouldBe(before);
    }

    [Fact]
    public void Edit_OfTheSameInstance_StillDerivesChildrenLayoutFromTheOrientationReadFromDisk()
    {
        string projectPath = CreateProjectWithStackPanel(".gumj");
        Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "setVariable", "element": "MyScreen", "name": "StackPanelInstance.Orientation", "value": "Horizontal" }
            ] }
            """).ExitCode.ShouldBe(0);

        CliTestHelper result = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "setVariable", "element": "MyScreen", "name": "StackPanelInstance.Spacing", "value": 4 }
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        Describe(LoadScreenDefault(projectPath), "StackPanelInstance").ShouldContain("StackPanelInstance.ChildrenLayout=LeftToRightStack");
    }

    [Fact]
    public void Edit_OfAContainer_DerivesTheLinesOfTheInstancesInsideIt()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumj");
        CliTestHelper.Run("new", projectPath).ExitCode.ShouldBe(0);
        CliTestHelper result = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addScreen", "name": "MyScreen" },
              { "op": "addInstance", "element": "MyScreen", "name": "Tabs", "type": "Controls/TabControl" },
              { "op": "addInstance", "element": "MyScreen", "name": "FirstTab", "type": "Controls/TabItem", "parent": "Tabs" },
              { "op": "addInstance", "element": "MyScreen", "name": "SecondTab", "type": "Controls/TabItem", "parent": "Tabs" }
            ] }
            """);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);

        result = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "setVariable", "element": "MyScreen", "name": "Tabs.SelectedIndex", "value": 1 }
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        Describe(LoadScreenDefault(projectPath), "SecondTab").ShouldContain("SecondTab.TabItemCategoryState=Selected");
    }

    private string CreateProjectWithSecondTabSelected()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumj");
        CliTestHelper.Run("new", projectPath).ExitCode.ShouldBe(0);
        CliTestHelper result = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addScreen", "name": "MyScreen" },
              { "op": "addInstance", "element": "MyScreen", "name": "Tabs", "type": "Controls/TabControl" },
              { "op": "addInstance", "element": "MyScreen", "name": "FirstTab", "type": "Controls/TabItem", "parent": "Tabs" },
              { "op": "addInstance", "element": "MyScreen", "name": "UnrelatedText", "type": "Text" },
              { "op": "setVariable", "element": "MyScreen", "name": "Tabs.SelectedIndex", "value": 1 }
            ] }
            """);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        return projectPath;
    }

    [Fact]
    public void Edit_AddingAnInstanceInsideAContainer_DerivesItsLinesFromTheContainer()
    {
        string projectPath = CreateProjectWithSecondTabSelected();

        CliTestHelper result = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addInstance", "element": "MyScreen", "name": "SecondTab", "type": "Controls/TabItem", "parent": "Tabs" },
              { "op": "setVariable", "element": "MyScreen", "name": "UnrelatedText.Text", "value": "Hi" }
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        Describe(LoadScreenDefault(projectPath), "SecondTab").ShouldContain("SecondTab.TabItemCategoryState=Selected");
    }

    [Fact]
    public void Edit_ReparentingAnInstanceIntoAContainer_DerivesItsLinesFromTheContainer()
    {
        string projectPath = CreateProjectWithSecondTabSelected();
        Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addInstance", "element": "MyScreen", "name": "SecondTab", "type": "Controls/TabItem" }
            ] }
            """).ExitCode.ShouldBe(0);

        CliTestHelper result = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "setVariable", "element": "MyScreen", "name": "SecondTab.Parent", "value": "Tabs.InnerPanelInstance" }
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        Describe(LoadScreenDefault(projectPath), "SecondTab").ShouldContain("SecondTab.TabItemCategoryState=Selected");
    }

    [Fact]
    public void Edit_OfAnotherInstance_KeepsChildrenLayoutSavedWithoutOrientation()
    {
        string projectPath = CreateProjectWithStackPanel(".gumj");
        // Set by hand, as a file edited outside gumcli would hold it.
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        project.Screens.Single(item => item.Name == "MyScreen").GetDefaultStateOrThrow()
            .SetValue("StackPanelInstance.ChildrenLayout", Gum.Managers.ChildrenLayout.LeftToRightStack, variableType: "ChildrenLayout");
        project.Save(projectPath, saveElements: true);
        string[] before = Describe(LoadScreenDefault(projectPath), "StackPanelInstance");
        before.ShouldContain(item => item.StartsWith("StackPanelInstance.ChildrenLayout="));

        EditAnotherInstance(projectPath);

        Describe(LoadScreenDefault(projectPath), "StackPanelInstance").ShouldBe(before);
    }
}
