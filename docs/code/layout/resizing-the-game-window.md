# Resolution and Resizing the Game Window

This page covers how Gum reacts to the game window's resolution and how to handle window resizes.

## One-Line Resize Helpers

`GumService` provides two enable-once methods that handle the most common resize patterns automatically. Call once at startup, right after `Initialize` — `GumService.Update` then polls the window size each frame and re-applies the fit whenever it changes, so no resize-handler boilerplate is required.

### Zoom To Window

`EnableZoomToWindow` keeps the canvas at its initial size and scales everything up or down so the window always shows the same content. The window size at the first call is treated as the 1:1 reference; resizing the window zooms proportionally.

```csharp
// Initialize
GumUI.EnableZoomToWindow();
```

### Expand To Window

`EnableExpandToWindow` resizes the canvas to match the window pixel-for-pixel so authored UI gets more (or less) space rather than scaling.

```csharp
// Initialize
GumUI.EnableExpandToWindow();
```

Calling either method replaces any previously enabled policy, so flipping at runtime, for example from a settings menu, is a single method call.

### `defaultZoom`

Both methods accept an optional `defaultZoom` multiplier applied at the reference resolution. With `defaultZoom: 2f`, `EnableZoomToWindow` renders everything at 2× the authored size when the window is at the reference resolution and continues scaling proportionally as the window resizes:

```csharp
// Initialize
GumUI.EnableZoomToWindow(defaultZoom: 2f);
```

The same parameter works for `EnableExpandToWindow` — useful if you author UI at a smaller virtual resolution and want it drawn larger:

```csharp
// Initialize
GumUI.EnableExpandToWindow(defaultZoom: 2f);
```

### `WindowZoomMode`

`EnableZoomToWindow` also accepts a `WindowZoomMode` enum that controls which window axis drives the zoom factor. The dominant axis fully fills the window; the other axis gets extra space or is cropped depending on the window's aspect ratio relative to the reference.

The default is `HeightDominant` (window height drives the zoom):

```csharp
// Initialize
GumUI.EnableZoomToWindow(WindowZoomMode.HeightDominant);
```

Pass `WidthDominant` to drive the zoom from window width instead:

```csharp
// Initialize
GumUI.EnableZoomToWindow(WindowZoomMode.WidthDominant);
```

Both parameters can be combined:

```csharp
// Initialize
GumUI.EnableZoomToWindow(WindowZoomMode.WidthDominant, defaultZoom: 1.5f);
```

### Viewport Adapters

On MonoGame, KNI and FNA both helpers fit Gum to `GraphicsDevice.Viewport`, so a viewport adapter that letterboxes or pillarboxes the window, such as MonoGame.Extended's `BoxingViewportAdapter`, keeps Gum inside the box. Call `Reset()` on the adapter before `EnableZoomToWindow`, because Gum treats the viewport at its first fit as zoom 1.0 and the adapter does not box the viewport until `Reset()` or its first resize:

```csharp
// Initialize
var adapter = new BoxingViewportAdapter(Window, GraphicsDevice, 800, 480);
// EnableZoomToWindow treats the viewport size at the first fit as zoom 1.0.
// The adapter boxes the viewport only after Reset() or its first resize, so call Reset() first.
adapter.Reset();
GumUI.EnableZoomToWindow();
```

Gum reads the viewport when `GumUI.Update` runs. A split-screen game that leaves one pane's viewport set at the end of `Draw` gets Gum sized to that pane, so set the viewport to the area Gum should fill before calling `Update`.

### High-DPI Displays

Gum measures its canvas in the pixels your game renders. On a high-DPI display, such as a Retina Mac or Windows at 150%, a game that renders at the display's full resolution shows Gum's UI smaller than on a standard display. Passing the display's scale as `defaultZoom` to `EnableExpandToWindow` keeps the UI the same size on every display. Your windowing library reports the scale, and it can change when the window moves to another display, so check it every frame before `Update`:

