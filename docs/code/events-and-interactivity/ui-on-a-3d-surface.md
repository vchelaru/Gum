# UI on a 3D Surface

Gum UI can be drawn into a render target and shown on a quad in a 3D scene, such as a screen on a wall or a panel that floats in front of the player. A perspective camera bends the quad, so neither [Cursor.TransformMatrix](../gum-code-reference/cursor/transformmatrix.md) nor `HitTestTransformMatrix` can map the mouse onto it, since both are flat 2D transforms.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

Instead, [Cursor.PositionMapper](../gum-code-reference/cursor/positionmapper.md) maps the mouse or touch position each frame. The mapper casts a ray from the camera through the pointer, finds where the ray hits the quad, and returns that point in render-target pixels, or null when the ray misses. Push, click, drag, hover and every Forms event then work as usual. `PositionMapper` works the same way on every runtime; only the ray cast and the quad drawing are specific to your engine.

The code below comes from the MonoGame [sample](https://github.com/vchelaru/Gum/tree/main/Samples/MonoGameGumWorldSpaceUi). Its `WorldQuadProjection` class holds the camera, the quad's placement and size, and the render target's size. `ScreenToCanvas(Vector2 screen, bool clampToEdge)` returns the render-target pixel under a screen point, or null when the ray misses the quad. `MapCursorPosition` wraps it for the cursor:

```csharp
// Class scope
bool _pushStartedOnQuad;

public Vector2? MapCursorPosition(Vector2 screen, Gum.Input.Cursor cursor)
{
    bool clamp = cursor.PrimaryDown && !cursor.PrimaryPush && _pushStartedOnQuad;
    Vector2? canvas = ScreenToCanvas(screen, clampToEdge: clamp);
    if (cursor.PrimaryPush)
    {
        _pushStartedOnQuad = canvas != null;
    }
    return canvas;
}
```

While a press that started on the quad is held, the hit is clamped to the quad's edge, so a slider thumb dragged off the quad stops at the edge instead of leaving the UI.

The game creates the projection, sets the mapper, and makes Gum's canvas the size of the render target:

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
GumUI.Cursor.PositionMapper = screen => Projection.MapCursorPosition(screen, GumUI.Cursor);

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
