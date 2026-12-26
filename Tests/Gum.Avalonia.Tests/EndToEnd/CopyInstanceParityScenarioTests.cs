using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.Cli.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using System.CommandLine;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// <c>gumcli edit</c>'s <c>copyInstance</c> and <c>moveInstanceToElement</c> write the same files as the tool's Duplicate,
/// Copy, Cut and Paste.
/// </summary>
[Trait("Category", "EndToEnd")]
public class CopyInstanceParityScenarioTests
{
    // The project before the edit.
    private ProjectFileSnapshot? _saved;

    [AvaloniaTheory]
    [InlineData("Card", "Panel")]
    [InlineData("Card", "Panel,Loose")]
    [InlineData("Card", "Label")]
    [InlineData("Card", "InSlot")]
    [InlineData("Card", "Panel,Label")]
    // Everything but Own is inherited.
    [InlineData("BigCard", "Panel")]
    [InlineData("BigCard", "Own")]
    public void Duplicate_GivesTheSameFiles(string element, string names)
    {
        using ProjectTreeHarness tree = CreateProject();
        ProjectFileSnapshot fromCli = RunCli(tree, $$"""{ "op": "copyInstance", "element": "{{element}}", "instance": {{List(names)}} }""");

        Select(tree, element, names);
        tree.Press(Key.D, PhysicalKey.D, RawInputModifiers.Control);

        ShouldMatch(tree, fromCli);
    }

    [AvaloniaTheory]
    [InlineData("Panel")]
    [InlineData("Label")]
    public void DuplicateInACategoryState_GivesTheSameFiles(string name)
    {
        using ProjectTreeHarness tree = CreateProject();
        ProjectFileSnapshot fromCli = RunCli(tree,
            $$"""{ "op": "copyInstance", "element": "Card", "instance": "{{name}}", "category": "Size", "state": "Big" }""");

        SelectBig(tree, name);
        tree.Press(Key.D, PhysicalKey.D, RawInputModifiers.Control);

        ShouldMatch(tree, fromCli);
    }

