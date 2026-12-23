using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Input;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Moq;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A screen built from a loaded project has HasEvents false, so it does not claim the cursor over its
/// empty area (#8682). ExposeChildrenEvents stays true, so its children still get events.
/// </summary>
public class ScreenHasEventsTests : BaseTestClass
{
    private const string ScreenName = "MainScreen";

    private static ScreenSave CreateScreen(string name, string? baseType = null)
    {
        ScreenSave screen = new ScreenSave { Name = name, BaseType = baseType };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        return screen;
    }

    private static void AddContainerInstance(ScreenSave screen, string name, float size, float x = 0)
    {
        screen.Instances.Add(new InstanceSave { Name = name, BaseType = "Container", ParentContainer = screen });
        StateSave state = screen.DefaultState!;
        state.SetValue(name + ".X", x, "float");
        state.SetValue(name + ".Y", 0f, "float");
        state.SetValue(name + ".Width", size, "float");
        state.SetValue(name + ".WidthUnits", DimensionUnitType.Absolute, nameof(DimensionUnitType));
        state.SetValue(name + ".Height", size, "float");
        state.SetValue(name + ".HeightUnits", DimensionUnitType.Absolute, nameof(DimensionUnitType));
    }

    private static GumProjectSave CreateProject(params ScreenSave[] screens)
    {
        GumProjectSave project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(project);
        project.Screens.AddRange(screens);
        ObjectFinder.Self.GumProjectSave = project;
        StandardRuntimeRegistrations.Register();
        return project;
    }

    // Fills the canvas, as generated screens do, so the screen is under the cursor everywhere.
    private static GraphicalUiElement BuildFullCanvas(ScreenSave screen)
    {
        GraphicalUiElement built = screen.ToGraphicalUiElement();
        built.Width = 0;
        built.WidthUnits = DimensionUnitType.RelativeToParent;
        built.Height = 0;
        built.HeightUnits = DimensionUnitType.RelativeToParent;
        built.UpdateLayout();
        return built;
    }

    // Runs the cursor walk over the roots with a scripted cursor.
    private class ScriptedWalk
    {
        private readonly List<GraphicalUiElement> _roots;
        private readonly Mock<ICursor> _cursor = new();
        private readonly Mock<IInputReceiverKeyboard> _keyboard = new();

        public ScriptedWalk(List<GraphicalUiElement> roots)
        {
            _roots = roots;
            _cursor.SetupProperty(c => c.VisualOver);
            _cursor.SetupProperty(c => c.WindowPushed);
            _cursor.SetupProperty(c => c.VisualRightPushed);
            _cursor.Setup(c => c.LastInputDevice).Returns(InputDevice.Mouse);
        }

        public InteractiveGue? VisualOver => _cursor.Object.VisualOver;

        public void Frame(float x, float y, bool push, bool click)
        {
            _cursor.Setup(c => c.X).Returns((int)x);
            _cursor.Setup(c => c.Y).Returns((int)y);
            _cursor.Setup(c => c.XRespectingGumZoomAndBounds()).Returns(x);
            _cursor.Setup(c => c.YRespectingGumZoomAndBounds()).Returns(y);
            _cursor.Setup(c => c.PrimaryPush).Returns(push);
            _cursor.Setup(c => c.PrimaryDown).Returns(push);
            _cursor.Setup(c => c.PrimaryClick).Returns(click);
            GueInteractiveExtensionMethods.DoUiActivityRecursively(_roots, _cursor.Object, _keyboard.Object, 0);
        }
    }

    public enum ScreenVisualSource
    {
        RegisteredForScreen,
        DefaultTemplate,
        RegisteredForBaseScreen,
    }

    [Theory]
    [InlineData(ScreenVisualSource.RegisteredForScreen)]
    [InlineData(ScreenVisualSource.DefaultTemplate)]
    [InlineData(ScreenVisualSource.RegisteredForBaseScreen)]
    public void ToGraphicalUiElement_Screen_HasEventsFalseAndExposesChildrenEvents(ScreenVisualSource source)
    {
        ScreenSave baseScreen = CreateScreen("BaseScreen");
        ScreenSave screen = CreateScreen(ScreenName,
            baseType: source == ScreenVisualSource.RegisteredForBaseScreen ? "BaseScreen" : null);
        CreateProject(baseScreen, screen);

        switch (source)
        {
            case ScreenVisualSource.RegisteredForScreen:
                ElementSaveExtensions.RegisterGueInstantiation(ScreenName, () => new ContainerRuntime());
                break;
            case ScreenVisualSource.DefaultTemplate:
                ElementSaveExtensions.RegisterDefaultInstantiationType(() => new ContainerRuntime());
                break;
            case ScreenVisualSource.RegisteredForBaseScreen:
                ElementSaveExtensions.RegisterGueInstantiation("BaseScreen", () => new ContainerRuntime());
                break;
        }

        GraphicalUiElement built = screen.ToGraphicalUiElement();

        InteractiveGue interactive = built.ShouldBeAssignableTo<InteractiveGue>()!;
        interactive.HasEvents.ShouldBeFalse();
        interactive.ExposeChildrenEvents.ShouldBeTrue();
    }

