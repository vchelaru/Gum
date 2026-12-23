using System.Xml.Linq;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// #9588: an instance does not get a name that a component deriving from its element already uses for its own instance.
/// A project that already has the clash loads, and an edit of the base's instance leaves the derived component's alone.
/// </summary>
public class EditInstanceNamesUsedInDerivedTests : BaseTestClass
{
    // Card <- Derived <- Deep, where Derived has its own Box and Deep its own Pin.
    private const string Chain = """
        { "op": "addComponent", "name": "Card" },
        { "op": "addInstance", "element": "Card", "name": "Leaf", "type": "Sprite" },
        { "op": "addComponent", "name": "Derived", "baseType": "Card" },
        { "op": "addInstance", "element": "Derived", "name": "Box", "type": "Rectangle" },
        { "op": "addComponent", "name": "Deep", "baseType": "Derived" },
        { "op": "addInstance", "element": "Deep", "name": "Pin", "type": "Rectangle" },
        { "op": "addComponent", "name": "Other" },
        { "op": "addInstance", "element": "Other", "name": "Box", "type": "Container" },
        { "op": "addInstance", "element": "Other", "name": "Holder", "type": "Card" },
        { "op": "addInstance", "element": "Other", "name": "Inside", "type": "Sprite", "parent": "Holder" }
        """;

    private string CreateProject()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        ShouldSucceed(Edit(projectPath, Chain));
        return projectPath;
    }

    private CliTestHelper Edit(string projectPath, string operations)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
        return CliTestHelper.Run("edit", projectPath, path);
    }

    private static void ShouldSucceed(CliTestHelper result) =>
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);

    private static string FileOf(string projectPath, string component) =>
        Path.Combine(Path.GetDirectoryName(projectPath)!, "Components", component + ".gucx");

    private static string[] SavedInstances(string projectPath, string component) =>
        XDocument.Load(FileOf(projectPath, component)).Descendants("Instance")
            .Select(item => $"{item.Attribute("Name")!.Value} {item.Attribute("BaseType")!.Value}" +
                (item.Attribute("DefinedByBase")?.Value == "true" ? " inherited" : ""))
            .Order(StringComparer.Ordinal).ToArray();

    [Theory]
    [InlineData("""{ "op": "addInstance", "element": "Card", "name": "Box", "type": "Sprite" }""", "Derived", "Box")]
    [InlineData("""{ "op": "addInstance", "element": "Card", "name": "box", "type": "Sprite" }""", "Derived", "Box")]
    [InlineData("""{ "op": "addInstance", "element": "Card", "name": "Pin", "type": "Sprite" }""", "Deep", "Pin")]
    [InlineData("""{ "op": "renameInstance", "element": "Card", "name": "Leaf", "newName": "Box" }""", "Derived", "Box")]
    [InlineData("""{ "op": "renameInstance", "element": "Card", "name": "Leaf", "newName": "Pin" }""", "Deep", "Pin")]
    [InlineData("""{ "op": "setBaseType", "element": "Derived", "baseType": "Other" }""", "Derived", "Box")]
    [InlineData("""{ "op": "renameInstance", "element": "Other", "name": "Box", "newName": "Pin" }, { "op": "setBaseType", "element": "Derived", "baseType": "Other" }""", "Deep", "Pin")]
    [InlineData("""{ "op": "renameInstance", "element": "Other", "name": "Inside", "newName": "Leaf" }, { "op": "extractToComponent", "element": "Other", "instance": "Holder", "name": "Part", "replace": true }""", "Card", "Leaf")]
    public void AnEditThatWouldGiveTwoInstancesOneName_IsRefused(string operations, string owner, string name)
    {
        string projectPath = CreateProject();
        string[] before = new[] { "Card", "Derived", "Deep", "Other" }.Select(item => File.ReadAllText(FileOf(projectPath, item))).ToArray();

        CliTestHelper result = Edit(projectPath, operations);

        result.ExitCode.ShouldBe(1);
        (result.StandardOutput + result.StandardError).ShouldContain($"\"{owner}\" already has an instance named \"{name}\"");
        new[] { "Card", "Derived", "Deep", "Other" }.Select(item => File.ReadAllText(FileOf(projectPath, item))).ShouldBe(before);
    }

    [Fact]
    public void ANameThatDerivedComponentsOnlyInherit_StaysUsable()
    {
        string projectPath = CreateProject();

        ShouldSucceed(Edit(projectPath, """
            { "op": "renameInstance", "element": "Card", "name": "Leaf", "newName": "leaf" },
            { "op": "addInstance", "element": "Deep", "name": "Own", "type": "Sprite" },
            { "op": "setBaseType", "element": "Deep", "baseType": "Card" }
            """));

        SavedInstances(projectPath, "Deep").ShouldBe(new[] { "Own Sprite", "Pin Rectangle", "leaf Sprite inherited" });
    }

    [Theory]
    [InlineData("""{ "op": "setBaseType", "element": "Card", "instance": "Leaf", "baseType": "Container" }""", new string[0])]
    [InlineData("""{ "op": "removeInstance", "element": "Card", "name": "Leaf" }""", new string[0])]
    [InlineData("""{ "op": "renameInstance", "element": "Card", "name": "Leaf", "newName": "Renamed" }""", new[] { "Renamed Sprite inherited" })]
    public void AProjectThatAlreadyHasTheClash_KeepsTheDerivedInstance_WhenTheBaseOneChanges(string operation, string[] added)
    {
        string projectPath = CreateProject();
        // Derived's Leaf becomes its own, as in a project saved before the check.
        XDocument derived = XDocument.Load(FileOf(projectPath, "Derived"));
        XElement leaf = derived.Descendants("Instance").Single(item => item.Attribute("Name")!.Value == "Leaf");
        leaf.Attribute("DefinedByBase")!.Remove();
        leaf.SetAttributeValue("BaseType", "Rectangle");
        derived.Save(FileOf(projectPath, "Derived"));
        XDocument deep = XDocument.Load(FileOf(projectPath, "Deep"));
        deep.Descendants("Instance").Single(item => item.Attribute("Name")!.Value == "Leaf").SetAttributeValue("BaseType", "Rectangle");
        deep.Save(FileOf(projectPath, "Deep"));
        ShouldSucceed(Edit(projectPath, """
            { "op": "setVariable", "element": "Derived", "name": "Leaf.X", "value": 12 },
            { "op": "setVariableReferences", "element": "Derived", "instance": "Box", "lines": [ "X = Leaf.X" ] }
            """));

        ShouldSucceed(Edit(projectPath, operation));

        SavedInstances(projectPath, "Derived").ShouldBe(new[] { "Box Rectangle", "Leaf Rectangle" }.Concat(added));
        SavedInstances(projectPath, "Deep").ShouldBe(
            new[] { "Box Rectangle inherited", "Leaf Rectangle inherited", "Pin Rectangle" }.Concat(added));
        string file = File.ReadAllText(FileOf(projectPath, "Derived"));
        file.ShouldContain("Leaf.X\"");
        file.ShouldContain("X = Leaf.X");
        CliTestHelper.Run("check", projectPath).ExitCode.ShouldBe(0);
    }
}
