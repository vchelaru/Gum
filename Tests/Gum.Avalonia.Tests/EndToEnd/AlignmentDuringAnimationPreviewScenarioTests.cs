using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.Animations;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Dialogs;
using Gum.Logic;
using Gum.Managers;
using Gum.Plugins.AlignmentButtons;
using Gum.ProjectServices.Editing;
using Gum.Wireframe;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// The Alignment tab while the Animations tab previews a time. A click writes to a real state or nowhere; the preview is thrown away, so a write into it is lost.
/// </summary>
[Trait("Category", "EndToEnd")]
public class AlignmentDuringAnimationPreviewScenarioTests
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


    [AvaloniaFact]
    public void AnAlignmentButton_WritesToARealStateOrNowhere()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, StateSaveCategory looks) = PreviewHalfwayThroughWalk(editor);
        editor.SelectedState.SelectedInstance = button.GetInstance("Panel");
        StateSave preview = PreviewAt(editor, "0.4");
        List<string> statesBefore = Describe(button);
        List<string> previewBefore = Describe(preview);

        Service<CommonControlLogic>().SetValues(AlignmentValues.For(Anchor.Right, margin: 0));

        bool previewChanged = !Describe(preview).SequenceEqual(previewBefore);
        bool realStatesChanged = !Describe(button).SequenceEqual(statesBefore);
        (previewChanged && !realStatesChanged).ShouldBeFalse("the click went into the preview, which is thrown away, so it is lost");
    }
}
