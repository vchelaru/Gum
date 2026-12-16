using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.Animations;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Dialogs;
using Gum.Logic;
using Gum.Managers;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Edits made while the Animations tab previews a time. The preview shows a combined state (the default with
/// the keyframes merged in) in place of a real one. No edit may treat that combined state as a state of the
/// element: nothing is written into it, copied from it, or spread from it into a category, and what an edit
/// does write lands in a real state.
/// </summary>
[Trait("Category", "EndToEnd")]
public class EditsDuringAnimationPreviewScenarioTests
{
    private const string Category = "Looks";

    // Button: Default sets Width 64 and Panel.X 10. Looks/Pressed sets Panel.X 0 and Looks/Released Panel.X 100,
    // and a "Walk" animation runs Pressed to Released, previewed at 0.5 so the preview shows Panel.X 50.
    private static (ComponentSave Button, StateSaveCategory Looks) PreviewHalfwayThroughWalk(AnimationEditorHarness editor)
    {
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        StateSaveCategory looks = button.Categories.Single();
        foreach (StateSave state in looks.States)
        {
            state.Variables.Clear();
        }
        StateSave defaultState = button.GetDefaultStateOrThrow();
        defaultState.SetValue("Width", 64f, "float");
        editor.Select(button);
        editor.Fixture.AddInstance(button, "Panel", "Rectangle");
        defaultState.SetValue("Panel.X", 10f, "float");
        looks.States[0].SetValue("Panel.X", 0f, "float");
        looks.States[1].SetValue("Panel.X", 100f, "float");
        editor.StartScenario();
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/Pressed");
        editor.AddStateKeyframe($"{Category}/Released");
        PreviewAt(editor, "0.5");
        return (button, looks);
    }

    private static StateSave PreviewAt(AnimationEditorHarness editor, string seconds)
    {
        editor.TypeAndEnter(editor.TimelineTimeBox, seconds);
        return editor.SelectedState.CustomCurrentStateSave.ShouldNotBeNull();
    }

    /// <summary>Every state of <paramref name="element"/> as sorted "state: name=value" lines.</summary>
    private static List<string> Describe(ElementSave element)
    {
        List<string> lines = new List<string>();
        foreach (StateSave state in element.AllStates)
        {
            foreach (VariableSave variable in state.Variables.Where(variable => variable.SetsValue))
            {
                lines.Add($"{state.Name}: {variable.Name}={variable.Value}");
            }
        }
        lines.Sort(StringComparer.Ordinal);
        return lines;
    }

    private static List<string> Describe(StateSave state) =>
        state.Variables.Select(variable => $"{variable.Name}={variable.Value}").OrderBy(line => line, StringComparer.Ordinal).ToList();

    private static void ShouldSetOnly(StateSaveCategory category, params string[] variableNames)
    {
        foreach (StateSave state in category.States)
        {
            state.Variables.Select(variable => variable.Name).ShouldBe(variableNames, ignoreOrder: true,
                customMessage: $"{state.Name} should set only what its category's states set");
        }
    }

    private static T Service<T>() where T : notnull => TestAppBuilder.Services.GetRequiredService<T>();

    #region States tab

    [AvaloniaFact]
    public void AddingAStateWithTheCategoryPlus_CopiesNoDefaultVariablesIntoTheCategory()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, StateSaveCategory looks) = PreviewHalfwayThroughWalk(editor);
        using StatesTabHarness states = new StatesTabHarness(editor.ThrowIfPluginFailed);

        states.Click(states.ItemFor(Category));
        editor.Dialogs.AnswerNext<AddStateDialogViewModel>(dialog => { dialog.Value = "Hovered"; return true; });
        states.ClickAddState(states.ItemFor(Category));

        looks.States.Select(state => state.Name).ShouldBe(new[] { "Pressed", "Released", "Hovered" });
        ShouldSetOnly(looks, "Panel.X");
        looks.States.Single(state => state.Name == "Hovered").GetValue("Panel.X").ShouldBe(10f, "a new state starts from Default's value");
    }

    [AvaloniaFact]
    public void AddingACategory_LeavesTheOtherCategorysStatesAlone()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, StateSaveCategory looks) = PreviewHalfwayThroughWalk(editor);
        using StatesTabHarness states = new StatesTabHarness(editor.ThrowIfPluginFailed);

        states.Click(states.ItemFor(Category));
        editor.Dialogs.AnswerNext<AddCategoryDialogViewModel>(dialog => { dialog.Value = "Size"; return true; });
        states.ClickNewCategory();
        editor.Dialogs.AnswerNext<AddStateDialogViewModel>(dialog => { dialog.Value = "Big"; return true; });
        states.ClickAddState(states.ItemFor("Size"));

        ShouldSetOnly(looks, "Panel.X");
        ShouldSetOnly(button.Categories.Single(category => category.Name == "Size"));
    }

    [AvaloniaFact]
    public void RenamingAState_ChangesOnlyItsName()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, StateSaveCategory looks) = PreviewHalfwayThroughWalk(editor);
        List<string> expected = Describe(button).Select(line => line.Replace("Released:", "Up:")).OrderBy(line => line, StringComparer.Ordinal).ToList();

        editor.Dialogs.AnswerNextUserString("Up");
        Service<IEditCommands>().AskToRenameState(looks.States[1], button);

        looks.States[1].Name.ShouldBe("Up");
        Describe(button).ShouldBe(expected);
    }

    [AvaloniaFact]
    public void MovingAStateToAnotherCategory_BringsOnlyTheVariablesItsStatesSet()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, StateSaveCategory looks) = PreviewHalfwayThroughWalk(editor);
        StateSaveCategory size = editor.Fixture.AddCategory(button, "Size");
        StateSave big = editor.Fixture.AddState(button, size, "Big");
        big.SetValue("Width", 200f, "float");
        PreviewAt(editor, "0.25");

        Service<IEditCommands>().MoveToCategory("Size", looks.States[0], button);

        size.States.Select(state => state.Name).ShouldBe(new[] { "Big", "Pressed" });
        ShouldSetOnly(size, "Panel.X", "Width");
        ShouldSetOnly(looks, "Panel.X");
    }

    #endregion

    #region Copy and paste

    [AvaloniaFact]
    public void CopyingTheShownState_ThenPastingItIntoTheCategory_AddsNoStateHoldingThePreview()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, StateSaveCategory looks) = PreviewHalfwayThroughWalk(editor);
        ICopyPasteLogic copyPaste = Service<ICopyPasteLogic>();
        List<string> before = Describe(button);

        copyPaste.OnCopy(CopyType.State);
        editor.SelectedState.SelectedStateSave = looks.States[1];
        editor.Dialogs.AnswerNextMessage(global::Gum.Services.Dialogs.MessageDialogResult.Affirmative);
        copyPaste.OnPaste(CopyType.State);

        Describe(button).ShouldBe(before);
    }

    [AvaloniaFact]
    public void CopyingTheShownState_ThenPastingItAsAnUncategorizedState_AddsNoStateHoldingThePreview()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, _) = PreviewHalfwayThroughWalk(editor);
        ICopyPasteLogic copyPaste = Service<ICopyPasteLogic>();

        copyPaste.OnCopy(CopyType.State);
        editor.SelectedState.SelectedStateSave = button.GetDefaultStateOrThrow();
        List<string> before = Describe(button);
        editor.Dialogs.AnswerNextMessage(global::Gum.Services.Dialogs.MessageDialogResult.Affirmative);
        copyPaste.OnPaste(CopyType.State);

        Describe(button).ShouldBe(before);
    }

    #endregion

    #region Instances

    [AvaloniaFact]
    public void AnArrowKeyNudge_WritesNothing()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, _) = PreviewHalfwayThroughWalk(editor);
        editor.SelectedState.SelectedInstance = button.GetInstance("Panel");
        StateSave preview = PreviewAt(editor, "0.4");
        List<string> statesBefore = Describe(button);
        List<string> previewBefore = Describe(preview);

        Service<global::Gum.ToolCommands.IElementCommands>().ModifyVariable("X", 5, button.GetInstance("Panel")!);

        Describe(button).ShouldBe(statesBefore);
        Describe(preview).ShouldBe(previewBefore);
    }

    [AvaloniaFact]
    public void TheVariablesTab_IsDisabled()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, _) = PreviewHalfwayThroughWalk(editor);
        using global::Gum.Avalonia.Tests.VariableGrid.VariableGridHarness grid = new global::Gum.Avalonia.Tests.VariableGrid.VariableGridHarness(editor.Fixture);
        editor.SelectedState.SelectedInstance = button.GetInstance("Panel");
        PreviewAt(editor, "0.4");
        grid.Settle();

        grid.Grid.IsEnabled.ShouldBeFalse("an edit there would go into the preview");
    }

    [AvaloniaFact]
    public void AddingAnInstance_LeavesTheCategoryStatesAlone()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, StateSaveCategory looks) = PreviewHalfwayThroughWalk(editor);

        editor.Fixture.AddInstance(button, "Label", "Text");

        button.GetInstance("Label").ShouldNotBeNull();
        ShouldSetOnly(looks, "Panel.X");
        button.GetDefaultStateOrThrow().GetValue("Width").ShouldBe(64f);
    }

    [AvaloniaFact]
    public void DeletingAnInstance_RemovesOnlyItsVariables()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, StateSaveCategory looks) = PreviewHalfwayThroughWalk(editor);
        editor.Fixture.AddInstance(button, "Label", "Text");
        PreviewAt(editor, "0.4");

        Service<IDeleteLogic>().RemoveInstance(button.GetInstance("Label")!, button);

        button.GetInstance("Label").ShouldBeNull();
        ShouldSetOnly(looks, "Panel.X");
        button.GetDefaultStateOrThrow().GetValue("Width").ShouldBe(64f);
    }

    #endregion

    #region Undo and save

    [AvaloniaFact]
    public void UndoingAnEarlierEdit_RestoresTheStatesAsTheyWere()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, StateSaveCategory looks) = PreviewHalfwayThroughWalk(editor);
        List<string> before = Describe(button);
        editor.Fixture.AddInstance(button, "Label", "Text");
        PreviewAt(editor, "0.4");

        editor.Undo();

        button.GetInstance("Label").ShouldBeNull();
        Describe(button).ShouldBe(before);
    }

    [AvaloniaFact]
    public void SavingWhilePreviewing_WritesTheRealStatesOnly()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, _) = PreviewHalfwayThroughWalk(editor);
        List<string> before = Describe(button);

        editor.SaveAll();

        string path = Path.Combine(editor.ProjectFolder, "Components", "Button." + GumProjectSave.ComponentExtension);
        ComponentSave saved = ElementReference.DeserializeElement<ComponentSave>(path, GumProjectSave.NativeVersion);
        Describe(saved).ShouldBe(before);
    }

    #endregion
}
