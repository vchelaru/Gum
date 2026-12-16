using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Dialogs;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.Services.Dialogs;
using Gum.StateAnimation.SaveClasses;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Edits that delete, rename or move files on disk write the project at once whatever the Auto Save setting
/// (#9296), so the project on disk never lists a file that is gone. Each case reads the project back from disk
/// without a Save All.
/// </summary>
[Trait("Category", "EndToEnd")]
public class FileChangingEditScenarioTests
{
    private static IServiceProvider Services => TestAppBuilder.Services;

    private static IProjectManager ProjectManager => Services.GetRequiredService<IProjectManager>();

    public enum FileEdit
    {
        DeleteComponent,
        DeleteScreen,
        DeleteBehavior,
        DeleteComponentAndBehavior,
        RenameBehavior,
        RenameFolder,
    }

    [AvaloniaTheory]
    [InlineData(FileEdit.DeleteComponent, true)]
    [InlineData(FileEdit.DeleteComponent, false)]
    [InlineData(FileEdit.DeleteScreen, true)]
    [InlineData(FileEdit.DeleteScreen, false)]
    [InlineData(FileEdit.DeleteBehavior, true)]
    [InlineData(FileEdit.DeleteBehavior, false)]
    [InlineData(FileEdit.DeleteComponentAndBehavior, true)]
    [InlineData(FileEdit.DeleteComponentAndBehavior, false)]
    [InlineData(FileEdit.RenameBehavior, true)]
    [InlineData(FileEdit.RenameBehavior, false)]
    [InlineData(FileEdit.RenameFolder, true)]
    [InlineData(FileEdit.RenameFolder, false)]
    public void FileChangingEdit_WritesTheProject_WhateverTheAutoSaveSetting(FileEdit edit, bool autoSave)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Controls/Card");
        ScreenSave title = tree.Project.AddScreen("Title");
        BehaviorSave clickable = AddBehavior(tree, "Clickable");
        WriteAnimation(tree, card);
        tree.SaveAll();
        string folder = tree.Project.ProjectFolder;
        string cardAnimations = ElementAnimationFiles.GetPath(card, tree.Project.Project)!.FullPath;
        File.Exists(cardAnimations).ShouldBeTrue("setup writes the component's animations");

        bool originalAutoSave = ProjectManager.AutoSave;
        try
        {
            ProjectManager.AutoSave = autoSave;

            switch (edit)
            {
                case FileEdit.DeleteComponent:
                    Delete(tree, tree.NodeFor(card));
                    break;
                case FileEdit.DeleteScreen:
                    Delete(tree, tree.NodeFor(title));
                    break;
                case FileEdit.DeleteBehavior:
                    Delete(tree, tree.NodeFor(clickable));
                    break;
                case FileEdit.DeleteComponentAndBehavior:
                    tree.Click(tree.NodeFor(card));
                    tree.Click(tree.NodeFor(clickable), RawInputModifiers.Control);
                    tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
                    tree.Press(Key.Delete, PhysicalKey.Delete);
                    break;
                case FileEdit.RenameBehavior:
                    tree.Click(tree.NodeFor(clickable));
                    tree.Dialogs.AnswerNextUserString("Pressable");
                    tree.Press(Key.F2, PhysicalKey.F2);
                    break;
                case FileEdit.RenameFolder:
                    tree.Dialogs.AnswerNext<RenameFolderDialogViewModel>(dialog => { dialog.Value = "Widgets"; return true; });
                    tree.RightClick(tree.FolderNode("Components", "Controls"));
                    tree.PickMenu("Rename Folder");
                    break;
            }
            tree.Input.Layout();
        }
        finally
        {
            ProjectManager.AutoSave = originalAutoSave;
        }

        GumProjectSave onDisk = GumProjectSave.Load(tree.Project.ProjectFilePath, out _).ShouldNotBeNull();
        AssertEveryListedFileExists(onDisk, folder);
        switch (edit)
        {
            case FileEdit.DeleteComponent:
                onDisk.ComponentReferences.ShouldBeEmpty();
                File.Exists(cardAnimations).ShouldBeFalse("the component's animations go with it");
                break;
            case FileEdit.DeleteScreen:
                onDisk.ScreenReferences.ShouldBeEmpty();
                break;
            case FileEdit.DeleteBehavior:
                onDisk.BehaviorReferences.ShouldBeEmpty();
                break;
            case FileEdit.DeleteComponentAndBehavior:
                onDisk.ComponentReferences.ShouldBeEmpty();
                onDisk.BehaviorReferences.ShouldBeEmpty();
                File.Exists(cardAnimations).ShouldBeFalse("the component's animations go with it");
                break;
            case FileEdit.RenameBehavior:
                onDisk.BehaviorReferences.Select(item => item.Name).ShouldBe(new[] { "Pressable" });
                break;
            case FileEdit.RenameFolder:
                onDisk.ComponentReferences.Select(item => item.Name).ShouldBe(new[] { "Widgets/Card" });
                break;
        }
        tree.AssertOracles();
    }

    private static void AssertEveryListedFileExists(GumProjectSave project, string folder)
    {
        IEnumerable<string> listed = project.ScreenReferences.Select(item => Path.Combine("Screens", item.Name + "." + GumProjectSave.ScreenExtension))
            .Concat(project.ComponentReferences.Select(item => Path.Combine("Components", item.Name + "." + GumProjectSave.ComponentExtension)))
            .Concat(project.BehaviorReferences.Select(item => Path.Combine("Behaviors", item.Name + "." + BehaviorReference.Extension)));
        foreach (string relative in listed)
        {
            File.Exists(Path.Combine(folder, relative)).ShouldBeTrue($"the project on disk lists {relative}");
        }
    }

    private static void Delete(ProjectTreeHarness tree, GumTreeNode node)
    {
        tree.Click(node);
        tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
        tree.Press(Key.Delete, PhysicalKey.Delete);
    }

    private static BehaviorSave AddBehavior(ProjectTreeHarness tree, string name)
    {
        tree.Dialogs.AnswerNextUserString(name);
        tree.RightClick(tree.RootNode("Behaviors"));
        tree.PickMenu("Add Behavior");
        return tree.Project.Project.Behaviors.Single(item => item.Name == name);
    }

    private static void WriteAnimation(ProjectTreeHarness tree, ElementSave element)
    {
        ElementAnimationsSave animations = new ElementAnimationsSave();
        animations.Animations.Add(new AnimationSave { Name = "Show" });
        tree.Project.WriteAnimations(element, animations);
    }
}
