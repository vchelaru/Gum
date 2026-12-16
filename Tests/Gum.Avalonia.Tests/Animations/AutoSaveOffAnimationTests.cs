using Avalonia.Headless.XUnit;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Managers;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.Animations;

/// <summary>
/// Animation edits with Auto Save off. The sidecar is its own file and is written at once, as with Auto Save on;
/// the element's reference to it waits for File > Save All like any other element edit, and is asked about before
/// the project is closed.
/// </summary>
public class AutoSaveOffAnimationTests
{
    private const string Category = "AnimationCategory";

    private static IServiceProvider Services => TestAppBuilder.Services;

    [AvaloniaFact]
    public void AddingAnAnimation_WithAutoSaveOff_WritesTheSidecar_MarksTheElement_AndSaveAllWritesItsReference()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave component = editor.AddComponent("Button", Category, "Pressed");
        editor.SaveAll();
        IProjectManager projectManager = Services.GetRequiredService<IProjectManager>();
        IUnsavedChangesTracker tracker = Services.GetRequiredService<IUnsavedChangesTracker>();
        bool autoSave = projectManager.AutoSave;
        try
        {
            projectManager.AutoSave = false;
            editor.Select(component);

            editor.AddAnimation("Blink");
            editor.AddStateKeyframe($"{Category}/Pressed");
            editor.Layout();

            File.Exists(editor.AnimationFilePath(component)).ShouldBeTrue("the sidecar is written at once");
            component.AnimationFiles.ShouldNotBeEmpty();
            tracker.HasUnsavedChanges(component).ShouldBeTrue("the element's new sidecar reference waits for Save All");
            ReadComponent(editor).AnimationFiles.ShouldBeEmpty("Auto Save is off");

            Services.GetRequiredService<IFileCommands>().SaveAll();

            tracker.HasAnyUnsavedChanges(projectManager.GumProjectSave!).ShouldBeFalse();
            ReadComponent(editor).AnimationFiles.ShouldBe(component.AnimationFiles);
        }
        finally
        {
            projectManager.AutoSave = autoSave;
        }
    }

    private static ComponentSave ReadComponent(AnimationEditorHarness editor)
    {
        GumProjectSave project = GumProjectSave.Load(editor.ProjectFilePath, out _).ShouldNotBeNull();
        return project.Components.Single(item => item.Name == "Button");
    }
}
