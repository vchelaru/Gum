using Gum.Input;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;

namespace MonoGameGumWorldSpaceUi;

/// <summary>
/// Gum's own <see cref="Cursor"/> with its input mapped onto a 3D quad: the mouse and touch positions it
/// reports are pixels on the render target the quad shows. Push, click, drag and Forms events all run
/// unchanged on top of these positions.
/// </summary>
public class WorldSpaceCursor : Cursor
{
    readonly PointerMapper _mouse;
    readonly PointerMapper _touch;

    public WorldSpaceCursor(WorldQuadProjection projection, GameWindow? window) : base(window)
    {
        _mouse = new PointerMapper(projection);
        _touch = new PointerMapper(projection);
    }

    /// <summary>The mouse in screen pixels. Tests override this to script input.</summary>
    protected virtual MouseState ReadScreenMouse() => base.GetMouseState();

    /// <summary>The touch points in screen pixels. Tests override this to script input.</summary>
    protected virtual TouchCollection ReadScreenTouches() => base.GetTouchCollection();

    protected override MouseState GetMouseState()
    {
        MouseState screen = ReadScreenMouse();
        Vector2 canvas = _mouse.ToCanvas(new Vector2(screen.X, screen.Y), screen.LeftButton == ButtonState.Pressed);
        return new MouseState((int)canvas.X, (int)canvas.Y, screen.ScrollWheelValue,
            screen.LeftButton, screen.MiddleButton, screen.RightButton, screen.XButton1, screen.XButton2);
    }

    protected override TouchCollection GetTouchCollection()
    {
        TouchCollection screen = ReadScreenTouches();
        if (screen.Count == 0)
        {
            _touch.ToCanvas(Vector2.Zero, isDown: false);
            return screen;
        }
        // Cursor follows the first touch, so only that one is mapped.
        TouchLocation first = screen[0];
        Vector2 canvas = _touch.ToCanvas(first.Position, isDown: true);
        return new TouchCollection(new[] { new TouchLocation(first.Id, first.State, canvas) });
    }

    /// <summary>
    /// Maps one pointer's screen position to the canvas. While a press that started on the quad is held, a
    /// position off the quad is clamped to its edge, so a drag (a slider thumb, a scroll bar) stops at the
    /// edge instead of jumping off the UI.
    /// </summary>
    sealed class PointerMapper
    {
        // Reported when the pointer is off the quad, so nothing in the UI is under it.
        static readonly Vector2 OffCanvas = new Vector2(-100_000, -100_000);

        readonly WorldQuadProjection _projection;
        bool _wasDown;
        bool _isDraggingFromQuad;

        public PointerMapper(WorldQuadProjection projection) => _projection = projection;

        public Vector2 ToCanvas(Vector2 screen, bool isDown)
        {
            Vector2? canvas = _projection.ScreenToCanvas(screen, clampToEdge: _isDraggingFromQuad);

            if (!isDown)
            {
                _isDraggingFromQuad = false;
            }
            else if (!_wasDown)
            {
                _isDraggingFromQuad = canvas != null;
            }
            _wasDown = isDown;

            return canvas ?? OffCanvas;
        }
    }
}
