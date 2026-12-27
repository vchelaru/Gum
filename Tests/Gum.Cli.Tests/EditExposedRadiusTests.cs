using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// A later <c>edit</c> keeps a variable called Radius that is not an old Circle's (#9946).
/// </summary>
public class EditExposedRadiusTests : BaseTestClass
{
    [Theory]
    [InlineData(".gumj")]
    [InlineData(".gumx")]
    public void Edit_OfAnotherVariable_KeepsACornerRadiusExposedAsRadius_AndTheSize(string extension)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject" + extension);
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Card" },
              { "op": "addInstance", "element": "Card", "name": "Box", "type": "Rectangle" },
              { "op": "exposeVariable", "element": "Card", "instance": "Box", "variable": "CornerRadius", "name": "Radius" },
              { "op": "addScreen", "name": "Menu" },
              { "op": "addInstance", "element": "Menu", "name": "CardA", "type": "Card",
                "values": { "Width": 80, "Height": 40, "Radius": 7 } }
            ] }
            """);

        Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "setVariables", "element": "Menu", "instance": "CardA", "values": { "X": 5 } }
            ] }
            """);

        StateSave state = new ProjectLoader().Load(projectPath).Project!.Screens.Single().GetDefaultStateOrThrow();
        state.Variables.Where(item => item.Name.StartsWith("CardA.")).Select(item => $"{item.Name}={item.Value}")
            .ShouldBe(new[] { "CardA.Width=80", "CardA.Height=40", "CardA.Radius=7", "CardA.X=5" }, ignoreOrder: true);
    }

    private void Edit(string projectPath, string operationsJson)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, operationsJson);
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, path);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }
}
