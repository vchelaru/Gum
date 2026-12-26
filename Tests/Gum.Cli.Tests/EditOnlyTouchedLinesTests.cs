using System.Text;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// <c>gumcli edit</c> changes only the lines an edit is about: a reference row it does not touch keeps its place and
/// its Category, and a file it does not change keeps its bytes, also when a save would write that file differently.
/// </summary>
public class EditOnlyTouchedLinesTests : BaseTestClass
{
    // In Card's states, not the order the instances are in or a sorted one.
    private static readonly string[] RowOrder = { "Title", "Box", "Label" };

    [Theory]
    [InlineData(".gumx", "On", "Width = Label.Width", "Width = Title.Width")]
    [InlineData(".gumj", "On", "Width = Label.Width", "Width = Title.Width")]
    [InlineData(".gumx", null, "Height = Label.Height", "Height = Title.Height")]
    [InlineData(".gumj", null, "Height = Label.Height", "Height = Title.Height")]
    public void SetVariableReferences_ChangesOnlyTheLine(string extension, string? state, string oldLine, string newLine)
    {
        string project = CreateProject(extension);
        string before = File.ReadAllText(FileOf(project, "Components/Card"));
        string inState = state == null ? "" : $$""", "category": "Mode", "state": "{{state}}" """;

        Edit(project, $$"""{ "op": "setVariableReferences", "element": "Card", "instance": "Box", "lines": [ "{{newLine}}" ]{{inState}} }""");

        File.ReadAllText(FileOf(project, "Components/Card")).ShouldBe(before.Replace(oldLine, newLine));
    }

    [Theory]
    [InlineData(".gumx", """{ "op": "renameInstance", "element": "Card", "name": "Label", "newName": "Labels" }""", "Components/Card", "Label", "Labels")]
    [InlineData(".gumj", """{ "op": "renameInstance", "element": "Card", "name": "Label", "newName": "Labels" }""", "Components/Card", "Label", "Labels")]
    [InlineData(".gumx", """{ "op": "renameVariable", "element": "Card", "name": "Gap", "newName": "Gaps" }""", "Components/Reader", "Card.Gap", "Card.Gaps")]
    [InlineData(".gumx", """{ "op": "renameElement", "name": "Card", "newName": "Cards" }""", "Components/Reader", "Components/Card.", "Components/Cards.")]
    public void Rename_ChangesOnlyTheNames(string extension, string operation, string file, string oldText, string newText)
    {
        string project = CreateProject(extension);
        string before = File.ReadAllText(FileOf(project, file));

        Edit(project, operation);

        string after = File.ReadAllText(FileOf(project, file));
        after.ShouldNotBe(before);
        after.ShouldBe(before.Replace(oldText, newText));
    }

    [Theory]
    [InlineData("""{ "op": "setVariableReferences", "element": "Card", "instance": "Box", "category": "Mode", "state": "On", "lines": [] }""", "Title,Box,Label")]
    [InlineData("""{ "op": "extractToComponent", "element": "Card", "instance": "Title", "name": "Heading", "replace": true }""", "Title,Box,Label")]
    [InlineData("""{ "op": "extractToComponent", "element": "Card", "instance": "Box", "name": "Boxes", "replace": true }""", "Title,Box,Label")]
    [InlineData("""{ "op": "removeInstance", "element": "Card", "name": "Box" }""", "Title,Label")]
    [InlineData("""{ "op": "copyInstance", "element": "Card", "instance": "Box", "newName": "Copy" }""", "Title,Box,Label")]
    public void OtherEditsOfTheRows_KeepTheRestInPlaceWithTheirCategory(string operation, string expected)
    {
        string project = CreateProject(".gumx");

        Edit(project, operation);

        GetRows(project).ShouldBe(expected.Split(',').Select(name => name + ".VariableReferences References"));
    }

