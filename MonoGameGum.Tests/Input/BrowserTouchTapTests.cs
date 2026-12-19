using Gum.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Input;

/// <summary>
/// A browser touch tap whose touchstart and touchend land between two frames still pushes and clicks
/// once (#9240), and a tap the touch panel sees across frames is not counted twice.
/// </summary>
public class BrowserTouchTapTests
{
    private readonly BrowserInputEvents _events = new BrowserInputEvents();
    private readonly Cursor _cursor = new Cursor(null);
    private double _time;
    private int _pushes;
    private int _clicks;

    public BrowserTouchTapTests()
    {
        _events.Attach(_cursor);
        _cursor.Activity(_time, Mouse(), new TouchCollection());
    }

    private static MouseState Mouse() =>
        new MouseState(10, 10, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released,
            ButtonState.Released, ButtonState.Released);

    private static TouchCollection Touch(TouchLocationState state) =>
        new TouchCollection(new[] { new TouchLocation(1, state, new Vector2(30, 40)) });

    private void Frame(TouchCollection touches)
    {
        _time += 1 / 60.0;
        _cursor.Activity(_time, Mouse(), touches);
        if (_cursor.PrimaryPush) _pushes++;
        if (_cursor.PrimaryClick) _clicks++;
    }

    [Fact]
    public void TouchStartAndEndWithinOneFrame_PushesAndClicksOnceWhereTheTouchWas()
    {
        _events.RaiseTouchDown(30, 40);
        _events.RaiseTouchUp(30, 40);

        Frame(new TouchCollection());
        _cursor.X.ShouldBe(30);
        _cursor.Y.ShouldBe(40);
        for (int i = 0; i < 5; i++)
        {
            Frame(new TouchCollection());
        }

        _pushes.ShouldBe(1);
        _clicks.ShouldBe(1);
    }

    [Fact]
    public void TapRecordedBeforeTheSurfaceResized_PushesAtTheSameSpotOnTheResizedSurface()
    {
        (int Width, int Height) surfaceSize = (800, 480);
        _cursor.ReadEventSurfaceSize = () => surfaceSize;

        _events.RaiseTouchDown(400, 240, (800, 480));
        _events.RaiseTouchUp(400, 240, (800, 480));
        // The engine resized the canvas before the next frame (#9373).
        surfaceSize = (1024, 768);
        Frame(new TouchCollection());

        _pushes.ShouldBe(1);
        _cursor.X.ShouldBe(512);
        _cursor.Y.ShouldBe(384);
    }

    [Fact]
    public void TouchSeenByTheTouchPanelAcrossFrames_PushesAndClicksOnce()
    {
        _events.RaiseTouchDown(30, 40);
        Frame(Touch(TouchLocationState.Pressed));
        Frame(Touch(TouchLocationState.Moved));
        _events.RaiseTouchUp(30, 40);
        Frame(Touch(TouchLocationState.Released));
        for (int i = 0; i < 5; i++)
        {
            Frame(new TouchCollection());
        }

        _pushes.ShouldBe(1);
        _clicks.ShouldBe(1);
    }

    [Fact]
    public void HeldTouchDrag_StaysDownAndFollowsTheTouchWithOnePush()
    {
        _events.RaiseTouchDown(30, 40);
        Frame(Touch(TouchLocationState.Pressed));
        for (int i = 1; i <= 4; i++)
        {
            Frame(new TouchCollection(new[] { new TouchLocation(1, TouchLocationState.Moved, new Vector2(30 + i * 10, 40)) }));
            _cursor.PrimaryDown.ShouldBeTrue();
            _cursor.X.ShouldBe(30 + i * 10);
        }
        _events.RaiseTouchUp(70, 40);
        Frame(Touch(TouchLocationState.Released));
        _cursor.PrimaryDown.ShouldBeFalse();
        Frame(new TouchCollection());

        _pushes.ShouldBe(1);
        _clicks.ShouldBe(1);
    }

    [Fact]
    public void TouchWithoutBrowserEvents_IsThePolledTouchPanel()
    {
        _events.Detach();
        Frame(Touch(TouchLocationState.Pressed));
        _cursor.PrimaryDown.ShouldBeTrue();
        Frame(new TouchCollection());
        Frame(new TouchCollection());

        _pushes.ShouldBe(1);
        _clicks.ShouldBe(1);
    }
}