    // An empty parent is a paste with the element selected.
    [AvaloniaTheory]
    [InlineData("Card", "")]
    [InlineData("Card", "Host")]
    [InlineData("Card", "Panel")]
    [InlineData("Other", "")]
    [InlineData("Other", "Host")]
    [InlineData("Other", "Shelf")]
    [InlineData("BigCard", "")]
    [InlineData("BigCard", "Own")]
    public void CopyAndPaste_GivesTheSameFiles(string target, string parent)
    {
        foreach (string names in new[] { "Panel", "Label,Loose", "InSlot" })
        {
            using ProjectTreeHarness tree = CreateProject();
            ProjectFileSnapshot fromCli = RunCli(tree,
                $$"""{ "op": "copyInstance", "element": "Card", "instance": {{List(names)}}, "toElement": "{{target}}", "parent": "{{parent}}" }""");

            Select(tree, "Card", names);
            tree.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control);
            PasteInto(tree, target, parent);

            ShouldMatch(tree, fromCli, names);
        }
    }

    // One state of Other has a line that reads Panel, which gives a value once Panel is there. The other state gets one too.
    [AvaloniaFact]
    public void CopyAndPaste_OfWhatACategoryStateReads_GivesTheSameFiles()
    {
        using ProjectTreeHarness tree = CreateProject(hasLineThatReadsPanel: true);
        ProjectFileSnapshot fromCli = RunCli(tree, """{ "op": "copyInstance", "element": "Card", "instance": "Panel", "toElement": "Other" }""");

        Select(tree, "Card", "Panel");
        tree.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control);
        PasteInto(tree, "Other", "");

        ShouldMatch(tree, fromCli);
    }

    [AvaloniaTheory]
    [InlineData("Card", "Panel", "Other", "")]
    [InlineData("Card", "Panel,Loose", "Other", "Shelf")]
    [InlineData("Card", "InSlot", "Other", "Host")]
    [InlineData("Card", "Host", "Other", "")]
    [InlineData("BigCard", "Own", "Other", "")]
    // A move into the base, whose instance BigCard then inherits.
    [InlineData("BigCard", "Own", "Card", "Panel")]
    public void CutAndPaste_GivesTheSameFiles(string element, string names, string target, string parent)
    {
        using ProjectTreeHarness tree = CreateProject();
        ProjectFileSnapshot fromCli = RunCli(tree,
            $$"""{ "op": "moveInstanceToElement", "element": "{{element}}", "instance": {{List(names)}}, "toElement": "{{target}}", "parent": "{{parent}}" }""");

        Select(tree, element, names);
        tree.Press(Key.X, PhysicalKey.X, RawInputModifiers.Control);
        PasteInto(tree, target, parent);

        ShouldMatch(tree, fromCli);
    }

    private static string List(string names) => "[" + string.Join(", ", names.Split(',').Select(name => $"\"{name}\"")) + "]";

    // Runs on a copy of the saved project, so the tool starts from the same files.
    private ProjectFileSnapshot RunCli(ProjectTreeHarness tree, string operation)
    {
        _saved = tree.SnapshotFiles();
        string folder = Path.Combine(Path.GetTempPath(), "GumCopyParity" + Guid.NewGuid().ToString("N"));
        GumProjectSave? toolProject = ObjectFinder.Self.GumProjectSave;
        try
        {
            string projectFolder = Path.Combine(folder, "Project");
            foreach (string file in Directory.EnumerateFiles(tree.Project.ProjectFolder, "*", SearchOption.AllDirectories))
            {
                string copy = Path.Combine(projectFolder, Path.GetRelativePath(tree.Project.ProjectFolder, file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file, copy);
            }
            string operations = Path.Combine(folder, "operations.json");
            File.WriteAllText(operations, $$"""{ "version": 1, "operations": [ {{operation}} ] }""");
            StringWriter errors = new StringWriter();
            TextWriter standardError = Console.Error;
            TextWriter standardOut = Console.Out;
            Console.SetError(errors);
            Console.SetOut(errors);
            try
            {
                EditCommand.Create().Invoke(new[] { Directory.GetFiles(projectFolder, "*.gumx").Single(), operations })
                    .ShouldBe(0, errors.ToString());
            }
            finally
            {
                Console.SetError(standardError);
                Console.SetOut(standardOut);
            }
            return ProjectFileSnapshot.Take(projectFolder);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = toolProject;
            Directory.Delete(folder, recursive: true);
        }
    }

    private void ShouldMatch(ProjectTreeHarness tree, ProjectFileSnapshot fromCli, string because = "")
    {
        ProjectFileSnapshot fromTool = tree.SnapshotFiles();
        Should.Throw<Exception>(() => fromTool.ShouldMatch(_saved!, ""), "the tool changed nothing " + because);
        fromCli.ShouldMatch(fromTool, "gumcli and the tool write the same files " + because);
        tree.AssertOracles();
    }

    private static void Select(ProjectTreeHarness tree, string element, string names)
    {
        ComponentSave component = Component(tree, element);
        RawInputModifiers modifiers = RawInputModifiers.None;
        foreach (string name in names.Split(','))
        {
            tree.Click(tree.NodeFor(component.GetInstance(name)!), modifiers);
            modifiers = RawInputModifiers.Control;
        }
    }

    private static void SelectBig(ProjectTreeHarness tree, string name)
    {
        Select(tree, "Card", name);
        StateSaveCategory size = Component(tree, "Card").Categories.Single(item => item.Name == "Size");
        tree.SelectedState.SelectedStateCategorySave = size;
        tree.SelectedState.SelectedStateSave = size.States.Single(item => item.Name == "Big");
        tree.Input.Layout();
        tree.SelectedState.SelectedInstance!.Name.ShouldBe(name);
    }

    private static void PasteInto(ProjectTreeHarness tree, string target, string parent)
    {
        ComponentSave component = Component(tree, target);
        // A click on what is selected already would not pick it as the target.
        tree.Click(tree.NodeFor(component));
        if (parent != "")
        {
            tree.Click(tree.NodeFor(component.GetInstance(parent)!));
        }
        tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);
    }

    private static ComponentSave Component(ProjectTreeHarness tree, string name) =>
        tree.Project.Project.Components.Single(item => item.Name == name);

    // Panel holds Label and Follower, which reads Label and Loose. InSlot is in Host's container Inner, and Host reads its place. BigCard inherits Card
    // and has Own; BigOther inherits Other.
    private static ProjectTreeHarness CreateProject(bool hasLineThatReadsPanel = false)
    {
        ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave box = tree.Project.AddComponent("Box");
        tree.Project.AddInstance(box, "Slot", "Container");
        tree.Project.AddInstance(box, "Inner", "Container");
        box.GetDefaultStateOrThrow().SetValue("DefaultChildContainer", "Slot", "string");

        ComponentSave card = tree.Project.AddComponent("Card");
        foreach ((string name, string type) in new[]
        {
            ("Loose", "Container"), ("Panel", "Container"), ("Label", "Text"), ("Follower", "Container"), ("Host", "Box"), ("InSlot", "Sprite"),
        })
        {
            tree.Project.AddInstance(card, name, type);
        }
        StateSave state = card.GetDefaultStateOrThrow();
        state.SetValue("Label.Parent", "Panel", "string");
        state.SetValue("Follower.Parent", "Panel", "string");
        state.SetValue("InSlot.Parent", "Host.Inner", "string");
        state.SetValue("Loose.X", 12f, "float");
        state.SetValue("Panel.Width", 200f, "float");
        state.SetValue("Label.X", 30f, "float");
        state.SetValue("Label.Text", "Hello", "string");
        state.GetVariableSave("Label.Text")!.ExposedAsName = "LabelText";
        AddLines(state, "Follower", "Width = Label.X", "Height = Loose.X + 1");
        state.SetValue("Follower.Width", 30f, "float");
        state.SetValue("Follower.Height", 13f, "float");
        AddLines(state, "Host", "Y = Index * 10");
        state.SetValue("Host.Y", 20f, "float");
        // Its state has the name of one in Size.
        tree.Project.AddState(card, tree.Project.AddCategory(card, "Tone"), "Big");
        StateSaveCategory size = tree.Project.AddCategory(card, "Size");
        foreach ((string name, float width) in new[] { ("Small", 100f), ("Big", 400f) })
        {
            StateSave sized = tree.Project.AddState(card, size, name);
            sized.SetValue("Panel.Width", width, "float");
            sized.SetValue("Label.FontSize", (int)width / 10, "int");
        }

        ComponentSave other = tree.Project.AddComponent("Other");
        tree.Project.AddInstance(other, "Loose", "Container");
        tree.Project.AddInstance(other, "Label", "Text");
        tree.Project.AddInstance(other, "Shelf", "Container");
        tree.Project.AddInstance(other, "Host", "Box");
        other.GetDefaultStateOrThrow().SetValue("Loose.X", 40f, "float");
        other.GetDefaultStateOrThrow().SetValue("Label.Parent", "Shelf", "string");
        tree.Project.AddInstance(other, "Last", "Container");
        if (hasLineThatReadsPanel)
        {
            StateSaveCategory mode = tree.Project.AddCategory(other, "Mode");
            AddLines(tree.Project.AddState(other, mode, "On"), "Last", "Width = Panel.Width");
            tree.Project.AddState(other, mode, "Off");
        }

        IInheritanceSync inheritance = TestAppBuilder.Services.GetRequiredService<IInheritanceSync>();
        ComponentSave bigCard = tree.Project.AddComponent("BigCard", "Card");
        inheritance.ReplaceInheritedInstances(bigCard);
        tree.Project.AddInstance(bigCard, "Own", "Container");
        bigCard.GetDefaultStateOrThrow().SetValue("Own.Y", 5f, "float");
        bigCard.GetDefaultStateOrThrow().SetValue("Host.X", 6f, "float");
        inheritance.ReplaceInheritedInstances(tree.Project.AddComponent("BigOther", "Other"));

        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Input.Layout();
        tree.UndoManager.RecordState();
        return tree;
    }

    private static void AddLines(StateSave state, string instance, params string[] lines) =>
        state.VariableLists.Add(new VariableListSave<string> { Name = instance + ".VariableReferences", Type = "string", Value = lines.ToList() });
}
