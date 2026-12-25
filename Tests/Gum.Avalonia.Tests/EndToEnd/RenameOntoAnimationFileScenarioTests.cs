using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.Dialogs;
using Gum.Services.Dialogs;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// An element is not renamed or moved to a name whose animation file already exists, such as one a deleted element left
/// behind (#9860). The rename, its undo and its redo are refused whole, and the message names the file.
/// </summary>
[Trait("Category", "EndToEnd")]
public class RenameOntoAnimationFileScenarioTests
{
    [AvaloniaTheory]
    [InlineData("Harness.gumx", false)]
    [InlineData("Harness.gumx", true)]
    [InlineData("Harness.gumj", false)]
    public void RenamingTheSelectedElement_ToANameWithAnAnimationFile_ChangesNothingAndNamesTheFile(string projectFileName, bool isScreen)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness(projectFileName);
        ElementSave element = isScreen ? tree.Project.AddScreen("Button") : tree.Project.AddComponent("Button");
        AnimationFixtures.Write(tree.Project, element, "Press", "Default");
        tree.Click(tree.RootNode("Components"));
        tree.Click(tree.NodeFor(element));
        string leftover = $"{element.Subfolder}/IconButtonAnimations.{(projectFileName.EndsWith(".gumj") ? "ganj" : "ganx")}";
        File.WriteAllText(Path.Combine(tree.Project.ProjectFolder, leftover), "left behind");

        ShouldChangeNothing(tree, element, leftover, () => Rename(tree, "IconButton"));
    }

    [AvaloniaFact]
    public void DraggingAnElementThatIsNotSelected_IntoAFolderWithItsAnimationFile_ChangesNothingAndNamesTheFile()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");
        AnimationFixtures.Write(tree.Project, button, "Press", "Default");
        ComponentSave label = tree.Project.AddComponent("Controls/Label");
        tree.Click(tree.NodeFor(label));
        string leftover = "Components/Controls/ButtonAnimations.ganx";
        File.WriteAllText(Path.Combine(tree.Project.ProjectFolder, leftover), "left behind");

        ShouldChangeNothing(tree, button, leftover, () => tree.Drag(tree.NodeFor(button), tree.FolderNode("Components", "Controls")));
    }

    [AvaloniaFact]
    public void UndoAndRedoOfARename_WhenAnAnimationFileTookTheName_ChangeNothingUntilItIsGone()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");
        AnimationFixtures.Write(tree.Project, button, "Press", "Default");
        tree.Click(tree.RootNode("Components"));
        tree.Click(tree.NodeFor(button));
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        Rename(tree, "IconButton");
        button.Name.ShouldBe("IconButton");

        ShouldRefuseUntilTheFileIsGone(tree, button, "Components/ButtonAnimations.ganx", tree.Undo);
        button.Name.ShouldBe("Button");
        ShouldRefuseUntilTheFileIsGone(tree, button, "Components/IconButtonAnimations.ganx", tree.Redo);
        button.Name.ShouldBe("IconButton");
        tree.AssertOracles();
    }

    private static void ShouldChangeNothing(ProjectTreeHarness tree, ElementSave element, string leftover, Action rename)
    {
        string name = element.Name;
        int steps = tree.UndoManager.History.Actions.Count;
        ProjectFileSnapshot before = tree.SnapshotFiles();
        // The refusal, or without it the question whether to rename.
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);

        rename();

        tree.SnapshotFiles().ShouldMatch(before, "a refused rename changes no file");
        element.Name.ShouldBe(name);
        tree.Dialogs.Messages.ShouldHaveSingleItem().ShouldContain($"\"{leftover}\" already exists");
        tree.UndoManager.History.Actions.Count.ShouldBe(steps);
    }

    private static void ShouldRefuseUntilTheFileIsGone(ProjectTreeHarness tree, ElementSave element, string leftover, Action undoOrRedo)
    {
        string path = Path.Combine(tree.Project.ProjectFolder, leftover);
        string name = element.Name;
        int undoIndex = tree.UndoManager.History.UndoIndex;
        File.WriteAllText(path, "left behind");
        ProjectFileSnapshot before = tree.SnapshotFiles();

        undoOrRedo();

        tree.SnapshotFiles().ShouldMatch(before, "a refused undo or redo changes no file");
        element.Name.ShouldBe(name);
        tree.UndoManager.History.UndoIndex.ShouldBe(undoIndex);
        tree.OutputWritten.ShouldContain($"\"{leftover}\" already exists");

        File.Delete(path);
        undoOrRedo();
    }

    private static void Rename(ProjectTreeHarness tree, string newName)
    {
        tree.Dialogs.AnswerNext<RenameElementDialogViewModel>(dialog => { dialog.Value = newName; return true; });
        tree.Press(Key.F2, PhysicalKey.F2);
    }
}
