using Gum.Input;
using Gum.Wireframe;
using Shouldly;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Input;

/// <summary>
/// The browser's mouse button events reach code outside Gum (#9234).
/// </summary>
public class BrowserMouseButtonEventTests
{
    [Fact]
    public void MouseButtonChanged_PressAndRelease_CarryButtonsDirectionPositionAndDevice()
    {
        BrowserInputEvents events = new BrowserInputEvents();
        events.Attach(new Cursor(null));
        List<BrowserMouseButtonChange> changes = new List<BrowserMouseButtonChange>();
        events.MouseButtonChanged += changes.Add;

        events.RaiseMouseDown(1, 30, 40, "mouse");
        events.RaiseMouseUp(0, 31, 41, "touch");

        changes.Count.ShouldBe(2);
        changes[0].Buttons.ShouldBe(Cursor.MouseButtonFlags.Left);
        changes[0].IsDown.ShouldBeTrue();
        changes[0].X.ShouldBe(30);
        changes[0].Y.ShouldBe(40);
        changes[0].Device.ShouldBe(InputDevice.Mouse);
        changes[1].Buttons.ShouldBe(Cursor.MouseButtonFlags.Left | Cursor.MouseButtonFlags.Right | Cursor.MouseButtonFlags.Middle);
        changes[1].IsDown.ShouldBeFalse();
        changes[1].Device.ShouldBe(InputDevice.TouchScreen);
    }

    [Theory]
    [InlineData("mouse", InputDevice.Mouse)]
    [InlineData("pen", InputDevice.Mouse)]
    [InlineData("touch", InputDevice.TouchScreen)]
    [InlineData("", null)]
    [InlineData("unknown", null)]
    [InlineData(null, null)]
    public void MouseButtonChanged_PointerType_MapsToDevice(string? pointerType, InputDevice? expected)
    {
        BrowserInputEvents events = new BrowserInputEvents();
        events.Attach(new Cursor(null));
        List<BrowserMouseButtonChange> changes = new List<BrowserMouseButtonChange>();
        events.MouseButtonChanged += changes.Add;

        events.RaiseMouseDown(1, pointerType: pointerType);

        changes.Count.ShouldBe(1);
        changes[0].Device.ShouldBe(expected);
    }
}
