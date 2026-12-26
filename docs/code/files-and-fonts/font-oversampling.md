# Font Oversampling

## Introduction

When the camera or a layer zooms in, text is scaled up along with everything else. The font was drawn at its normal `FontSize`, so the letters end up soft or blocky next to art that is drawn at full size. Font oversampling fixes this. While the view is zoomed in, Gum builds the font again at a larger size, then draws the letters smaller so they fit. The text takes up the same space in your layout, but it is made of more pixels, so the edges stay sharp. While the view is zoomed out, Gum builds a smaller font the same way, so the letters are drawn at their real size instead of shrunk from a bigger font.

{% hint style="info" %}
Font oversampling is a preview feature. It first shipped in the `2026.8.18.1-preview.1` packages. You can also use it by building Gum from source.
{% endhint %}

{% hint style="info" %}
Works on MonoGame, KNI, FNA, and Raylib. [SkiaSharp-based runtimes](../about/runtimes.md) do not need it, since SkiaSharp draws text at whatever size it is asked for, so the text stays sharp when you zoom.
{% endhint %}

## Enabling Oversampling

You need two things:

1. Turn on the flag: `TextRuntime.UseFontOversampling = true`. This is one `static` switch for the whole game, not a property on each text. If you want blocky text in a pixel art game, leave it off.
2. Give Gum a way to get the larger fonts: either build them while the game runs, or build them ahead of time.

