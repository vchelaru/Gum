using Gum.Automation;
using Gum.DataTypes;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// The two ways to keep a Window in place (HasEvents false or IsEnabled false on its title bar) and what each
/// does to a button inside the title bar, plus a fixed-size Window whose visual has no borders.
/// </summary>
public class WindowTitleBarInputTests : BeginnerDriverTestBase
{
    private Window _window = null!;
    private Button _titleBarButton = null!;
    private int _titleBarButtonClicks;

    private void AddWindowWithTitleBarButton()
    {
        _window = new Window { X = 100, Y = 100 };
        _window.Visual.WidthUnits = DimensionUnitType.Absolute;
        _window.Visual.HeightUnits = DimensionUnitType.Absolute;
        _window.Width = 200;
        _window.Height = 150;
        _titleBarButton = new Button { X = 150, Y = 0, Width = 30, Height = 20 };
        _titleBarButton.Click += (_, _) => _titleBarButtonClicks++;
        _window.GetVisual("TitleBarInstance")!.AddChild(_titleBarButton.Visual);
        AddToRoot(_window, "Window");
    }

    private void Drag(int x, int y, int byX, int byY)
    {
        Driver.MoveTo(x, y);
        Driver.SetButton(MouseButton.Primary, held: true);
        Driver.MoveTo(x + byX, y + byY);
        Driver.SetButton(MouseButton.Primary, held: false);
    }

    private void DragTitleBarThenClickItsButton()
    {
        Drag(150, 112, 40, 0);
        GraphicalUiElement button = _titleBarButton.Visual;
        Driver.Click(
            (int)(button.AbsoluteLeft + button.AbsoluteWidth / 2),
            (int)(button.AbsoluteTop + button.AbsoluteHeight / 2));
    }

    [Fact]
    public void Dragging_ShouldNotMoveWindow_WhenTitleBarHasNoEvents()
    {
        AddWindowWithTitleBarButton();
        DragTitleBarThenClickItsButton();
        _window.X.ShouldBe(140, "the drag moves a window whose title bar has events");
        _titleBarButtonClicks.ShouldBe(1);
        _window.X = 100;

        ((InteractiveGue)_window.GetVisual("TitleBarInstance")!).HasEvents = false;
        DragTitleBarThenClickItsButton();

        _window.X.ShouldBe(100);
        _titleBarButtonClicks.ShouldBe(2);
    }

    [Fact]
    public void Dragging_ShouldNotMoveWindowOrClickTitleBarButton_WhenTitleBarDisabled()
    {
        AddWindowWithTitleBarButton();
        _window.GetFrameworkElement("TitleBarInstance")!.IsEnabled = false;

        DragTitleBarThenClickItsButton();

        _window.X.ShouldBe(100);
        _titleBarButtonClicks.ShouldBe(0);
    }

    [Fact]
    public void NoResize_VisualWithoutBorders_ShouldNotThrowAndNotResize()
    {
        ContainerRuntime visual = new ContainerRuntime { X = 100, Y = 100, Width = 200, Height = 150 };
        visual.AddChild(new ContainerRuntime { Name = "InnerPanelInstance", Y = 24, Width = 200, Height = 126 });
        visual.AddChild(new ContainerRuntime { Name = "TitleBarInstance", Width = 200, Height = 24 });
        Window window = new Window(visual);
        window.ResizeMode = ResizeMode.NoResize;
        AddToRoot(window, "Window");

        Drag(299, 200, 40, 0);
        Drag(200, 249, 0, 40);

        window.ActualWidth.ShouldBe(200);
        window.ActualHeight.ShouldBe(150);
        window.X.ShouldBe(100);

        Drag(150, 112, 40, 0);
        window.X.ShouldBe(140, "the title bar still moves it");
    }
}
