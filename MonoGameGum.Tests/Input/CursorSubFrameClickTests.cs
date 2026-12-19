using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Input;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Input;

/// <summary>
/// A press and release that both happen between two frames (#9129): the polled mouse state shows the
/// button up on both frames, so only the button events the platform reported reveal the click.
/// </summary>
public class CursorSubFrameClickTests : BaseTestClass
{
    private readonly ICursor? _originalCursor = FormsUtilities.Cursor;
    private TimeSpan _total;

    public override void Dispose()
    {
        if (_originalCursor != null)
        {
            FormsUtilities.SetCursor(_originalCursor);
        }
        base.Dispose();
    }

    private sealed class SourcedCursor : Cursor
    {
        public SourcedCursor() : base((GameWindow?)null) { }

        public MouseState Next { get; set; }

        protected override MouseState GetMouseState() => Next;

        protected override TouchCollection GetTouchCollection() => new TouchCollection();
    }

    private static MouseState Mouse(int x = 10, int y = 10, bool left = false, bool right = false, bool middle = false) =>
        new MouseState(x, y, 0,
            left ? ButtonState.Pressed : ButtonState.Released,
            middle ? ButtonState.Pressed : ButtonState.Released,
            right ? ButtonState.Pressed : ButtonState.Released,
            ButtonState.Released, ButtonState.Released);