    // Every file holds something a save would write differently.
    [Theory]
    [InlineData(".gumx", "")]
    [InlineData(".gumj", "")]
    [InlineData(".gumx", """{ "op": "setVariable", "element": "Card", "name": "Title.Width", "value": 15 }""", "Components/Card")]
    [InlineData(".gumj", """{ "op": "setVariable", "element": "Card", "name": "Title.Width", "value": 15 }""", "Components/Card")]
    [InlineData(".gumx", """{ "op": "setVariable", "element": "Text", "name": "FontSize", "value": 31 }""", "Standards/Text")]
    [InlineData(".gumx", """{ "op": "setProjectProperty", "name": "DefaultCanvasWidth", "value": 321 }""", "Game")]
    [InlineData(".gumx", """{ "op": "addScreen", "name": "New" }""", "Game", "Screens/New")]
    // What the operation reaches without naming it.
    [InlineData(".gumx", """{ "op": "setVariable", "element": "Card", "name": "Gap", "value": 25 }""", "Components/Card", "Components/Reader")]
    [InlineData(".gumj", """{ "op": "setVariable", "element": "Card", "name": "Gap", "value": 25 }""", "Components/Card", "Components/Reader")]
    [InlineData(".gumx", """{ "op": "addInstance", "element": "Card", "name": "More", "type": "Container" }""", "Components/BigCard", "Components/Card")]
    [InlineData(".gumx", """{ "op": "renameState", "element": "Card", "category": "Mode", "name": "On", "newName": "Lit" }""", "Components/Card", "Components/CardAnimations", "Screens/Main")]
    [InlineData(".gumx", """{ "op": "removeState", "element": "Card", "category": "Mode", "name": "Off" }""", "Components/Card", "Screens/Main")]
    [InlineData(".gumx", """{ "op": "moveInstanceToElement", "element": "Card", "instance": "Title", "toElement": "Messy" }""", "Components/BigCard", "Components/Card", "Components/Messy")]
    [InlineData(".gumx", """{ "op": "renameElement", "name": "Card", "newName": "Cards" }""",
        "Components/BigCard", "Components/Card", "Components/CardAnimations", "Components/Cards", "Components/CardsAnimations", "Components/Reader", "Game", "Screens/Main")]
    // The element file lists its animation file, so the first animation changes both.
    [InlineData(".gumx", """{ "op": "addAnimation", "element": "Messy", "name": "Fade" }""", "Components/Messy", "Components/MessyAnimations")]
    [InlineData(".gumx", """{ "op": "setAnimationLoops", "element": "Card", "animation": "Glow", "loops": true }""", "Components/CardAnimations")]
    public void Edit_WritesOnlyTheFilesItChanges(string extension, string operation, params string[] expected)
    {
        string project = CreateProject(extension);
        string directory = Path.GetDirectoryName(project)!;
        foreach (string file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
        {
            File.WriteAllText(file, File.ReadAllText(file) + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: extension == ".gumx"));
        }
        Dictionary<string, byte[]> before = ProjectFiles.Read(directory);

        Edit(project, operation);

        ProjectFiles.ChangedSince(directory, before).Select(path => Path.ChangeExtension(path, null)).ShouldBe(expected);
    }

