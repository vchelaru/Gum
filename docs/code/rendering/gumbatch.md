# GumBatch

{% hint style="info" %}
`GumBatch` is available on MonoGame, KNI, FNA, and [SkiaSharp-based runtimes](../about/runtimes.md). It is not available on raylib.
{% endhint %}

### Introduction

GumBatch is an object which supports _immediate mode_ rendering, similar to MonoGame's SpriteBatch. GumBatch can support rendering text with DrawString as well as any IRenderableIpso.

For information on getting your project set up to use GumBatch, including how to wire up KernSmith so you do not need to ship any `.fnt` files, see the [Setup for GumBatch](../getting-started/setup/setup-for-gumbatch.md) page.

{% hint style="info" %}
GumBatch draws only what you pass it. In some cases controls may create additional controls on the popup layer, such as ComboBox and Tooltip. If your UI includes these controls, you may need to also draw your popup layers, as shown in the following code:

```csharp
// Draw
Core.GumBatch.Begin();
Core.GumBatch.Draw(YourCustomObjects);
// Now draw the popup root so popups show up
Core.GumBatch.Draw(GumUI.PopupRoot);
Core.GumBatch.End();
```
{% endhint %}

### Relationship with the Camera

GumBatch draws through the same `Camera` as the rest of Gum, the one at `GumUI.Renderer.Camera`. It does **not** ignore the camera: the camera's `Zoom`, `Position` (`X` and `Y`), and `CameraCenterOnScreen` all apply to everything you draw between `Begin` and `End`. So if you zoom the camera to handle a window resize (see [Resolution and Resizing the Game Window](../layout/resizing-the-game-window.md)), your GumBatch output zooms along with the rest of your UI.

`Begin` also refreshes the camera's client dimensions from the current `GraphicsDevice.Viewport` on every call, so GumBatch always matches the live viewport size.

On SkiaSharp runtimes, `Begin` does not change the camera size. The size comes from the width and height you pass to `GumUI.Initialize` and `GumUI.HandleResize`.

`Begin` accepts an optional transform: `Begin(Matrix)`. This matrix **composes on top of** the camera transform rather than replacing it. The effective transform is your matrix multiplied with the camera's view.

On SkiaSharp runtimes, the matrix is an `SKMatrix`:

```csharp
// Draw
gumBatch.Begin(SKMatrix.CreateScale(2, 2));
```

{% hint style="warning" %}
Because the matrix composes on top of the camera, setting `Camera.Zoom` to a non-default value **and** passing a scaling matrix to `Begin(Matrix)` applies the scale twice. Drive scaling from a single source: either leave the matrix off and use `Camera.Zoom`, or pass a matrix and keep `Camera.Zoom` at `1`.
{% endhint %}

### Batching Multiple Draw Calls: Deferred Mode

`Begin` takes an optional `GumBatchDrawMode`, mirroring MonoGame's own `SpriteSortMode.Immediate`/`Deferred` distinction:

```csharp
// Draw
Core.GumBatch.Begin(mode: RenderingLibrary.Graphics.Renderer.GumBatchDrawMode.Deferred);
Core.GumBatch.Draw(cardOne);
Core.GumBatch.Draw(cardTwo);
Core.GumBatch.End();
```

`Immediate` is the default and matches every example on this page: each `Draw` call submits right away, in call order. `Deferred` instead collects every `Draw` call made before the matching `End` and, at `End`, sorts them by `Z` (same stable sort a `Layer` uses for its own top-level renderables) and runs them through the active `Renderer.SiblingOrdering`. This lets separate `Draw` calls batch together, for example under [BatchKeyGroupedOrderer](../performance-and-optimization/batchkeygroupedorderer.md), which they otherwise can't since each `Immediate` call is its own isolated submission. Reach for `Deferred` when you draw many small pieces of content through separate `Draw` calls (for example, one call per game entity) and want them to batch as if they were siblings under one parent.

{% hint style="warning" %}
`Deferred` only reorders Gum's own `Draw` calls relative to each other. It does not change when raw draws issued directly on `gumBatch.SpriteBatch` submit (see [Mixing with SpriteBatch](#mixing-with-spritebatch) below) - those still submit immediately, at their own call site. So a raw `SpriteBatch` draw interleaved with `Deferred` `Draw` calls no longer shares a predictable position with them in the final paint order, since Gum's own draws are pushed to the end of the cycle.
{% endhint %}

