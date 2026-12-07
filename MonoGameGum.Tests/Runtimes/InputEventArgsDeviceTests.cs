using System;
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
/// Every cursor event an InteractiveGue raises passes an InputEventArgs naming the cursor (#8929).
/// Events raised from code with no device pass an InputEventArgs whose InputDevice is null.
/// </summary>
public class InputEventArgsDeviceTests : BaseTestClass
{
    #region Helpers

    private readonly Mock<IInputReceiverKeyboard> _keyboard = new();
    private readonly List<GraphicalUiElement> _roots = new();
    private readonly Mock<ICursor> _cursor = new();
    private readonly InteractiveGue _box;

    // What each handler saw: the args' InputDevice, or this marker when the args were not InputEventArgs.
    private static readonly object NotInputEventArgs = new();
    private readonly Dictionary<string, object?> _devices = new();

    public InputEventArgsDeviceTests()
    {
        _cursor.SetupProperty(c => c.VisualOver);
        _cursor.SetupProperty(c => c.WindowPushed);
        _cursor.SetupProperty(c => c.VisualRightPushed);
        _cursor.Setup(c => c.LastInputDevice).Returns(InputDevice.Mouse);

        _box = new InteractiveGue(new InvisibleRenderable());
        _box.WidthUnits = DimensionUnitType.Absolute;
        _box.HeightUnits = DimensionUnitType.Absolute;
        _box.Width = 10;
        _box.Height = 10;
        _box.HasEvents = true;
        _roots.Add(_box);
    }

    private void Record(string name, EventArgs args) =>
        _devices[name] = args is InputEventArgs inputArgs ? inputArgs.InputDevice : NotInputEventArgs;

    private void Frame(float x, float y, int xChange = 0, bool push = false, bool down = false, bool click = false, int scroll = 0)
    {
        _cursor.Setup(c => c.X).Returns((int)x);
        _cursor.Setup(c => c.Y).Returns((int)y);
        _cursor.Setup(c => c.XRespectingGumZoomAndBounds()).Returns(x);
        _cursor.Setup(c => c.YRespectingGumZoomAndBounds()).Returns(y);
        _cursor.Setup(c => c.XChange).Returns(xChange);
        _cursor.Setup(c => c.PrimaryPush).Returns(push);
        _cursor.Setup(c => c.PrimaryDown).Returns(down);
        _cursor.Setup(c => c.PrimaryClick).Returns(click);
        _cursor.Setup(c => c.ScrollWheelChange).Returns(scroll);
        GueInteractiveExtensionMethods.DoUiActivityRecursively(_roots, _cursor.Object, _keyboard.Object, 0);
    }

    #endregion

    [Fact]
    public void RollOnHoverOverAndRollOver_ShouldPassTheCursor()
    {
        _box.RollOn += (_, args) => Record("RollOn", args);
        _box.HoverOver += (_, args) => Record("HoverOver", args);
        _box.RollOver += (_, args) => Record("RollOver", args);

        Frame(5, 5, xChange: 1);

        _devices["RollOn"].ShouldBe(_cursor.Object);
        _devices["HoverOver"].ShouldBe(_cursor.Object);
        _devices["RollOver"].ShouldBe(_cursor.Object);
    }

    [Fact]
    public void RollOnHoverOverAndRollOver_ShouldBeRaisedWithTheCursor_WhenDisabled()
    {
        _box.IsEnabled = false;
        _box.RollOn += (_, args) => Record("RollOn", args);
        _box.HoverOver += (_, args) => Record("HoverOver", args);
        _box.RollOver += (_, args) => Record("RollOver", args);

        Frame(5, 5, xChange: 1);

        _devices["RollOn"].ShouldBe(_cursor.Object);
        _devices["HoverOver"].ShouldBe(_cursor.Object);
        _devices["RollOver"].ShouldBe(_cursor.Object);
    }

    [Fact]
    public void PushDraggingAndRemovedAsPushed_ShouldPassTheCursor()
    {
        _box.Push += (_, args) => Record("Push", args);
        _box.Dragging += (_, args) => Record("Dragging", args);
        _box.RemovedAsPushed += (_, args) => Record("RemovedAsPushed", args);

        Frame(5, 5, push: true, down: true);
        Frame(5, 5);

        _devices["Push"].ShouldBe(_cursor.Object);
        _devices["Dragging"].ShouldBe(_cursor.Object);
        _devices["RemovedAsPushed"].ShouldBe(_cursor.Object);
    }

    [Fact]
    public void LosePush_ShouldPassTheCursor_WhenClickedAndWhenRolledOffWhilePushed()
    {
        _box.LosePush += (_, args) => Record("LosePush", args);
        Frame(5, 5, push: true, down: true);
        Frame(5, 5, click: true);
        _devices["LosePush"].ShouldBe(_cursor.Object);
        _devices.Clear();

        Frame(5, 5, push: true, down: true);
        Frame(50, 50, down: true);

        _devices["LosePush"].ShouldBe(_cursor.Object);
    }

    [Fact]
    public void BubblingEvents_ShouldPassInputEventArgsNamingTheCursor()
    {
        _box.RollOverBubbling += (_, args) => Record("RollOverBubbling", args);
        _box.MouseWheelScroll += (_, args) => Record("MouseWheelScroll", args);
        _box.ClickBubbling += (_, args) => Record("ClickBubbling", args);
        Frame(5, 5, push: true, down: true);

        Frame(5, 5, xChange: 1, click: true, scroll: 1);

        _devices["RollOverBubbling"].ShouldBe(_cursor.Object);
        _devices["MouseWheelScroll"].ShouldBe(_cursor.Object);
        _devices["ClickBubbling"].ShouldBe(_cursor.Object);
    }

    [Fact]
    public void Push_ShouldKeepItsArgs_WhenItsHandlerRaisesAnotherInputEvent()
    {
        object innerDevice = new();
        object? innerSeen = null;
        object? outerSeenAfterInner = null;
        bool outerHandledAfterInner = false;
        _box.Click += (_, args) =>
        {
            innerSeen = ((InputEventArgs)args).InputDevice;
            ((InputEventArgs)args).Handled = false;
        };
        _box.Push += (_, args) =>
        {
            InputEventArgs outer = (InputEventArgs)args;
            outer.Handled = true;
            _box.CallClick(innerDevice);
            outerSeenAfterInner = outer.InputDevice;
            outerHandledAfterInner = outer.Handled;
        };

        Frame(5, 5, push: true, down: true);

        innerSeen.ShouldBe(innerDevice);
        outerSeenAfterInner.ShouldBe(_cursor.Object);
        outerHandledAfterInner.ShouldBeTrue();
    }

    [Fact]
    public void CallClickAndCallRightClick_ShouldPassInputEventArgsWithNoDevice()
    {
        _box.Click += (_, args) => Record("Click", args);
        _box.RightClick += (_, args) => Record("RightClick", args);

        _box.CallClick();
        _box.CallRightClick();

        _devices["Click"].ShouldBeNull();
        _devices["RightClick"].ShouldBeNull();
    }
}
