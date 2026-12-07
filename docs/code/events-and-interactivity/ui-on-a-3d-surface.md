# UI on a 3D Surface

Gum UI can be drawn into a `RenderTarget2D` and shown on a quad in a 3D scene, such as a screen on a wall or a panel that floats in front of the player. This page is MonoGame-only. A perspective camera bends the quad, so neither [Cursor.TransformMatrix](../gum-code-reference/cursor/transformmatrix.md) nor `HitTestTransformMatrix` can map the mouse onto it, since both are flat 2D transforms.

Instead, a subclass of Gum's `Cursor` replaces where its input comes from. Each frame it casts a ray from the camera through the mouse, finds where the ray hits the quad, and reports that point in render-target pixels. Push, click, drag, hover and every Forms event then work as usual. This keeps all of `Cursor`'s own logic, which a [custom ICursor](mouse-and-touch-screen-cursor.md#disabling-the-cursor-globally) would have to rewrite.

```csharp
public class WorldSpaceCursor : Gum.Input.Cursor
{
    // Returns the render-target pixel under a screen point, or null when the ray misses the quad.
    public System.Func<Microsoft.Xna.Framework.Vector2, Microsoft.Xna.Framework.Vector2?> ScreenToCanvas;

    public WorldSpaceCursor(Microsoft.Xna.Framework.GameWindow window) : base(window) { }

    protected override Microsoft.Xna.Framework.Input.MouseState GetMouseState()
    {
        var screen = base.GetMouseState();
        // A miss reports a point far off the canvas, so nothing is under the cursor.
        var canvas = ScreenToCanvas(new Microsoft.Xna.Framework.Vector2(screen.X, screen.Y))
            ?? new Microsoft.Xna.Framework.Vector2(-100_000, -100_000);
        return new Microsoft.Xna.Framework.Input.MouseState((int)canvas.X, (int)canvas.Y,
            screen.ScrollWheelValue, screen.LeftButton, screen.MiddleButton, screen.RightButton,
            screen.XButton1, screen.XButton2);
    }
}
```

Install the cursor and make Gum's canvas the size of the render target:

```csharp
// Initialize
GumUI.CanvasWidth = renderTarget.Width;
GumUI.CanvasHeight = renderTarget.Height;
Gum.Forms.FormsUtilities.SetCursor(new WorldSpaceCursor(Window) { ScreenToCanvas = ScreenToCanvas });

// Draw
GraphicsDevice.SetRenderTarget(renderTarget);
GraphicsDevice.Clear(Microsoft.Xna.Framework.Color.Transparent);
GumUI.Draw();
GraphicsDevice.SetRenderTarget(null);
// ...draw the quad with renderTarget as its texture...
```

`ScreenToCanvas` unprojects the mouse into a ray with `Viewport.Unproject`, moves the ray into the quad's own space, and intersects it with the quad's plane. The sample's `WorldQuadProjection` class does this in about 30 lines.

Two details make the cursor feel right:

* **Touch** goes through `GetTouchCollection`, which a subclass overrides the same way to map each touch position.
* **Dragging off the quad** would jump the cursor to the far-off miss point. The sample clamps the hit to the quad's edge while a press that started on the quad is held, so a slider thumb stops at the edge instead.

The complete sample, with a moving quad, a `Button` and a `Slider`:

{% embed url="https://github.com/vchelaru/Gum/tree/main/Samples/MonoGameGumWorldSpaceUi" %}
