using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// An edit stores what a line inside an instance's component gives there, however the line names what it reads, as typing
/// the value in the Variables tab does.
/// </summary>
public class EditInstanceReferenceLineTests : BaseTestClass
{
    [Theory]
    [InlineData("Height = Width", 11f)]
    [InlineData("Height = Components/Other.Width", 11f)]
    [InlineData("Height = Width * 2", 22f)]
    public void SetVariable_OnAnInstance_StoresWhatTheLineInsideItGives(string line, float expected)
    {
        string project = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", project, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(project, $$"""
            { "op": "addComponent", "name": "Other" },
            { "op": "addInstance", "element": "Other", "name": "Box", "type": "Container" },
            { "op": "addScreen", "name": "Main" },
            { "op": "addInstance", "element": "Main", "name": "In", "type": "Other" },
            { "op": "setVariable", "element": "Main", "name": "In.Width", "value": 9 },
            { "op": "setVariableReferences", "element": "Other", "instance": "Box", "lines": [ "{{line}}" ] }
            """);

        Edit(project, """{ "op": "setVariable", "element": "Main", "name": "In.Width", "value": 11 }""");

        Value(project).ShouldBe(expected);

        Edit(project, """{ "op": "clearVariable", "element": "Main", "name": "In.Width" }""");

        Value(project).ShouldBeNull();
    }

    private void Edit(string project, string operations)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
        CliTestHelper result = CliTestHelper.Run("edit", project, path);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }

    private static object? Value(string project) =>
        new ProjectLoader().Load(project).Project!.Screens.Single().DefaultState!.GetValue("In.Box.Height");
}
