using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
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

    private static StateSave LoadPage(string projectPath, string name = "Page") =>
        new ProjectLoader().Load(projectPath).Project!.Components.Single(item => item.Name == name).GetDefaultStateOrThrow();

    private static string[] GetSelected(string projectPath, string name = "Page") =>
        LoadPage(projectPath, name).Variables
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

    // I2 is TA's last tab. The index 2 then has no tab, and a game shows the first one.
    [Theory]
    [InlineData("""{ "op": "removeInstance", "element": "Page", "name": "I2" }""")]
    [InlineData("""{ "op": "clearVariable", "element": "Page", "name": "I2.Parent" }""")]
    [InlineData("""{ "op": "setVariable", "element": "Page", "name": "TA.SelectedIndex", "value": 9 }""")]
    public void Edit_LeavingTheIndexWithoutATab_SelectsTheTabAGameSelects(string operation)
    {
        string projectPath = CreateTabs(hasCategory: false);
        EditSucceeds(projectPath, CreateInheritingPages + """
            , { "op": "setVariable", "element": "Page", "name": "TA.SelectedIndex", "value": 2 },
            { "op": "setVariable", "element": "HugePage", "name": "TA.SelectedIndex", "value": 9 }
            """);
        GetShown(projectPath, "Page").ShouldBe(new[] { "I2", "J1" });
        GetShown(projectPath, "HugePage").ShouldBe(new[] { "I2", "J1" });

        EditSucceeds(projectPath, operation);

        GetShown(projectPath, "Page").ShouldBe(new[] { "I0", "J1" });
        // BigPage sets 2 itself, so it keeps I2 while that is a tab, and HugePage inherits from it.
        string expected = operation.Contains("SelectedIndex") ? "I2" : "I0";
        GetShown(projectPath, "BigPage").ShouldBe(new[] { expected, "J1" });
        GetShown(projectPath, "HugePage").ShouldBe(new[] { expected, "J1" });
    }

    // Page's TA has no usable index of its own, so it shows what Tabs, or its base BaseTabs, says. TB sets its own.
    [Theory]
    [InlineData("Tabs", "2", "I2")]
    [InlineData("Tabs", "-1", "")]
    [InlineData("Tabs", "-2", "")]
    [InlineData("Tabs", "4", "")]
    [InlineData("BaseTabs", "2", "I2")]
    [InlineData("BaseTabs", "-1", "")]
    public void Edit_IndexOfTheTabControlComponent_SelectsTheTabInEveryElementThatUsesIt(string edited, string index, string expected)
    {
        string projectPath = CreateTabs(hasCategory: false);
        EditSucceeds(projectPath, """
            { "op": "addComponent", "name": "BaseTabs", "baseType": "Controls/TabControl" },
            { "op": "addComponent", "name": "Tabs", "baseType": "BaseTabs" },
            { "op": "setBaseType", "element": "Page", "instance": "TA", "baseType": "Tabs" },
            { "op": "setBaseType", "element": "Page", "instance": "TB", "baseType": "Tabs" },
            { "op": "setVariable", "element": "Page", "name": "TA.SelectedIndex", "value": 5 },
            """ + CreateInheritingPages);
        GetShown(projectPath, "Page").ShouldBe(new[] { "I0", "J1" });
        string[] bigBefore = GetShown(projectPath, "BigPage");

        EditSucceeds(projectPath, $$"""{ "op": "setVariable", "element": "{{edited}}", "name": "SelectedIndex", "value": {{index}} }""");

        GetShown(projectPath, "Page").ShouldBe(expected == "" ? new[] { "J1" } : new[] { expected, "J1" });
        // BigPage sets an index that has a tab.
        GetShown(projectPath, "BigPage").ShouldBe(bigBefore);
    }

    // The component's index selects I3 in Page. BigPage and HugePage inherit that but keep the index 0.
    [Fact]
    public void Edit_IndexOfTheTabControlComponent_KeepsTheTabOfAnInheritingElementWithItsOwnIndex()
    {
        string projectPath = CreateTabs(hasCategory: false);
        EditSucceeds(projectPath, """
            { "op": "addComponent", "name": "Tabs", "baseType": "Controls/TabControl" },
            { "op": "setBaseType", "element": "Page", "instance": "TA", "baseType": "Tabs" },
            { "op": "clearVariable", "element": "Page", "name": "TA.SelectedIndex" },
            { "op": "addComponent", "name": "BigPage", "baseType": "Page" },
            { "op": "setVariable", "element": "BigPage", "name": "TA.SelectedIndex", "value": 0 },
            { "op": "addComponent", "name": "HugePage", "baseType": "BigPage" }
            """);
        EditSucceeds(projectPath, """{ "op": "addInstance", "element": "Page", "name": "I3", "type": "Controls/TabItem", "parent": "TA" }""");
        GetShown(projectPath, "Page").ShouldBe(new[] { "I0", "J1" });

        EditSucceeds(projectPath, """{ "op": "setVariable", "element": "Tabs", "name": "SelectedIndex", "value": 3 }""");

        GetShown(projectPath, "Page").ShouldBe(new[] { "I3", "J1" });
        GetShown(projectPath, "BigPage").ShouldBe(new[] { "I0", "J1" });
        GetShown(projectPath, "HugePage").ShouldBe(new[] { "I0", "J1" });
    }

    // Card's index 1 has no tab until N1 is added, so BigCard inherits N0 as selected and stores nothing for it.
    [Fact]
    public void Edit_AddInstanceThatGivesTheBaseIndexATab_KeepsTheTabOfAnInheritingElementWithItsOwnIndex()
    {
        string projectPath = CreateTabs(hasCategory: false);
        EditSucceeds(projectPath, """
            { "op": "addComponent", "name": "Card" },
            { "op": "addInstance", "element": "Card", "name": "TA", "type": "Controls/TabControl" },
            { "op": "setVariable", "element": "Card", "name": "TA.SelectedIndex", "value": 1 },
            { "op": "addComponent", "name": "BigCard", "baseType": "Card" },
            { "op": "setVariable", "element": "BigCard", "name": "TA.SelectedIndex", "value": 0 },
            { "op": "addComponent", "name": "HugeCard", "baseType": "BigCard" }
            """);
        EditSucceeds(projectPath, """{ "op": "addInstance", "element": "Card", "name": "N0", "type": "Controls/TabItem", "parent": "TA" }""");
        GetShown(projectPath, "Card").ShouldBe(new[] { "N0" });

        EditSucceeds(projectPath, """{ "op": "addInstance", "element": "Card", "name": "N1", "type": "Controls/TabItem", "parent": "TA" }""");

        GetShown(projectPath, "Card").ShouldBe(new[] { "N1" });
        GetShown(projectPath, "BigCard").ShouldBe(new[] { "N0" });
        GetShown(projectPath, "HugeCard").ShouldBe(new[] { "N0" });
    }

    // Page's TA selects index 1. A tab in the component comes before Page's own, so I0 is then the second one.
    [Fact]
    public void Edit_TabInTheTabControlComponent_SelectsTheTabNowAtTheIndexInTheElementsThatUseIt()
    {
        string projectPath = CreateTabs(hasCategory: false);
        EditSucceeds(projectPath, """
            { "op": "addComponent", "name": "Tabs", "baseType": "Controls/TabControl" },
            { "op": "setBaseType", "element": "Page", "instance": "TA", "baseType": "Tabs" },
            """ + CreateInheritingPages);

        EditSucceeds(projectPath, """{ "op": "addInstance", "element": "Tabs", "name": "In0", "type": "Controls/TabItem", "parent": "InnerPanelInstance" }""");
        GetShown(projectPath, "Page").ShouldBe(new[] { "I0", "J1" });
        GetShown(projectPath, "BigPage").ShouldBe(new[] { "I1", "J1" });
        // In0 itself is the selected one.
        GetShown(projectPath, "HugePage").ShouldBe(new[] { "J1" });

        EditSucceeds(projectPath, """{ "op": "removeInstance", "element": "Tabs", "name": "In0" }""");
        GetShown(projectPath, "Page").ShouldBe(new[] { "I1", "J1" });
        GetShown(projectPath, "BigPage").ShouldBe(new[] { "I2", "J1" });
        GetShown(projectPath, "HugePage").ShouldBe(new[] { "I0", "J1" });
    }

    [Fact]
    public void Edit_BaseTypeOfTheTabControlComponent_SelectsTheTabOfTheNewBaseInTheElementsThatUseIt()
    {
        string projectPath = CreateTabs(hasCategory: false);
        EditSucceeds(projectPath, """
            { "op": "addComponent", "name": "SecondTabs", "baseType": "Controls/TabControl" },
            { "op": "setVariable", "element": "SecondTabs", "name": "SelectedIndex", "value": 2 },
            { "op": "addComponent", "name": "Tabs", "baseType": "Controls/TabControl" },
            { "op": "setBaseType", "element": "Page", "instance": "TA", "baseType": "Tabs" },
            { "op": "clearVariable", "element": "Page", "name": "TA.SelectedIndex" }
            """);
        GetShown(projectPath, "Page").ShouldBe(new[] { "I0", "J1" });

        EditSucceeds(projectPath, """{ "op": "setBaseType", "element": "Tabs", "baseType": "SecondTabs" }""");

        GetShown(projectPath, "Page").ShouldBe(new[] { "I2", "J1" });
    }

    [Fact]
    public void Edit_AddingAnObjectBeforeTheTabs_KeepsTheSelectedTabs()
    {
        string projectPath = CreateTabs(hasCategory: false);
        EditSucceeds(projectPath, CreateInheritingPages);

        EditSucceeds(projectPath, """
            { "op": "addInstance", "element": "Page", "name": "Line", "type": "Container", "parent": "TA" },
            { "op": "moveInstance", "element": "Page", "name": "Line", "before": "I0" }
            """);

        GetShown(projectPath, "Page").ShouldBe(new[] { "I1", "J1" });
        GetShown(projectPath, "BigPage").ShouldBe(new[] { "I2", "J1" });
        GetShown(projectPath, "HugePage").ShouldBe(new[] { "I0", "J1" });
    }

    // BigPage's default state selects the category state of Page, and Page's own does not.
    [Fact]
    public void Edit_IndexInACategoryStateThatADefaultStateSelects_SelectsItsTab()
    {
        string projectPath = CreateTabs(hasCategory: true);
        EditSucceeds(projectPath, """
            { "op": "clearVariable", "element": "Page", "name": "TA.SelectedIndex" },
            { "op": "addState", "element": "Page", "category": "Mode", "name": "On" },
            { "op": "addComponent", "name": "BigPage", "baseType": "Page" },
            { "op": "setVariable", "element": "BigPage", "name": "ModeState", "value": "On" }
            """);
        GetShown(projectPath, "BigPage").ShouldBe(new[] { "I0", "J1" });

        EditSucceeds(projectPath, """{ "op": "setVariable", "element": "Page", "category": "Mode", "state": "On", "name": "TA.SelectedIndex", "value": 2 }""");

        GetShown(projectPath, "Page").ShouldBe(new[] { "I0", "J1" });
        GetShown(projectPath, "BigPage").ShouldBe(new[] { "I2", "J1" });
    }

    // BigPage's default state selects Look.On, which selects the state of Mode that sets the index.
    [Theory]
    [InlineData("""{ "op": "setVariable", "element": "Page", "category": "Look", "state": "On", "name": "ModeState", "value": "Last" }""")]
    [InlineData("""{ "op": "setVariable", "element": "Page", "category": "Mode", "state": "First", "name": "TA.SelectedIndex", "value": 2 }""")]
    public void Edit_StateThatASelectedStateSelects_SelectsItsTab(string operation)
    {
        string projectPath = CreateTabs(hasCategory: true);
        EditSucceeds(projectPath, """
            { "op": "clearVariable", "element": "Page", "name": "TA.SelectedIndex" },
            { "op": "addState", "element": "Page", "category": "Mode", "name": "First" },
            { "op": "addState", "element": "Page", "category": "Mode", "name": "Last" },
            { "op": "setVariable", "element": "Page", "category": "Mode", "state": "First", "name": "TA.SelectedIndex", "value": 0 },
            { "op": "setVariable", "element": "Page", "category": "Mode", "state": "Last", "name": "TA.SelectedIndex", "value": 2 },
            { "op": "addCategory", "element": "Page", "name": "Look" },
            { "op": "addState", "element": "Page", "category": "Look", "name": "On" },
            { "op": "setVariable", "element": "Page", "category": "Look", "state": "On", "name": "ModeState", "value": "First" },
            { "op": "addComponent", "name": "BigPage", "baseType": "Page" },
            { "op": "setVariable", "element": "BigPage", "name": "LookState", "value": "On" },
            { "op": "addComponent", "name": "HugePage", "baseType": "BigPage" }
            """);
        GetShown(projectPath, "HugePage").ShouldBe(new[] { "I0", "J1" });

        EditSucceeds(projectPath, operation);

        GetShown(projectPath, "Page").ShouldBe(new[] { "I0", "J1" });
        GetShown(projectPath, "BigPage").ShouldBe(new[] { "I2", "J1" });
        GetShown(projectPath, "HugePage").ShouldBe(new[] { "I2", "J1" });
    }

    [Fact]
    public void Edit_AddInstanceAtAnIndexThatHadNoTab_SelectsOnlyTheNewTab()
    {
        string projectPath = CreateTabs(hasCategory: false);
        EditSucceeds(projectPath, """{ "op": "setVariable", "element": "Page", "name": "TA.SelectedIndex", "value": 3 }""");
        GetSelected(projectPath).ShouldBe(new[] { "I0", "J1" });

        EditSucceeds(projectPath, """{ "op": "addInstance", "element": "Page", "name": "I3", "type": "Controls/TabItem", "parent": "TA" }""");

        GetSelected(projectPath).ShouldBe(new[] { "I3", "J1" });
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

    // The copy goes right behind its source, so the copy of I0 is TA's second tab. That of I1 is the third.
    [Theory]
    [InlineData(false, "I0", "I3")]
    [InlineData(true, "I0", "I3")]
    [InlineData(false, "I1", "I1")]
    [InlineData(true, "I1", "I1")]
    public void Edit_CopyInstance_SelectsTheTabNowAtTheIndex(bool hasCategory, string copied, string expected) =>
        EditSelects(hasCategory, $$"""{ "op": "copyInstance", "element": "Page", "instance": "{{copied}}", "newName": "I3" }""", expected, "J1");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Edit_MoveInstanceToElement_SelectsTheTabNowAtTheIndex(bool hasCategory) =>
        EditSelects(hasCategory, """
            { "op": "addComponent", "name": "Other" },
            { "op": "moveInstanceToElement", "element": "Page", "instance": "I0", "toElement": "Other" }
            """, "I2", "J1");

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
    public void Edit_SetBaseType_SelectsTheTabAtTheIndexInTheNewBase()
    {
        string projectPath = CreateTabs(hasCategory: false);
        EditSucceeds(projectPath, """
            { "op": "duplicateComponent", "name": "Page", "newName": "Reordered" },
            { "op": "moveInstance", "element": "Reordered", "name": "I0", "after": "I2" },
            { "op": "addComponent", "name": "BigPage", "baseType": "Page" },
            { "op": "setVariable", "element": "BigPage", "name": "TA.SelectedIndex", "value": 2 }
            """);
        GetSelected(projectPath, "BigPage").ShouldBe(new[] { "I2" });

        EditSucceeds(projectPath, """{ "op": "setBaseType", "element": "BigPage", "baseType": "Reordered" }""");

        GetSelected(projectPath, "BigPage").ShouldBe(new[] { "I0" });
    }

    // BigPage selects TA's third tab, and HugePage, from BigPage, the first. TB's tabs are inherited in both. With two
    // tabs left BigPage's index has no tab, and Page's 1 is used.
    [Theory]
    [InlineData("""{ "op": "moveInstance", "element": "Page", "name": "I0", "after": "I2" }""", "I0", "I1")]
    [InlineData("""{ "op": "removeInstance", "element": "Page", "name": "I0" }""", "I2", "I1")]
    [InlineData("""{ "op": "setVariable", "element": "Page", "name": "I2.Parent", "value": "TB.InnerPanelInstance" }""", "I1", "I0")]
    [InlineData("""{ "op": "clearVariable", "element": "Page", "name": "I0.Parent" }""", "I2", "I1")]
    [InlineData("""{ "op": "extractToComponent", "element": "Page", "instance": "I0", "name": "FancyTab", "replace": true }""", "I2", "I0")]
    public void Edit_MovingATabInABase_SelectsTheTabNowAtTheIndexInInheritingComponents(string operation, string big, string huge)
    {
        string projectPath = CreateTabs(hasCategory: false);
        EditSucceeds(projectPath, CreateInheritingPages);
        GetSelected(projectPath, "BigPage").ShouldBe(new[] { "I2" });
        GetSelected(projectPath, "HugePage").ShouldBe(new[] { "I0" });

        EditSucceeds(projectPath, operation);

        string.Join(",", GetSelected(projectPath, "BigPage").Where(name => name[0] == 'I')).ShouldBe(big);
        string.Join(",", GetSelected(projectPath, "HugePage").Where(name => name[0] == 'I')).ShouldBe(huge);
    }

    // Small has two tabs in TA, before Extra.
    [Fact]
    public void Edit_SetBaseType_GivesTheComponentsBelowTheNewInstancesAndTheirSelectedTab()
    {
        string projectPath = CreateTabs(hasCategory: false);
        EditSucceeds(projectPath, CreateInheritingPages + """
            , { "op": "addComponent", "name": "Small" },
            { "op": "addInstance", "element": "Small", "name": "TA", "type": "Controls/TabControl" },
            { "op": "setVariable", "element": "Small", "name": "TA.SelectedIndex", "value": 1 },
            { "op": "addInstance", "element": "Small", "name": "I0", "type": "Controls/TabItem", "parent": "TA" },
            { "op": "addInstance", "element": "Small", "name": "I1", "type": "Controls/TabItem", "parent": "TA" }
            """);

        EditSucceeds(projectPath, """
            { "op": "addInstance", "element": "Small", "name": "Extra", "type": "Controls/TabItem", "parent": "TA" },
            { "op": "setBaseType", "element": "BigPage", "baseType": "Small" }
            """);

        LoadPage(projectPath, "HugePage").ParentContainer!.Instances.Select(item => item.Name).ShouldBe(new[] { "TA", "I0", "I1", "Extra" });
        GetSelected(projectPath, "BigPage").ShouldBe(new[] { "Extra" });
        GetSelected(projectPath, "HugePage").ShouldBe(new[] { "I0" });
    }

    [Theory]
    [InlineData("""{ "op": "setVariable", "element": "Page", "name": "TA.SelectedIndex", "value": 0 }""", "I0", "I1")]
    [InlineData("""{ "op": "setVariable", "element": "Page", "name": "TA.SelectedIndex", "value": 2 }""", "I2", "I0")]
    [InlineData("""{ "op": "clearVariable", "element": "Page", "name": "TA.SelectedIndex" }""", "I0", "I1")]
    public void Edit_SelectedIndexInABase_KeepsOneSelectedTabInInheritingComponents(string operation, string page, string reordered)
    {
        string projectPath = CreateTabs(hasCategory: false);
        // Reordered has the tabs I1, I2, I0 and inherits the index.
        EditSucceeds(projectPath, CreateInheritingPages + """
            , { "op": "addComponent", "name": "Reordered", "baseType": "Page" },
            { "op": "moveInstance", "element": "Reordered", "name": "I0", "after": "I2" }
            """);

        EditSucceeds(projectPath, operation);

        GetShown(projectPath, "Page").ShouldBe(new[] { page, "J1" });
        GetShown(projectPath, "BigPage").ShouldBe(new[] { "I2", "J1" });
        GetShown(projectPath, "HugePage").ShouldBe(new[] { "I0", "J1" });
        GetShown(projectPath, "Reordered").ShouldBe(new[] { reordered, "J1" });
    }

    [Fact]
    public void Edit_HiddenTabStateInABase_IsInheritedAsSet()
    {
        string projectPath = CreateTabs(hasCategory: false);
        EditSucceeds(projectPath, CreateInheritingPages);

        EditSucceeds(projectPath, """
            { "op": "setVariable", "element": "Page", "name": "J2.TabItemCategoryState", "value": "Selected", "allowHidden": true }
            """);

        GetShown(projectPath, "BigPage").ShouldBe(new[] { "I2", "J1", "J2" });
    }

    // Only the strip's children are tabs in a game. I1 is the first of them once I0 is with the pages.
    [Fact]
    public void Edit_SetParentToTheOtherSlot_SelectsOnlyATabInTheStrip()
    {
        string projectPath = CreateTabs(hasCategory: false);
        EditSucceeds(projectPath, """
            { "op": "setVariable", "element": "Page", "name": "TA.SelectedIndex", "value": 0 },
            { "op": "setVariable", "element": "Page", "name": "I0.Parent", "value": "TA.ContentPanelInstance" }
            """);

        GetSelected(projectPath).ShouldBe(new[] { "I1", "J1" });
    }

    // BigPage selects TA's third tab, and HugePage, from BigPage, the first.
    private const string CreateInheritingPages = """
        { "op": "addComponent", "name": "BigPage", "baseType": "Page" },
        { "op": "setVariable", "element": "BigPage", "name": "TA.SelectedIndex", "value": 2 },
        { "op": "addComponent", "name": "HugePage", "baseType": "BigPage" },
        { "op": "setVariable", "element": "HugePage", "name": "TA.SelectedIndex", "value": 0 }
        """;

    // The tabs shown as selected, inherited states included.
    private static string[] GetShown(string projectPath, string name)
    {
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ObjectFinder.Self.GumProjectSave = project;
        ComponentSave component = project.Components.Single(item => item.Name == name);
        return component.Instances
            .Where(item => component.GetDefaultStateOrThrow().GetValueRecursive(item.Name + ".TabItemCategoryState") as string == "Selected")
            .Select(item => item.Name)
            .OrderBy(item => item, StringComparer.Ordinal)
            .ToArray();
    }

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
