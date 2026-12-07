using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Input;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using MonoGameGumWorldSpaceUi;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.WorldSpaceUi;

/// <summary>
/// Guards the recipe in Samples/MonoGameGumWorldSpaceUi: Gum drawn into a render target on a
/// perspective 3D quad, with a <see cref="Cursor"/> subclass that maps the mouse onto the quad.
/// </summary>
public class WorldSpaceUiTests : BaseTestClass
{
    private readonly ICursor? _originalCursor = FormsUtilities.Cursor;
    private TimeSpan _total;

    // The canvas matches BaseTestClass's 800x600, so canvas pixels are Gum's own coordinates.
    private readonly WorldQuadProjection _projection = new WorldQuadProjection
    {
        QuadWorld = Matrix.CreateRotationX(-0.3f) * Matrix.CreateRotationY(0.6f),
        View = Matrix.CreateLookAt(new Vector3(0, 0.6f, 5f), Vector3.Zero, Vector3.Up),
        Projection = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(50), 1280 / 720f, 0.1f, 100f),
        Viewport = new Viewport(0, 0, 1280, 720),
        QuadSize = new Vector2(4, 3),
        CanvasSize = new Vector2(800, 600),
    };

    public override void Dispose()
    {
        if (_originalCursor != null)
        {
            FormsUtilities.SetCursor(_originalCursor);
        }
        base.Dispose();
    }

    private sealed class ScriptedWorldSpaceCursor : WorldSpaceCursor
    {
        public ScriptedWorldSpaceCursor(WorldQuadProjection projection) : base(projection, window: null) { }

        public MouseState Mouse { get; set; }
        public TouchCollection Touches { get; set; } = new TouchCollection();

        protected override MouseState ReadScreenMouse() => Mouse;
        protected override TouchCollection ReadScreenTouches() => Touches;
    }

    private Vector2 Screen(Vector2 canvas)
    {
        Vector3 local = new Vector3(
            (canvas.X / _projection.CanvasSize.X - 0.5f) * _projection.QuadSize.X,
            (0.5f - canvas.Y / _projection.CanvasSize.Y) * _projection.QuadSize.Y,
            0);
        Vector3 screen = _projection.Viewport.Project(
            Vector3.Transform(local, _projection.QuadWorld), _projection.Projection, _projection.View, Matrix.Identity);
        return new Vector2(screen.X, screen.Y);
    }

    private static MouseState MouseAt(Vector2 screen, bool leftDown) =>
        new MouseState((int)MathF.Round(screen.X), (int)MathF.Round(screen.Y), 0,
            leftDown ? ButtonState.Pressed : ButtonState.Released,
            ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);

    private void Frame()
    {
        TimeSpan step = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);
        _total += step;
        Gum.GumService.Default.Update(new GameTime(_total, step));
    }

    [Theory]
    [InlineData(400, 300)]
    [InlineData(100, 50)]
    [InlineData(750, 560)]
    public void ScreenToCanvas_PointProjectedFromTheQuad_MapsBackToTheSameCanvasPixel(float x, float y)
    {
        Vector2? canvas = _projection.ScreenToCanvas(Screen(new Vector2(x, y)), clampToEdge: false);

        canvas.ShouldNotBeNull();
        canvas.Value.X.ShouldBe(x, tolerance: 1.5f);
        canvas.Value.Y.ShouldBe(y, tolerance: 1.5f);
    }

    [Fact]
    public void ScreenToCanvas_PointOffTheQuad_ReturnsNull()
    {
        _projection.ScreenToCanvas(new Vector2(20, 20), clampToEdge: false).ShouldBeNull();
    }

    [Fact]
    public void CreateQuadVertices_EachCornerOnScreen_MapsToItsTextureCoordinateOnTheCanvas()
    {
        // The drawn texture and the cursor mapping must agree on which corner is which.
        foreach (VertexPositionTexture vertex in _projection.CreateQuadVertices())
        {
            Vector3 screen = _projection.Viewport.Project(Vector3.Transform(vertex.Position, _projection.QuadWorld),
                _projection.Projection, _projection.View, Matrix.Identity);

            Vector2? canvas = _projection.ScreenToCanvas(new Vector2(screen.X, screen.Y), clampToEdge: true);

            canvas.ShouldNotBeNull();
            canvas.Value.X.ShouldBe(vertex.TextureCoordinate.X * _projection.CanvasSize.X, tolerance: 1.5f);
            canvas.Value.Y.ShouldBe(vertex.TextureCoordinate.Y * _projection.CanvasSize.Y, tolerance: 1.5f);
        }
    }

    [Fact]
    public void ScreenToCanvas_PointOffTheQuadWithClamp_ReturnsTheNearestEdge()
    {
        // Past the right edge, level with the middle of the canvas.
        Vector2 pastRightEdge = Screen(new Vector2(1000, 300));

        Vector2? canvas = _projection.ScreenToCanvas(pastRightEdge, clampToEdge: true);

        canvas.ShouldNotBeNull();
        canvas.Value.X.ShouldBe(800);
        canvas.Value.Y.ShouldBe(300, tolerance: 1.5f);
    }

    [Fact]
    public void GetMouseState_ClickProjectedOntoAButton_ClicksIt()
    {
        Button button = new Button { X = 300, Y = 250, Width = 200, Height = 60 };
        button.AddToRoot();
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        ScriptedWorldSpaceCursor cursor = new ScriptedWorldSpaceCursor(_projection);
        FormsUtilities.SetCursor(cursor);
        Vector2 onButton = Screen(new Vector2(400, 280));

        cursor.Mouse = MouseAt(onButton, leftDown: false);
        Frame();
        cursor.Mouse = MouseAt(onButton, leftDown: true);
        Frame();
        cursor.Mouse = MouseAt(onButton, leftDown: false);
        Frame();

        clicks.ShouldBe(1);
        cursor.X.ShouldBeInRange(400 - 2, 400 + 2);
        cursor.Y.ShouldBeInRange(280 - 2, 280 + 2);
    }

    [Fact]
    public void GetMouseState_PressOffTheQuadThenReleaseOnAButton_DoesNotClick()
    {
        Button button = new Button { X = 300, Y = 250, Width = 200, Height = 60 };
        button.AddToRoot();
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        ScriptedWorldSpaceCursor cursor = new ScriptedWorldSpaceCursor(_projection);
        FormsUtilities.SetCursor(cursor);

        cursor.Mouse = MouseAt(new Vector2(20, 20), leftDown: false);
        Frame();
        cursor.Mouse = MouseAt(new Vector2(20, 20), leftDown: true);
        Frame();
        cursor.Mouse = MouseAt(Screen(new Vector2(400, 280)), leftDown: false);
        Frame();

        clicks.ShouldBe(0);
    }

    [Fact]
    public void GetMouseState_DragThatLeavesTheQuad_StaysOnTheEdge()
    {
        ScriptedWorldSpaceCursor cursor = new ScriptedWorldSpaceCursor(_projection);
        FormsUtilities.SetCursor(cursor);

        cursor.Mouse = MouseAt(Screen(new Vector2(700, 300)), leftDown: true);
        Frame();
        cursor.Mouse = MouseAt(Screen(new Vector2(1000, 300)), leftDown: true);
        Frame();

        cursor.X.ShouldBe(800);
        cursor.Y.ShouldBeInRange(300 - 2, 300 + 2);
    }

    [Fact]
    public void GetMouseState_HoverOffTheQuadWithNoPress_IsFarOffTheCanvas()
    {
        ScriptedWorldSpaceCursor cursor = new ScriptedWorldSpaceCursor(_projection);
        FormsUtilities.SetCursor(cursor);

        cursor.Mouse = MouseAt(Screen(new Vector2(1000, 300)), leftDown: false);
        Frame();

        cursor.X.ShouldBeLessThan(-1000);
    }

    [Fact]
    public void GetTouchCollection_TouchOnTheQuad_IsMappedToCanvasPixels()
    {
        ScriptedWorldSpaceCursor cursor = new ScriptedWorldSpaceCursor(_projection);
        FormsUtilities.SetCursor(cursor);
        cursor.Mouse = MouseAt(new Vector2(20, 20), leftDown: false);
        cursor.Touches = new TouchCollection(new[]
        {
            new TouchLocation(1, TouchLocationState.Pressed, Screen(new Vector2(200, 150))),
        });

        Frame();

        cursor.LastInputDevice.ShouldBe(InputDevice.TouchScreen);
        cursor.X.ShouldBeInRange(200 - 2, 200 + 2);
        cursor.Y.ShouldBeInRange(150 - 2, 150 + 2);
    }
}
