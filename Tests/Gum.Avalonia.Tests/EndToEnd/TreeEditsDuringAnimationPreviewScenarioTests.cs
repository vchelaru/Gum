using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Gum.Avalonia.Plugins.TreeView;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Adds, renames, deletes, undo and save made while the Animations tab previews a time, driven through the
/// tree, the Standards palette and the States tab. A preview is what <c>AnimationViewModel.SetStateAtTime</c>
/// leaves: <c>CustomCurrentStateSave</c> holds the default with a keyframe merged in and no state is selected.
/// An edit that targets Default or the element's structure goes ahead; nothing lands in a category state it
/// did not target, and nothing is written into the preview or read from it.
/// </summary>
[Trait("Category", "EndToEnd")]
public class TreeEditsDuringAnimationPreviewScenarioTests
{
    public enum Selection
    {
        /// <summary>Default was selected when the preview started.</summary>
        Default,
        /// <summary>A Looks state was selected when the preview started.</summary>
        CategoryState,
        /// <summary>The Looks category node was clicked while the preview shows.</summary>
        CategoryNode,
    }

    // MainScreen: Default sets Panel.X 10, Looks/Left Panel.X 0 and Looks/Right Panel.X 100.
    private static (ScreenSave Screen, StateSaveCategory Looks) BuildScreen(ProjectTreeHarness tree)
    {
        ScreenSave screen = tree.Project.AddScreen("MainScreen");
        tree.Project.AddInstance(screen, "Panel", "Container");
        StateSaveCategory looks = tree.Project.AddCategory(screen, "Looks");
        StateSave left = tree.Project.AddState(screen, looks, "Left");
        StateSave right = tree.Project.AddState(screen, looks, "Right");
        screen.GetDefaultStateOrThrow().SetValue("Panel.X", 10f, "float");
        left.SetValue("Panel.X", 0f, "float");
        right.SetValue("Panel.X", 100f, "float");
        tree.Click(tree.NodeFor(screen));
        tree.SaveAll();
        return (screen, looks);
    }

    // As AnimationViewModel.SetStateAtTime does: the shown state becomes the merge, and the selected state null.
    private static StateSave StartPreview(ProjectTreeHarness tree, ScreenSave screen, StateSaveCategory looks, Selection selection)
    {
        if (selection == Selection.CategoryState)
        {
            tree.States.Click(tree.States.ItemFor("Looks", "Right"));
        }
        StateSave preview = screen.GetDefaultStateOrThrow().Clone();
        preview.MergeIntoThis(looks.States[1], 0.4f);
        tree.SelectedState.CustomCurrentStateSave = preview;
        tree.SelectedState.SelectedStateSave = null;
        if (selection == Selection.CategoryNode)
        {
            tree.States.Click(tree.States.ItemFor("Looks"));
        }
        tree.SelectedState.CustomCurrentStateSave.ShouldBeSameAs(preview, "the preview should still show");
        return preview;
    }

    private static List<string> Describe(IEnumerable<StateSave> states) =>
        states.SelectMany(state => state.Variables.Where(variable => variable.SetsValue)
                .Select(variable => $"{state.Name}: {variable.Name}={FormatValue(variable.Value)}"))
            .OrderBy(line => line, StringComparer.Ordinal).ToList();

    private static string FormatValue(object? value) => value is System.Collections.IEnumerable list and not string
        ? string.Join(",", list.Cast<object?>())
        : value?.ToString() ?? "null";

    private sealed record Before(List<string> Category, List<string> Preview);

    private static Before Capture(StateSaveCategory looks, StateSave preview) =>
        new Before(Describe(looks.States), Describe(new[] { preview }));

    /// <summary>The category and the preview are as they were, and the saved file matches the element.</summary>
    private static void ShouldLeaveCategoryAndPreview(ProjectTreeHarness tree, ScreenSave screen, StateSaveCategory looks, StateSave preview, Before before)
    {
        Describe(looks.States).ShouldBe(before.Category, "a category state the edit did not target changed");
        Describe(new[] { preview }).ShouldBe(before.Preview, "the edit was written into the preview, which is thrown away");
        tree.SaveAll();
        ScreenSave saved = tree.Grid.ReadSaved(screen);
        Describe(saved.AllStates).ShouldBe(Describe(screen.AllStates), "the saved file should hold the element's real states");
    }

