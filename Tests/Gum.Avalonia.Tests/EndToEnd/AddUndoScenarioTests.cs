using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.Logic;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.Dialogs;
using Gum.Services.Dialogs;
using Gum.StateAnimation.SaveClasses;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Adding or duplicating an element through the tree is one undo step: Ctrl+Z removes it from the project, the tree and
/// disk (with the files the add wrote), Ctrl+Y puts the same element and its files back, selected (#9348). Creating a
/// project is not undoable.
/// </summary>
[Trait("Category", "EndToEnd")]
public class AddUndoScenarioTests
{
    private static readonly TimeSpan AsyncWork = TimeSpan.FromSeconds(60);

    [AvaloniaFact]
    public void UndoAfterDuplicatingAComponent_RemovesTheCopyAndItsFiles_AndRedoBringsThemBackSelected()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        tree.Project.AddInstance(card, "Title", "Text");
        ElementAnimationsSave animations = new ElementAnimationsSave();
        animations.Animations.Add(new AnimationSave { Name = "Show" });
        tree.Project.WriteAnimations(card, animations);
        string components = Path.Combine(tree.Project.ProjectFolder, "Components");
        File.WriteAllText(Path.Combine(components, "Card.codsj"), "{\"GenerationBehavior\":1}");
        tree.SaveAll();
        ProjectFileSnapshot beforeDuplicate = tree.SnapshotFiles();
        tree.Click(tree.NodeFor(card));

        tree.Dialogs.AnswerNextUserString("CardCopy");
        tree.RightClick(tree.NodeFor(card));
        tree.PickMenu("Duplicate \"Card\"");

        ComponentSave copy = tree.Project.Project.Components.Single(component => component.Name == "CardCopy");
        string[] copyFiles =
        {
            Path.Combine(components, "CardCopy.gucx"),
            ElementAnimationFiles.GetPath(copy, tree.Project.Project)!.FullPath,
            Path.Combine(components, "CardCopy.codsj"),
        };
        Dictionary<string, byte[]> written = copyFiles.ToDictionary(file => file, File.ReadAllBytes);
        tree.UndoManager.History.Actions.Last().Description.ShouldBe("Duplicate component: CardCopy");

        tree.Undo();
        tree.Input.Layout();
        tree.Project.Project.Components.ShouldBe(new[] { card });
        tree.ChildTexts(tree.RootNode("Components")).ShouldBe(new[] { "Card" });
        tree.SelectedState.SelectedElement.ShouldBe(card);
        copyFiles.ShouldAllBe(file => !File.Exists(file));
        tree.SnapshotFiles().ShouldMatch(beforeDuplicate, "undoing the duplicate should leave the files as they were before it");

        tree.Redo();
        tree.Input.Layout();
        tree.Project.Project.Components.ShouldBe(new[] { card, copy });
        tree.ChildTexts(tree.RootNode("Components")).ShouldBe(new[] { "Card", "CardCopy" });
        tree.SelectedState.SelectedElement.ShouldBe(copy);
        foreach (string file in copyFiles)
        {
            File.ReadAllBytes(file).ShouldBe(written[file], file);
        }
        GumProjectSave onDisk = GumProjectSave.Load(tree.Project.ProjectFilePath, out _).ShouldNotBeNull();
        onDisk.ComponentReferences.Select(item => item.Name).ShouldBe(new[] { "Card", "CardCopy" });
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void AddingAComponentWithAutoSaveOff_ThenUndoAndRedo_LeaveEveryListedFileOnDisk()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Button");
        tree.SaveAll();
        IProjectManager projectManager = TestAppBuilder.Services.GetRequiredService<IProjectManager>();
        bool originalAutoSave = projectManager.AutoSave;
        try
        {
            projectManager.AutoSave = false;
            AddComponentThroughTheTree(tree, "Card");
            tree.Undo();
            tree.Redo();
        }
        finally
        {
            projectManager.AutoSave = originalAutoSave;
        }