### Rendering TextRuntimes

The most flexible way to draw text with GumBatch is to create a `TextRuntime`. TextRuntimes support all of Gum's layout rules (wrapping, alignment, rotation, sizing) and integrate with Gum's font system so you can set `Font` and `FontSize` directly and let KernSmith create the atlas on demand.

The following code shows how to create a `TextRuntime` and render it using GumBatch:

```csharp
// Class scope
TextRuntime textRuntime;

protected override void Initialize()
{
    // This assumes CustomSetPropertyOnRenderable.InMemoryFontCreator
    // has already been assigned to a KernSmithFontCreator. See the
    // Setup for GumBatch page.
    textRuntime = new TextRuntime();
    textRuntime.Font = "Arial";
    textRuntime.FontSize = 16;
    textRuntime.Text =
        "I am an immediate mode TextRuntime. I am really long text which will wrap within the bounds of the TextRuntime";
    textRuntime.X = 0;
    textRuntime.XUnits = Gum.Converters.GeneralUnitType.PixelsFromMiddle;
    textRuntime.XOrigin = HorizontalAlignment.Center;

    textRuntime.Y = 0;
    textRuntime.YUnits = Gum.Converters.GeneralUnitType.PixelsFromMiddle;
    textRuntime.YOrigin = VerticalAlignment.Center;

    textRuntime.HorizontalAlignment = HorizontalAlignment.Center;
    textRuntime.VerticalAlignment = VerticalAlignment.Center;

    textRuntime.Width = 300;
    textRuntime.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
    textRuntime.Height = 0;
    textRuntime.HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;

    textRuntime.Rotation = 90;
}

protected override void Draw(GameTime gameTime)
{
    gumBatch.Begin();
    gumBatch.Draw(textRuntime);
    gumBatch.End();
}
```

<figure><img src="../../.gitbook/assets/image (66).png" alt=""><figcaption><p>Rendering a TextRuntime in immediate mode with GumBatch</p></figcaption></figure>

