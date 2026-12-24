using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Dialogs;
using Gum.Logic;
using Gum.Managers;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Undo and redo after files were read again from disk (#9709): steps keep working on what the reload left as it was, and
/// never write over a file that another program changed.
/// </summary>
[Trait("Category", "EndToEnd")]
public class ReloadUndoScenarioTests
{
    private static FileChangeReactionLogic FileChanges => TestAppBuilder.Services.GetRequiredService<FileChangeReactionLogic>();

    [AvaloniaFact]
    public void RedoingAnAddItsEditAndItsRename_AfterAProjectReload_RestoresTheFilesAsTheyWere()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.SaveAndReload();
        tree.TreeManager.RefreshUi();
        tree.Input.Layout();
        tree.Dialogs.AnswerNext<AddComponentDialogViewModel>(dialog => { dialog.Value = "Card"; return true; });
        tree.RightClick(tree.RootNode("Components"));
        tree.PickMenu("Add Component");
        tree.Click(tree.NodeFor(tree.Project.Project.Components.Single()));
        tree.Grid.TypeAndEnter("Width", "150");
        tree.Dialogs.AnswerNext<RenameElementDialogViewModel>(dialog => { dialog.Value = "Panel"; return true; });
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        tree.Click(tree.NodeFor(tree.Project.Project.Components.Single()));
        tree.Press(Key.F2, PhysicalKey.F2);
        ProjectFileSnapshot finished = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.Actions.Count;
        for (int i = 0; i < steps; i++)
        {
            tree.Undo();
        }
        tree.Project.Project.Components.ShouldBeEmpty();

        tree.Project.OpenProject(tree.Project.ProjectFilePath);
        tree.Input.Layout();
        for (int i = 0; i < steps; i++)
        {
            tree.Redo();
        }
        tree.Input.Layout();

        ComponentSave panel = tree.Project.Project.Components.ShouldHaveSingleItem();
        panel.Name.ShouldBe("Panel", tree.OutputWritten);
        panel.GetDefaultStateOrThrow().GetValue("Width").ShouldBe(150f);
        tree.SnapshotFiles().ShouldMatch(finished, "redoing everything should restore the files");
        tree.AssertOracles();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void RedoingADelete_AfterAReloadThatLeftTheComponentAsItWas_DeletesItAndItsFile(bool reloadProject)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddInstance(tree.Project.AddComponent("Card"), "Title", "Text");
        tree.Project.SaveAndReload();
        tree.TreeManager.RefreshUi();
        tree.Input.Layout();
        string cardFile = Path.Combine(tree.Project.ProjectFolder, "Components", "Card.gucx");
        tree.Click(tree.NodeFor(tree.Project.Project.Components.Single()));
        tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
        tree.Press(Key.Delete, PhysicalKey.Delete);
        tree.Project.Project.Components.ShouldBeEmpty();
        ProjectFileSnapshot deleted = tree.SnapshotFiles();
        tree.Undo();

        if (reloadProject)
        {
            tree.Project.OpenProject(tree.Project.ProjectFilePath);
        }
        else
        {
            FileChanges.ReactToFileChanged(new FilePath(cardFile));
        }
        tree.Input.Layout();
        tree.Redo();
        tree.Input.Layout();

        tree.Project.Project.Components.ShouldBeEmpty(tree.OutputWritten);
        tree.SnapshotFiles().ShouldMatch(deleted, "redoing the delete should remove what it removed before");
        tree.AssertOracles();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void UndoingABehaviorEdit_AfterOnlyItsFileWasReadAgain_ChangesTheProjectsBehavior(bool inABatch)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        string file = AddBehaviorWithAnInstance(tree);
        BehaviorSave edited = tree.Project.Project.Behaviors.Single();

        using (IDisposable? batch = inABatch ? FileChanges.DeferDependentUpdates() : null)
        {
            FileChanges.ReactToFileChanged(new FilePath(file));
        }
        BehaviorSave reloaded = tree.Project.Project.Behaviors.ShouldHaveSingleItem();
        reloaded.ShouldNotBeSameAs(edited, "the reload should have replaced it");
        tree.Undo();

        reloaded.RequiredInstances.ShouldBeEmpty(tree.OutputWritten);
        File.ReadAllText(file).ShouldNotContain("Label");
        tree.Redo();
        reloaded.RequiredInstances.ShouldHaveSingleItem().Name.ShouldBe("Label");
        tree.Input.Layout();
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void UndoingABehaviorEdit_AfterItsFileChangedOnDisk_LeavesTheFileAlone_AndSaysWhy()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        string file = AddBehaviorWithAnInstance(tree);
        string changed = File.ReadAllText(file).Replace("Label", "Caption");
        File.WriteAllText(file, changed);

        FileChanges.ReactToFileChanged(new FilePath(file));
        tree.Undo();

        tree.Project.Project.Behaviors.ShouldHaveSingleItem().RequiredInstances.ShouldHaveSingleItem().Name.ShouldBe("Caption");
        File.ReadAllText(file).ShouldBe(changed);
        tree.OutputWritten.ShouldContain("Skipped undoing an edit because Clickable changed on disk since");
        tree.Input.Layout();
        tree.AssertOracles();
    }

    // The behavior's file, saved with a Text instance named Label whose add is the last step.
    private static string AddBehaviorWithAnInstance(ProjectTreeHarness tree)
    {
        tree.Dialogs.AnswerNextUserString("Clickable");
        tree.RightClick(tree.RootNode("Behaviors"));
        tree.PickMenu("Add Behavior");
        TestAppBuilder.Services.GetRequiredService<IAddInstanceLogic>().AddInstanceAtDestination(tree.Project.Standard("Text"), "Label");
        string file = Path.Combine(tree.Project.ProjectFolder, "Behaviors", "Clickable." + BehaviorReference.Extension);
        File.ReadAllText(file).ShouldContain("Label");
        return file;
    }
}
