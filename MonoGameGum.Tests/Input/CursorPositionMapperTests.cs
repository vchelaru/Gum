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
/// <see cref="Cursor.PositionMapper"/> remaps the device position before hit-testing, so Gum shown on a
/// surface the window does not map 1:1 to (a 3D quad) can be clicked without subclassing the cursor.
/// </summary>
public class CursorPositionMapperTests : BaseTestClass
{
    private readonly ICursor? _originalCursor = FormsUtilities.Cursor;
    private readonly ScriptedCursor _cursor = new();
    private TimeSpan _total;

    // Only the raw device is scripted; the mapping under test is the public hook.
    private sealed class ScriptedCursor : Cursor
    {
        public ScriptedCursor() : base(null) { }
        public MouseState Mouse { get; set; }
        public TouchCollection Touches { get; set; } = new TouchCollection();
        protected override MouseState GetMouseState() => Mouse;
        protected override TouchCollection GetTouchCollection() => Touches;
    }

    public CursorPositionMapperTests()
    {
        FormsUtilities.SetCursor(_cursor);
    }

    public override void Dispose()
    {
        if (_originalCursor != null)
        {
            FormsUtilities.SetCursor(_originalCursor);
        }
        base.Dispose();
    }

    private static MouseState MouseAt(int x, int y, bool leftDown) =>
        new MouseState(x, y, 0, leftDown ? ButtonState.Pressed : ButtonState.Released,
            ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);

    private void Frame()
    {
        TimeSpan step = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);
        _total += step;
        Gum.GumService.Default.Update(new GameTime(_total, step));
    }

    private static Button AddButton()
    {
        Button button = new Button { X = 300, Y = 250, Width = 200, Height = 60 };
        button.AddToRoot();
        return button;
    }

    [Fact]
    public void PositionMapper_MapsScreenPointOntoButton_ButtonGetsPushAndClick()
    {
        Button button = AddButton();
        int pushes = 0, visualClicks = 0, clicks = 0;
        button.Visual.Push += (_, _) => pushes++;
        button.Visual.Click += (_, _) => visualClicks++;
        button.Click += (_, _) => clicks++;
        // The device is far from the button; the mapper puts it on the button's center.
        _cursor.PositionMapper = _ => new Vector2(400, 280);

        _cursor.Mouse = MouseAt(5, 5, leftDown: false);
        Frame();
        _cursor.Mouse = MouseAt(5, 5, leftDown: true);
        Frame();
        _cursor.Mouse = MouseAt(5, 5, leftDown: false);
        Frame();

        pushes.ShouldBe(1);
        visualClicks.ShouldBe(1);
        clicks.ShouldBe(1);
        _cursor.X.ShouldBe(400);
        _cursor.Y.ShouldBe(280);
    }

    [Fact]
    public void PositionMapper_ReturnsNull_HoversAndClicksNothing()
    {
        Button button = AddButton();
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        // The device is on the button, but the mapper says the pointer is off the UI.
        _cursor.PositionMapper = _ => null;

        _cursor.Mouse = MouseAt(400, 280, leftDown: false);
        Frame();
        _cursor.VisualOver.ShouldBeNull();
        _cursor.Mouse = MouseAt(400, 280, leftDown: true);
        Frame();
        _cursor.Mouse = MouseAt(400, 280, leftDown: false);
        Frame();

        clicks.ShouldBe(0);
        _cursor.VisualOver.ShouldBeNull();
    }

    [Fact]
    public void PositionMapper_Touch_IsMappedToo()
    {
        Vector2 seen = default;
        _cursor.PositionMapper = p => { seen = p; return p * 2; };
        _cursor.Touches = new TouchCollection(new[]
        {
            new TouchLocation(1, TouchLocationState.Pressed, new Vector2(100, 50)),
        });

        Frame();

        _cursor.LastInputDevice.ShouldBe(InputDevice.TouchScreen);
        seen.ShouldBe(new Vector2(100, 50));
        _cursor.X.ShouldBe(200);
        _cursor.Y.ShouldBe(100);
    }

    [Fact]
    public void PositionMapper_RunsBeforeTransformMatrix()
    {
        _cursor.PositionMapper = p => p + new Vector2(10, 0);
        _cursor.TransformMatrix = Matrix.CreateScale(2);

        _cursor.Mouse = MouseAt(5, 5, leftDown: false);
        Frame();

        _cursor.X.ShouldBe(30);
        _cursor.Y.ShouldBe(10);
    }

    [Fact]
    public void PositionMapper_SeesThisFramesPrimaryPushAndDown()
    {
        bool sawPush = false, sawDown = false;
        _cursor.PositionMapper = p => { sawPush = _cursor.PrimaryPush; sawDown = _cursor.PrimaryDown; return p; };

        _cursor.Mouse = MouseAt(5, 5, leftDown: false);
        Frame();
        sawDown.ShouldBeFalse();
        _cursor.Mouse = MouseAt(5, 5, leftDown: true);
        Frame();

        sawPush.ShouldBeTrue();
        sawDown.ShouldBeTrue();
    }

    [Fact]
    public void PositionMapper_EnteringOrLeavingUi_ChangeIsZeroThatFrame()
    {
        Vector2? mapped = new Vector2(100, 100);
        _cursor.PositionMapper = _ => mapped;
        _cursor.Mouse = MouseAt(5, 5, leftDown: false);
        Frame();

        mapped = new Vector2(110, 103);
        Frame();
        _cursor.XChange.ShouldBe(10);
        _cursor.YChange.ShouldBe(3);

        mapped = null;
        Frame();
        _cursor.XChange.ShouldBe(0);
        _cursor.YChange.ShouldBe(0);

        Frame();
        _cursor.XChange.ShouldBe(0);
        _cursor.YChange.ShouldBe(0);

        mapped = new Vector2(300, 200);
        Frame();
        _cursor.XChange.ShouldBe(0);
        _cursor.YChange.ShouldBe(0);

        mapped = new Vector2(305, 198);
        Frame();
        _cursor.XChange.ShouldBe(5);
        _cursor.YChange.ShouldBe(-2);
    }
}
