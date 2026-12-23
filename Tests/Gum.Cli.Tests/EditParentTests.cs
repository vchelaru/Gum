using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// <c>gumcli edit</c> puts an added instance where the tool's add puts it (the parent component's Default Slot) and
/// refuses the parents the tool refuses.
/// </summary>
public class EditParentTests : BaseTestClass, IClassFixture<PreparedProjectFixture>
{
    private readonly PreparedProjectFixture _projects;

    public EditParentTests(PreparedProjectFixture projects)
    {
        _projects = projects;
    }

    // Panel's Default Slot is Inner, Outer's is a Panel, and SpritePanel's only takes Sprites.
    private string CreateProject() => _projects.Copy("Page", TempDirectory, "MyProject.gumx", projectPath =>
    {
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        EditSucceeds(projectPath, """
            { "op": "addComponent", "name": "Panel" },
            { "op": "addInstance", "element": "Panel", "name": "Inner", "type": "Container" },
            { "op": "addInstance", "element": "Panel", "name": "Extra", "type": "Container" },
            { "op": "setInstanceProperty", "element": "Panel", "instance": "Extra", "property": "IsSlot", "value": true },
            { "op": "addComponent", "name": "Outer" },
            { "op": "addInstance", "element": "Outer", "name": "Mid", "type": "Panel" },
            { "op": "addComponent", "name": "SpritePanel" },
            { "op": "addInstance", "element": "SpritePanel", "name": "Inner", "type": "Container" },
            { "op": "setVariable", "element": "SpritePanel", "name": "Inner.ContainedType", "value": "Sprite" },
            { "op": "addComponent", "name": "Page" },
            { "op": "addInstance", "element": "Page", "name": "PanelHost", "type": "Panel" },
            { "op": "addInstance", "element": "Page", "name": "OuterHost", "type": "Outer" },
            { "op": "addInstance", "element": "Page", "name": "SpriteHost", "type": "SpritePanel" },
            { "op": "addInstance", "element": "Page", "name": "Sprites", "type": "Container" },
            { "op": "setVariable", "element": "Page", "name": "Sprites.ContainedType", "value": "Sprite" },
            { "op": "addInstance", "element": "Page", "name": "Plain", "type": "Container" },
            { "op": "addInstance", "element": "Page", "name": "Label", "type": "Text" },
            { "op": "addCategory", "element": "Panel", "name": "Size" },
            { "op": "addState", "element": "Panel", "category": "Size", "name": "Big" },
            { "op": "setVariable", "element": "Panel", "name": "DefaultChildContainer", "value": "Inner" },
            { "op": "setVariable", "element": "Outer", "name": "DefaultChildContainer", "value": "Mid" },
            { "op": "setVariable", "element": "SpritePanel", "name": "DefaultChildContainer", "value": "Inner" }
            """);
    });

