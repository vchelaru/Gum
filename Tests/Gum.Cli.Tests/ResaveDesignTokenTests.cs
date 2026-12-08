using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// A project loaded and saved by gumcli re-bakes its design token rows like the tool's load (#8975): a token file
/// edited while nothing had the project open reaches the token rows and the elements that read them.
/// </summary>
public class ResaveDesignTokenTests : BaseTestClass
{
    private const string Tokens = """{ "spacing": { "$type": "dimension", "$value": { "value": 24, "unit": "px" } } }""";

    [Fact]
    public void Resave_TokenFileEditedWhileClosed_RebakesTokenRowsAndTheirReaders()
    {
        string projectPath = Path.Combine(TempDirectory, "Tokens", "Tokens.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        string tokenPath = Path.Combine(TempDirectory, "Tokens", "Brand.tokens.json");
        File.WriteAllText(tokenPath, Tokens);

        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        ComponentSave styles = new ComponentSave { Name = "Styles", BaseType = "Container" };
        styles.States.Add(new StateSave { Name = "Default", ParentContainer = styles });
        styles.DefaultState.SetValue("Width", 24f, "float");
        styles.DefaultState.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences", Type = "string", Value = new List<string> { "Width = {Brand:spacing}" }
        });
        project.Components.Add(styles);
        project.ComponentReferences.Add(new ElementReference { Name = "Styles", ElementType = ElementType.Component });
        ComponentSave reader = new ComponentSave { Name = "Reader", BaseType = "Container" };
        reader.States.Add(new StateSave { Name = "Default", ParentContainer = reader });
        reader.DefaultState.SetValue("Height", 24f, "float");
        reader.DefaultState.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences", Type = "string", Value = new List<string> { "Height = Components/Styles.Width" }
        });
        project.Components.Add(reader);
        project.ComponentReferences.Add(new ElementReference { Name = "Reader", ElementType = ElementType.Component });
        project.Save(projectPath, saveElements: true);
        File.WriteAllText(tokenPath, Tokens.Replace("24", "30"));

        CliTestHelper result = CliTestHelper.Run("resave", projectPath);

        result.ExitCode.ShouldBe(0, result.StandardError);
        GumProjectSave saved = GumProjectSave.Load(projectPath, out _)!;
        saved.Components.Single(item => item.Name == "Styles").DefaultState.GetValue("Width").ShouldBe(30f);
        saved.Components.Single(item => item.Name == "Reader").DefaultState.GetValue("Height").ShouldBe(30f);
    }
}
