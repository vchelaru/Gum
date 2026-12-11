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
