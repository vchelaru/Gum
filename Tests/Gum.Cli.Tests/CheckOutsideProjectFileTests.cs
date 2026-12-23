using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Shouldly;
using System.Text.Json;

namespace Gum.Cli.Tests;

/// <summary>
/// A project in Gum/ whose art sits in Content/ beside it: check finds the art through "../", and reports a file
/// that is missing or whose name or folder differs from the one on disk only by case.
/// </summary>
public class CheckOutsideProjectFileTests : BaseTestClass
{
    [Theory]
    [InlineData("../Content/Sprites/Sheet.psd", null, null)]
    [InlineData("../Content/Sprites/Missing.png", "GUM0006", "../Content/Sprites/Missing.png")]
    [InlineData("../Content/Sprites/sheet.psd", "GUM0008", "../Content/Sprites/Sheet.psd")]
    [InlineData("../content/sprites/Sheet.psd", "GUM0008", "../Content/Sprites/Sheet.psd")]
    public void Check_SpriteFileOutsideTheProjectFolder_IsFoundOrReported(string sourceFile, string? expectedCode, string? expectedPath)
    {
        string gameFolder = Path.Combine(TempDirectory, "Game");
        string spritesFolder = Path.Combine(gameFolder, "Content", "Sprites");
        Directory.CreateDirectory(spritesFolder);
        File.WriteAllText(Path.Combine(spritesFolder, "Sheet.psd"), "");
        string projectPath = Path.Combine(gameFolder, "Gum", "Game.gumj");
        Directory.CreateDirectory(Path.GetDirectoryName(projectPath)!);
        GumProjectSave project = new ProjectCreator().Create(projectPath);
        ComponentSave component = new ComponentSave { Name = "MyComponent", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = component };
        state.Variables.Add(new VariableSave { Name = "Icon.SourceFile", Type = "string", Value = sourceFile, IsFile = true, SetsValue = true });
        component.States.Add(state);
        component.Instances.Add(new InstanceSave { Name = "Icon", BaseType = "Sprite", ParentContainer = component });
        project.Components.Add(component);
        project.ComponentReferences.Add(new ElementReference { Name = "MyComponent", ElementType = ElementType.Component });
        project.Save(projectPath, saveElements: true);

        CliTestHelper result = CliTestHelper.Run("check", projectPath, "--json");

        if (expectedCode == null)
        {
            result.StandardOutput.ShouldBe("[]");
            result.ExitCode.ShouldBe(0);
            return;
        }
        using JsonDocument document = JsonDocument.Parse(result.StandardOutput);
        JsonElement error = document.RootElement.EnumerateArray().ShouldHaveSingleItem();
        error.GetProperty("code").GetString().ShouldBe(expectedCode);
        error.GetProperty("element").GetString().ShouldBe("MyComponent");
        error.GetProperty("message").GetString()!.ShouldContain(expectedPath!, Case.Sensitive);
    }
}
