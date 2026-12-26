using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>Disabling a Forms control whose category has no Disabled state is saved without an error (#9937).</summary>
public class EditMissingDisabledStateTests : BaseTestClass
{
    [Theory]
    [InlineData(".gumx", "M", "Sv.")]
    [InlineData(".gumj", "M", "Sv.")]
    [InlineData(".gumx", "Controls/ScrollViewer", "")]
    public void Edit_ScrollViewerDisabledThenEnabled_SavesAndPassesCheck(string extension, string element, string prefix)
    {
        string projectPath = Path.Combine(TempDirectory, "P" + extension);
        CliTestHelper.Run("new", projectPath).ExitCode.ShouldBe(0);
        PreparedProjectFixture.KeepOnly(projectPath, "Controls/ScrollViewer");
        Edit(projectPath, """{ "op": "addScreen", "name": "M" }, { "op": "addInstance", "element": "M", "name": "Sv", "type": "Controls/ScrollViewer" }""");

        foreach (bool isEnabled in new[] { false, true })
        {
            Edit(projectPath, $$"""{ "op": "setVariable", "element": "{{element}}", "name": "{{prefix}}IsEnabled", "value": {{(isEnabled ? "true" : "false")}} }""");

            GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
            StateSave state = project.AllElements.Single(item => item.Name == element).DefaultState!;
            state.GetValue(prefix + "IsEnabled").ShouldBe(isEnabled);
            state.GetValue(prefix + "ScrollViewerCategoryState").ShouldBe(prefix.Length == 0 ? "Enabled" : null);
        }
    }

    private void Edit(string projectPath, string operations)
    {
        string path = Path.Combine(TempDirectory, "ops.json");
        File.WriteAllText(path, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, path);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }
}
