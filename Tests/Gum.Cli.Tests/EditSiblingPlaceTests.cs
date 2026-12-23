using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// A tab is selected when its position among its siblings is the TabControl's <c>SelectedIndex</c>, so an
/// <c>edit</c> that moves one instance also derives the tabs whose position it changed, with or without a category
/// on the element.
/// </summary>
public class EditSiblingPlaceTests : BaseTestClass, IClassFixture<PreparedProjectFixture>
{
    private readonly PreparedProjectFixture _projects;

    public EditSiblingPlaceTests(PreparedProjectFixture projects)
    {
        _projects = projects;
    }

    // SelectedIndex is 1 in both: I1 of I0, I1, I2 and J1 of J0, J1, J2.
    private string CreateTabs(bool hasCategory) =>
        _projects.Copy($"Tabs{hasCategory}", TempDirectory, "MyProject.gumj", projectPath => PrepareTabs(projectPath, hasCategory));

    private void PrepareTabs(string projectPath, bool hasCategory)
    {
        CliTestHelper.Run("new", projectPath).ExitCode.ShouldBe(0);
        PreparedProjectFixture.KeepOnly(projectPath, "Controls/TabControl", "Controls/TabItem");
        EditSucceeds(projectPath, """
            { "op": "addComponent", "name": "Page" },
            { "op": "addInstance", "element": "Page", "name": "TA", "type": "Controls/TabControl" },
            { "op": "addInstance", "element": "Page", "name": "TB", "type": "Controls/TabControl" },
            { "op": "setVariable", "element": "Page", "name": "TA.SelectedIndex", "value": 1 },
            { "op": "setVariable", "element": "Page", "name": "TB.SelectedIndex", "value": 1 },
            { "op": "addInstance", "element": "Page", "name": "I0", "type": "Controls/TabItem", "parent": "TA" },
            { "op": "addInstance", "element": "Page", "name": "I1", "type": "Controls/TabItem", "parent": "TA" },
            { "op": "addInstance", "element": "Page", "name": "I2", "type": "Controls/TabItem", "parent": "TA" },
            { "op": "addInstance", "element": "Page", "name": "J0", "type": "Controls/TabItem", "parent": "TB" },
            { "op": "addInstance", "element": "Page", "name": "J1", "type": "Controls/TabItem", "parent": "TB" },
            { "op": "addInstance", "element": "Page", "name": "J2", "type": "Controls/TabItem", "parent": "TB" }
            """ + (hasCategory ? """, { "op": "addCategory", "element": "Page", "name": "Mode" }""" : ""));
        GetSelected(projectPath).ShouldBe(new[] { "I1", "J1" });
    }

    private void EditSucceeds(string projectPath, string operations)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, "{ \"version\": 1, \"operations\": [ " + operations + " ] }");
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, path);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }

    private static StateSave LoadPage(string projectPath) =>
        new ProjectLoader().Load(projectPath).Project!.Components.Single(item => item.Name == "Page").GetDefaultStateOrThrow();

    private static string[] GetSelected(string projectPath) =>
        LoadPage(projectPath).Variables
            .Where(item => item.GetRootName() == "TabItemCategoryState" && item.Value as string == "Selected")
            .Select(item => item.SourceObject!)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

    private void EditSelects(bool hasCategory, string operation, params string[] expected)
    {
        string projectPath = CreateTabs(hasCategory);

        EditSucceeds(projectPath, operation);

        GetSelected(projectPath).ShouldBe(expected);
    }

    // I0 is drawn before TB's tabs, so it becomes TB's first tab and J0 the second.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Edit_SetParent_SelectsTheTabNowAtTheIndexInBothParents(bool hasCategory) =>
        EditSelects(hasCategory, """{ "op": "setVariable", "element": "Page", "name": "I0.Parent", "value": "TB.InnerPanelInstance" }""", "I2", "J0");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Edit_ClearParent_SelectsTheTabNowAtTheIndex(bool hasCategory) =>
        EditSelects(hasCategory, """{ "op": "clearVariable", "element": "Page", "name": "I0.Parent" }""", "I2", "J1");

    // I1 is the selected tab. Outside a tab control nothing derives its state, so it keeps none.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Edit_ClearParentOfTheSelectedTab_LeavesItUnselected(bool hasCategory) =>
        EditSelects(hasCategory, """{ "op": "clearVariable", "element": "Page", "name": "I1.Parent" }""", "I2", "J1");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Edit_RemoveInstance_SelectsTheTabNowAtTheIndex(bool hasCategory) =>
        EditSelects(hasCategory, """{ "op": "removeInstance", "element": "Page", "name": "I0" }""", "I2", "J1");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Edit_MoveInstance_SelectsTheTabNowAtTheIndex(bool hasCategory) =>
        EditSelects(hasCategory, """{ "op": "moveInstance", "element": "Page", "name": "I0", "after": "I2" }""", "I2", "J1");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Edit_ExtractToComponent_KeepsTheTabsRight(bool hasCategory) =>
        EditSelects(hasCategory, """{ "op": "extractToComponent", "element": "Page", "instance": "I1", "name": "FancyTab", "replace": true }""", "I1", "J1");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Edit_AddInstanceWithAParent_LeavesTheOtherTabsSelected(bool hasCategory) =>
        EditSelects(hasCategory, """{ "op": "addInstance", "element": "Page", "name": "I3", "type": "Controls/TabItem", "parent": "TA" }""", "I1", "J1");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Edit_SetInstanceProperty_LeavesTheTabsSelected(bool hasCategory) =>
        EditSelects(hasCategory, """{ "op": "setInstanceProperty", "element": "Page", "instance": "I0", "property": "IsSlot", "value": true }""", "I1", "J1");

    [Fact]
    public void Edit_MoveInstance_ReappliesARowThatReadsTheIndex()
    {
        string projectPath = CreateTabs(hasCategory: false);
        EditSucceeds(projectPath, """
            { "op": "setVariableReferences", "element": "Page", "instance": "I2", "lines": [ "Width = @Index * 10" ] }
            """);
        LoadPage(projectPath).GetVariableSave("I2.Width")!.Value.ShouldBe(20f);

        EditSucceeds(projectPath, """{ "op": "moveInstance", "element": "Page", "name": "I0", "after": "I2" }""");

        LoadPage(projectPath).GetVariableSave("I2.Width")!.Value.ShouldBe(10f);
    }

    [Fact]
    public void Edit_MovingATab_KeepsAHiddenValueStoredOnATabWhosePlaceDidNotChange()
    {
        string projectPath = CreateTabs(hasCategory: true);
        EditSucceeds(projectPath, """
            { "op": "setVariable", "element": "Page", "name": "J2.TabItemCategoryState", "value": "Selected", "allowHidden": true }
            """);

        EditSucceeds(projectPath, """{ "op": "moveInstance", "element": "Page", "name": "I0", "after": "I2" }""");

        GetSelected(projectPath).ShouldBe(new[] { "I2", "J1", "J2" });
    }
}
