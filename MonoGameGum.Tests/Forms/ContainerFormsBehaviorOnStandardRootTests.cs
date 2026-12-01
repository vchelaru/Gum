using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using Shouldly;
using System;
using System.IO;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A StackPanel or Panel component (registered as a ContainerRuntime-based DefaultFromFile runtime) whose base is Sprite or Text keeps the standard's renderable
/// and values when built by name.
/// </summary>
public class ContainerFormsBehaviorOnStandardRootTests : BaseTestClass
{
    [Theory]
    [InlineData(StandardFormsBehaviorNames.StackPanelBehaviorName)]
    [InlineData(StandardFormsBehaviorNames.PanelBehaviorName)]
    public void ByName_SpriteRoot_KeepsSpriteRenderableAndColor(string behavior)
    {
        GraphicalUiElement visual = Build("Sprite", behavior, new VariableSave { Name = "Red", Type = "int", Value = 40, SetsValue = true });

        visual.RenderableComponent.ShouldBeOfType<RenderingLibrary.Graphics.Sprite>();
        ((RenderingLibrary.Graphics.Sprite)visual.RenderableComponent).Color.R.ShouldBe((byte)40);
    }

    [Theory]
    [InlineData(StandardFormsBehaviorNames.StackPanelBehaviorName)]
    [InlineData(StandardFormsBehaviorNames.PanelBehaviorName)]
    public void ByName_TextRoot_KeepsTextRenderableAndText(string behavior)
    {
        GraphicalUiElement visual = Build("Text", behavior, new VariableSave { Name = "Text", Type = "string", Value = "hello", SetsValue = true });

        visual.RenderableComponent.ShouldBeOfType<RenderingLibrary.Graphics.Text>();
        ((RenderingLibrary.Graphics.Text)visual.RenderableComponent).RawText.ShouldBe("hello");
    }

    private static GraphicalUiElement Build(string standard, string behavior, VariableSave value)
    {
        string gumx = Path.Combine(LocateRepoRoot(), "Tools", "Gum.ProjectServices", "Templates", "FormsTemplate", "GumProject.gumx");
        GumProjectSave project = GumProjectSave.Load(gumx, out _)!;
        ComponentSave component = new ComponentSave { Name = standard + behavior, BaseType = standard };
        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = behavior });
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = component };
        defaultState.Variables.Add(value);
        component.States.Add(defaultState);
        project.Components.Add(component);
        project.Initialize();
        ObjectFinder.Self.GumProjectSave = project;
        Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();

        GraphicalUiElement visual = component.ToGraphicalUiElement();
        return visual;
    }

    private static string LocateRepoRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "GumFull.sln")))
            {
                return directory.FullName;
            }
            directory = directory.Parent;
        }
        throw new FileNotFoundException($"Could not locate GumFull.sln by walking up from {AppContext.BaseDirectory}.");
    }
}
