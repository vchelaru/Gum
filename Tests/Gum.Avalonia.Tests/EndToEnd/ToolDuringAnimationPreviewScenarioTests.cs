using Avalonia.Headless.XUnit;
using CommunityToolkit.Mvvm.Messaging;
using Gum.Avalonia.Tests.Animations;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Messages;
using Gum.Plugins;
using Gum.Services;
using Gum.Wireframe;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// While the Animations tab previews a time, <c>SelectedStateSave</c> is null (no state is being edited) and the
/// canvas reads <c>ShownStateSave</c>. Every tab and refresh that reads the selected state runs during a preview
/// without throwing, and the canvas keeps showing the previewed values.
/// </summary>
[Trait("Category", "EndToEnd")]
public class ToolDuringAnimationPreviewScenarioTests
{
    private const string Category = "Looks";

    private static T Service<T>() where T : notnull => TestAppBuilder.Services.GetRequiredService<T>();

    // Button with a Panel (X 10 in Default, 0 in Pressed, 100 in Released) and a Walk animation Pressed -> Released.
    private static (ComponentSave Button, InstanceSave Panel) PreviewWalk(AnimationEditorHarness editor, string seconds)
    {
        ComponentSave button = editor.AddComponent("Button", Category, "Pressed", "Released");
        StateSaveCategory looks = button.Categories.Single();
        foreach (StateSave state in looks.States)
        {
            state.Variables.Clear();
        }
        editor.Select(button);
        InstanceSave panel = editor.Fixture.AddInstance(button, "Panel", "Rectangle");
        button.GetDefaultStateOrThrow().SetValue("Panel.X", 10f, "float");
        looks.States[0].SetValue("Panel.X", 0f, "float");
        looks.States[1].SetValue("Panel.X", 100f, "float");
        editor.StartScenario();
        editor.AddAnimation("Walk");
        editor.AddStateKeyframe($"{Category}/Pressed");
        editor.AddStateKeyframe($"{Category}/Released");
        editor.TypeAndEnter(editor.TimelineTimeBox, seconds);
        editor.SelectedState.CustomCurrentStateSave.ShouldNotBeNull("the preview should show");
        return (button, panel);
    }

    [Fact]
    [NeedsDisplay]
    public void ACanvasRebuildDuringAPreview_KeepsShowingThePreview()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave button = canvas.Project.AddComponent("Button");
            canvas.AddInstance(button, "Panel", "Rectangle", 10, 10, 32, 32);
            StateSaveCategory looks = canvas.Project.AddCategory(button, Category);
            StateSave released = canvas.Project.AddState(button, looks, "Released");
            released.SetValue("Panel.X", 100f, "float");
            canvas.Tree.Click(canvas.Tree.NodeFor(button));
            StateSave preview = button.GetDefaultStateOrThrow().Clone();
            preview.MergeIntoThis(released, 0.5f);
            // As AnimationViewModel.SetStateAtTime does.
            canvas.Project.SelectedState.CustomCurrentStateSave = preview;
            canvas.Project.SelectedState.SelectedStateSave = null;
            canvas.Wireframe.RootGue!.ApplyState(preview);

            canvas.Wireframe.RefreshAll(true);

            canvas.Project.SelectedState.SelectedStateSave.ShouldBeNull();
            canvas.Wireframe.GetRepresentation(button.GetInstance("Panel")!).ShouldNotBeNull()
                .X.ShouldBe(55f, tolerance: 0.01f, "a rebuild should apply the previewed value, halfway from 10 to 100");
        });
    }

    [AvaloniaFact]
    public void TheToolsTabsAndRefreshes_RunDuringAPreview_WithoutThrowing()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        (ComponentSave button, InstanceSave panel) = PreviewWalk(editor, "0.5");
        IGuiCommands gui = Service<IGuiCommands>();
        using StatesTabHarness states = new StatesTabHarness(editor.ThrowIfPluginFailed);

        // Every plugin (Variables, Code, Alignment, Texture Coordinates, States, Errors) hears these events.
        // Selecting an instance ends the preview (it selects a real state), as it did before; preview again after.
        editor.SelectedState.SelectedInstance = panel;
        editor.SelectedState.SelectedInstance = null;
        editor.TypeAndEnter(editor.TimelineTimeBox, "0.4");
        editor.SelectedState.CustomCurrentStateSave.ShouldNotBeNull("scrubbing should preview again");
        gui.RefreshVariables(force: true);
        gui.RefreshVariableValues();
        gui.RefreshStateTreeView();
        gui.RefreshElementTreeView();
        Service<IWireframeObjectManager>().RefreshAll(true);
        Service<IMessenger>().Send(new RequestErrorRefreshMessage { IncludesProject = true });
        Service<IStateEditingIndicatorService>().GetInfo();
        Service<PluginManager>().ReactToStateSaveSelected(null);
        states.ItemFor(Category).ShouldNotBeNull();
        editor.TypeAndEnter(editor.TimelineTimeBox, "0.25");
        editor.TypeAndEnter(editor.TimelineTimeBox, "0.75");

        editor.ThrowIfPluginFailed();
        editor.SelectedState.CustomCurrentStateSave.ShouldNotBeNull("the preview should still show after the refreshes");
        editor.SelectedState.SelectedStateSave.ShouldBeNull();
    }
}
