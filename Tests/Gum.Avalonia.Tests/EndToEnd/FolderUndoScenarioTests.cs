using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.Dialogs;
using Gum.Services.Dialogs;
using Gum.StateAnimation.SaveClasses;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Renaming or deleting a folder in the Project tree is one undo step (#9327): Ctrl+Z puts the folder, its elements and
/// the references to them back, on disk and in the project, and Ctrl+Y does the command again.
/// </summary>
[Trait("Category", "EndToEnd")]
public class FolderUndoScenarioTests
{
    [AvaloniaFact]
    public void UndoAfterRenamingAFolder_RestoresItsNestedElementsAndTheReferencesToThem_AndRedoRenamesAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave toggle = tree.Project.AddComponent("Widgets/Toggle");
        ComponentSave knob = tree.Project.AddComponent("Widgets/Parts/Knob");
        tree.Project.AddInstance(toggle, "KnobInstance", "Widgets/Parts/Knob");
        ElementAnimationsSave animations = new ElementAnimationsSave();
        animations.Animations.Add(new AnimationSave { Name = "Show" });
        tree.Project.WriteAnimations(toggle, animations);
        ComponentSave fancyKnob = tree.Project.AddComponent("FancyKnob", baseType: "Widgets/Parts/Knob");
        ScreenSave title = tree.Project.AddScreen("Title");
        tree.Project.AddInstance(title, "SoundToggle", "Widgets/Toggle");
        VariableGridHarness grid = tree.Grid;
        ComponentSave panel = tree.Project.AddComponent("Panel");
        tree.Click(tree.NodeFor(panel));
        grid.TypeLinesAndApply("VariableReferences", "Width = Components/Widgets/Toggle.Width");
        tree.SaveAll();
        ProjectFileSnapshot before = tree.SnapshotFiles();
        string projectBefore = ProjectText(tree);
        int stepsBefore = tree.UndoManager.History.Actions.Count;

        RenameFolder(tree, "Widgets", "Controls");
        tree.Project.Project.Components.Select(item => item.Name)
            .ShouldBe(new[] { "Controls/Parts/Knob", "Controls/Toggle", "FancyKnob", "Panel" }, ignoreOrder: true);
        title.Instances.Single().BaseType.ShouldBe("Controls/Toggle");
        toggle.Instances.Single().BaseType.ShouldBe("Controls/Parts/Knob");
        fancyKnob.BaseType.ShouldBe("Controls/Parts/Knob");
        panel.GetDefaultStateOrThrow().GetVariableListSave("VariableReferences").ValueAsIList.Cast<string>()
            .ShouldBe(new[] { "Width = Components/Controls/Toggle.Width" });
        tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1, "the rename is one step");
        tree.UndoManager.History.Actions.Last().ToString().ShouldBe("Project: Rename folder: Widgets → Controls");
        ProjectFileSnapshot renamed = tree.SnapshotFiles();
        string projectRenamed = ProjectText(tree);

        tree.Undo();
        tree.Input.Layout();
        tree.SnapshotFiles().ShouldMatch(before, "undo restores every file");
        ProjectText(tree).ShouldBe(projectBefore);
        Directory.Exists(Path.Combine(tree.Project.ProjectFolder, "Components", "Controls")).ShouldBeFalse();
        tree.ChildTexts(tree.FolderNode("Components", "Widgets")).ShouldBe(new[] { "Parts", "Toggle" });
        tree.SelectedState.SelectedElement.ShouldBeOneOf(toggle, knob);

        tree.Redo();
        tree.Input.Layout();
        tree.SnapshotFiles().ShouldMatch(renamed, "redo renames again");
        ProjectText(tree).ShouldBe(projectRenamed);
        Directory.Exists(Path.Combine(tree.Project.ProjectFolder, "Components", "Widgets")).ShouldBeFalse();
        tree.ChildTexts(tree.FolderNode("Components", "Controls")).ShouldBe(new[] { "Parts", "Toggle" });
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void AnEditAfterAFolderRename_UndoesFirst_ThenTheRenameUndoes()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave toggle = tree.Project.AddComponent("Widgets/Toggle");
        tree.SaveAll();
        ProjectFileSnapshot before = tree.SnapshotFiles();

        RenameFolder(tree, "Widgets", "Controls");
        tree.Project.AddCategory(toggle, "Size");
        tree.Undo();
        tree.Input.Layout();

        toggle.Categories.ShouldBeEmpty();
        toggle.Name.ShouldBe("Controls/Toggle");
        tree.Undo();
        tree.Input.Layout();
        toggle.Name.ShouldBe("Widgets/Toggle");
        tree.SnapshotFiles().ShouldMatch(before, "both undos restore every file");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void UndoingAFolderRename_WhenTheOldFolderNameIsTakenAgain_ChangesNothingAndSaysWhy_AndRedoLikewise()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave toggle = tree.Project.AddComponent("Widgets/Toggle");
        tree.SaveAll();
        string components = Path.Combine(tree.Project.ProjectFolder, "Components");
        RenameFolder(tree, "Widgets", "Controls");
        AddFolder(tree, "Widgets");
        int undoIndex = tree.UndoManager.History.UndoIndex;

        tree.Undo();

        toggle.Name.ShouldBe("Controls/Toggle");
        File.Exists(Path.Combine(components, "Controls", "Toggle.gucx")).ShouldBeTrue();
        tree.UndoManager.History.UndoIndex.ShouldBe(undoIndex);
        tree.OutputWritten.ShouldContain("Can't undo the folder rename: a folder named Widgets exists.");

        Directory.Delete(Path.Combine(components, "Widgets"));
        tree.Undo();
        toggle.Name.ShouldBe("Widgets/Toggle");
        AddFolder(tree, "Controls");
        tree.Redo();

        toggle.Name.ShouldBe("Widgets/Toggle");
        File.Exists(Path.Combine(components, "Widgets", "Toggle.gucx")).ShouldBeTrue();
        tree.OutputWritten.ShouldContain("Can't redo the folder rename: a folder named Controls exists.");
    }

    [AvaloniaFact]
    public void UndoAfterDeletingAnEmptyFolder_RecreatesItInTheTreeAndOnDisk_AndRedoDeletesItAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Button");
        AddFolder(tree, "Empty");
        string emptyFolder = Path.Combine(tree.Project.ProjectFolder, "Components", "Empty");
        int stepsBefore = tree.UndoManager.History.Actions.Count;

        DeleteFolder(tree, "Empty");
        Directory.Exists(emptyFolder).ShouldBeFalse();
        tree.UndoManager.History.Actions.Count.ShouldBe(stepsBefore + 1);
        tree.UndoManager.History.Actions.Last().DisplayDescription.ShouldBe("Delete folder: Empty");

        tree.Undo();
        tree.Input.Layout();
        Directory.Exists(emptyFolder).ShouldBeTrue();
        tree.ChildTexts(tree.RootNode("Components")).ShouldBe(new[] { "Empty", "Button" });

        tree.Redo();
        tree.Input.Layout();
        Directory.Exists(emptyFolder).ShouldBeFalse();
        tree.ChildTexts(tree.RootNode("Components")).ShouldBe(new[] { "Button" });
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void UndoingAFolderDelete_WhenTheFolderExistsAgain_ChangesNothingAndSaysWhy_AndRedoRefusesAFolderNoLongerEmpty()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        AddFolder(tree, "Empty");
        string emptyFolder = Path.Combine(tree.Project.ProjectFolder, "Components", "Empty");
        DeleteFolder(tree, "Empty");
        AddFolder(tree, "Empty");
        int undoIndex = tree.UndoManager.History.UndoIndex;

        tree.Undo();

        tree.UndoManager.History.UndoIndex.ShouldBe(undoIndex);
        tree.OutputWritten.ShouldContain("Can't undo the folder delete: a folder named Empty exists.");

        Directory.Delete(emptyFolder);
        tree.Undo();
        File.WriteAllText(Path.Combine(emptyFolder, "Notes.txt"), "kept");
        tree.Redo();

        File.Exists(Path.Combine(emptyFolder, "Notes.txt")).ShouldBeTrue();
        tree.OutputWritten.ShouldContain("Can't redo the folder delete: Empty contains a file.");
    }

    private static void RenameFolder(ProjectTreeHarness tree, string folder, string newName)
    {
        tree.Dialogs.AnswerNext<RenameFolderDialogViewModel>(dialog => { dialog.Value = newName; return true; });
        tree.RightClick(tree.FolderNode("Components", folder));
        tree.PickMenu("Rename Folder");
    }

    private static void DeleteFolder(ProjectTreeHarness tree, string folder)
    {
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        tree.RightClick(tree.FolderNode("Components", folder));
        tree.PickMenu("Delete Folder");
    }

    private static void AddFolder(ProjectTreeHarness tree, string folder)
    {
        tree.Dialogs.AnswerNext<AddFolderDialogViewModel>(dialog => { dialog.Value = folder; return true; });
        tree.RightClick(tree.RootNode("Components"));
        tree.PickMenu("Add Folder");
    }

    // Every element as the project holds it in memory, plus the project's element lists.
    private static string ProjectText(ProjectTreeHarness tree)
    {
        GumProjectSave project = tree.Project.Project;
        IEnumerable<string> elements = project.Screens.Cast<ElementSave>().Concat(project.Components)
            .OrderBy(element => element.Name, StringComparer.Ordinal)
            .Select(Serialize);
        return string.Join("\n", project.ScreenReferences.Select(item => item.Name)
            .Concat(project.ComponentReferences.Select(item => item.Name).OrderBy(name => name, StringComparer.Ordinal))
            .Concat(elements));
    }

    private static string Serialize(ElementSave element)
    {
        string text;
        if (element is ScreenSave screen)
        {
            FileManager.XmlSerialize(screen, out text);
        }
        else
        {
            FileManager.XmlSerialize((ComponentSave)element, out text);
        }
        return text;
    }
}
