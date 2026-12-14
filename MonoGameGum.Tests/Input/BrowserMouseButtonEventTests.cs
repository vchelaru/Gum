using Gum.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using Shouldly;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Input;

/// <summary>
/// The browser's mouse button events reach code outside Gum (#9234), and the mouse events a browser
/// synthesizes after a touch don't push the cursor a second time.
/// </summary>
public class BrowserMouseButtonEventTests
{
    private static MouseState Mouse() =>
        new MouseState(10, 10, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released,
            ButtonState.Released, ButtonState.Released);

    private static TouchCollection Touch(TouchLocationState state) =>
        new TouchCollection(new[] { new TouchLocation(1, state, new Vector2(10, 10)) });

    [Fact]
    public void MouseButtonChanged_PressAndRelease_CarryButtonsDirectionPositionAndPointerType()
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
        changes[0].PointerType.ShouldBe("mouse");
        changes[1].Buttons.ShouldBe(Cursor.MouseButtonFlags.Left | Cursor.MouseButtonFlags.Right | Cursor.MouseButtonFlags.Middle);
        changes[1].IsDown.ShouldBeFalse();
        changes[1].PointerType.ShouldBe("touch");
    }

    [Fact]
    public void Cursor_TouchTapThenItsCompatibilityMouseEvents_PushesAndClicksOnce()
    {
        BrowserInputEvents events = new BrowserInputEvents();
        Cursor cursor = new Cursor(null);
        events.Attach(cursor);
        double time = 0;
        int pushes = 0, clicks = 0;
        void Frame(TouchCollection touches)
        {
            time += 1 / 60.0;
            cursor.Activity(time, Mouse(), touches);
            if (cursor.PrimaryPush) pushes++;
            if (cursor.PrimaryClick) clicks++;
        }
        cursor.Activity(time, Mouse(), new TouchCollection());

        Frame(Touch(TouchLocationState.Pressed));
        Frame(Touch(TouchLocationState.Released));
        // The browser fires mousedown and mouseup for the tap after touchend.
        events.RaiseMouseDown(1, pointerType: "touch");
        events.RaiseMouseUp(0, pointerType: "touch");
        for (int i = 0; i < 5; i++)
        {
            Frame(new TouchCollection());
        }

        pushes.ShouldBe(1);
        clicks.ShouldBe(1);
    }
}
