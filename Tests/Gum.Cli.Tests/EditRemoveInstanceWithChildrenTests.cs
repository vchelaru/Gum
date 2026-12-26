using Gum.DataTypes;
using Gum.Managers;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// <c>removeInstance</c> with <c>withChildren</c>, the tool's "Delete parent and children".
/// </summary>
public class EditRemoveInstanceWithChildrenTests : BaseTestClass
{
    private string CreateProject(string operations)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(projectPath, operations);
        return projectPath;
    }

    private void Edit(string projectPath, string operations)
    {
        string operationsPath = Path.Combine(TempDirectory, "operations.json");
        File.WriteAllText(operationsPath, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, operationsPath);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }

    private static GumProjectSave Load(string projectPath)
    {
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ObjectFinder.Self.GumProjectSave = project;
        return project;
    }

    [Fact]
    public void WithChildren_RemovesEverythingInsideInTheElementAndThoseInheritingIt()
    {
        string projectPath = CreateProject("""
            { "op": "addComponent", "name": "Card" },
            { "op": "addInstance", "element": "Card", "name": "Panel", "type": "Container" },
            { "op": "addInstance", "element": "Card", "name": "Row", "type": "Container", "parent": "Panel" },
            { "op": "addInstance", "element": "Card", "name": "Icon", "type": "Sprite", "parent": "Row" },
            { "op": "addInstance", "element": "Card", "name": "Title", "type": "Text" },
            { "op": "addComponent", "name": "BigCard", "baseType": "Card" }
            """);

        Edit(projectPath, """{ "op": "removeInstance", "element": "Card", "name": "Panel", "withChildren": true }""");

        GumProjectSave project = Load(projectPath);
        project.GetComponentSave("Card")!.Instances.Select(item => item.Name).ShouldBe(new[] { "Title" });
        project.GetComponentSave("BigCard")!.Instances.Select(item => item.Name).ShouldBe(new[] { "Title" });
        project.GetComponentSave("Card")!.DefaultState!.Variables.ShouldNotContain(item => item.SourceObject == "Icon" || item.SourceObject == "Row");
    }

    [Fact]
    public void WithChildren_KeepsAnInheritedInstanceInsideAndItsChildren()
    {
        string projectPath = CreateProject("""
            { "op": "addComponent", "name": "Card" },
            { "op": "addInstance", "element": "Card", "name": "Title", "type": "Text" },
            { "op": "addComponent", "name": "BigCard", "baseType": "Card" },
            { "op": "addInstance", "element": "BigCard", "name": "Panel", "type": "Container" },
            { "op": "addInstance", "element": "BigCard", "name": "Row", "type": "Container", "parent": "Panel" },
            { "op": "setVariables", "element": "BigCard", "instance": "Title", "values": { "Parent": "Row", "Text": "Hi" } },
            { "op": "addInstance", "element": "BigCard", "name": "Badge", "type": "Sprite", "parent": "Title" }
            """);

        Edit(projectPath, """{ "op": "removeInstance", "element": "BigCard", "name": "Panel", "withChildren": true }""");

        ComponentSave bigCard = Load(projectPath).GetComponentSave("BigCard")!;
        bigCard.Instances.Select(item => item.Name).ShouldBe(new[] { "Title", "Badge" });
        bigCard.DefaultState!.GetVariableSave("Title.Parent").ShouldBeNull();
        bigCard.DefaultState!.GetValue("Title.Text").ShouldBe("Hi");
    }
}
