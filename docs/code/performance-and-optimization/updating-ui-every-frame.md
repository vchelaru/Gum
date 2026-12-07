# Updating UI Every Frame

## Introduction

A debug overlay or a HUD that shows live values changes its text every frame. Most of these changes are cheap, but some make Gum lay out far more of the UI than the label you changed, and some add draw calls or allocations every frame. This page shows how to keep those frames cheap.

{% hint style="info" %}
The numbers on this page come from one 100-row debug panel (about 540 visuals) measured on a desktop PC. They show the size of each effect, and they change between Gum versions. Measure your own UI with [UpdateLayoutCallCount](measuring-layout-calls.md) and [Measuring Draw Calls](lastframedrawstates.md).
{% endhint %}

## Change Text Only When the Value Changes

```csharp
// Class scope
int lastShownFps = -1;

// Update
int fps = (int)Math.Round(1 / gameTime.ElapsedGameTime.TotalSeconds);
if (fps != lastShownFps)
{
    lastShownFps = fps;
    fpsLabel.Text = $"FPS {fps}";
}
```

Formatting a string allocates memory every time, even when the label already shows that text. Comparing the value first skips both the string and the text update on frames where nothing changed.

Rounding helps the comparison skip more frames: show whole numbers or one decimal place rather than every digit. Values that change on almost every frame, such as frame time or memory use, can refresh 4 to 10 times per second instead of every frame.

A `Label` whose text has many lines separated by `\n` creates a new string for each line that changed whenever its text changes. Splitting it into one `Label` per line avoids those strings, but each `Label` adds about 13 KB of memory plus its own layout and drawing, so split only when separate lines change independently and a measurement shows a gain.

## Let Gum Lay Out Only What Changed

When a property such as `Text` or `Width` changes, Gum lays out that element and whatever its size affects, such as a parent sized by its children, and moves the elements after it in a stack. Everything else keeps its last layout. In the measured panel, one label changing to a value of a different width took 4 layout calls.

Calling `UpdateLayout` yourself lays out the element and everything in it, whether it changed or not, so do not call it every frame.

## Give Changing Values a Fixed Width

```csharp
// Initialize
Label valueLabel = new();
valueLabel.Visual.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
valueLabel.Visual.Width = 80;
row.AddChild(valueLabel);
```

By default a `Label` is as wide as its text. A value whose width changes, such as `99` becoming `100`, resizes the label, and inside a `StackPanel` that moves every element after it. Values with the same number of digits can still differ by a pixel, because of kerning or because a minus sign or decimal point appears.

A fixed width keeps the label the same size, so a new value lays out only that label. In the measured panel, 20 value changes took about 0.6 milliseconds when the labels resized and 0.07 milliseconds with fixed widths. Pick a width that fits the longest value, because text that does not fit wraps to a new line and changes the label's height.

## Batch Changes That Resize Elements

```csharp
// Update
bool fpsChanged = fps != lastShownFps;
bool enemiesChanged = enemyCount != lastShownEnemyCount;

if (fpsChanged || enemiesChanged)
{
    GumUI.SuspendLayout();

    if (fpsChanged)
    {
        lastShownFps = fps;
        fpsLabel.Text = $"FPS {fps}";
    }
    if (enemiesChanged)
    {
        lastShownEnemyCount = enemyCount;
        enemyLabel.Text = $"Enemies {enemyCount}";
    }

    GumUI.ResumeLayout();
}
```

`GumUI.SuspendLayout()` stops all layout, and the changes made until `GumUI.ResumeLayout()` only record which elements need it. `ResumeLayout` then lays out just those elements, parents first, so each change is laid out once. Elements that did not change are laid out only when a changed element's layout reaches them, for example the elements after a resized label in a stack. In the measured panel, 20 changes that resized labels took about 0.7 milliseconds on their own and 0.14 milliseconds inside the pair.

The pair stops layout for all UI, not only the panel, so call `ResumeLayout` in the same frame and keep only the changes between the two calls.

{% hint style="info" %}
**Shipping after December 2026:** `GumService.SuspendLayout` and `ResumeLayout` ship in the first release after December 5, 2026, or now if building Gum from source. Before this, use the `SuspendLayout(recursive: true)` pair on one visual described below.
{% endhint %}

`SuspendLayout(recursive: true)` and `ResumeLayout(recursive: true)` on one visual, such as `debugPanel.Visual`, also batch changes, but resuming lays out most of the panel (544 layout calls in the measured panel for those 20 changes), so the same 20 changes still took about 0.7 milliseconds. That pair also ends the suspension of every element in the panel, including elements that other code suspended on purpose. Prefer `GumUI.SuspendLayout()` and `GumUI.ResumeLayout()`, and keep the `if` around either pair so frames without changes skip it.

Setting `GraphicalUiElement.IsAllLayoutSuspended` and then calling `UpdateLayout` on the panel is not a replacement for the pair. `UpdateLayout` lays out every element in the panel, whether it changed or not, which was 497 layout calls per frame in the measured panel even when no size changed. That approach suits building new UI, as [IsAllLayoutSuspended](../gum-code-reference/graphicaluielement/isalllayoutsuspended.md#what-the-final-updatelayout-costs) describes.

## Set Font Properties Once

```csharp
// Initialize
Label titleLabel = new();
titleLabel.AddToRoot();
var titleText = (Gum.GueDeriving.TextRuntime)titleLabel.TextComponent;
titleText.FontSize = 24;
titleText.IsBold = true;
```

Each assignment to `Font`, `FontSize`, `IsBold` or another font property makes Gum find the font again, even when the new value is the same as the old one. In one measurement, each such assignment took about 30 microseconds and allocated about 2 KB. Set font properties when you create the text, or only when the value actually changes, never every frame. [Font Performance](../files-and-fonts/font-performance.md#batching-font-property-changes) shows how to change several of them at once.

## Keep UI Art and Text on One Texture

Gum draws in the order of the visual tree, and each switch to another texture starts a new draw call. The default Forms visuals and their default font draw from one texture, so the measured panel drew in 1 draw call. Adding labels that use a second font page, or a `NineSlice` that uses a different image, means switching textures at each of those elements: 100 labels on a second font page raised the panel to 201 draw calls, and nine-slices from a separate sprite sheet raised it to 109.

To keep the count low:

* Use as few fonts and font sizes as you can, and put your own UI images in one sprite sheet.
* Use [Measuring Draw Calls](lastframedrawstates.md) to find which elements switch textures.
* Try the [Batch Key Grouped Orderer](batchkeygroupedorderer.md), which groups draws by texture while keeping overlapping elements in the right order.

## Reporting Performance Problems

When you report a performance problem, include the Gum versions your game uses. The Gum assemblies can each have a different version, and a game that builds Gum from source or from a fork can differ from any release.

```csharp
using System.Reflection;
using Gum;
using Gum.Wireframe;

// Initialize
static string VersionOf(Assembly assembly) =>
    assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
    ?? assembly.GetName().Version?.ToString()
    ?? "unknown";

System.Diagnostics.Debug.WriteLine($"GumCommon: {VersionOf(typeof(GraphicalUiElement).Assembly)}");
System.Diagnostics.Debug.WriteLine($"Gum runtime: {VersionOf(typeof(GumService).Assembly)}");
System.Diagnostics.Debug.WriteLine($"Framework: {VersionOf(typeof(Microsoft.Xna.Framework.Game).Assembly)}");
```

Also include the platform, the resolution, a description of the UI (roughly how many controls, and which ones change every frame), and how long `GumUI.Update` and `GumUI.Draw` take in a typical frame.