```csharp
// Class scope
float displayScale;

// Update
float currentScale = 1.5f; // the window's display scale, from your windowing library
if (currentScale != displayScale)
{
    displayScale = currentScale;
    GumUI.EnableExpandToWindow(defaultZoom: displayScale);
}
GumUI.Update(gameTime);
```

### What Happens Without the Helpers

If you don't call either method, Gum does not zoom when the window resizes. On MonoGame, KNI, FNA and raylib the canvas also stays at its initial size and authored UI keeps its original layout. The objects in the following animation are properly docked to the corners and center as indicated by the displayed text:

<figure><img src="../../.gitbook/assets/20_06 44 11.gif" alt=""><figcaption></figcaption></figure>

This is sometimes the behavior you want (e.g. if you draw Gum to a `RenderTarget2D` and scale that yourself). For most games, however, you'll want one of the helpers above.

## Setting the Initial Resolution

On MonoGame, Gum uses `GraphicsDevice.Viewport` by default to set its internal resolution on initialization. This value can be assigned in the Game's constructor by assigning `_graphics.PreferredBackBufferWidth` and `_graphics.PreferredBackBufferHeight`. Most likely your game is already doing this to set the initial Window size. The following shows an example game with Gum:

<pre class="language-csharp"><code class="lang-csharp">public class Game1 : Game
{
    GraphicsDeviceManager _graphics;

    GumService GumUI => GumService.Default;

    public Game1()
    {
        _graphics = new GraphicsDeviceManager(this);
        Content.RootDirectory = "Content";
        IsMouseVisible = true;
    
<strong>        // This sets the initial size:
</strong><strong>        // If not explicitly set, then size values
</strong><strong>        // default to 800x480 on desktop platforms
</strong><strong>        _graphics.PreferredBackBufferWidth = 800;
</strong><strong>        _graphics.PreferredBackBufferHeight = 600;
</strong>    }

    protected override void Initialize()
    {
<strong>        // Internally this will initialize using the viewport values
</strong><strong>        GumUI.Initialize(this);
</strong>        ...
</code></pre>

Keep in mind that the `Preferred` properties are not guaranteed, and MonoGame can choose to use different values internally. For example, if MonoGame runs on a Mac with UI scaling, then the actual resolution may not match the preferred values. The one-line helpers above handle this automatically because they re-read `GraphicsDevice.Viewport` every frame; if you write your own resize handler, read `GraphicsDevice.Viewport` rather than trusting `Preferred*`.

## Custom Resize Handling

If the helpers above don't fit your case — for example you want a zoom multiplier that varies non-linearly with window size, or you want to cap zoom at a maximum factor — you can subscribe to MonoGame's `Window.ClientSizeChanged` event yourself and write the fit math you need. The helpers are built on top of this same pattern.

### Manual Expand (No Zoom)

The Screen contains a Container which is sized to the entire screen with a small border around the edges. The Container has a ColoredRectangle which fills the entire Container. Each Text object is docked as indicated by its displayed string.

The following code shows how to handle a resize:

<pre class="language-csharp"><code class="lang-csharp">protected override void Initialize()
{
    // other initialization goes here:
    
    // This allows you to resize:
    Window.AllowUserResizing = true;
    // This event is raised whenever a resize occurs, allowing
    // us to perform custom logic on a resize
<strong>    Window.ClientSizeChanged += HandleClientSizeChanged;
</strong>}

<strong>private void HandleClientSizeChanged(object sender, EventArgs e)
</strong><strong>{
</strong><strong>    GumUI.CanvasWidth = _graphics.GraphicsDevice.Viewport.Width;
</strong><strong>    GumUI.CanvasHeight = _graphics.GraphicsDevice.Viewport.Height;
</strong><strong>}
</strong></code></pre>

You don't need to call `Root.UpdateLayout()` from a resize handler — `GumService.Update` picks up the new canvas size on the next frame and lays out automatically. Only call it explicitly if your game logic needs the new layout *immediately* during the same frame (e.g. you're about to read computed positions before the next `Update`).

<figure><img src="../../.gitbook/assets/20_07 01 46.gif" alt=""><figcaption><p>Resizing the window resulting in Gum layout updates</p></figcaption></figure>

### Manual Zoom

You may want to zoom your game rather than provide more visible space to the user when resizing. In this case you need to decide whether to use width or height when deciding how much to zoom your game. For this example we will use height since some users may have monitors with differing aspect ratios.

To properly zoom we need to store the original size in a variable in the Game class so that we can use it to determine the zoom level. The following code is a modified version of the code above with additional logic and variables added to handle zooming:

```csharp
protected override void Initialize()
{
    // other initialization goes here:
    
    // This allows you to resize:
    Window.AllowUserResizing = true;
    // This event is raised whenever a resize occurs, allowing
    // us to perform custom logic on a resize
    Window.ClientSizeChanged += HandleClientSizeChanged;

    // store off the original height so we can use it for zooming
    originalHeight = _graphics.GraphicsDevice.Viewport.Height;
}

private void HandleClientSizeChanged(object sender, EventArgs e)
{
    float zoom = _graphics.GraphicsDevice.Viewport.Height / (float)originalHeight;
    
    GumUI.Renderer.Camera.Zoom = zoom;

    GumUI.CanvasWidth = _graphics.GraphicsDevice.Viewport.Width/zoom;
    GumUI.CanvasHeight = _graphics.GraphicsDevice.Viewport.Height/zoom;
}
```

As with the expand example, `Root.UpdateLayout()` is only needed if your game logic depends on the new layout in the same frame as the resize.

<figure><img src="../../.gitbook/assets/20_07 03 01.gif" alt=""><figcaption><p>Gum responding to resizes by zooming and adjusting canvas sizes</p></figcaption></figure>

{% hint style="info" %}
`Renderer.Camera.Zoom` also affects immediate-mode drawing with GumBatch, since GumBatch renders through the same camera. See [Relationship with the Camera](../rendering/gumbatch.md#relationship-with-the-camera).
{% endhint %}

### Silk.NET

`GumUI.Initialize(window)` subscribes to the window's resize event. At the next `Update`, Gum recreates its SkiaSharp surface at the new framebuffer size, calls `HandleResize`, and lays out again, so elements using relative units (`RelativeToParent`, `Dock(Fill)`, etc.) reposition automatically. There is nothing to wire up in your game loop.

Gum applies the resize in `Update` and not inside the event because dragging a window border runs a nested "live resize" message loop, where the GL context is not safe to touch.

If your app sets a screen's `Width`/`Height` in pixels, for example a loaded `.gumj` screen sized once at startup, those values do **not** track the canvas on their own. Use `RelativeToParent` units instead:

```csharp
// Initialize
screen.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToParent;
screen.Width = 0;
screen.HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToParent;
screen.Height = 0;
```

For a complete working example, see the Gum Silk.NET sample:

{% embed url="https://github.com/vchelaru/Gum/tree/main/Samples/SilkNetGum" %}

## RenderTargets, Scaling, and Offsets

Gum can be drawn to a RenderTarget2D which can then be drawn with a SpriteBatch. By using a RenderTarget2D, the entire contents of Gum can be scaled, offset, and even rotated. This type of offset can break interaction unless the Cursor is adjusted in response to these changes by setting its `TransformMatrix`. For more information see the [Cursor TransformMatrix page](../gum-code-reference/cursor/transformmatrix.md).

## FrameworkElement PopupRoot and ModalRoot

The FrameworkElement object has two InteractiveGues: PopupRoot and ModalRoot. These are typically created automatically by GumService but can be assigned manually. In either case, the size of these two containers is automatically managed by GumService in its Update call so you do not need to update these manually.
