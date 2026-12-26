using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;
using System.Text;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// An edit typed in the Variables tab and the same one made by <c>gumcli edit</c> write the same bytes and the same files,
/// also in a project whose files hold rows in an unusual order, values out of order, a byte order mark and a final newline.
/// </summary>
[Trait("Category", "EndToEnd")]
public class EditedFileParityScenarioTests
{
    [AvaloniaTheory]
    [InlineData("Harness.gumx", true)]
    [InlineData("Harness.gumx", false)]
    [InlineData("Harness.gumj", true)]
    [InlineData("Harness.gumj", false)]
    public void ReferenceLine_KeepsTheOtherRowsInPlace(string projectFile, bool inState)
    {
        using ProjectTreeHarness tree = OpenUnusualProject(projectFile);
        ProjectFileSnapshot saved = tree.SnapshotFiles();
        ProjectFileSnapshot fromCli = GumCliEdit.Run(tree,
            """{ "op": "setVariableReferences", "element": "Card", "instance": "Box", "lines": [ "Width = Title.Width" ]"""
            + (inState ? """, "category": "Mode", "state": "On" }""" : " }"));

        Select(tree, inState);
        tree.Grid.TypeLinesAndApply("VariableReferences", "Width = Title.Width");

        ShouldMatch(tree, saved, fromCli);
        StateSave edited = GetState(tree.Grid.ReadSaved(Card(tree)), inState);
        edited.VariableLists.Select(list => $"{list.Name} {list.Category}").ShouldBe(new[]
        {
            "Title.VariableReferences References", "Box.VariableReferences References", "Label.VariableReferences References"
        });
    }

    [AvaloniaTheory]
    [InlineData("Harness.gumx")]
    [InlineData("Harness.gumj")]
    public void Value_LeavesTheOtherFilesAsTheyAre(string projectFile)
    {
        using ProjectTreeHarness tree = OpenUnusualProject(projectFile);
        ProjectFileSnapshot saved = tree.SnapshotFiles();
        ProjectFileSnapshot fromCli = GumCliEdit.Run(tree, """{ "op": "setVariable", "element": "Card", "name": "Box.Y", "value": 9 }""");

        Select(tree, inState: false);
        tree.Grid.TypeAndEnter("Y", "9");

        ShouldMatch(tree, saved, fromCli);
    }

    private static void ShouldMatch(ProjectTreeHarness tree, ProjectFileSnapshot saved, ProjectFileSnapshot fromCli)
    {
        ProjectFileSnapshot fromTool = tree.SnapshotFiles();
        Should.Throw<Exception>(() => fromTool.ShouldMatch(saved, ""), "the tool changed nothing");
        // No AssertOracles: its Save All rewrites the files this project has in another form on purpose.
        fromCli.ShouldMatch(fromTool, "gumcli and the tool write the same files");
    }

    private static void Select(ProjectTreeHarness tree, bool inState)
    {
        tree.Click(tree.NodeFor(Card(tree).GetInstance("Box")!));
        if (inState)
        {
            tree.SelectedState.SelectedStateSave = GetState(Card(tree), inState);
            tree.SelectedState.SelectedInstance = Card(tree).GetInstance("Box");
        }
    }

    private static ComponentSave Card(ProjectTreeHarness tree) => tree.Project.Project.Components.Single(item => item.Name == "Card");

    private static StateSave GetState(ElementSave element, bool inState) =>
        inState ? element.Categories.Single().States.Single() : element.GetDefaultStateOrThrow();

    private static ProjectTreeHarness OpenUnusualProject(string projectFile)
    {
        ProjectTreeHarness tree = new ProjectTreeHarness(projectFile);
        ComponentSave card = tree.Project.AddComponent("Card");
        foreach (string name in new[] { "Box", "Label", "Title" })
        {
            tree.Project.AddInstance(card, name, "Container");
        }
        StateSave state = card.GetDefaultStateOrThrow();
        state.SetValue("Label.Width", 10f, "float");
        state.SetValue("Title.Width", 30f, "float");
        AddReferences(state);
        AddReferences(tree.Project.AddState(card, tree.Project.AddCategory(card, "Mode"), "On"));
        tree.Project.AddComponent("Other").GetDefaultStateOrThrow().SetValue("Width", 40f, "float");
        tree.SaveAll();

        foreach (ComponentSave component in tree.Project.Project.Components)
        {
            foreach (StateSave unsorted in component.AllStates)
            {
                unsorted.Variables.Reverse();
            }
        }
        tree.Project.Project.Save(tree.Project.ProjectFilePath, saveElements: true);
        bool isJson = projectFile.EndsWith(".gumj");
        foreach (string file in Directory.GetFiles(tree.Project.ProjectFolder, "*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file).StartsWith(".gu")))
        {
            File.WriteAllText(file, File.ReadAllText(file) + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: !isJson));
        }
        tree.Project.OpenProject(tree.Project.ProjectFilePath);
        tree.TreeManager.RefreshUi();
        tree.Input.Layout();
        return tree;
    }

    // Not in the order of the instances, nor a sorted one.
    private static void AddReferences(StateSave state)
    {
        foreach ((string name, string line) in new[] { ("Title", "X = Y"), ("Box", "Width = Label.Width"), ("Label", "X = Y") })
        {
            state.VariableLists.Add(new VariableListSave<string>
            {
                Name = name + ".VariableReferences", Type = "string", Category = "References", Value = new List<string> { line }
            });
        }
        state.SetValue("Title.X", 0f, "float");
        state.SetValue("Box.Width", 10f, "float");
        state.SetValue("Label.X", 0f, "float");
    }
}