        GumProjectSave onDisk = GumProjectSave.Load(tree.Project.ProjectFilePath, out _).ShouldNotBeNull();
        foreach (ElementReference reference in onDisk.ComponentReferences)
        {
            File.Exists(Path.Combine(tree.Project.ProjectFolder, "Components", reference.Name + ".gucx")).ShouldBeTrue(reference.Name);
        }
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void AnEditAndASaveAfterAddingAComponent_UndoBeforeTheAdd_AndRedoRestoresBothOnDisk()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.SaveAll();
        ProjectFileSnapshot start = tree.SnapshotFiles();
        ComponentSave card = AddComponentThroughTheTree(tree, "Card");
        tree.Click(tree.NodeFor(card));
        tree.Grid.TypeAndEnter("Width", "150");
        tree.SaveAll();
        ProjectFileSnapshot finished = tree.SnapshotFiles();

        tree.Undo();
        tree.Project.Project.Components.ShouldBe(new[] { card });
        tree.Undo();
        tree.Input.Layout();
        tree.SnapshotFiles().ShouldMatch(start, "undoing the edit and the add should restore the files");
        tree.Redo();
        tree.Redo();
        tree.Input.Layout();

        tree.SnapshotFiles().ShouldMatch(finished, "redoing the add and the edit should restore the saved files");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void RenamingAnAddedComponent_ThenUndoingBoth_RemovesItsFile_AndRedoingBoth_LeavesTheRenamedFile()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.SaveAll();
        string components = Path.Combine(tree.Project.ProjectFolder, "Components");
        ComponentSave card = AddComponentThroughTheTree(tree, "Card");
        tree.Click(tree.NodeFor(card));
        tree.Dialogs.AnswerNext<RenameElementDialogViewModel>(dialog => { dialog.Value = "Panel"; return true; });
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        tree.Press(Key.F2, PhysicalKey.F2);
        File.Exists(Path.Combine(components, "Panel.gucx")).ShouldBeTrue();

        tree.Undo();
        tree.Undo();
        tree.Input.Layout();
        tree.Project.Project.Components.ShouldBeEmpty();
        File.Exists(Path.Combine(components, "Card.gucx")).ShouldBeFalse();
        File.Exists(Path.Combine(components, "Panel.gucx")).ShouldBeFalse();
        tree.Redo();
        tree.Redo();
        tree.Input.Layout();

        card.Name.ShouldBe("Panel");
        tree.Project.Project.Components.ShouldBe(new[] { card });
        File.Exists(Path.Combine(components, "Panel.gucx")).ShouldBeTrue();
        File.Exists(Path.Combine(components, "Card.gucx")).ShouldBeFalse();
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void PastingACopiedComponent_IsOneStep_ThatUndoRemovesWithItsFile()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        tree.SaveAll();
        ProjectFileSnapshot start = tree.SnapshotFiles();
        tree.Click(tree.NodeFor(card));

