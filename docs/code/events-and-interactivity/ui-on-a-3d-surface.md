# UI on a 3D Surface

Gum UI can be drawn into a `RenderTarget2D` and shown on a quad in a 3D scene, such as a screen on a wall or a panel that floats in front of the player. This page is MonoGame-only. A perspective camera bends the quad, so neither [Cursor.TransformMatrix](../gum-code-reference/cursor/transformmatrix.md) nor `HitTestTransformMatrix` can map the mouse onto it, since both are flat 2D transforms.

{% hint style="info" %}
Available in Gum November 2026 and later.
{% endhint %}

Instead, a subclass of Gum's `Cursor` replaces where its input comes from. Each frame it casts a ray from the camera through the mouse, finds where the ray hits the quad, and reports that point in render-target pixels. Push, click, drag, hover and every Forms event then work as usual. This keeps all of `Cursor`'s own logic, which a [custom ICursor](mouse-and-touch-screen-cursor.md#disabling-the-cursor-globally) would have to rewrite.

The code below comes from the [sample](https://github.com/vchelaru/Gum/tree/main/Samples/MonoGameGumWorldSpaceUi), which has two classes to copy:

* `WorldQuadProjection` holds the camera, the quad's placement and size, and the render target's size. Its `ScreenToCanvas(Vector2 screen, bool clampToEdge)` returns the render-target pixel under a screen point, or null when the ray misses the quad.
* `WorldSpaceCursor` is the `Cursor` subclass. Its `GetMouseState` override reports the mapped position:

```csharp
protected override MouseState GetMouseState()
{
    MouseState screen = ReadScreenMouse();
    Vector2 canvas = _mouse.ToCanvas(new Vector2(screen.X, screen.Y), screen.LeftButton == ButtonState.Pressed);
    return new MouseState((int)canvas.X, (int)canvas.Y, screen.ScrollWheelValue,
        screen.LeftButton, screen.MiddleButton, screen.RightButton, screen.XButton1, screen.XButton2);
}
```

`_mouse.ToCanvas` calls `ScreenToCanvas` and returns a point far off the canvas on a miss, so nothing is under the cursor. While a press that started on the quad is held, it clamps the hit to the quad's edge, so a slider thumb dragged off the quad stops at the edge instead of jumping. `GetTouchCollection` is overridden the same way and maps the first touch, which is the one `Cursor` follows.

The game creates the projection, installs the cursor, and makes Gum's canvas the size of the render target:

```csharp
// Class scope
protected readonly WorldQuadProjection Projection = new WorldQuadProjection
{
    QuadSize = new Vector2(4, 3),
    CanvasSize = new Vector2(CanvasWidth, CanvasHeight),
    View = Matrix.CreateLookAt(new Vector3(0, 0.6f, 5f), Vector3.Zero, Vector3.Up),
};

// Initialize
GumUI.CanvasWidth = CanvasWidth;
GumUI.CanvasHeight = CanvasHeight;
FormsUtilities.SetCursor(new WorldSpaceCursor(Projection, Window));

// Update
Projection.QuadWorld = Matrix.CreateRotationX(-0.3f) * Matrix.CreateRotationY(sway);
Projection.Viewport = GraphicsDevice.Viewport;
Projection.Projection = Matrix.CreatePerspectiveFieldOfView(
    MathHelper.ToRadians(50), GraphicsDevice.Viewport.AspectRatio, 0.1f, 100f);

GumUI.Update(gameTime);

// Draw
GraphicsDevice.SetRenderTarget(_uiTarget);
GraphicsDevice.Clear(Color.Transparent);
GumUI.Draw();
GraphicsDevice.SetRenderTarget(null);
// ...draw Projection.CreateQuadVertices() with a BasicEffect whose Texture is _uiTarget...
```

The quad must be drawn with the same matrices the projection uses, and `Projection` must be updated before `GumUI.Update` so the cursor follows a moving quad.

{% embed url="https://github.com/vchelaru/Gum/tree/main/Samples/MonoGameGumWorldSpaceUi" %}
