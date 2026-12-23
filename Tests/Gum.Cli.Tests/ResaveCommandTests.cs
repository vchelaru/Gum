using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

public class ResaveCommandTests : BaseTestClass
{
    // The Forms template's files are hand-maintained and not all in saved form (trailing newlines,
    // blank lines), so the first save may reformat them; every save after that must be stable.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Resave_FreshFormsProject_SecondSaveShouldMatchTheFirst(bool raw)
    {
        string filePath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", filePath);
        string[] arguments = raw ? new[] { "resave", filePath, "--raw" } : new[] { "resave", filePath };
        CliTestHelper.Run(arguments).ExitCode.ShouldBe(0);
        Dictionary<string, byte[]> afterFirstSave = ReadAllFiles();

        CliTestHelper result = CliTestHelper.Run(arguments);

        result.ExitCode.ShouldBe(0, result.StandardError);
        foreach (KeyValuePair<string, byte[]> file in afterFirstSave)
        {
            File.ReadAllBytes(file.Key).ShouldBe(file.Value, file.Key);
        }
    }

    [Fact]
    public void Resave_ShouldRewriteElementFiles()
    {
        string filePath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", filePath, "--template", "empty");
        string standardFile = Directory.GetFiles(Path.Combine(TempDirectory, "MyProject", "Standards"), "*.gutx").First();
        string savedContent = File.ReadAllText(standardFile);
        File.WriteAllText(standardFile, savedContent + "<!-- not part of the saved format -->");

        CliTestHelper result = CliTestHelper.Run("resave", filePath);

        result.ExitCode.ShouldBe(0, result.StandardError);
        File.ReadAllText(standardFile).ShouldBe(savedContent);
    }

    [Fact]
    public void Resave_ShouldRewriteBehaviorFiles()
    {
        string filePath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", filePath);
        string behaviorFile = Directory.GetFiles(Path.Combine(TempDirectory, "MyProject", "Behaviors"), "*.behx").First();
        CliTestHelper.Run("resave", filePath).ExitCode.ShouldBe(0);
        string savedContent = File.ReadAllText(behaviorFile);
        File.WriteAllText(behaviorFile, savedContent + "<!-- not part of the saved format -->");

        CliTestHelper result = CliTestHelper.Run("resave", filePath);

        result.ExitCode.ShouldBe(0, result.StandardError);
        File.ReadAllText(behaviorFile).ShouldBe(savedContent);
    }

