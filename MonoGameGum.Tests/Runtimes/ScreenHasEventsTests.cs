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

    private static void AddContainerInstance(ScreenSave screen, string name, float size)
    {
        screen.Instances.Add(new InstanceSave { Name = name, BaseType = "Container", ParentContainer = screen });
        StateSave state = screen.DefaultState!;
        state.SetValue(name + ".X", 0f, "float");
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

        GraphicalUiElement builtScreen = screen.ToGraphicalUiElement();
        // Fills the canvas, as generated screens do, so the screen is under the cursor everywhere.
        builtScreen.Width = 0;
        builtScreen.WidthUnits = DimensionUnitType.RelativeToParent;
        builtScreen.Height = 0;
        builtScreen.HeightUnits = DimensionUnitType.RelativeToParent;
        builtScreen.UpdateLayout();
        builtScreen.AbsoluteWidth.ShouldBe(800);
        InteractiveGue button = (InteractiveGue)builtScreen.GetGraphicalUiElementByName("ButtonInstance")!;
        button.HasEvents.ShouldBeTrue();
        int buttonClicks = 0;
        button.Click += (_, _) => buttonClicks++;

        // Roots are tested from the last one to the first, so the screen is checked before the element behind it.
        List<GraphicalUiElement> roots = new() { behind, builtScreen };
        Mock<ICursor> cursor = new();
        cursor.SetupProperty(c => c.VisualOver);
        cursor.SetupProperty(c => c.WindowPushed);
        cursor.SetupProperty(c => c.VisualRightPushed);
        cursor.Setup(c => c.LastInputDevice).Returns(InputDevice.Mouse);
        Mock<IInputReceiverKeyboard> keyboard = new();

        void Frame(float x, float y, bool push, bool click)
        {
            cursor.Setup(c => c.X).Returns((int)x);
            cursor.Setup(c => c.Y).Returns((int)y);
            cursor.Setup(c => c.XRespectingGumZoomAndBounds()).Returns(x);
            cursor.Setup(c => c.YRespectingGumZoomAndBounds()).Returns(y);
            cursor.Setup(c => c.PrimaryPush).Returns(push);
            cursor.Setup(c => c.PrimaryDown).Returns(push);
            cursor.Setup(c => c.PrimaryClick).Returns(click);
            GueInteractiveExtensionMethods.DoUiActivityRecursively(roots, cursor.Object, keyboard.Object, 0);
        }

        Frame(400, 300, push: false, click: false);
        cursor.Object.VisualOver.ShouldBe(behind);

        Frame(5, 5, push: true, click: false);
        Frame(5, 5, push: false, click: true);
        cursor.Object.VisualOver.ShouldBe(button);
        buttonClicks.ShouldBe(1);
    }
}
