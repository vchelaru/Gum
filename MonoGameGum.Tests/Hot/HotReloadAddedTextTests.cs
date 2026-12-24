using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using Shouldly;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Hot;

/// <summary>#9739 as reported, on every runtime. The other controls are in <c>HotReloadNamedChildTests</c>.</summary>
// Linked into the raylib and Skia test projects.
public class HotReloadAddedTextTests : BaseTestClass
{
    private readonly MissingFileBehavior _missingFileBehavior = GraphicalUiElement.MissingFileBehavior;

    public HotReloadAddedTextTests()
    {
        // Skia's tests have no file for its default font, which does not matter here.
        GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ConsumeSilently;
    }

    public override void Dispose()
    {
        GraphicalUiElement.MissingFileBehavior = _missingFileBehavior;
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    private static GumProjectSave Project(bool withText)
    {
        GumProjectSave project = new GumProjectSave();
        foreach (string name in new[] { "Container", "Text" })
        {
            StandardElementSave standard = new StandardElementSave { Name = name };
            standard.States.Add(new StateSave { Name = "Default", ParentContainer = standard });
            project.StandardElements.Add(standard);
        }
        project.Behaviors.Add(new BehaviorSave { Name = StandardFormsBehaviorNames.ButtonBehaviorName });

        ComponentSave button = new ComponentSave { Name = "MyButton", BaseType = "Container" };
        button.States.Add(new StateSave { Name = "Default", ParentContainer = button });
        button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ButtonBehaviorName });
        if (withText)
        {
            button.Instances.Add(new InstanceSave { Name = "TextInstance", BaseType = "Text", ParentContainer = button });
        }
        project.Components.Add(button);

        ScreenSave screen = new ScreenSave { Name = "MyScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Play", BaseType = "MyButton", ParentContainer = screen });
        project.Screens.Add(screen);
        project.Initialize();
        return project;
    }

    [Fact]
    public void Button_TextInstanceAdded_ShowsTextSetAfterTheReload()
    {
        GumProjectSave project = Project(withText: false);
        ObjectFinder.Self.GumProjectSave = project;
        FormsUtilities.RegisterFromFileFormRuntimeDefaults();
        ElementSaveExtensions.RegisterGueInstantiation("Container", () => new ContainerRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Text", () => new TextRuntime());
        GraphicalUiElement screen = project.Screens.Single().ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
        InteractiveGue visual = (InteractiveGue)screen.GetGraphicalUiElementByName("Play")!;
        Button button = (Button)visual.FormsControlAsObject!;

        GumProjectSave edited = Project(withText: true);
        ObjectFinder.Self.GumProjectSave = edited;
        GumHotReloadManager.ApplyDiff(new[] { screen }, edited, SystemManagers.Default);
        button.Text = "Play";

        ((TextRuntime)visual.GetGraphicalUiElementByName("TextInstance")!).Text.ShouldBe("Play");
    }
}