        tree.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control);
        tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);

        ComponentSave pasted = tree.Project.Project.Components.Single(item => item != card);
        tree.UndoManager.History.Actions.Last().Description.ShouldBe($"Paste component: {pasted.Name}");
        tree.Undo();
        tree.Input.Layout();
        tree.Project.Project.Components.ShouldBe(new[] { card });
        tree.SnapshotFiles().ShouldMatch(start, "undoing the paste should remove the pasted component's file");
        tree.Redo();
        tree.Project.Project.Components.ShouldContain(pasted);
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void AddingAComponent_WhoseAnimationsFileIsAlreadyOnDisk_SavesItWithItsAnimationFiles()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.SaveAll();
        string animationsFile = ElementAnimationFiles.GetPath(new ComponentSave { Name = "Card" }, tree.Project.Project)!.FullPath;
        File.WriteAllText(animationsFile, "<ElementAnimationsSave />");
        AddComponentThroughTheTree(tree, "Card");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void UndoingAnAdd_LeavesAnAnimationsFileThatWasThereBeforeTheAdd()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.SaveAll();
        string animationsFile = ElementAnimationFiles.GetPath(new ComponentSave { Name = "Card" }, tree.Project.Project)!.FullPath;
        File.WriteAllText(animationsFile, "<ElementAnimationsSave />");
        string cardFile = Path.Combine(tree.Project.ProjectFolder, "Components", "Card.gucx");

        AddComponentThroughTheTree(tree, "Card");
        tree.Undo();
        tree.Input.Layout();

        File.Exists(cardFile).ShouldBeFalse("the add wrote it");
        File.ReadAllText(animationsFile).ShouldBe("<ElementAnimationsSave />", "it was there before the add");
        tree.Redo();
        File.Exists(cardFile).ShouldBeTrue();
    }

    [AvaloniaFact]
    public void UndoingAnAddThatAdoptedAnAnimationsFile_KeepsTheFile_AndRedoListsItAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.SaveAll();
        string animationsFile = ElementAnimationFiles.GetPath(new ComponentSave { Name = "Card" }, tree.Project.Project)!.FullPath;
        File.WriteAllText(animationsFile, "<ElementAnimationsSave />");

        AddComponentThroughTheTree(tree, "Card");
        tree.Undo();
        tree.Input.Layout();
        File.ReadAllText(animationsFile).ShouldBe("<ElementAnimationsSave />", "it was there before the add");
        tree.Redo();

        ComponentSave card = tree.Project.Project.Components.Single(component => component.Name == "Card");
        card.AnimationFiles.ShouldBe(new[] { "Components/CardAnimations.ganx" });
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void UndoingAnAdd_LeavesACustomCodeStubThatWasThereBeforeTheAdd_AndRecyclesTheGeneratedFileTheAddWrote()
    {
        using CodeTabHarness code = new CodeTabHarness();
        ComponentSave old = code.Project.AddComponent("Card");
        code.Tree.SaveAll();
        code.Select(old);
        code.SetUpManualGeneration();
        code.ClickGenerate();
        string stub = code.CodeFile("Components/Card.cs");
        string generated = code.CodeFile("Components/Card.Generated.cs");
        string stubText = File.ReadAllText(stub);
        // Card leaves the project outside the tool, leaving its code files behind.
        code.Project.Project.Components.Remove(old);
        code.Project.Project.ComponentReferences.RemoveAll(reference => reference.Name == "Card");
        File.Delete(Path.Combine(code.Project.ProjectFolder, "Components", "Card.gucx"));
        File.Delete(Path.Combine(code.Project.ProjectFolder, "Components", "Card.codsj"));
        File.Delete(generated);
        code.Tree.SaveAll();
        code.Tree.TreeManager.RefreshUi();
        DateTime longAgo = DateTime.UtcNow.AddHours(-1);
        File.SetCreationTimeUtc(stub, longAgo);
        File.SetLastWriteTimeUtc(stub, longAgo);

        AddComponentThroughTheTree(code.Tree, "Card");
        File.Exists(generated).ShouldBeTrue("the add generates code automatically");
        code.Tree.Undo();

        File.ReadAllText(stub).ShouldBe(stubText, "it was there before the add");
        File.Exists(generated).ShouldBeFalse("the add wrote it");
    }

    private static ComponentSave AddComponentThroughTheTree(ProjectTreeHarness tree, string name)
    {
        tree.Dialogs.AnswerNext<AddComponentDialogViewModel>(dialog => { dialog.Value = name; return true; });
        tree.RightClick(tree.RootNode("Components"));
        tree.PickMenu("Add Component");
        return tree.Project.Project.Components.Single(item => item.Name == name);
    }

    [AvaloniaFact]
    public void CreatingANewProject_LeavesAnEmptyHistory()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Dialogs.AnswerNext<NewProjectDialogViewModel>(dialog =>
        {
            dialog.IsIncludeFormsControls = false;
            dialog.ProjectName = "Fresh";
            dialog.Location = tree.Project.ProjectFolder;
            dialog.SelectedFileFormat = NewProjectDialogViewModel.XmlFormat;
            return true;
        });

        tree.PickMainMenu("File", "New Project");
        tree.WaitUntil(() => tree.SelectedState.SelectedScreen?.Name == NewProjectLogic.StartingScreenName, AsyncWork, "the new project's starting screen");

        tree.UndoManager.History.Actions.ShouldBeEmpty();
        GumProjectSave project = TestAppBuilder.Services.GetRequiredService<IProjectManager>().GumProjectSave.ShouldNotBeNull();
        tree.Project.FollowProjectFile(project.FullFileName!);
        tree.Undo();
        project.Screens.Select(screen => screen.Name).ShouldBe(new[] { NewProjectLogic.StartingScreenName });
        tree.AssertOracles();
    }
}
