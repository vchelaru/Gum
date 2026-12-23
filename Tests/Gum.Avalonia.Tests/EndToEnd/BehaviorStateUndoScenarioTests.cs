using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Dialogs;
using Gum.Plugins.InternalPlugins.StatePlugin.ViewModels;
using Gum.Services.Dialogs;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Each States-tab gesture on a behavior's categories and states is one undo step: Ctrl+Z puts the
/// behavior back as it was before the gesture, Ctrl+Y redoes it, and the behavior stays selected.
/// The same gestures on an element are covered by <see cref="StateScenarioTests"/>.
/// </summary>
[Trait("Category", "EndToEnd")]
public class BehaviorStateUndoScenarioTests
{
    [AvaloniaFact]
    public void AddingACategory_UndoRemovesIt_AndRedoAddsItAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        BehaviorSave behavior = AddBehaviorWithStates(tree);

        tree.Dialogs.AnswerNext<AddCategoryDialogViewModel>(dialog => { dialog.Value = "Size"; return true; });
        tree.States.ClickNewCategory();
        Shown(behavior).ShouldBe(new[] { "Looks: Pressed, Hover", "Size: " });

        AssertUndoRedo(tree, behavior,
            before: new[] { "Looks: Pressed, Hover" },
            after: new[] { "Looks: Pressed, Hover", "Size: " });
    }

    [AvaloniaFact]
    public void AddingAState_UndoRemovesIt_AndRedoAddsItAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        BehaviorSave behavior = AddBehaviorWithStates(tree);

        tree.Dialogs.AnswerNext<AddStateDialogViewModel>(dialog => { dialog.Value = "Disabled"; return true; });
        tree.States.ClickAddState(tree.States.ItemFor("Looks"));

        AssertUndoRedo(tree, behavior,
            before: new[] { "Looks: Pressed, Hover" },
            after: new[] { "Looks: Pressed, Hover, Disabled" });
    }

    [AvaloniaFact]
    public void RenamingAState_UndoRestoresTheName_AndRedoRenamesItAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        BehaviorSave behavior = AddBehaviorWithStates(tree);

        tree.Dialogs.AnswerNextUserString("Disabled");
        tree.States.RightClick(tree.States.ItemFor("Looks", "Hover"));
        tree.States.PickMenu("Rename \"Hover\"");
        Shown(behavior).ShouldBe(new[] { "Looks: Pressed, Disabled" });

        AssertUndoRedo(tree, behavior,
            before: new[] { "Looks: Pressed, Hover" },
            after: new[] { "Looks: Pressed, Disabled" });
    }

    [AvaloniaFact]
    public void RenamingACategory_UndoRestoresTheName_AndRedoRenamesItAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        BehaviorSave behavior = AddBehaviorWithStates(tree);

        tree.Dialogs.AnswerNextUserString("Appearance");
        tree.States.Click(tree.States.ItemFor("Looks"));
        tree.States.RightClick(tree.States.ItemFor("Looks"));
        tree.States.PickMenu("Rename Category");
        Shown(behavior).ShouldBe(new[] { "Appearance: Pressed, Hover" });

        AssertUndoRedo(tree, behavior,
            before: new[] { "Looks: Pressed, Hover" },
            after: new[] { "Appearance: Pressed, Hover" });
    }

    [AvaloniaFact]
    public void MovingAStateUp_UndoRestoresTheOrder_AndRedoMovesItAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        BehaviorSave behavior = AddBehaviorWithStates(tree);

        tree.States.RightClick(tree.States.ItemFor("Looks", "Hover"));
        tree.States.PickMenu("^ Move Up");
        Shown(behavior).ShouldBe(new[] { "Looks: Hover, Pressed" });

        AssertUndoRedo(tree, behavior,
            before: new[] { "Looks: Pressed, Hover" },
            after: new[] { "Looks: Hover, Pressed" });
    }

    [AvaloniaFact]
    public void SortingACategory_UndoRestoresTheOrder_AndRedoSortsItAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        BehaviorSave behavior = AddBehaviorWithStates(tree);

        tree.States.Click(tree.States.ItemFor("Looks"));
        tree.States.RightClick(tree.States.ItemFor("Looks"));
        tree.States.PickMenu("Sort Alphabetically");
        Shown(behavior).ShouldBe(new[] { "Looks: Hover, Pressed" });

        AssertUndoRedo(tree, behavior,
            before: new[] { "Looks: Pressed, Hover" },
            after: new[] { "Looks: Hover, Pressed" });
    }

    [AvaloniaFact]
    public void DuplicatingAState_UndoRemovesTheCopy_AndRedoAddsItAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        BehaviorSave behavior = AddBehaviorWithStates(tree);

        tree.States.RightClick(tree.States.ItemFor("Looks", "Hover"));
        tree.States.PickMenu("Duplicate \"Hover\"");
        Shown(behavior).ShouldBe(new[] { "Looks: Pressed, Hover, Hover1" });

        AssertUndoRedo(tree, behavior,
            before: new[] { "Looks: Pressed, Hover" },
            after: new[] { "Looks: Pressed, Hover, Hover1" });
    }

    [AvaloniaFact]
    public void DeletingAState_UndoRestoresIt_AndRedoDeletesItAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        BehaviorSave behavior = AddBehaviorWithStates(tree);

        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        tree.States.RightClick(tree.States.ItemFor("Looks", "Hover"));
        tree.States.PickMenu("Delete \"Hover\"");
        Shown(behavior).ShouldBe(new[] { "Looks: Pressed" });

        AssertUndoRedo(tree, behavior,
            before: new[] { "Looks: Pressed, Hover" },
            after: new[] { "Looks: Pressed" });
    }

    [AvaloniaFact]
    public void DeletingACategory_UndoRestoresIt_AndRedoDeletesItAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        BehaviorSave behavior = AddBehaviorWithStates(tree);

        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        tree.States.Click(tree.States.ItemFor("Looks"));
        tree.States.RightClick(tree.States.ItemFor("Looks"));
        tree.States.PickMenu("Delete \"Looks\"");
        Shown(behavior).ShouldBeEmpty();

        AssertUndoRedo(tree, behavior,
            before: new[] { "Looks: Pressed, Hover" },
            after: System.Array.Empty<string>());
    }

    [AvaloniaTheory]
    [InlineData(false, "rename")]
    [InlineData(false, "add state")]
    [InlineData(false, "delete")]
    [InlineData(true, "rename")]
    [InlineData(true, "add state")]
    [InlineData(true, "delete")]
    public void ChangingTheFirstOfTwoCategories_UndoAndRedoHighlightTheSelectedRow(bool onComponent, string change)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        IStateContainer owner = onComponent ? AddComponentWithStates(tree) : AddBehaviorWithStates(tree);
        tree.Dialogs.AnswerNext<AddCategoryDialogViewModel>(dialog => { dialog.Value = "Size"; return true; });
        tree.States.ClickNewCategory();
        tree.States.Click(tree.States.ItemFor("Looks"));

        if (change == "rename")
        {
            tree.Dialogs.AnswerNextUserString("Appearance");
            tree.States.RightClick(tree.States.ItemFor("Looks"));
            tree.States.PickMenu("Rename Category");
        }
        else if (change == "add state")
        {
            tree.Dialogs.AnswerNext<AddStateDialogViewModel>(dialog => { dialog.Value = "Disabled"; return true; });
            tree.States.ClickAddState(tree.States.ItemFor("Looks"));
        }
        else
        {
            tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
            tree.States.RightClick(tree.States.ItemFor("Looks"));
            tree.States.PickMenu("Delete \"Looks\"");
        }

        tree.Undo();
        AssertOneRowHighlighted(tree, owner, "after the undo");
        tree.SelectedState.SelectedStateCategorySave!.Name.ShouldBe("Looks");
        tree.Redo();
        if (change != "delete")
        {
            AssertOneRowHighlighted(tree, owner, "after the redo");
        }
        tree.Undo();
        AssertOneRowHighlighted(tree, owner, "after the second undo");
    }

    [AvaloniaTheory]
    [InlineData(false, "state")]
    [InlineData(false, "category")]
    [InlineData(false, "nothing")]
    [InlineData(true, "state")]
    [InlineData(true, "category")]
    [InlineData(true, "nothing")]
    public void AddingRenamingAndDeletingAState_HighlightsOneRow(bool onComponent, string selectedFirst)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        IStateContainer owner = onComponent ? AddComponentWithStates(tree) : AddBehaviorWithStates(tree);
        tree.Dialogs.AnswerNext<AddCategoryDialogViewModel>(dialog => { dialog.Value = "Size"; return true; });
        tree.States.ClickNewCategory();
        if (selectedFirst == "state")
        {
            tree.States.Click(tree.States.ItemFor("Looks", "Hover"));
        }
        else if (selectedFirst == "category")
        {
            tree.States.Click(tree.States.ItemFor("Looks"));
        }
        else
        {
            tree.SelectedState.SelectedStateSave = null;
            tree.SelectedState.SelectedStateCategorySave = null;
            HighlightedRows(tree).ShouldBeEmpty();
        }

        tree.Dialogs.AnswerNext<AddStateDialogViewModel>(dialog => { dialog.Value = "Disabled"; return true; });
        tree.States.ClickAddState(tree.States.ItemFor("Looks"));
        tree.SelectedState.SelectedStateSave!.Name.ShouldBe("Disabled");
        AssertOneRowHighlighted(tree, owner, "after the add");
        tree.States.Click(tree.States.ItemFor("Looks", "Hover"));
        tree.SelectedState.SelectedStateSave!.Name.ShouldBe("Hover");
        AssertOneRowHighlighted(tree, owner, "after clicking another state");

        tree.Dialogs.AnswerNextUserString("Off");
        tree.States.RightClick(tree.States.ItemFor("Looks", "Disabled"));
        tree.States.PickMenu("Rename \"Disabled\"");
        tree.SelectedState.SelectedStateSave!.Name.ShouldBe("Off");
        AssertOneRowHighlighted(tree, owner, "after the rename");

        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        tree.States.RightClick(tree.States.ItemFor("Looks", "Off"));
        tree.States.PickMenu("Delete \"Off\"");
        AssertHighlightMatchesSelection(tree, owner, "after the delete");

        for (int i = 1; i <= 3; i++)
        {
            tree.Undo();
            AssertHighlightMatchesSelection(tree, owner, $"after undo {i}");
        }
        for (int i = 1; i <= 3; i++)
        {
            tree.Redo();
            AssertHighlightMatchesSelection(tree, owner, $"after redo {i}");
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CancelingAddState_HighlightsTheSelectedCategory(bool onComponent)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        IStateContainer owner = onComponent ? AddComponentWithStates(tree) : AddBehaviorWithStates(tree);
        tree.States.Click(tree.States.ItemFor("Looks", "Hover"));

        tree.Dialogs.AnswerNext<AddStateDialogViewModel>(_ => false);
        tree.States.ClickAddState(tree.States.ItemFor("Looks"));

        AssertHighlightMatchesSelection(tree, owner, "after the cancel");
    }

    private static StateTreeViewItem[] HighlightedRows(ProjectTreeHarness tree) => tree.States.ViewModel.States
        .Concat(tree.States.ViewModel.Categories.SelectMany(item => item.States.Prepend<StateTreeViewItem>(item)))
        .Where(item => item.IsSelected).ToArray();

    // As AssertOneRowHighlighted, for a selection that can also be an uncategorized state or nothing.
    private static void AssertHighlightMatchesSelection(ProjectTreeHarness tree, IStateContainer owner, string when)
    {
        if (tree.SelectedState.SelectedStateCategorySave != null)
        {
            AssertOneRowHighlighted(tree, owner, when);
        }
        else
        {
            StateSave? state = tree.SelectedState.SelectedStateSave;
            HighlightedRows(tree).Cast<StateViewModel>().Select(row => row.Data)
                .ShouldBe(state == null ? Array.Empty<StateSave>() : new[] { state }, when);
        }
    }

    // The row the tree control draws as selected is the selected state's or category's, and no other.
    private static void AssertOneRowHighlighted(ProjectTreeHarness tree, IStateContainer owner, string when)
    {
        StateSaveCategory category = tree.SelectedState.SelectedStateCategorySave.ShouldNotBeNull(when);
        owner.Categories.ShouldContain(category, when);
        StateTreeViewItem row = tree.SelectedState.SelectedStateSave is { } state
            ? tree.States.ItemFor(category.Name, state.Name)
            : tree.States.ItemFor(category.Name);
        tree.States.RowItemFor(row).IsSelected.ShouldBeTrue(when);
        tree.States.Tree.GetVisualDescendants().OfType<TreeViewItem>().Where(item => item.IsSelected)
            .Select(item => item.DataContext).ShouldBe(new object[] { row }, when);
        HighlightedRows(tree).ShouldBe(new[] { row }, when);
    }

    private static ComponentSave AddComponentWithStates(ProjectTreeHarness tree)
    {
        ComponentSave component = tree.Project.AddComponent("Card");
        StateSaveCategory looks = tree.Project.AddCategory(component, "Looks");
        tree.Project.AddState(component, looks, "Pressed");
        tree.Project.AddState(component, looks, "Hover");
        tree.SaveAll();
        tree.TreeManager.RefreshUi();
        tree.Click(tree.NodeFor(component));
        return component;
    }

    // A behavior "Clickable" with category Looks holding Pressed and Hover, built through the tab.
    private static BehaviorSave AddBehaviorWithStates(ProjectTreeHarness tree)
    {
        tree.Dialogs.AnswerNextUserString("Clickable");
        tree.RightClick(tree.RootNode("Behaviors"));
        tree.PickMenu("Add Behavior");
        BehaviorSave behavior = tree.Project.Project.Behaviors.Single();
        tree.Dialogs.AnswerNext<AddCategoryDialogViewModel>(dialog => { dialog.Value = "Looks"; return true; });
        tree.States.ClickNewCategory();
        tree.Dialogs.AnswerNext<AddStateDialogViewModel>(dialog => { dialog.Value = "Pressed"; return true; });
        tree.States.ClickAddState(tree.States.ItemFor("Looks"));
        tree.Dialogs.AnswerNext<AddStateDialogViewModel>(dialog => { dialog.Value = "Hover"; return true; });
        tree.States.ClickAddState(tree.States.ItemFor("Looks"));
        Shown(behavior).ShouldBe(new[] { "Looks: Pressed, Hover" });
        return behavior;
    }

    private static void AssertUndoRedo(ProjectTreeHarness tree, BehaviorSave behavior, string[] before, string[] after)
    {
        tree.Undo();
        Shown(behavior).ShouldBe(before, "after the undo");
        tree.SelectedState.SelectedBehavior.ShouldBeSameAs(behavior, "after the undo");
        AssertSelectionIsLive(tree, behavior, "after the undo");

        tree.Redo();
        Shown(behavior).ShouldBe(after, "after the redo");
        tree.SelectedState.SelectedBehavior.ShouldBeSameAs(behavior, "after the redo");
        AssertSelectionIsLive(tree, behavior, "after the redo");
        tree.AssertOracles();
    }

    // The States tab highlights what is selected, and it is something the behavior has (#9597).
    private static void AssertSelectionIsLive(ProjectTreeHarness tree, BehaviorSave behavior, string when)
    {
        if (tree.SelectedState.SelectedStateSave is { } state)
        {
            StateSaveCategory owner = behavior.Categories.Single(category => category.States.Contains(state));
            tree.SelectedState.SelectedStateCategorySave.ShouldBeSameAs(owner, when);
            tree.States.ItemFor(owner.Name, state.Name).IsSelected.ShouldBeTrue(when);
        }
        else if (behavior.Categories.Count > 0)
        {
            StateSaveCategory category = tree.SelectedState.SelectedStateCategorySave.ShouldNotBeNull(when);
            behavior.Categories.ShouldContain(category, when);
            tree.States.ItemFor(category.Name).IsSelected.ShouldBeTrue(when);
        }
        else
        {
            tree.SelectedState.SelectedStateCategorySave.ShouldBeNull(when);
        }
    }

    private static string[] Shown(BehaviorSave behavior) => behavior.Categories
        .Select(category => category.Name + ": " + string.Join(", ", category.States.Select(state => state.Name)))
        .ToArray();
}
