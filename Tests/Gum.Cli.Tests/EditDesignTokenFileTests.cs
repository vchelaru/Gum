using Gum.DataTypes;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// <c>gumcli edit setVariableReferences</c> with a row reading the default alias of an unlisted <c>*.tokens.json</c> adds
/// the file to the <c>.gumx</c>, as typing or picking the row in the tool does (#8975).
/// </summary>
public class EditDesignTokenFileTests : BaseTestClass
{
    [Fact]
    public void SetVariableReferences_RowReadingAnUnlistedTokenFile_AddsTheFileAndBakes()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        File.WriteAllText(Path.Combine(TempDirectory, "MyProject", "Theme.tokens.json"),
            """{ "spacing": { "$type": "dimension", "$value": { "value": 12, "unit": "px" } } }""");
        string operations = Path.Combine(TempDirectory, "ops.json");
        File.WriteAllText(operations, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Panel", "baseType": "Container" },
              { "op": "setVariableReferences", "element": "Panel", "lines": [ "Width = {Theme:spacing}" ] }
            ] }
            """);

        CliTestHelper result = CliTestHelper.Run("edit", projectPath, operations);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        project.DesignTokenFiles.ShouldContain(file => file.Alias == "Theme" && file.Path == "Theme.tokens.json");
        project.Components.Single(item => item.Name == "Panel").DefaultState.GetValue("Width").ShouldBe(12f);
        CliTestHelper.Run("check", projectPath).StandardOutput.ShouldNotContain("GUM0051");
    }
}