**Build them while the game runs.** Reference a KernSmith package, see [Dynamic KernSmith Generation](font-strategies.md#dynamic-kernsmith-generation). This works for any zoom.

```csharp
// Initialize
TextRuntime.UseFontOversampling = true;
```

**Build them ahead of time (MonoGame/KNI/FNA).** With no creator set, or when the creator cannot build the font, Gum looks for the larger size in your project's `FontCache` folder, using the same file name any font of that size has. A text with `FontSize` 12 that is drawn at 2x needs `Font24...fnt`, and at 3x it needs `Font36...fnt`. The outline, the shadow blur and the size of a `[FontSize]` run are multiplied by the zoom too, so at 2x an outline of 1 and a blur of 2 need `Font24..._o2_ds4.fnt`. No code is needed beyond the flag.

```csharp
// Initialize
TextRuntime.UseFontOversampling = true;
```

If a size is not in `FontCache`, that text keeps its normal font and is drawn larger, as if oversampling were off. With no creator set, nothing is reported. Because only the sizes you built are used, oversample from a camera with a few known zoom levels. Gum asks for an exact size (`FontSize` times `GlobalFontScale` times zoom, smaller when the zoom is below 1), so a zoom that lands between your sizes is not served; the font at the nearest size is not substituted. [gumcli fonts](../../cli/fonts.md) builds the larger sizes with its `--font` and `--size` options. To put these sizes in a `.gumpkg` bundle, see [Fonts No Element Uses](../../cli/pack.md#fonts-no-element-uses). Raylib does not read the `FontCache` for oversampling and needs `IRaylibFontCreator`.

{% hint style="info" %}
Bundling these sizes with `gumcli pack` is available in January 2027, or now if building Gum from source.
{% endhint %}

A Gum project that uses the KernSmith font generator can turn on the flag for you, with its **Use font oversampling** setting. See [Fonts](../../gum-tool/fonts.md#use-font-oversampling). A value set in code wins over the project's.

{% hint style="info" %}
The project setting is available in January 2027, or now if building Gum from source.
{% endhint %}

After that it runs on its own. Each frame, every text you can see checks the zoom of the `Layer` it sits on. Building a font takes long enough to drop frames, so a text never builds one while the zoom is changing. During a zoom in or out it keeps drawing from the font it already has, and once the zoom has held still for a quarter of a second it builds its font once at the new size. Changing `Font` or `FontSize` builds the font right away, even during a zoom. You do not need to write any code that runs each frame.

{% hint style="info" %}
**As of January 2027:** oversampling waits for the zoom to stop changing before it builds a font. Before this, it built a new font on every frame of a zoom. Available in January 2027, or now if building Gum from source.
{% endhint %}

Gum frees the fonts of a zoom level once no text uses them, so zooming back to that level builds them again. A text that you hide or remove stops using its fonts after about a second. When you show it again, it is sharp the first time it draws.

{% hint style="info" %}
Freeing the fonts of hidden and removed texts, and of texts back at their normal font, is available in January 2027, or now if building Gum from source.
{% endhint %}

Two kinds of text keep their normal font: text with a custom `.fnt` file, which exists at one size only, and text with no `Font`.

The layer matters here. A layer with `LayerCameraSettings.IsInScreenSpace = true`, which is how most HUDs are set up, keeps its own `Zoom` (1 by default) no matter where the camera goes. Text on that layer never builds a new font, which is right, because it never looks zoomed. Only text on a layer that follows the camera zoom is oversampled. See [Layer, LayerCameraSettings](../gum-code-reference/layer.md#layercamerasettings).

## FontSize, GlobalFontScale and FontScale

`GlobalFontScale` works like a font size, with oversampling on or off. A text with `FontSize` 20 at a `GlobalFontScale` of 1.5 is the same as a text with `FontSize` 30: same wrapping, same size, and just as sharp. Texts pick up a new `GlobalFontScale` the next time they are laid out.

This needs a font of that size, from a creator or from `FontCache`. Text without one, such as text with a custom `.fnt` file, stretches its normal font instead.

{% hint style="info" %}
**As of January 2027:** `GlobalFontScale` picks a font of the scaled size. Before this, it stretched the normal font. Available in January 2027, or now if building Gum from source.
{% endhint %}

Gum builds the oversampled font from `FontSize`, `GlobalFontScale` and the zoom. `FontScale` is not part of that size, so changing `FontScale` never builds a new font, and the text draws its font `FontScale` times larger. Text that should stay sharp sets `FontSize`. Animated text (popups, bounces, scale-ins) sets `FontSize` to the largest size the animation reaches and animates `FontScale` at or below 1.

{% hint style="info" %}
**As of January 2027:** oversampling leaves out `FontScale` and builds fonts smaller than `FontSize` when zoomed out. Before this, the size included `FontScale` and never went below `FontSize`. Available in January 2027, or now if building Gum from source.
{% endhint %}

## Manual Control

`RegenerateOversampledFont(oversampleRatio)` builds the font again at a size you pick, such as during a cut scene that zooms without touching `Camera.Zoom`. Gum builds the font at `FontSize` times `GlobalFontScale` times the ratio, so passing the zoom keeps each pixel of the font on one pixel of the screen when `FontScale` is 1. Inline `[FontScale]` runs still look enlarged, because a text has only one font size. It returns `false` and does nothing if `UseFontOversampling` is off, if `oversampleRatio` is zero or less, or if nothing can supply that size: no creator is set (Raylib), or the creator could not build it and `FontCache` has no font of that size (MonoGame/KNI/FNA).

When you know where a zoom-in will end, such as an animated zoom to a fixed level, call `RegenerateOversampledFont` with the end zoom before the zoom starts. The text then draws from the end-size font for the whole zoom, and has nothing left to build when it settles.

Once the zoom settles, the automatic path builds fonts only if the size of at least one text moved by `TextRuntime.OversamplingRegenerateThresholdPixels` (1 pixel by default) or more from the font it has. Then every text at that zoom gets a new font.

With a creator that can add glyphs to a font, such as KernSmith's, oversampled text bakes only the characters it shows, at `FontSize` times `GlobalFontScale` (used to measure) and at the zoomed size (used to draw). Other characters in the font's ranges are added the first time a text shows them. This keeps startup from rasterizing every character in the ranges twice. Characters outside the ranges are still missing.

{% hint style="info" %}
**As of January 2027:** oversampled fonts bake only the characters their texts show. Before this, both fonts baked every character in the ranges. Available in January 2027, or now if building Gum from source.
{% endhint %}

## Writing Your Own Creator

How your creator fails tells Gum how much is missing:

* Return `null` when you do not have that size or style. Gum still asks for the others.
* Throw when you cannot find the font at all. Gum does not ask for that font again at any size.

Return a new font from every call, even for a size you returned before, because Gum disposes a zoomed font when no text uses it any more.

After a `null` or a throw, Gum looks in `FontCache` for the exact size (MonoGame/KNI/FNA). Gum reports a throw once, and a `null` once for each size it cannot find in `FontCache` either, through `CustomSetPropertyOnRenderable.PropertyAssignmentError`. To make Gum ask again, assign `CustomSetPropertyOnRenderable.InMemoryFontCreator` again.

{% hint style="info" %}
**As of January 2027:** a `null` skips only that size and is reported. Before this, one `null` turned oversampling off for every size of the font, and Gum reported nothing. Available in January 2027, or now if building Gum from source.
{% endhint %}

## System Fonts vs. Registered `.ttf`

On MonoGame, KNI, and FNA, text keeps the same size while its font is built again at other sizes, whether `Font` is a font name like `"Arial"` or a `.ttf` file. On Raylib, `Font` (or `CustomFontFile`) has to point at a real `.ttf` file for that; with a font name, the width and the line breaks may shift a little each time the font is built. See [Font Strategies, System Fonts vs Registered Fonts](font-strategies.md#system-fonts-vs-registered-fonts) to learn how to register a `.ttf`.

{% hint style="info" %}
The MonoGame, KNI, and FNA behavior is available in January 2027, or now if building Gum from source.
{% endhint %}

## Limitation: `[FontSize]`/`[IsBold]`/`[IsItalic]`/`[OutlineThickness]` BBCode Runs on Raylib

On Raylib, oversampling builds the base font of a `TextRuntime` again. Runs that only scale that font, meaning runs with no tag or with a `[FontScale=...]` tag, come out at the right size, the same as on MonoGame, KNI, and FNA. Runs that ask for a different font, meaning `[FontSize=...]`, `[IsBold=...]`, `[IsItalic=...]`, and `[OutlineThickness=...]`, keep their own size and are not oversampled. Changing them would upset the line height and baseline math they already rely on. MonoGame, KNI, and FNA do not have this limit, and oversampling works with every kind of run there.

## Try It

Drag the **Zoom** slider to zoom the camera. The text sharpens once the slider stops moving, because it is oversampled. Turn off **Oversampling** to see how the same text looks without it. The font (`std/DroidSans.ttf`) ships with XnaFiddle, so there is nothing to upload. This sample is MonoGame-only, since it uses `Content.RootDirectory` and the MonoGame `KernSmithFontCreator`.

```csharp
using Gum;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.GueDeriving;
using Gum.Wireframe;
using KernSmith.Gum;
using RenderingLibrary;

// Class scope
TextRuntime previewText;
Label zoomLabel;
Slider zoomSlider;
CheckBox oversampleCheck;

// Initialize
KernSmithFontCreator.RegisterFont("Droid Sans",
    System.IO.Path.Combine(Content.RootDirectory, "std/DroidSans.ttf"));

TextRuntime.UseFontOversampling = true;

previewText = new TextRuntime();
previewText.Font = "Droid Sans";
previewText.FontSize = 48;
previewText.Text = "Crisp under zoom";
previewText.AddToRoot();
previewText.Anchor(Gum.Wireframe.Anchor.Center);

oversampleCheck = new CheckBox();
oversampleCheck.Text = "Oversampling";
oversampleCheck.Width = 200;
oversampleCheck.IsChecked = true;
oversampleCheck.X = 8;
oversampleCheck.Y = 8;
oversampleCheck.AddToRoot();
oversampleCheck.Checked += (_, _) => TextRuntime.UseFontOversampling = true;
oversampleCheck.Unchecked += (_, _) => TextRuntime.UseFontOversampling = false;

zoomLabel = new Label();
zoomLabel.Text = "Zoom: 1.0x";
zoomLabel.Width = 200;
zoomLabel.X = 8;
zoomLabel.Y = 40;
zoomLabel.AddToRoot();

zoomSlider = new Slider();
zoomSlider.Minimum = 1;
zoomSlider.Maximum = 4;
zoomSlider.Value = 1;
zoomSlider.Width = 200;
zoomSlider.X = 8;
zoomSlider.Y = 70;
zoomSlider.AddToRoot();
zoomSlider.ValueChanged += (_, _) =>
{
    GumUI.SystemManagers.Renderer.Camera.Zoom = (float)zoomSlider.Value;
    zoomLabel.Text = $"Zoom: {zoomSlider.Value:0.0}x";
};

// Update
GumUI.Update(gameTime);

// Draw
GumUI.Draw();
```

[Try on XnaFiddle.NET](https://xnafiddle.net/#code=H4sIAAAAAAAACp1WbW_aMBD-zq-w0D4EDXl0q7SpVSdtQa3QhloBfdm-TCYcYDWxke2U0qn_fefECSZ1tmr5gnv3-O65N19zzcWKjKWQFyyDizw77eSFCI_0XKpMvxDQWAqjZBrQDGHJ8tTccJ2zVNObDxXEc0AvchiC4g8o9y3ccgVLhZhK-A2UmGbcrF8IqMdzAmKB1sTqO58rpna1R54oqeXS0DvB6Lk1vJXq_rTT2eTzlCckSZnWxJI6IifFb-d3h-B3odhmzRM9hAeewJgJtgJFVk56WmLybArK6u3xekTOPnuyKg_ozIJn8GgmuTA8A7JRaBW2VlRa-s7mkJInKbPiVAqnKcegCml5LMXxGpL7r_KRyAdQmmWbFAqR8-MCK0KKeoWojMh-FX9yRgRsw0FGZs11r_Rlv5Eey1wDlpPPU8CbRuVYHqt6di6VNJAYWBSUFFIlD5IvyEhww1nKn-AFkSJf1ANYp31y2Do3GB-XAjsI6dRX41wbzAiYKyU3oMzuUpTlZ0gPTY4hk2p3ju0ZK2BGKnJW37WfDbxuIg8WHWajTyZMG2yqJ1BfWXKPLujUzGcY_Gy3AS9BIWN0Aitur1tZ1B0qm48pE7rbPyAz3SEoo6NLesWwpWOZzbmAyA4XCEMnUpohjkSCJnd90tVm8a6wZU1RY5bdnp8ar8fotQbr-7JqEjsOVe3qC14jupbwTERejB4Qp1xYtB9UO3CK-UPw8acwxHnuxorrDclF1fAtFr8sFjNpk9LG7YtI1raU_lPihDTGjILy89WYIJeCasB8Hw1kzdtPb7cdfssXZo3494NBO2iki18cI3_GQsg7RHxqV__4uzqYxCaoovL2jES_-uRXzz5ur-2vNqPXWIj_MrvE18Dv2_qldCUrzn44NaCu1E-UnJAjOnjshmDBCu3VjYzvFTbXx8ErB2k-0LuHvaRe_tHkXkrpmAue5RlCj8J69uj0x0H9DUtzaL3dGrPTB4J2Ghv1x_ClYHc1KcVrJlaNNqjB-y2x3xTlO-k2lMbX1b4UaC3G-VaM2uIipWiZSmZ6TW97HsHWeON643fz3smADp79dnn2Cjln2m6b_YZ71Uq83iyYgchu55n9T2DlDuH96NA1aM-k8B5W_4PBULHtK_wf7EIap8AUbqXUPqNSCczzFtci5sjjVHIu7DeZFsIXPJ87fwBk4c0ZeQoAAA)

{% hint style="info" %}
A browser cannot run FreeType, KernSmith's default backend, so KernSmith uses `StbTrueType` there. The fiddle passes it to `new KernSmithFontCreator(GraphicsDevice, KernSmith.RasterizerBackend.StbTrueType)` directly. See [Backend Selection](advanced-font-effects.md#backend-selection-freetype-vs-stbtruetype).
{% endhint %}

## Related Pages

* [Font Strategies](font-strategies.md): building fonts with KernSmith and registering `.ttf` files.
* [Automatic Glyph Growth](font-automatic-growth.md): adding characters to a live font that weren't baked in ahead of time.
* [Camera](../gum-code-reference/camera.md): zooming the camera.
* [Layer](../gum-code-reference/layer.md): `LayerCameraSettings` and screen space layers.
