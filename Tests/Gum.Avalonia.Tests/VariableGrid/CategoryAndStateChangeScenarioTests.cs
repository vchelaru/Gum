using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// The tab follows a change to categories or states made while the selection stays the same (#9590), and undo and
/// redo of one leave a state or category the element still has selected.
/// </summary>
public class CategoryAndStateChangeScenarioTests
{
    private static IEditCommands EditCommands => TestAppBuilder.Services.GetRequiredService<IEditCommands>();

    [AvaloniaFact]
    public void RenamingACategory_RenamesItsRow_AndKeepsItsStates()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        Scene scene = new Scene(grid);
        int renames = 0;
        void RenameShows(string selection, Action select)
        {
            string oldRow = scene.Look.Name + "State";
            string newName = "Style" + ++renames;
            select();
            Shows(grid, oldRow).ShouldBeTrue(selection);

            RenameCategory(grid, scene.Look, scene.Type, newName);

            Shows(grid, oldRow).ShouldBeFalse(selection);
            Choices(grid, newName + "State").ShouldBe(new[] { "A", "B" }, selection);
        }

        RenameShows("the component", () => grid.Select(scene.Type));
        RenameShows("a component that inherits from it", () => grid.Select(scene.Derived));
        RenameShows("an instance", () => grid.Select(scene.One));
        grid.ComboText(scene.Look.Name + "State").ShouldBe("A");
        RenameShows("several instances", () => grid.Select(scene.One, scene.Two));
    }

    [AvaloniaFact]
    public void RenamingAState_ShowsTheNewNameAsTheValue()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        Scene scene = new Scene(grid);
        grid.Select(scene.One);
        grid.ComboText("LookState").ShouldBe("A");

        RenameState(grid, scene.A, scene.Type, "Alpha");

        grid.ComboText("LookState").ShouldBe("Alpha");
        Choices(grid, "LookState").ShouldBe(new[] { "Alpha", "B" });

        // Through the variable that exposes it.
        grid.Select(scene.OuterHost);
        grid.PickComboItem("OneLook", "Alpha");
        RenameState(grid, scene.A, scene.Type, "First");
        grid.ComboText("OneLook").ShouldBe("First");
    }

    [AvaloniaFact]
    public void AddingACategory_ShowsItsRow()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        Scene scene = new Scene(grid);
        grid.Select(scene.One);
        grid.Project.AddCategory(scene.Type, "Size");
        Shows(grid, "SizeState").ShouldBeTrue();

        // A paste leaves the selection alone.
        grid.Select(scene.Type);
        ICopyPasteLogic copyPaste = TestAppBuilder.Services.GetRequiredService<ICopyPasteLogic>();
        grid.SelectedState.SelectedStateCategorySave = scene.Look;
        copyPaste.OnCopy(CopyType.Category);
        grid.Select(scene.Type.DefaultState!);
        copyPaste.OnPaste(CopyType.Category);
        grid.Settle();
        string pasted = scene.Type.Categories.Last().Name;
        pasted.ShouldNotBe("Size");
        Choices(grid, pasted + "State").ShouldBe(new[] { "A", "B" });
    }

    [AvaloniaFact]
    public void AddingOrDeletingAState_UpdatesTheChoices_AndDeletingTheCategoryRemovesTheRow()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        Scene scene = new Scene(grid);
        grid.Select(scene.One, scene.Two);

        StateSave added = grid.Project.AddState(scene.Type, scene.Look, "C");
        grid.Settle();
        Choices(grid, "LookState").ShouldBe(new[] { "A", "B", "C" });

        // A state is deleted from the selected element.
        grid.Select(scene.Type);
        grid.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        EditCommands.AskToDeleteState(added, scene.Type);
        grid.Settle();
        Choices(grid, "LookState").ShouldBe(new[] { "A", "B" });

        grid.Select(scene.One, scene.Two);
        grid.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        EditCommands.AskToDeleteStateCategory(scene.Look, scene.Type);
        grid.Settle();

        Shows(grid, "LookState").ShouldBeFalse();
        Shows(grid, "Visible").ShouldBeTrue();
        grid.TypeAndEnter("X", "12");
        VariableGridHarness.StoredValue(scene.Host, "One.X").ShouldBe(12f);
        VariableGridHarness.StoredValue(scene.Host, "Two.X").ShouldBe(12f);
    }

    [AvaloniaFact]
    public void RenamingACategoryOrState_RebuildsOnce_AndKeepsFocusAndScrollPosition()
    {
        using VariableGridHarness grid = new VariableGridHarness(height: 300);
        Scene scene = new Scene(grid);
        grid.Select(scene.One);
        TextBox field = grid.TextField("Height");
        field.BringIntoView();
        grid.Settle();
        grid.Input.Click(field);
        double offset = ((ScrollViewer)grid.Grid.Content!).Offset.Y;
        offset.ShouldBeGreaterThan(0);
        // Every refresh of the grid clears this list.
        int refreshes = 0;
        grid.ViewModel.BehaviorVariables.CollectionChanged += (_, _) => refreshes++;

        RenameCategory(grid, scene.Look, scene.Type, "Style");
        refreshes.ShouldBe(1);
        RenameState(grid, scene.A, scene.Type, "Alpha");
        refreshes.ShouldBe(2);

        Shows(grid, "StyleState").ShouldBeTrue();
        grid.TextField("Height").ShouldBeSameAs(field);
        field.IsFocused.ShouldBeTrue();
        ((ScrollViewer)grid.Grid.Content!).Offset.Y.ShouldBe(offset);
    }

    public enum Change
    {
        RenameCategory,
        RenameState,
        DeleteState,
        MoveState,
    }

    [AvaloniaTheory]
    [InlineData(Change.RenameCategory, "Style", "A")]
    [InlineData(Change.RenameState, "Look", "Alpha")]
    [InlineData(Change.DeleteState, "Look", "B")]
    [InlineData(Change.MoveState, "Size", "A")]
    public void RedoWithAStateSelected_SelectsTheStateTheChangeLeftSelected(Change change, string category, string state)
    {
        using VariableGridHarness grid = new VariableGridHarness();
        Scene scene = new Scene(grid);
        grid.Project.AddCategory(scene.Type, "Size");
        grid.Select(scene.Type);
        grid.Select(scene.A);
        switch (change)
        {
            case Change.RenameCategory:
                RenameCategory(grid, scene.Look, scene.Type, "Style");
                break;
            case Change.RenameState:
                RenameState(grid, scene.A, scene.Type, "Alpha");
                break;
            case Change.DeleteState:
                grid.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
                EditCommands.AskToDeleteState(scene.A, scene.Type);
                break;
            case Change.MoveState:
                EditCommands.MoveToCategory("Size", scene.A, scene.Type);
                break;
        }

        grid.Undo();
        grid.ViewModel.StateInformation.ShouldBe("Editing state \"Look/A\"");
        grid.Redo();

        grid.ViewModel.StateInformation.ShouldBe($"Editing state \"{category}/{state}\"");
        // An edit reaches the element, not a state it no longer has.
        grid.TypeAndEnter("Width", "215");
        StateSave live = scene.Type.Categories.Single(item => item.Name == category).States.Single(item => item.Name == state);
        VariableGridHarness.StoredValue(scene.Type, "Width", live).ShouldBe(215f);
    }

    [AvaloniaFact]
    public void UndoWithACategorySelected_KeepsALiveCategorySelected()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        Scene scene = new Scene(grid);
        grid.Select(scene.Type);
        grid.SelectedState.SelectedStateCategorySave = scene.Look;
        RenameCategory(grid, scene.Look, scene.Type, "Style");

        grid.Undo();
        grid.SelectedState.SelectedStateCategorySave.ShouldBe(scene.Type.Categories.Single());
        grid.SelectedState.SelectedStateCategorySave!.Name.ShouldBe("Look");

        grid.Redo();
        grid.SelectedState.SelectedStateCategorySave.ShouldBe(scene.Type.Categories.Single());
        grid.SelectedState.SelectedStateCategorySave!.Name.ShouldBe("Style");
    }

    private static void RenameCategory(VariableGridHarness grid, StateSaveCategory category, ComponentSave owner, string newName)
    {
        grid.Dialogs.AnswerNextUserString(newName);
        EditCommands.AskToRenameStateCategory(category, owner);
        grid.Settle();
    }

    private static void RenameState(VariableGridHarness grid, StateSave state, ComponentSave owner, string newName)
    {
        grid.Dialogs.AnswerNextUserString(newName);
        EditCommands.AskToRenameState(state, owner);
        grid.Settle();
    }

    private static bool Shows(VariableGridHarness grid, string name) =>
        grid.ShownMemberNames().Any(shown => shown == name || shown.EndsWith("." + name, StringComparison.Ordinal))
        || grid.Grid.Categories.SelectMany(category => category.Members)
            .Any(member => member.DisplayName.Replace(" ", "") == name);

    private static string[] Choices(VariableGridHarness grid, string name) =>
        grid.Combo(name).Items.Cast<object?>().Select(item => item?.ToString() ?? "").ToArray();

    /// <summary>A component with the category Look (A, B), one that inherits from it, and a host with two instances showing A.</summary>
    private sealed class Scene
    {
        public Scene(VariableGridHarness grid)
        {
            Type = grid.Project.AddComponent("Lk");
            Look = grid.Project.AddCategory(Type, "Look");
            A = grid.Project.AddState(Type, Look, "A");
            grid.Project.AddState(Type, Look, "B");
            Derived = grid.Project.AddComponent("Derived", "Lk");
            Host = grid.Project.AddComponent("Host");
            One = grid.Project.AddInstance(Host, "One", "Lk");
            Two = grid.Project.AddInstance(Host, "Two", "Lk");
            foreach (InstanceSave instance in new[] { One, Two })
            {
                grid.Select(instance);
                grid.PickComboItem("LookState", "A");
            }
            Host.DefaultState!.GetVariableSave("One.LookState")!.ExposedAsName = "OneLook";
            ComponentSave outer = grid.Project.AddComponent("Outer");
            OuterHost = grid.Project.AddInstance(outer, "H", "Host");
        }

        public ComponentSave Type { get; }
        public StateSaveCategory Look { get; }
        public StateSave A { get; }
        public ComponentSave Derived { get; }
        public ComponentSave Host { get; }
        public InstanceSave One { get; }
        public InstanceSave Two { get; }
        public InstanceSave OuterHost { get; }
    }
}