    private void Frame()
    {
        TimeSpan step = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);
        _total += step;
        Gum.GumService.Default.Update(new GameTime(_total, step));
    }

    [Fact]
    public void Activity_ButtonDownAndUpBetweenFrames_PushesThenClicksOnTheNextFrame()
    {
        Cursor cursor = new Cursor(null);
        cursor.Activity(0, Mouse(), new TouchCollection());

        cursor.RecordMouseButtonsDown(Cursor.MouseButtonFlags.Left);
        cursor.RecordMouseButtonsUp(Cursor.MouseButtonFlags.Left);
        cursor.Activity(0.016, Mouse(), new TouchCollection());

        cursor.PrimaryPush.ShouldBeTrue();
        cursor.PrimaryDown.ShouldBeTrue();
        cursor.PrimaryClick.ShouldBeFalse();

        cursor.Activity(0.032, Mouse(), new TouchCollection());

        cursor.PrimaryPush.ShouldBeFalse();
        cursor.PrimaryDown.ShouldBeFalse();
        cursor.PrimaryClick.ShouldBeTrue();

        cursor.Activity(0.048, Mouse(), new TouchCollection());

        cursor.PrimaryPush.ShouldBeFalse();
        cursor.PrimaryClick.ShouldBeFalse();
    }

    [Fact]
    public void Activity_ButtonUpAndDownBetweenFramesWhileHeld_ClicksThenPushesOnTheNextFrame()
    {
        Cursor cursor = new Cursor(null);
        cursor.Activity(0, Mouse(), new TouchCollection());
        cursor.Activity(0.016, Mouse(left: true), new TouchCollection());

        cursor.RecordMouseButtonsUp(Cursor.MouseButtonFlags.Left);
        cursor.RecordMouseButtonsDown(Cursor.MouseButtonFlags.Left);
        cursor.Activity(0.032, Mouse(left: true), new TouchCollection());

        cursor.PrimaryClick.ShouldBeTrue();
        cursor.PrimaryDown.ShouldBeFalse();

        cursor.Activity(0.048, Mouse(left: true), new TouchCollection());

        cursor.PrimaryPush.ShouldBeTrue();
        cursor.PrimaryDown.ShouldBeTrue();
    }

    [Fact]
    public void Activity_SecondaryAndMiddleDownAndUpBetweenFrames_PushThenClick()
    {
        Cursor cursor = new Cursor(null);
        cursor.Activity(0, Mouse(), new TouchCollection());

        cursor.RecordMouseButtonsDown(Cursor.MouseButtonFlags.Right | Cursor.MouseButtonFlags.Middle);
        cursor.RecordMouseButtonsUp(Cursor.MouseButtonFlags.Right | Cursor.MouseButtonFlags.Middle);
        cursor.Activity(0.016, Mouse(), new TouchCollection());

        cursor.SecondaryPush.ShouldBeTrue();
        cursor.MiddlePush.ShouldBeTrue();
        cursor.PrimaryPush.ShouldBeFalse();

        cursor.Activity(0.032, Mouse(), new TouchCollection());

        cursor.SecondaryClick.ShouldBeTrue();
        cursor.MiddleClick.ShouldBeTrue();
    }

    [Fact]
    public void Activity_EventsThatMatchThePolledState_ChangeNothing()
    {
        Cursor cursor = new Cursor(null);
        cursor.Activity(0, Mouse(), new TouchCollection());

        cursor.RecordMouseButtonsDown(Cursor.MouseButtonFlags.Left);
        cursor.Activity(0.016, Mouse(left: true), new TouchCollection());
        cursor.PrimaryPush.ShouldBeTrue();

        // Held across frames: a drag, with no events in between.
        cursor.Activity(0.032, Mouse(x: 40, left: true), new TouchCollection());
        cursor.PrimaryPush.ShouldBeFalse();
        cursor.PrimaryDown.ShouldBeTrue();
        cursor.PrimaryClick.ShouldBeFalse();

        cursor.RecordMouseButtonsUp(Cursor.MouseButtonFlags.Left);
        cursor.Activity(0.048, Mouse(x: 40), new TouchCollection());
        cursor.PrimaryClick.ShouldBeTrue();

        cursor.Activity(0.064, Mouse(x: 40), new TouchCollection());
        cursor.PrimaryPush.ShouldBeFalse();
        cursor.PrimaryClick.ShouldBeFalse();
    }

    [Fact]
    public void ClearInputValues_DropsButtonEventsRecordedBeforeIt()
    {
        Cursor cursor = new Cursor(null);
        cursor.Activity(0, Mouse(), new TouchCollection());

        cursor.RecordMouseButtonsDown(Cursor.MouseButtonFlags.Left);
        cursor.RecordMouseButtonsUp(Cursor.MouseButtonFlags.Left);
        cursor.ClearInputValues();
        cursor.Activity(0.016, Mouse(), new TouchCollection());

        cursor.PrimaryPush.ShouldBeFalse();
    }

    // Runs frames until the recorded transitions have played out, counting pushes and clicks.
    private static (int pushes, int clicks, int doubleClicks) CountFrames(Cursor cursor, MouseState polled, int frames, ref double time)
    {
        int pushes = 0, clicks = 0, doubleClicks = 0;
        for (int i = 0; i < frames; i++)
        {
            time += 1 / 60.0;
            cursor.Activity(time, polled, new TouchCollection());
            if (cursor.PrimaryPush) pushes++;
            if (cursor.PrimaryClick) clicks++;
            if (cursor.PrimaryDoubleClick) doubleClicks++;
        }
        return (pushes, clicks, doubleClicks);
    }

    [Fact]
    public void Activity_QueuedClickWithPosition_PushesAndClicksWhereTheEventHappened()
    {
        Cursor cursor = new Cursor(null);
        cursor.Activity(0, Mouse(x: 10, y: 10), new TouchCollection());

        cursor.RecordMouseButtonsDown(Cursor.MouseButtonFlags.Left, 200, 150);
        cursor.RecordMouseButtonsUp(Cursor.MouseButtonFlags.Left, 200, 150);
        // The mouse moved on before the frame read it.
        cursor.Activity(0.016, Mouse(x: 10, y: 10), new TouchCollection());

        cursor.PrimaryPush.ShouldBeTrue();
        cursor.X.ShouldBe(200);
        cursor.Y.ShouldBe(150);

        cursor.Activity(0.032, Mouse(x: 10, y: 10), new TouchCollection());

        cursor.PrimaryClick.ShouldBeTrue();
        cursor.X.ShouldBe(200);
        cursor.Y.ShouldBe(150);

        cursor.Activity(0.048, Mouse(x: 10, y: 10), new TouchCollection());
        cursor.X.ShouldBe(10);
    }

    [Fact]
    public void Activity_QueuedClickRecordedBeforeTheSurfaceResized_PlaysAtTheSameSpotOnTheResizedSurface()
    {
        // A MonoGame web canvas starts at 800x480 and the engine resizes it to the page within the first frames (#9373).
        (int Width, int Height) surfaceSize = (800, 480);
        Cursor cursor = new Cursor(null) { ReadEventSurfaceSize = () => surfaceSize };
        cursor.Activity(0, Mouse(), new TouchCollection());

        cursor.RecordMouseButtonsDown(Cursor.MouseButtonFlags.Left, 400, 240, (800, 480));
        cursor.RecordMouseButtonsUp(Cursor.MouseButtonFlags.Left, 400, 240, (800, 480));
        surfaceSize = (1024, 768);
        cursor.Activity(0.016, Mouse(), new TouchCollection());

        cursor.PrimaryPush.ShouldBeTrue();
        cursor.X.ShouldBe(512);
        cursor.Y.ShouldBe(384);

        cursor.Activity(0.032, Mouse(), new TouchCollection());

        cursor.PrimaryClick.ShouldBeTrue();
        cursor.X.ShouldBe(512);
        cursor.Y.ShouldBe(384);
    }

    [Fact]
    public void Activity_TwoClicksASecondApartPlayedAfterAStall_DoNotDoubleClick()
    {
        double clock = 0;
        Cursor cursor = new Cursor(null) { TransitionClock = () => clock };
        double time = 0;
        cursor.Activity(time, Mouse(), new TouchCollection());

        cursor.RecordMouseButtonsDown(Cursor.MouseButtonFlags.Left);
        cursor.RecordMouseButtonsUp(Cursor.MouseButtonFlags.Left);
        clock = 1.0;
        cursor.RecordMouseButtonsDown(Cursor.MouseButtonFlags.Left);
        cursor.RecordMouseButtonsUp(Cursor.MouseButtonFlags.Left);
        clock = 1.1;

        (int pushes, int clicks, int doubleClicks) = CountFrames(cursor, Mouse(), 6, ref time);

        pushes.ShouldBe(2);
        clicks.ShouldBe(2);
        doubleClicks.ShouldBe(0);
    }

    [Fact]
    public void Update_QueuedClickWithPosition_ClicksTheButtonUnderTheEvent()
    {
        Button button = new Button();
        button.AddToRoot();
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        SourcedCursor cursor = new SourcedCursor();
        FormsUtilities.SetCursor(cursor);
        int x = (int)(button.Visual.AbsoluteLeft + button.Visual.AbsoluteWidth / 2);
        int y = (int)(button.Visual.AbsoluteTop + button.Visual.AbsoluteHeight / 2);
        int awayX = (int)(button.Visual.AbsoluteLeft + button.Visual.AbsoluteWidth + 100);
        cursor.Next = Mouse(awayX, y);
        Frame();

        cursor.RecordMouseButtonsDown(Cursor.MouseButtonFlags.Left, x, y);
        cursor.RecordMouseButtonsUp(Cursor.MouseButtonFlags.Left, x, y);
        Frame();
        Frame();
        Frame();

        clicks.ShouldBe(1);
    }

    [Fact]
    public void Activity_DoubleClickBetweenTwoFrames_PushesAndClicksTwiceAndDoubleClicks()
    {
        Cursor cursor = new Cursor(null);
        double time = 0;
        cursor.Activity(time, Mouse(), new TouchCollection());

        cursor.RecordMouseButtonsDown(Cursor.MouseButtonFlags.Left);
        cursor.RecordMouseButtonsUp(Cursor.MouseButtonFlags.Left);
        cursor.RecordMouseButtonsDown(Cursor.MouseButtonFlags.Left);
        cursor.RecordMouseButtonsUp(Cursor.MouseButtonFlags.Left);

        (int pushes, int clicks, int doubleClicks) = CountFrames(cursor, Mouse(), 6, ref time);

        pushes.ShouldBe(2);
        clicks.ShouldBe(2);
        doubleClicks.ShouldBe(1);
    }

    [Fact]
    public void Activity_ClickThenHeldPressBetweenFrames_PushesAndClicksTwice()
    {
        Cursor cursor = new Cursor(null);
        double time = 0;
        cursor.Activity(time, Mouse(), new TouchCollection());

        cursor.RecordMouseButtonsDown(Cursor.MouseButtonFlags.Left);
        cursor.RecordMouseButtonsUp(Cursor.MouseButtonFlags.Left);
        cursor.RecordMouseButtonsDown(Cursor.MouseButtonFlags.Left);
        (int pushes, int clicks, _) = CountFrames(cursor, Mouse(left: true), 5, ref time);
        cursor.PrimaryDown.ShouldBeTrue();

        cursor.RecordMouseButtonsUp(Cursor.MouseButtonFlags.Left);
        (int laterPushes, int laterClicks, _) = CountFrames(cursor, Mouse(), 3, ref time);

        (pushes + laterPushes).ShouldBe(2);
        (clicks + laterClicks).ShouldBe(2);
    }

    [Fact]
    public void BrowserEvents_ReachOnlyTheLatestPlatformCursor()
    {
        BrowserInputEvents events = new BrowserInputEvents();
        Cursor replaced = new Cursor(null);
        Cursor current = new Cursor(null);
        events.Attach(replaced);
        events.Attach(current);
        replaced.Activity(0, Mouse(), new TouchCollection());
        current.Activity(0, Mouse(), new TouchCollection());

        events.RaiseMouseDown(1);
        events.RaiseMouseUp(0);
        replaced.Activity(0.016, Mouse(), new TouchCollection());
        current.Activity(0.016, Mouse(), new TouchCollection());

        replaced.PrimaryPush.ShouldBeFalse();
        current.PrimaryPush.ShouldBeTrue();
    }

    [Fact]
    public void BrowserEvents_AfterDetach_ReachNoCursor()
    {
        BrowserInputEvents events = new BrowserInputEvents();
        Cursor cursor = new Cursor(null);
        events.Attach(cursor);
        cursor.Activity(0, Mouse(), new TouchCollection());

        events.Detach();
        events.RaiseMouseDown(1);
        events.RaiseMouseUp(0);
        cursor.Activity(0.016, Mouse(), new TouchCollection());

        cursor.PrimaryPush.ShouldBeFalse();
    }

    [Fact]
    public void ToCanvasPixels_CanvasDrawnAtItsOwnSize_KeepsTheOffset()
    {
        BrowserInputEvents.ToCanvasPixels(684.8, cssSize: 1024, canvasPixels: 1024).ShouldBe(684);
    }

    [Fact]
    public void ToCanvasPixels_CanvasStretchedByCss_ScalesToCanvasPixels()
    {
        // An 800-pixel canvas shown 1024 CSS pixels wide: the middle of the page is the middle of the canvas.
        BrowserInputEvents.ToCanvasPixels(512, cssSize: 1024, canvasPixels: 800).ShouldBe(400);
    }

    [Fact]
    public void ToCanvasPixels_CanvasWithNoLayoutSize_KeepsTheOffset()
    {
        BrowserInputEvents.ToCanvasPixels(40, cssSize: 0, canvasPixels: 800).ShouldBe(40);
    }

    [Fact]
    public void Update_DoubleClickBetweenTwoFrames_RaisesClickTwiceAndDoubleClickOnce()
    {
        Button button = new Button();
        button.AddToRoot();
        int clicks = 0;
        int doubleClicks = 0;
        button.Visual.Click += (_, _) => clicks++;
        button.Visual.DoubleClick += (_, _) => doubleClicks++;
        SourcedCursor cursor = new SourcedCursor();
        FormsUtilities.SetCursor(cursor);
        int x = (int)(button.Visual.AbsoluteLeft + button.Visual.AbsoluteWidth / 2);
        int y = (int)(button.Visual.AbsoluteTop + button.Visual.AbsoluteHeight / 2);
        cursor.Next = Mouse(x, y);
        Frame();

        cursor.RecordMouseButtonsDown(Cursor.MouseButtonFlags.Left);
        cursor.RecordMouseButtonsUp(Cursor.MouseButtonFlags.Left);
        cursor.RecordMouseButtonsDown(Cursor.MouseButtonFlags.Left);
        cursor.RecordMouseButtonsUp(Cursor.MouseButtonFlags.Left);
        for (int i = 0; i < 6; i++)
        {
            Frame();
        }

        clicks.ShouldBe(2);
        doubleClicks.ShouldBe(1);
    }

    [Fact]
    public void Update_PolledClickOverSeveralFrames_RaisesPushClickAndReleaseOnceInOrder()
    {
        Button button = new Button();
        button.AddToRoot();
        List<string> raised = new List<string>();
        button.Visual.Push += (_, _) => raised.Add("Push");
        button.Visual.Click += (_, _) => raised.Add("Click");
        button.Visual.RemovedAsPushed += (_, _) => raised.Add("Release");
        SourcedCursor cursor = new SourcedCursor();
        FormsUtilities.SetCursor(cursor);
        int x = (int)(button.Visual.AbsoluteLeft + button.Visual.AbsoluteWidth / 2);
        int y = (int)(button.Visual.AbsoluteTop + button.Visual.AbsoluteHeight / 2);

        cursor.Next = Mouse(x, y);
        Frame();
        cursor.Next = Mouse(x, y, left: true);
        Frame();
        Frame();
        cursor.Next = Mouse(x, y);
        Frame();
        Frame();

        raised.ShouldBe(new[] { "Push", "Click", "Release" });
    }

    [Fact]
    public void Update_ButtonDownAndUpBetweenFrames_RaisesPushClickAndReleaseOnceInOrder()
    {
        Button button = new Button();
        button.AddToRoot();
        List<string> raised = new List<string>();
        button.Visual.Push += (_, _) => raised.Add("Push");
        button.Visual.Click += (_, _) => raised.Add("Click");
        button.Visual.RemovedAsPushed += (_, _) => raised.Add("Release");
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        SourcedCursor cursor = new SourcedCursor();
        FormsUtilities.SetCursor(cursor);
        int x = (int)(button.Visual.AbsoluteLeft + button.Visual.AbsoluteWidth / 2);
        int y = (int)(button.Visual.AbsoluteTop + button.Visual.AbsoluteHeight / 2);
        cursor.Next = Mouse(x, y);
        Frame();

        cursor.RecordMouseButtonsDown(Cursor.MouseButtonFlags.Left);
        cursor.RecordMouseButtonsUp(Cursor.MouseButtonFlags.Left);
        Frame();
        Frame();
        Frame();

        raised.ShouldBe(new[] { "Push", "Click", "Release" });
        clicks.ShouldBe(1);
    }
}