    // #8750: false is only the default, so a screen (or its base screen) that sets HasEvents keeps it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ToGraphicalUiElement_ScreenSetsHasEvents_KeepsIt(bool setOnBaseScreen)
    {
        ScreenSave baseScreen = CreateScreen("BaseScreen");
        ScreenSave screen = CreateScreen(ScreenName, baseType: "BaseScreen");
        (setOnBaseScreen ? baseScreen : screen).DefaultState!.SetValue("HasEvents", true, "bool");
        CreateProject(baseScreen, screen);
        ElementSaveExtensions.RegisterGueInstantiation(ScreenName, () => new ContainerRuntime());

        GraphicalUiElement built = screen.ToGraphicalUiElement();

        built.ShouldBeAssignableTo<InteractiveGue>()!.HasEvents.ShouldBeTrue();
    }

    [Fact]
    public void ToGraphicalUiElement_ContainerComponent_KeepsHasEventsTrue()
    {
        ComponentSave component = new ComponentSave { Name = "Panel", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        GumProjectSave project = CreateProject();
        project.Components.Add(component);

        GraphicalUiElement built = component.ToGraphicalUiElement();

        built.ShouldBeAssignableTo<InteractiveGue>()!.HasEvents.ShouldBeTrue();
    }

    [Fact]
    public void Cursor_OverLoadedScreen_PassesEmptyAreaToElementBehindAndHitsScreenChild()
    {
        ScreenSave screen = CreateScreen(ScreenName);
        AddContainerInstance(screen, "ButtonInstance", size: 10);
        CreateProject(screen);
        ElementSaveExtensions.RegisterGueInstantiation(ScreenName, () => new ContainerRuntime());

        InteractiveGue behind = new InteractiveGue(new InvisibleRenderable());
        behind.WidthUnits = DimensionUnitType.Absolute;
        behind.HeightUnits = DimensionUnitType.Absolute;
        behind.Width = 800;
        behind.Height = 600;
        behind.HasEvents = true;

        GraphicalUiElement builtScreen = BuildFullCanvas(screen);
        builtScreen.AbsoluteWidth.ShouldBe(800);
        InteractiveGue button = (InteractiveGue)builtScreen.GetGraphicalUiElementByName("ButtonInstance")!;
        button.HasEvents.ShouldBeTrue();
        int buttonClicks = 0;
        button.Click += (_, _) => buttonClicks++;

        // Roots are tested from the last one to the first, so the screen is checked before the element behind it.
        List<GraphicalUiElement> roots = new() { behind, builtScreen };
        ScriptedWalk walk = new ScriptedWalk(roots);

        walk.Frame(400, 300, push: false, click: false);
        walk.VisualOver.ShouldBe(behind);

        walk.Frame(5, 5, push: true, click: false);
        walk.Frame(5, 5, push: false, click: true);
        walk.VisualOver.ShouldBe(button);
        buttonClicks.ShouldBe(1);
    }

    // Both screens under one root (as under GumService.Default.Root) go through the children walk.
    [Fact]
    public void Cursor_OverEmptyAreaOfALaterSiblingScreen_HitsTheEarlierScreensChild()
    {
        ScreenSave lower = CreateScreen("LowerScreen");
        AddContainerInstance(lower, "ButtonInstance", size: 10);
        ScreenSave upper = CreateScreen("UpperScreen");
        AddContainerInstance(upper, "PanelInstance", size: 10, x: 100);
        CreateProject(lower, upper);
        ElementSaveExtensions.RegisterGueInstantiation("LowerScreen", () => new ContainerRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("UpperScreen", () => new ContainerRuntime());
        ContainerRuntime root = new ContainerRuntime { Width = 800, Height = 600, HasEvents = false };
        GraphicalUiElement lowerVisual = BuildFullCanvas(lower);
        GraphicalUiElement upperVisual = BuildFullCanvas(upper);
        root.AddChild(lowerVisual);
        root.AddChild(upperVisual);
        upperVisual.AbsoluteWidth.ShouldBe(800);
        InteractiveGue button = (InteractiveGue)lowerVisual.GetGraphicalUiElementByName("ButtonInstance")!;
        InteractiveGue panel = (InteractiveGue)upperVisual.GetGraphicalUiElementByName("PanelInstance")!;
        int buttonClicks = 0;
        button.Click += (_, _) => buttonClicks++;
        ScriptedWalk walk = new ScriptedWalk(new List<GraphicalUiElement> { root });

        walk.Frame(5, 5, push: true, click: false);
        walk.Frame(5, 5, push: false, click: true);
        walk.VisualOver.ShouldBe(button);
        buttonClicks.ShouldBe(1);

        walk.Frame(105, 5, push: false, click: false);
        walk.VisualOver.ShouldBe(panel);

        walk.Frame(400, 300, push: false, click: false);
        walk.VisualOver.ShouldBeNull();
    }
}
