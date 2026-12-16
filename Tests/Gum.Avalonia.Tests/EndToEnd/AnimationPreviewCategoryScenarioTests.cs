using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.Animations;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// The States tab while the Animations tab previews a time. The preview shows a combined state (the
/// default with the keyframes merged in) in place of a real one; selecting a category must not treat
/// that combined state as one of the category's states.
/// </summary>
[Trait("Category", "EndToEnd")]
public class AnimationPreviewCategoryScenarioTests
{
    [AvaloniaFact]
    public void SelectingACategory_ThenAddingAState_WhileAnAnimationPreviews_CopiesNoDefaultVariablesIntoTheCategory()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        // Pressed and Released set only X; Default also sets Width, which the category never touched.
        ComponentSave button = editor.AddComponent("Button", "Looks", "Pressed", "Released");
        button.GetDefaultStateOrThrow().SetValue("Width", 64f, "float");
        editor.Select(button);
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe("Looks/Pressed");
        editor.AddStateKeyframe("Looks/Released");
        StatesTabHarness states = new StatesTabHarness(editor.ThrowIfPluginFailed);

        editor.TypeAndEnter(editor.TimelineTimeBox, "0.5");
        editor.SelectedState.CustomCurrentStateSave.ShouldNotBeNull();
        states.Click(states.ItemFor("Looks"));
        editor.Dialogs.AnswerNext<Gum.Dialogs.AddStateDialogViewModel>(dialog => { dialog.Value = "Hovered"; return true; });
        states.ClickAddState(states.ItemFor("Looks"));

        foreach (StateSave state in button.Categories.Single().States)
        {
            state.Variables.Select(variable => variable.Name).ShouldBe(new[] { "X" }, ignoreOrder: true,
                customMessage: $"{state.Name} should set only what the category sets");
        }
    }
}