    private CliTestHelper Edit(string projectPath, string operations)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, "{ \"version\": 1, \"operations\": [ " + operations + " ] }");
        return CliTestHelper.Run("edit", projectPath, path);
    }

    private void EditSucceeds(string projectPath, string operations)
    {
        CliTestHelper result = Edit(projectPath, operations);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }

    private static object? GetPageValue(string projectPath, string name) => GetValue(projectPath, "Page", name);

    private static object? GetValue(string projectPath, string componentName, string name) =>
        new ProjectLoader().Load(projectPath).Project!.Components.Single(item => item.Name == componentName)
            .GetDefaultStateOrThrow().GetVariableSave(name)?.Value;

    [Theory]
    [InlineData("PanelHost", "PanelHost.Inner")]
    [InlineData("OuterHost", "OuterHost.Mid.Inner")]
    [InlineData("PanelHost.Extra", "PanelHost.Extra")]
    [InlineData("Plain", "Plain")]
    public void Edit_AddInstance_PutsItInTheParentsDefaultSlotUnlessASlotIsNamed(string parent, string expected)
    {
        string projectPath = CreateProject();

        EditSucceeds(projectPath, "{ \"op\": \"addInstance\", \"element\": \"Page\", \"name\": \"Added\", \"type\": \"Text\", \"parent\": \"" + parent + "\" }");

        GetPageValue(projectPath, "Added.Parent").ShouldBe(expected);
    }

    // The tool's Parent list offers the instance and its slots separately, and stores the one picked.
    [Theory]
    [InlineData("PanelHost")]
    [InlineData("PanelHost.Inner")]
    [InlineData("PanelHost.Extra")]
    public void Edit_SetParent_StoresTheParentAsGiven(string parent)
    {
        string projectPath = CreateProject();

        EditSucceeds(projectPath, "{ \"op\": \"setVariable\", \"element\": \"Page\", \"name\": \"Label.Parent\", \"value\": \"" + parent + "\" }");

        GetPageValue(projectPath, "Label.Parent").ShouldBe(parent);
    }

    [Theory]
    [InlineData("""{ "op": "addInstance", "element": "Page", "name": "Added", "type": "Text", "parent": "Sprites" }""", "Sprites", "Added")]
    [InlineData("""{ "op": "addInstance", "element": "Page", "name": "Added", "type": "Text", "parent": "SpriteHost" }""", "SpriteHost.Inner", "Added")]
    [InlineData("""{ "op": "setVariable", "element": "Page", "name": "Label.Parent", "value": "Sprites" }""", "Sprites", "Label")]
    [InlineData("""{ "op": "setVariable", "element": "Page", "name": "Label.Parent", "value": "SpriteHost.Inner" }""", "SpriteHost.Inner", "Label")]
    [InlineData("""
        { "op": "exposeVariable", "element": "Page", "instance": "Label", "variable": "Parent", "name": "LabelParent" },
        { "op": "setVariable", "element": "Page", "name": "LabelParent", "value": "Sprites" }
        """, "Sprites", "Label")]
    public void Edit_ParentWhoseContainedTypeRefusesTheInstance_Fails(string operation, string parent, string child)
    {
        string projectPath = CreateProject();

        CliTestHelper result = Edit(projectPath, operation);

        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain($"The instance \"{parent}\" has a type restriction of Sprite so \"{child}\" cannot be added as a child.");
        GetPageValue(projectPath, child + ".Parent").ShouldBeNull();
    }

    // Label's Parent, exposed by Page and again by Book, is looked up in Page. Plain is inside Label.
    [Theory]
    [InlineData("Page", "LabelParent", "Sprites", "The instance \"Sprites\" has a type restriction of Sprite so \"Label\" cannot be added as a child.")]
    [InlineData("Book", "DeepParent", "Sprites", "The instance \"Sprites\" has a type restriction of Sprite so \"Label\" cannot be added as a child.")]
    [InlineData("Page", "LabelParent", "Neighbor", "\"Page\" has no instance \"Neighbor\"")]
    [InlineData("Book", "DeepParent", "PanelHost.Nope", "has no instance \"Nope\"")]
    [InlineData("Page", "LabelParent", "Label", "Label -> Label")]
    [InlineData("Book", "DeepParent", "Plain", "Label -> Plain -> Label")]
    [InlineData("Page", "LabelParent", "PanelHost.Extra", null)]
    [InlineData("Book", "DeepParent", "PanelHost.Extra", null)]
    public void Edit_ExposedParentOnAnInstance_IsCheckedInsideTheComponent(string type, string exposedName, string parent, string? error)
    {
        string projectPath = CreateProject();
        EditSucceeds(projectPath, """
            { "op": "setVariable", "element": "Page", "name": "Plain.Parent", "value": "Label" },
            { "op": "exposeVariable", "element": "Page", "instance": "Label", "variable": "Parent", "name": "LabelParent" },
            { "op": "addComponent", "name": "Book" },
            { "op": "addInstance", "element": "Book", "name": "First", "type": "Page" },
            { "op": "exposeVariable", "element": "Book", "instance": "First", "variable": "LabelParent", "name": "DeepParent" },
            { "op": "addComponent", "name": "Shelf" },
            { "op": "addInstance", "element": "Shelf", "name": "Neighbor", "type": "Container" }
            """);

        CliTestHelper result = Edit(projectPath,
            "{ \"op\": \"addInstance\", \"element\": \"Shelf\", \"name\": \"Front\", \"type\": \"" + type + "\" }, " +
            "{ \"op\": \"setVariable\", \"element\": \"Shelf\", \"name\": \"Front." + exposedName + "\", \"value\": \"" + parent + "\" }");

        result.ExitCode.ShouldBe(error == null ? 0 : 1, result.StandardOutput + result.StandardError);
        (result.StandardOutput + result.StandardError).ShouldContain(error ?? "");
        GetValue(projectPath, "Shelf", $"Front.{exposedName}").ShouldBe(error == null ? parent : null);
    }

    // The instance's own Contained Type counts, not the one Page starts with.
    [Theory]
    [InlineData("SpritesType", "Text", "Sprites", null)]
    [InlineData("PlainType", "Sprite", "Plain", "The instance \"Plain\" has a type restriction of Sprite so \"Label\" cannot be added as a child.")]
    public void Edit_ExposedParent_IsCheckedAgainstTheContainedTypeSetOnTheInstance(string typeVariable, string containedType, string parent, string? error)
    {
        string projectPath = CreateProject();
        EditSucceeds(projectPath, """
            { "op": "exposeVariable", "element": "Page", "instance": "Label", "variable": "Parent", "name": "LabelParent" },
            { "op": "exposeVariable", "element": "Page", "instance": "Sprites", "variable": "ContainedType", "name": "SpritesType" },
            { "op": "exposeVariable", "element": "Page", "instance": "Plain", "variable": "ContainedType", "name": "PlainType" },
            { "op": "addComponent", "name": "Shelf" },
            { "op": "addInstance", "element": "Shelf", "name": "Front", "type": "Page" }
            """);

        CliTestHelper result = Edit(projectPath,
            "{ \"op\": \"setVariable\", \"element\": \"Shelf\", \"name\": \"Front." + typeVariable + "\", \"value\": \"" + containedType + "\" }, " +
            "{ \"op\": \"setVariable\", \"element\": \"Shelf\", \"name\": \"Front.LabelParent\", \"value\": \"" + parent + "\" }");

        result.ExitCode.ShouldBe(error == null ? 0 : 1, result.StandardOutput + result.StandardError);
        result.StandardError.ShouldContain(error ?? "");
        GetValue(projectPath, "Shelf", "Front.LabelParent").ShouldBe(error == null ? parent : null);
    }

    [Fact]
    public void Edit_ParentWhoseContainedTypeMatches_IsSet()
    {
        string projectPath = CreateProject();

        EditSucceeds(projectPath, """{ "op": "addInstance", "element": "Page", "name": "Icon", "type": "Sprite", "parent": "SpriteHost" }""");

        GetPageValue(projectPath, "Icon.Parent").ShouldBe("SpriteHost.Inner");
    }

    [Theory]
    [InlineData("Caption", 0, "")]
    [InlineData("Title", 1, "\"Label.Text\" is already exposed as \"Caption\"; use renameVariable to rename it.")]
    public void Edit_ExposeVariableThatIsAlreadyExposed_KeepsItsNameAndFailsOnlyForAnotherName(string newName, int exitCode, string error)
    {
        string projectPath = CreateProject();
        EditSucceeds(projectPath, """{ "op": "exposeVariable", "element": "Page", "instance": "Label", "variable": "Text", "name": "Caption" }""");

        CliTestHelper result = Edit(projectPath,
            "{ \"op\": \"exposeVariable\", \"element\": \"Page\", \"instance\": \"Label\", \"variable\": \"Text\", \"name\": \"" + newName + "\" }");

        result.ExitCode.ShouldBe(exitCode);
        result.StandardError.ShouldContain(error);
        new ProjectLoader().Load(projectPath).Project!.Components.Single(item => item.Name == "Page")
            .GetDefaultStateOrThrow().GetVariableSave("Label.Text")!.ExposedAsName.ShouldBe("Caption");
    }

    [Theory]
    [InlineData("""{ "op": "setVariable", "element": "Panel", "name": "DefaultChildContainer", "value": "Extra" }""", "Extra", "PanelHost.Extra")]
    [InlineData("""{ "op": "clearVariable", "element": "Panel", "name": "DefaultChildContainer" }""", null, "PanelHost")]
    [InlineData("""{ "op": "setBaseType", "element": "Panel", "baseType": "Rectangle" }""", "Inner", "PanelHost.Inner")]
    public void Edit_DefaultSlot_IsUsedByTheNextAdd(string operation, string? expectedSlot, string expectedParent)
    {
        string projectPath = CreateProject();

        EditSucceeds(projectPath, operation + """
            , { "op": "addInstance", "element": "Page", "name": "Added", "type": "Text", "parent": "PanelHost" }
            """);

        GetValue(projectPath, "Panel", "DefaultChildContainer").ShouldBe(expectedSlot);
        GetPageValue(projectPath, "Added.Parent").ShouldBe(expectedParent);
    }

    [Theory]
    [InlineData("""{ "op": "setVariable", "element": "Panel", "name": "DefaultChildContainer", "value": "Missing" }""",
        "\"Panel\" has no instance named \"Missing\".")]
    [InlineData("""{ "op": "setVariable", "element": "Panel", "category": "Size", "state": "Big", "name": "DefaultChildContainer", "value": "Extra" }""",
        "\"DefaultChildContainer\" can only be set in the default state.")]
    [InlineData("""{ "op": "setVariable", "element": "Page", "name": "PanelHost.DefaultChildContainer", "value": "Extra" }""",
        "Use \"DefaultChildContainer\" on \"Panel\".")]
    public void Edit_DefaultSlotThatTheToolWouldNotStore_Fails(string operation, string error)
    {
        string projectPath = CreateProject();

        CliTestHelper result = Edit(projectPath, operation);

        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain(error);
        GetValue(projectPath, "Panel", "DefaultChildContainer").ShouldBe("Inner");
    }

    [Fact]
    public void Describe_ListsTheDefaultSlotForAComponentAndNotForAnInstance()
    {
        string projectPath = CreateProject();

        CliTestHelper component = CliTestHelper.Run("describe", projectPath, "Panel");
        CliTestHelper instance = CliTestHelper.Run("describe", projectPath, "Page", "--instance", "PanelHost");

        component.StandardOutput.ShouldContain("DefaultChildContainer");
        instance.ExitCode.ShouldBe(0);
        instance.StandardOutput.ShouldNotContain("DefaultChildContainer");
    }
}