    [Fact]
    public void Resave_BehaviorLinkedFromSharedPath_ShouldLeaveSharedFileUntouched()
    {
        string formsPath = Path.Combine(TempDirectory, "Forms", "Forms.gumx");
        CliTestHelper.Run("new", formsPath);
        string sharedFile = Path.Combine(TempDirectory, "Shared", "ButtonBehavior.behx");
        Directory.CreateDirectory(Path.GetDirectoryName(sharedFile)!);
        string sourceBehavior = Directory.GetFiles(Path.Combine(TempDirectory, "Forms", "Behaviors"), "*.behx").First();
        File.WriteAllText(sharedFile, File.ReadAllText(sourceBehavior) + "<!-- not part of the saved format -->");
        string linkedPath = Path.Combine(TempDirectory, "Linked", "Linked.gumx");
        CliTestHelper.Run("new", linkedPath, "--template", "empty");
        string project = File.ReadAllText(linkedPath);
        string reference = "<BehaviorReference Name=\"ButtonBehavior\" SourcePath=\"../Shared/ButtonBehavior.behx\" />";
        File.WriteAllText(linkedPath, project.Replace("</GumProjectSave>", reference + "</GumProjectSave>"));
        string sharedBefore = File.ReadAllText(sharedFile);

        CliTestHelper result = CliTestHelper.Run("resave", linkedPath);

        result.ExitCode.ShouldBe(0, result.StandardError);
        File.ReadAllText(sharedFile).ShouldBe(sharedBefore);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Resave_MissingProjectFile_ShouldReturnExitCode2(bool raw)
    {
        string fakePath = Path.Combine(TempDirectory, "nonexistent.gumx");

        CliTestHelper result = raw
            ? CliTestHelper.Run("resave", fakePath, "--raw")
            : CliTestHelper.Run("resave", fakePath);

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain("not found");
    }

    [Theory]
    [InlineData(".gumx")]
    [InlineData(".gumj")]
    public void Resave_ValuesTwoAndThreeInstancesDeep_ShouldBeKept(string extension)
    {
        string filePath = Path.Combine(TempDirectory, "MyProject", "MyProject" + extension);
        CliTestHelper.Run("new", filePath, "--template", "empty").ExitCode.ShouldBe(0);
        string operations = Path.Combine(Path.GetTempPath(), "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(operations, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Leaf" },
              { "op": "addInstance", "element": "Leaf", "name": "NameText", "type": "Text" },
              { "op": "addComponent", "name": "Row" },
              { "op": "addInstance", "element": "Row", "name": "Target1", "type": "Leaf" },
              { "op": "addCategory", "element": "Row", "name": "RowCategory" },
              { "op": "addState", "element": "Row", "category": "RowCategory", "name": "Wide" },
              { "op": "addScreen", "name": "Main" },
              { "op": "addInstance", "element": "Main", "name": "Item2", "type": "Row" },
              { "op": "addCategory", "element": "Main", "name": "Page" },
              { "op": "addState", "element": "Main", "category": "Page", "name": "Second" }
            ] }
            """);
        try
        {
            CliTestHelper.Run("edit", filePath, operations).ExitCode.ShouldBe(0);
        }
        finally
        {
            File.Delete(operations);
        }
        GumProjectSave project = new ProjectLoader().Load(filePath).Project!;
        ScreenSave main = project.Screens.Single();
        // Not in name order, so a save that reorders nothing shows too.
        main.DefaultState!.SetValue("Item2.Target1.Width", 12f, "float");
        main.DefaultState!.SetValue("Item2.Target1.NameText.Visible", false, "bool");
        main.DefaultState!.SetValue("Item2.Target1.NameText.Text", "First", "string");
        main.DefaultState!.SetValue("Item2.RowCategoryState", "Wide", "RowCategory");
        main.Categories.Single().States.Single().SetValue("Item2.Target1.NameText.Text", "Second", "string");
        project.Save(filePath, saveElements: true);

        CliTestHelper.Run("resave", filePath).ExitCode.ShouldBe(0);

        ScreenSave resaved = new ProjectLoader().Load(filePath).Project!.Screens.Single();
        Describe(resaved.DefaultState!).ShouldBe(new[]
        {
            "Item2.RowCategoryState RowCategory Wide True",
            "Item2.Target1.NameText.Text string First True",
            "Item2.Target1.NameText.Visible bool False True",
            "Item2.Target1.Width float 12 True",
        });
        Describe(resaved.Categories.Single().States.Single()).ShouldBe(new[] { "Item2.Target1.NameText.Text string Second True" });
        Dictionary<string, byte[]> afterFirstResave = ReadAllFiles();
        CliTestHelper.Run("resave", filePath).ExitCode.ShouldBe(0);
        foreach (KeyValuePair<string, byte[]> file in afterFirstResave)
        {
            File.ReadAllBytes(file.Key).ShouldBe(file.Value, file.Key);
        }
    }

    private static string[] Describe(StateSave state) =>
        state.Variables.Where(item => item.Name.StartsWith("Item2."))
            .Select(item => $"{item.Name} {item.Type} {item.Value} {item.SetsValue}").ToArray();

    private Dictionary<string, byte[]> ReadAllFiles()
    {
        return Directory.GetFiles(TempDirectory, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, File.ReadAllBytes);
    }
}