    // What a chip click does once the pointer gesture is recognized (AvaloniaStandardsPalette); the
    // gesture itself is covered by AddDestinationScenarioTests, and a headless click on a chip right after
    // a fresh window is laid out can miss.
    private static void ClickChip(ProjectTreeHarness tree, string typeName)
    {
        AvaloniaStandardsPalette palette = tree.Input.Window.GetVisualDescendants().OfType<AvaloniaStandardsPalette>().Single();
        palette.CurrentElementNameProvider!.Invoke().ShouldNotBeNull("a chip click is ignored with nothing open");
        palette.AddToCurrentRequested!.Invoke(typeName);
        tree.ThrowIfCrashed();
    }

    private static T Service<T>() where T : notnull => TestAppBuilder.Services.GetRequiredService<T>();

    #region Adding instances

    [AvaloniaTheory]
    [InlineData(Selection.Default)]
    [InlineData(Selection.CategoryState)]
    [InlineData(Selection.CategoryNode)]
    public void AStandardsChipClick_AddsTheInstance_WithoutTouchingTheCategoryOrThePreview(Selection selection)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ScreenSave screen, StateSaveCategory looks) = BuildScreen(tree);
        StateSave preview = StartPreview(tree, screen, looks, selection);
        Before before = Capture(looks, preview);

        ClickChip(tree, "Sprite");

        screen.Instances.Count(instance => instance.BaseType == "Sprite").ShouldBe(1);
        ShouldLeaveCategoryAndPreview(tree, screen, looks, preview, before);
    }

    [AvaloniaTheory]
    [InlineData(Selection.Default)]
    [InlineData(Selection.CategoryNode)]
    public void ACtrlShiftClickOnAComponent_AddsItUnderTheSelection_WithoutTouchingTheCategoryOrThePreview(Selection selection)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave label = tree.Project.AddComponent("Label");
        (ScreenSave screen, StateSaveCategory looks) = BuildScreen(tree);
        StateSave preview = StartPreview(tree, screen, looks, selection);
        Before before = Capture(looks, preview);

        tree.Click(tree.NodeFor(label), RawInputModifiers.Control | RawInputModifiers.Shift);

        screen.Instances.Count(instance => instance.BaseType == "Label").ShouldBe(1);
        ShouldLeaveCategoryAndPreview(tree, screen, looks, preview, before);
    }

    [AvaloniaTheory]
    [InlineData(Selection.Default)]
    [InlineData(Selection.CategoryNode)]
    public void DraggingAComponentFromTheTree_AddsTheInstance_WithoutTouchingTheCategoryOrThePreview(Selection selection)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave label = tree.Project.AddComponent("Label");
        (ScreenSave screen, StateSaveCategory looks) = BuildScreen(tree);
        StateSave preview = StartPreview(tree, screen, looks, selection);
        Before before = Capture(looks, preview);

        tree.Drag(tree.NodeFor(label), tree.NodeFor(screen.GetInstance("Panel")!));

        InstanceSave added = screen.Instances.Single(instance => instance.BaseType == "Label");
        screen.GetDefaultStateOrThrow().GetValue($"{added.Name}.Parent").ShouldBe("Panel");
        ShouldLeaveCategoryAndPreview(tree, screen, looks, preview, before);
    }

    [AvaloniaTheory]
    [InlineData(Selection.Default)]
    [InlineData(Selection.CategoryNode)]
    public void TheAddInstanceDialog_AddsTheInstance_WithoutTouchingTheCategoryOrThePreview(Selection selection)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ScreenSave screen, StateSaveCategory looks) = BuildScreen(tree);
        StateSave preview = StartPreview(tree, screen, looks, selection);
        Before before = Capture(looks, preview);

        tree.Dialogs.AnswerNext<global::Gum.Dialogs.AddInstanceDialogViewModel>(dialog => { dialog.Value = "Box"; return true; });
        Service<IDialogService>().Show<global::Gum.Dialogs.AddInstanceDialogViewModel>();
        tree.ThrowIfCrashed();

        screen.GetInstance("Box").ShouldNotBeNull();
        ShouldLeaveCategoryAndPreview(tree, screen, looks, preview, before);
    }

    #endregion

    #region Rename and delete

    [AvaloniaTheory]
    [InlineData(Selection.Default)]
    [InlineData(Selection.CategoryNode)]
    public void DeletingAState_LeavesItsSiblingsAlone(Selection selection)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ScreenSave screen, StateSaveCategory looks) = BuildScreen(tree);
        StateSave preview = StartPreview(tree, screen, looks, selection);
        List<string> rightBefore = Describe(new[] { looks.States[1] });
        List<string> previewBefore = Describe(new[] { preview });

        Service<IDeleteLogic>().RemoveState(looks.States[0], screen);

        looks.States.Select(state => state.Name).ShouldBe(new[] { "Right" });
        Describe(new[] { looks.States[0] }).ShouldBe(rightBefore);
        Describe(new[] { preview }).ShouldBe(previewBefore);
    }

    [AvaloniaTheory]
    [InlineData(Selection.Default)]
    [InlineData(Selection.CategoryNode)]
    public void RenamingTheCategory_ChangesOnlyItsName(Selection selection)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ScreenSave screen, StateSaveCategory looks) = BuildScreen(tree);
        StateSave preview = StartPreview(tree, screen, looks, selection);
        Before before = Capture(looks, preview);

        tree.Dialogs.AnswerNextUserString("Position");
        Service<IEditCommands>().AskToRenameStateCategory(looks, screen);

        looks.Name.ShouldBe("Position");
        Describe(looks.States).ShouldBe(before.Category);
        Describe(new[] { preview }).ShouldBe(before.Preview);
    }

    [AvaloniaTheory]
    [InlineData(Selection.Default)]
    [InlineData(Selection.CategoryNode)]
    public void DeletingTheCategory_LeavesDefaultAlone(Selection selection)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ScreenSave screen, StateSaveCategory looks) = BuildScreen(tree);
        StateSave preview = StartPreview(tree, screen, looks, selection);
        StateSave defaultState = screen.GetDefaultStateOrThrow();
        List<string> defaultBefore = Describe(new[] { defaultState }).Where(line => !line.Contains("LooksState")).ToList();

        Service<IDeleteLogic>().RemoveStateCategory(looks, screen);

        screen.Categories.ShouldBeEmpty();
        Describe(new[] { defaultState }).Where(line => !line.Contains("LooksState")).ShouldBe(defaultBefore);
    }

    #endregion

    #region Undo and redo

    [AvaloniaTheory]
    [InlineData(Selection.Default)]
    [InlineData(Selection.CategoryState)]
    [InlineData(Selection.CategoryNode)]
    public void UndoDuringAPreview_UndoesTheLastEdit_AndCapturesNothingFromThePreview(Selection selection)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ScreenSave screen, StateSaveCategory looks) = BuildScreen(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        List<string> statesBefore = Describe(screen.AllStates);
        ClickChip(tree, "Sprite");
        StateSave preview = StartPreview(tree, screen, looks, selection);
        List<string> previewBefore = Describe(new[] { preview });

        tree.Undo();

        screen.Instances.Select(instance => instance.Name).ShouldBe(new[] { "Panel" });
        Describe(screen.AllStates).ShouldBe(statesBefore);
        Describe(new[] { preview }).ShouldBe(previewBefore, "undo wrote into the preview");
        tree.SnapshotFiles().ShouldMatch(start, "undo should restore the files");
    }

    [AvaloniaTheory]
    [InlineData(Selection.Default)]
    [InlineData(Selection.CategoryNode)]
    public void RedoAfterThePreviewEnds_RestoresTheEditExactly(Selection selection)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ScreenSave screen, StateSaveCategory looks) = BuildScreen(tree);
        ClickChip(tree, "Sprite");
        ProjectFileSnapshot afterAdd = tree.SnapshotFiles();
        List<string> statesAfterAdd = Describe(screen.AllStates);
        StartPreview(tree, screen, looks, selection);
        tree.Undo();

        tree.States.Click(tree.States.ItemFor("Looks", "Left"));
        tree.SelectedState.CustomCurrentStateSave.ShouldBeNull("selecting a state ends the preview");
        tree.Redo();

        Describe(screen.AllStates).ShouldBe(statesAfterAdd);
        tree.SnapshotFiles().ShouldMatch(afterAdd, "redo should restore the files");
    }

    [AvaloniaTheory]
    [InlineData(Selection.Default)]
    [InlineData(Selection.CategoryNode)]
    public void AnEditUndoneAfterThePreviewEnds_RestoresTheStateBeforeIt(Selection selection)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        (ScreenSave screen, StateSaveCategory looks) = BuildScreen(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        StartPreview(tree, screen, looks, selection);
        ClickChip(tree, "Sprite");

        tree.States.Click(tree.States.ItemFor("Looks", "Left"));
        tree.Undo();

        screen.Instances.Select(instance => instance.Name).ShouldBe(new[] { "Panel" });
        tree.SnapshotFiles().ShouldMatch(start, "the undo baseline should be the real states, not the preview");
    }

    #endregion
}
