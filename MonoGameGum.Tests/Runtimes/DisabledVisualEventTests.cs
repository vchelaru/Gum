using System.Collections.Generic;
using Gum.DataTypes;
using Gum.Input;
using Gum.Wireframe;
using Moq;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Which cursor events a disabled visual raises (#8930). Hover events still raise so a disabled control can
/// show a tooltip; push, click, the previews, the bubbling events and MouseWheelScroll do not.
/// </summary>
public class DisabledVisualEventTests : BaseTestClass
{
    #region Helpers

    private readonly List<string> _log = new();
    private readonly Mock<IInputReceiverKeyboard> _keyboard = new();
    private readonly List<GraphicalUiElement> _roots = new();
    private readonly Mock<ICursor> _cursor = new();

    public DisabledVisualEventTests()
    {
        _cursor.SetupProperty(c => c.VisualOver);
        _cursor.SetupProperty(c => c.WindowPushed);
        _cursor.SetupProperty(c => c.VisualRightPushed);
        _cursor.Setup(c => c.LastInputDevice).Returns(InputDevice.Mouse);
    }

    private static InteractiveGue CreateBox(float size)
    {
        InteractiveGue box = new(new InvisibleRenderable());
        box.WidthUnits = DimensionUnitType.Absolute;
        box.HeightUnits = DimensionUnitType.Absolute;
        box.Width = size;
        box.Height = size;
        box.HasEvents = true;
        return box;
    }

    private void TrackAll(InteractiveGue box, string name)
    {
        box.RollOn += (_, _) => _log.Add("RollOn " + name);
        box.RollOff += (_, _) => _log.Add("RollOff " + name);
        box.HoverOver += (_, _) => _log.Add("HoverOver " + name);
        box.RollOver += (_, _) => _log.Add("RollOver " + name);
        box.RollOverBubbling += (_, _) => _log.Add("RollOverBubbling " + name);
        box.MouseWheelScroll += (_, _) => _log.Add("MouseWheelScroll " + name);
        box.Push += (_, _) => _log.Add("Push " + name);
        box.PushPreview += (_, _) => _log.Add("PushPreview " + name);
        box.Click += (_, _) => _log.Add("Click " + name);
        box.ClickPreview += (_, _) => _log.Add("ClickPreview " + name);
        box.ClickBubbling += (_, _) => _log.Add("ClickBubbling " + name);
        box.DoubleClick += (_, _) => _log.Add("DoubleClick " + name);
        box.RightClick += (_, _) => _log.Add("RightClick " + name);
    }

    private List<string> Frame(float x, float y, int xChange = 0, int scroll = 0,
        bool push = false, bool down = false, bool click = false, bool doubleClick = false,
        bool rightPush = false, bool rightClick = false)
    {
        _cursor.Setup(c => c.X).Returns((int)x);
        _cursor.Setup(c => c.Y).Returns((int)y);
        _cursor.Setup(c => c.XRespectingGumZoomAndBounds()).Returns(x);
        _cursor.Setup(c => c.YRespectingGumZoomAndBounds()).Returns(y);
        _cursor.Setup(c => c.XChange).Returns(xChange);
        _cursor.Setup(c => c.ScrollWheelChange).Returns(scroll);
        _cursor.Setup(c => c.PrimaryPush).Returns(push);
        _cursor.Setup(c => c.PrimaryDown).Returns(down);
        _cursor.Setup(c => c.PrimaryClick).Returns(click);
        _cursor.Setup(c => c.PrimaryDoubleClick).Returns(doubleClick);
        _cursor.Setup(c => c.SecondaryPush).Returns(rightPush);
        _cursor.Setup(c => c.SecondaryDown).Returns(rightPush);
        _cursor.Setup(c => c.SecondaryClick).Returns(rightClick);
        _log.Clear();
        GueInteractiveExtensionMethods.DoUiActivityRecursively(_roots, _cursor.Object, _keyboard.Object, 0);
        return new List<string>(_log);
    }

    // Moves the cursor onto the box, then pushes and releases both buttons over it, then moves off.
    private List<string> HoverPushClickAndLeave()
    {
        List<string> all = new();
        all.AddRange(Frame(5, 5, xChange: 1, scroll: 1));
        all.AddRange(Frame(5, 5, push: true, down: true, rightPush: true));
        all.AddRange(Frame(5, 5, click: true, doubleClick: true, rightClick: true));
        all.AddRange(Frame(50, 50, xChange: 1));
        return all;
    }

    #endregion

    [Fact]
    public void Walk_ShouldRaiseEveryEvent_WhenEnabled()
    {
        InteractiveGue box = CreateBox(10);
        _roots.Add(box);
        TrackAll(box, "A");

        List<string> events = HoverPushClickAndLeave();

        events.ShouldBe(new[]
        {
            "RollOverBubbling A", "MouseWheelScroll A", "RollOn A", "HoverOver A", "RollOver A",
            "PushPreview A", "Push A", "HoverOver A",
            "ClickPreview A", "Click A", "DoubleClick A", "RightClick A", "ClickBubbling A", "HoverOver A",
            "RollOff A",
        }, ignoreOrder: true);
    }

    [Fact]
    public void Walk_ShouldRaiseOnlyHoverEvents_WhenDisabled()
    {
        InteractiveGue box = CreateBox(10);
        box.IsEnabled = false;
        _roots.Add(box);
        TrackAll(box, "A");

        List<string> events = HoverPushClickAndLeave();

        events.ShouldBe(new[]
        {
            "RollOn A", "HoverOver A", "RollOver A",
            "HoverOver A",
            "HoverOver A",
            "RollOff A",
        });
    }

    [Fact]
    public void Walk_ShouldRaiseOnlyHoverEvents_WhenAParentIsDisabled()
    {
        InteractiveGue parent = CreateBox(10);
        parent.IsEnabled = false;
        InteractiveGue child = CreateBox(10);
        parent.Children.Add(child);
        _roots.Add(parent);
        TrackAll(child, "Child");

        List<string> events = HoverPushClickAndLeave();

        events.ShouldBe(new[]
        {
            "RollOn Child", "HoverOver Child", "RollOver Child",
            "HoverOver Child",
            "HoverOver Child",
            "RollOff Child",
        });
    }

    [Fact]
    public void Walk_ShouldNotRaiseClickOnAnEnabledParent_WhenTheDisabledChildIsUnderTheCursor()
    {
        InteractiveGue parent = CreateBox(10);
        InteractiveGue child = CreateBox(10);
        child.IsEnabled = false;
        parent.Children.Add(child);
        _roots.Add(parent);
        TrackAll(parent, "Parent");

        List<string> events = HoverPushClickAndLeave();

        events.ShouldNotContain("Push Parent");
        events.ShouldNotContain("Click Parent");
        events.ShouldContain("PushPreview Parent");
        events.ShouldContain("ClickPreview Parent");
    }
}
