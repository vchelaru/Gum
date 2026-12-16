using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Dialogs;
using Gum.Managers;
using Gum.Plugins.PropertiesWindowPlugin;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Every kind of edit with Auto Save off: it writes nothing, marks the project unsaved (so closing or replacing the
/// project asks first), and File > Save All writes it and clears the mark. Each case reloads the saved project and
/// checks the edit is in it.
/// </summary>
[Trait("Category", "EndToEnd")]
public class AutoSaveOffEditScenarioTests
{
    private static IServiceProvider Services => TestAppBuilder.Services;

    private static IProjectManager ProjectManager => Services.GetRequiredService<IProjectManager>();

    private static IUnsavedChangesTracker Tracker => Services.GetRequiredService<IUnsavedChangesTracker>();

    public enum EditKind
    {
        SetVariable,
        AddInstance,
        DeleteInstance,
        AddComponent,
        AddScreen,
        AddCategory,
        AddState,
        RenameElement,
        CopyPasteInstance,
        DragInstanceIntoParent,
        UndoAfterSave,
        RedoAfterSave,
        ProjectProperty,
        AddBehavior,
        DeleteComponent,
    }

    [AvaloniaTheory]
    [InlineData(EditKind.SetVariable)]
    [InlineData(EditKind.AddInstance)]
    [InlineData(EditKind.DeleteInstance)]
    [InlineData(EditKind.AddComponent)]
    [InlineData(EditKind.AddScreen)]
    [InlineData(EditKind.AddCategory)]
    [InlineData(EditKind.AddState)]
    [InlineData(EditKind.RenameElement)]
    [InlineData(EditKind.CopyPasteInstance)]
    [InlineData(EditKind.DragInstanceIntoParent)]
    [InlineData(EditKind.UndoAfterSave)]
    [InlineData(EditKind.RedoAfterSave)]
    [InlineData(EditKind.ProjectProperty)]
    [InlineData(EditKind.AddBehavior)]
    [InlineData(EditKind.DeleteComponent)]
    public void Edit_WithAutoSaveOff_IsMarkedUnsaved_AndSaveAllWritesIt(EditKind kind)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");
        tree.Project.AddInstance(button, "Panel", "Container");
        tree.Project.AddInstance(button, "Label", "Text");
        tree.Project.AddCategory(button, "Size");
        if (kind == EditKind.DeleteComponent)
        {
            tree.Project.AddComponent("Card");
        }
        if (kind is EditKind.UndoAfterSave or EditKind.RedoAfterSave)
        {
            tree.Click(tree.NodeFor(button));
            tree.Grid.TypeAndEnter("Width", "150");
            if (kind == EditKind.RedoAfterSave)
            {
                tree.Undo();
            }
        }
        tree.SaveAll();
        Tracker.HasAnyUnsavedChanges(ProjectManager.GumProjectSave!).ShouldBeFalse("setup is saved");
        ProjectFileSnapshot saved = tree.SnapshotFiles();
        bool autoSave = ProjectManager.AutoSave;
        Action<GumProjectSave> checkReloaded;
        try
        {
            ProjectManager.AutoSave = false;

            checkReloaded = Edit(tree, button, kind);
            tree.Input.Layout();

            if (kind == EditKind.RenameElement)
            {
                // Renaming an element renames its file, so it is written at once: the project never lists a file that is gone.
                File.Exists(Path.Combine(tree.Project.ProjectFolder, "Components", "Button.gucx")).ShouldBeFalse();
                File.Exists(Path.Combine(tree.Project.ProjectFolder, "Components", "PrimaryButton.gucx")).ShouldBeTrue();
                checkReloaded(GumProjectSave.Load(tree.Project.ProjectFilePath, out _).ShouldNotBeNull());
            }
            else if (kind == EditKind.DeleteComponent)
            {
                // Deleting an element deletes its file, so it is written at once too (#9296).
                File.Exists(Path.Combine(tree.Project.ProjectFolder, "Components", "Card.gucx")).ShouldBeFalse();
                checkReloaded(GumProjectSave.Load(tree.Project.ProjectFilePath, out _).ShouldNotBeNull());
            }
            else
            {
                Tracker.HasAnyUnsavedChanges(ProjectManager.GumProjectSave!).ShouldBeTrue("the edit must be marked so closing asks first");
                tree.SnapshotFiles().ShouldMatch(saved, "Auto Save is off, so the edit writes nothing yet");
            }

            tree.PickMainMenu("File", "Save All");

            Tracker.HasAnyUnsavedChanges(ProjectManager.GumProjectSave!).ShouldBeFalse("Save All wrote everything");
        }
        finally
        {
            ProjectManager.AutoSave = autoSave;
        }

        GumProjectSave reloaded = GumProjectSave.Load(tree.Project.ProjectFilePath, out _).ShouldNotBeNull();
        reloaded.Initialize();
        checkReloaded(reloaded);
        tree.AssertOracles();
    }

    private static ComponentSave Component(GumProjectSave project, string name) => project.Components.Single(item => item.Name == name);

    private static Action<GumProjectSave> Edit(ProjectTreeHarness tree, ComponentSave button, EditKind kind)
    {
        switch (kind)
        {
            case EditKind.SetVariable:
                tree.Click(tree.NodeFor(button));
                tree.Grid.TypeAndEnter("Width", "175");
                return project => Component(project, "Button").DefaultState!.GetValue("Width").ShouldBe(175f);
            case EditKind.AddInstance:
                tree.Project.AddInstance(button, "Icon", "Sprite");
                return project => Component(project, "Button").GetInstance("Icon").ShouldNotBeNull();
            case EditKind.DeleteInstance:
                tree.Click(tree.NodeFor(button.GetInstance("Label")!));
                tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
                tree.Press(Key.Delete, PhysicalKey.Delete);
                return project => Component(project, "Button").GetInstance("Label").ShouldBeNull();
            case EditKind.AddComponent:
                tree.Project.AddComponent("Card");
                return project => project.Components.Select(item => item.Name).ShouldContain("Card");
            case EditKind.AddScreen:
                tree.Project.AddScreen("Title");
                return project => project.Screens.Select(item => item.Name).ShouldContain("Title");
            case EditKind.AddCategory:
                tree.Project.AddCategory(button, "Look");
                return project => Component(project, "Button").Categories.Select(item => item.Name).ShouldContain("Look");
            case EditKind.AddState:
                tree.Project.AddState(button, button.Categories.Single(), "Big");
                return project => Component(project, "Button").Categories.Single(item => item.Name == "Size")
                    .States.Select(item => item.Name).ShouldContain("Big");
            case EditKind.RenameElement:
                tree.Click(tree.NodeFor(button));
                tree.Dialogs.AnswerNext<RenameElementDialogViewModel>(dialog => { dialog.Value = "PrimaryButton"; return true; });
                tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
                tree.Press(Key.F2, PhysicalKey.F2);
                return project => project.Components.Select(item => item.Name).ShouldBe(new[] { "PrimaryButton" });
            case EditKind.CopyPasteInstance:
                tree.Click(tree.NodeFor(button.GetInstance("Label")!));
                tree.Press(Key.C, PhysicalKey.C, RawInputModifiers.Control);
                tree.Press(Key.V, PhysicalKey.V, RawInputModifiers.Control);
                return project => Component(project, "Button").Instances.Count.ShouldBe(3);
            case EditKind.DragInstanceIntoParent:
                tree.Drag(tree.NodeFor(button.GetInstance("Label")!), tree.NodeFor(button.GetInstance("Panel")!));
                return project => Component(project, "Button").DefaultState!.GetValue("Label.Parent").ShouldBe("Panel");
            case EditKind.UndoAfterSave:
                tree.Click(tree.NodeFor(button));
                tree.Undo();
                return project => Component(project, "Button").DefaultState!.GetValue("Width").ShouldNotBe(150f);
            case EditKind.RedoAfterSave:
                tree.Click(tree.NodeFor(button));
                tree.Redo();
                return project => Component(project, "Button").DefaultState!.GetValue("Width").ShouldBe(150f);
            case EditKind.ProjectProperty:
                ProjectPropertiesViewModel properties = SettingsPagesForTests.ProjectProperties();
                properties.CanvasWidth = 1234;
                return project => project.DefaultCanvasWidth.ShouldBe(1234);
            case EditKind.AddBehavior:
                tree.Dialogs.AnswerNextUserString("Clickable");
                tree.RightClick(tree.RootNode("Behaviors"));
                tree.PickMenu("Add Behavior");
                return project => project.BehaviorReferences.Select(item => item.Name).ShouldContain("Clickable");
            case EditKind.DeleteComponent:
                ComponentSave card = tree.Project.Project.Components.Single(item => item.Name == "Card");
                tree.Click(tree.NodeFor(card));
                tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
                tree.Press(Key.Delete, PhysicalKey.Delete);
                return project => project.Components.Select(item => item.Name).ShouldNotContain("Card");
            default:
                throw new ArgumentOutOfRangeException(nameof(kind));
        }
    }
}