If you would rather load a specific `.fnt` file instead of using KernSmith, set `UseCustomFont = true` and assign `CustomFontFile` to the path of the `.fnt` file. See [Custom Font File](../files-and-fonts/font-strategies.md#custom-font-file) for details.

### Rendering Strings

GumBatch can also render strings directly via `DrawString`. This is a lower-level API than `TextRuntime` (it does not support layout, wrapping, or rotation) but the call shape matches `SpriteBatch.DrawString` and is convenient for quick HUD-style text.

On SkiaSharp runtimes, `DrawString` takes a font name and size instead of a `BitmapFont`, and an `SKPoint` and `SKColor` for the position and color. You do not need KernSmith or a `BitmapFont`:

```csharp
// Draw
gumBatch.DrawString("Arial", 18, "I am at X=100, Y=200", new SKPoint(100, 200), SKColors.White);
```

On MonoGame, KNI, and FNA, `DrawString` takes a `BitmapFont`. The recommended way to obtain one is to ask KernSmith for it directly:

```csharp
// Class scope
BitmapFont font;

protected override void Initialize()
{
    // After CustomSetPropertyOnRenderable.InMemoryFontCreator has been
    // assigned (see Setup for GumBatch), you can ask it for a BitmapFont
    // at any font/size combination, with no files on disk:
    font = CustomSetPropertyOnRenderable.InMemoryFontCreator
        .TryCreateFont(new BmfcSave
        {
            FontName = "Arial",
            FontSize = 18,
        });
}
```

The following code renders a string at X = 100, Y = 200:

```csharp
// Draw
gumBatch.Begin();
gumBatch.DrawString(
    font,
    "I am at X=100, Y=200",
    new Vector2(100, 200),
    Color.White);
gumBatch.End();
```

<figure><img src="../../.gitbook/assets/image (63).png" alt=""><figcaption><p>A single text object rendered using DrawString</p></figcaption></figure>

Multiple strings can be rendered between `Begin` and `End` calls:

```csharp
// Draw
gumBatch.Begin();
for(int i = 0; i < 10; i++)
{
    gumBatch.DrawString(
        font,
        $"This is string {i}",
        new Vector2(0, 20*i),
        Color.White);

}
gumBatch.End();
```

<figure><img src="../../.gitbook/assets/image (64).png" alt=""><figcaption><p>Multiple DrawString calls between Begin and End</p></figcaption></figure>

DrawString can accept newlines and color the text:

```csharp
// Draw
gumBatch.Begin();
gumBatch.DrawString(
    font,
    $"This string contains\nnewlines which result in\nthe text rendering over multiple lines",
    new Vector2(20, 20),
    Color.Purple);
gumBatch.End();
```

<figure><img src="../../.gitbook/assets/image (65).png" alt=""><figcaption><p>Colored text with newlines</p></figcaption></figure>

If you would rather load a pre-built `.fnt` file instead of generating with KernSmith, you can construct a `BitmapFont` directly:

```csharp
// Initialize
font = new BitmapFont("Fonts/Font18Caladea.fnt", SystemManagers.Default);
```

This is useful when you have a hand-tuned font atlas (for example one produced by the Gum tool's FontCache or by an external tool such as bmfont). See [File Loading](../files-and-fonts/file-loading.md) for the file resolution rules.

### Rendering Parent/Child Hierarchy

GumBatch.Draw renders any argument renderable object. If the object has children, then the Draw call performs a hierarchical draw, respecting the parent/child relationship to control draw order.

For example, the following code creates a parent ColoredRectangleRuntime and a child TextRuntime:

Since the Draw call is only called on the Parent, then only the Parent reference is kept at class scope:

```csharp
// Class scope
ColoredRectangleRuntime buttonRectangle;

protected override void Initialize()
{
    // It's possible to create a runtime object...
    buttonRectangle = new ColoredRectangleRuntime();
    buttonRectangle.Width = 128;
    buttonRectangle.Height = 32;
    buttonRectangle.Color = Color.DarkBlue;
    buttonRectangle.X = 0;
    buttonRectangle.Y = 100;
    // ... and add children to it:
    var buttonText = new TextRuntime();
    buttonText.Text = "Button text";
    buttonText.X = 0;
    buttonText.Y = 0;
    buttonText.Width = 0;
    buttonText.Height = 0;
    buttonText.XUnits = Gum.Converters.GeneralUnitType.PixelsFromMiddle;
    buttonText.YUnits = Gum.Converters.GeneralUnitType.PixelsFromMiddle;
    buttonText.XOrigin = HorizontalAlignment.Center;
    buttonText.YOrigin = VerticalAlignment.Center;
    buttonText.HorizontalAlignment = HorizontalAlignment.Center;
    buttonText.VerticalAlignment = VerticalAlignment.Center;
    buttonText.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToParent;
    buttonText.HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToParent;
    buttonRectangle.Children.Add(buttonText);
}

protected override void Draw(GameTime gameTime)
{
    // The draw call is only performed on the buttonRectangle - the children
    // (buttonText) are drawn automatically:
    gumBatch.Begin();
    gumBatch.Draw(buttonRectangle);
    gumBatch.End();
}
```

<figure><img src="../../.gitbook/assets/ButtonTextOverBlueButton.png" alt=""><figcaption><p>buttonRectangle drawn with its child buttonText</p></figcaption></figure>

### Mixing with SpriteBatch

GumBatch wraps an internal `SpriteBatch` and exposes it through the `SpriteBatch` property. This lets you issue your own SpriteBatch draw calls between `GumBatch.Begin` and `GumBatch.End` without managing a second batch. Both your draws and Gum's draws land in the same batch, so they share sort order, blend state, and transform matrix.

This is useful when you want to draw a few of your own textures alongside Gum's immediate-mode output without paying for two Begin/End pairs.

```csharp
// Draw
gumBatch.Begin();

// Your own SpriteBatch draw, sharing the batch Gum is using:
gumBatch.SpriteBatch.Draw(
    myTexture,
    new Vector2(50, 50),
    Color.White);

// Gum draws into the same batch:
gumBatch.Draw(someGumObject);

gumBatch.End();
```

The underlying `SpriteBatch` instance is stable for the lifetime of the GumBatch. Gum may mutate its state (clip regions, blend, transform) but never swaps the instance, so it is safe to cache the reference if you want.

{% hint style="warning" %}
You are sharing a batch with Gum, so any state you change on the SpriteBatch directly (e.g. by calling `End` and re-issuing `Begin` with different parameters) will affect subsequent Gum draws. If you need independent state, use your own separate SpriteBatch instead.
{% endhint %}

### RenderTargets

GumBatch can be used to render Gum objects on RenderTarget2Ds, just like regular SpriteBatch calls.

The following code shows how to render on a RenderTarget:

```csharp
// Draw
// Assuming MyRenderTarget is a valid render target:
GraphicsDevice.SetRenderTarget(MyRenderTarget);
gumBatch.Begin();
gumBatch.Draw(SomeGumObject);
gumBatch.End();

// now set the render target to null to draw it to screen:
GraphicsDevice.SetRenderTarget(null);
spriteBatch.Draw(MyRenderTarget, new Vector2(0, 0), Color.White);
```

On SkiaSharp runtimes, pass the canvas you want to draw on to `Begin`. GumBatch draws onto that canvas until `End`, then goes back to the canvas it used before:

```csharp
// Draw
gumBatch.Begin(offscreenSurface.Canvas);
gumBatch.Draw(SomeGumObject);
gumBatch.End();
```

{% hint style="info" %}
Content drawn to a render target this way is not interactive by default, because the cursor is measured in window pixels while the content was drawn, and then scaled or offset, into the render target. To keep it clickable, map the cursor back into render-target space with [`HitTestTransformMatrix`](../events-and-interactivity/mouse-and-touch-screen-cursor.md#several-coordinate-spaces-at-once-hittesttransformmatrix).
{% endhint %}

{% hint style="warning" %}
A container only ever drawn through `GumBatch` (never `AddToRoot`) has no `EffectiveManagers`, which breaks Forms controls that depend on it — most notably a `Menu`/`ComboBox` popup, which opens but never closes on an outside click. Call `container.AttachManagersOnly(SystemManagers.Default)` once after creating it so this works correctly.
{% endhint %}

For a runnable example, see the `RenderTarget` screen in the Gum immediate-mode sample. It draws a scaled, offset render target alongside a full-screen UI drawn at 1:1, both interactive in the same frame:

{% embed url="https://github.com/vchelaru/Gum/tree/main/Samples/MonoGameGumImmediateMode" %}

If you are rendering multiple translucent objects onto the render target, see [Render Targets](render-targets.md) for the `BlendState` needed to accumulate alpha correctly (the default `BlendState` can "remove" alpha from the render target when new instances are drawn on top of existing content). That page also covers the equivalent raylib pattern.

### IsRenderTarget Containers

GumBatch does not draw the children of a container with `IsRenderTarget` set to true by itself. Without an extra call, the container draws empty. Call `PreRenderRoots` each frame with the objects you are about to draw, before `Begin`:

```csharp
// Class scope
System.Collections.Generic.List<IRenderableIpso> roots = new();

// Initialize
roots.Add(panel); // panel has IsRenderTarget = true, or contains a container that does

// Draw
GumUI.Renderer.PreRenderRoots(roots);
gumBatch.Begin();
gumBatch.Draw(panel);
gumBatch.End();
```

`PreRenderRoots` must not be called between `Begin` and `End`.

### Performance diagnostics

`Begin`/`Draw`/`End` supports the same draw-call diagnostics as `GumUI.Draw()`. Reading `SystemManagers.Default.Renderer.GetDrawStateSummary()` or `RenderStateChangeStatistics.DrawCallCount` after an `End` call reports the cost for that frame, including across multiple `Begin`/`End` cycles run in the same frame (for example one per camera, plus a screen-level overlay pass). See [Measuring Draw Calls](../performance-and-optimization/lastframedrawstates.md#immediate-mode-gumbatch-callers) for the full detail on when these reset and what to do if your host never calls `SystemManagers.Activity`/`GumUI.Update`.