    // Card has reference rows in RowOrder with a Category, in Default and in each state of Mode. Reader reads Card's Gap,
    // BigCard derives from Card, Main has an instance of Card in each state, and Messy has nothing to do with them.
    private string CreateProject(string extension)
    {
        string path = Path.Combine(TempDirectory, "Game", "Game" + extension);
        CliTestHelper.Run("new", path, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(path, """
            { "op": "addComponent", "name": "Card" },
            { "op": "addVariable", "element": "Card", "name": "Gap", "type": "float", "value": 20 },
            { "op": "addInstance", "element": "Card", "name": "Box", "type": "Container" },
            { "op": "addInstance", "element": "Card", "name": "Label", "type": "Container" },
            { "op": "addInstance", "element": "Card", "name": "Title", "type": "Container" },
            { "op": "setVariables", "element": "Card", "instance": ["Box", "Label", "Title"], "values": { "Width": 10, "Height": 12 } },
            { "op": "setVariableReferences", "element": "Card", "instance": "Box", "lines": [ "Height = Label.Height" ] },
            { "op": "setVariableReferences", "element": "Card", "instance": "Label", "lines": [ "X = Y" ] },
            { "op": "setVariableReferences", "element": "Card", "instance": "Title", "lines": [ "X = Y" ] },
            { "op": "addCategory", "element": "Card", "name": "Mode" },
            { "op": "addState", "element": "Card", "category": "Mode", "name": "On" },
            { "op": "addState", "element": "Card", "category": "Mode", "name": "Off" },
            { "op": "setVariableReferences", "element": "Card", "instance": "Box", "category": "Mode", "state": "On", "lines": [ "Width = Label.Width" ] },
            { "op": "setVariableReferences", "element": "Card", "instance": "Label", "category": "Mode", "state": "On", "lines": [ "Y = X" ] },
            { "op": "setVariableReferences", "element": "Card", "instance": "Title", "category": "Mode", "state": "On", "lines": [ "Y = X" ] },
            { "op": "addAnimation", "element": "Card", "name": "Glow" },
            { "op": "addKeyframe", "element": "Card", "animation": "Glow", "state": "Mode/On", "time": 0 },
            { "op": "addComponent", "name": "Reader" },
            { "op": "addInstance", "element": "Reader", "name": "A", "type": "Container" },
            { "op": "addInstance", "element": "Reader", "name": "B", "type": "Container" },
            { "op": "setVariableReferences", "element": "Reader", "instance": "A", "lines": [ "Width = Components/Card.Gap" ] },
            { "op": "setVariableReferences", "element": "Reader", "instance": "B", "lines": [ "Height = Components/Card.Gap" ] },
            { "op": "addComponent", "name": "BigCard", "baseType": "Card" },
            { "op": "addComponent", "name": "Messy" },
            { "op": "addScreen", "name": "Main" },
            { "op": "addInstance", "element": "Main", "name": "First", "type": "Card" },
            { "op": "addInstance", "element": "Main", "name": "Second", "type": "Card" },
            { "op": "setVariable", "element": "Main", "name": "First.ModeState", "value": "On" },
            { "op": "setVariable", "element": "Main", "name": "Second.ModeState", "value": "Off" }
            """);

        GumProjectSave project = GumProjectSave.Load(path, out _)!;
        foreach (StateSave state in project.Components.Single(item => item.Name == "Card").AllStates)
        {
            state.VariableLists.Sort((first, second) => PlaceOf(first).CompareTo(PlaceOf(second)));
            state.VariableLists.ForEach(list => list.Category = "References");
        }
        foreach (VariableListSave list in project.Components.Single(item => item.Name == "Reader").DefaultState!.VariableLists)
        {
            list.Category = "References";
        }
        project.Components.Single(item => item.Name == "Reader").DefaultState!.VariableLists.Reverse();
        project.Save(path, saveElements: true);
        return path;
    }

    private static int PlaceOf(VariableListSave list) => Array.IndexOf(RowOrder, list.SourceObject);

    // The rows of On, without those of a new instance.
    private static List<string> GetRows(string path) =>
        GumProjectSave.Load(path, out _)!.Components.Single(item => item.Name == "Card").Categories.Single().States
            .Single(state => state.Name == "On").VariableLists
            .Where(list => PlaceOf(list) >= 0).Select(list => $"{list.Name} {list.Category}").ToList();

    private static string FileOf(string project, string name) =>
        Path.Combine(Path.GetDirectoryName(project)!, name + (project.EndsWith("j") ? ".gucj" : ".gucx"));

    private void Edit(string project, string operations)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
        CliTestHelper result = CliTestHelper.Run("edit", project, path);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }
}
