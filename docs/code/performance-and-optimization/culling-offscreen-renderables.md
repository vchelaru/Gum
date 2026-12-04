# Culling Off-Screen Renderables

## Introduction

When content lives inside a clipping container — such as a `ListBox`, `ScrollViewer`, or any element with `ClipsChildren` set to `true` — items scrolled out of view are still walked and drawn every frame. The clip region only hides them *visually*; each off-screen item still costs a draw call, and can introduce render-state breaks (see [Measuring Draw Calls](lastframedrawstates.md)).

To avoid that wasted work, Gum skips drawing any renderable that falls entirely outside the active clip region, along with all of its children. For a long list this can remove most of the per-frame draw cost, since only the handful of visible items are drawn.

## How It Works

* The cull only happens when a clip region is active. Content that is not inside a `ClipsChildren` container is never culled.
* A renderable whose bounds fall completely outside the clip region is skipped, and Gum does not walk into its children either — so an off-screen list item and everything inside it cost nothing to draw.
* The renderer's `OffscreenCullMarginInPixels` widens the clip region before the test (see [Drawn Bounds and the Cull Margin](#drawn-bounds-and-the-cull-margin)).

Layout and visual state still run for off-screen content, so an item that scrolls back into view is already correct — only the drawing is skipped.

## Bounds Clip Mode

A clipping `ContainerRuntime` whose `ClipMode` is `ClipMode.Bounds` draws only the children that fit fully inside it and hides the rest instead of cutting them at its edge. Gum does not restart the batch when it enters or leaves such a container. Content that must show partially at the edge, such as text in a `TextBox`, needs the default, `ClipMode.Scissor`.

```csharp
// Initialize
ContainerRuntime container = new();
container.ClipsChildren = true;
container.ClipMode = RenderingLibrary.ClipMode.Bounds;
```

{% hint style="info" %}
`ClipMode` is available in January 2027, or now if building Gum from source.
{% endhint %}

## Drawn Bounds and the Cull Margin

An element's layout bounds are the box Gum positions and sizes. What it draws can reach past that box: a drop shadow, a blur, a thick stroke, a glyph that overhangs its letter, or a child placed outside its parent. `OffscreenCullMarginInPixels` on the renderer says how far, in screen pixels, any element's drawing may reach past its own box. The default, 0, means everything draws inside its box.

```csharp
// Initialize
GumUI.Renderer.OffscreenCullMarginInPixels = 15;
```

Gum uses the margin in two places:

* **The cull** skips an element only when its box sits farther outside the clip region than the margin.
* **The scissor:** a container with `ClipMode.Scissor` whose visible children all sit at least the margin inside its edges cuts nothing, so Gum draws it without a scissor that frame. Each skipped scissor saves the batch restarts on entering and leaving the container. With a margin above 0, the container must also draw nothing itself, as a plain `ContainerRuntime` does.

The margin applies at every level of the tree, so Gum checks only the direct children of a clip container. A grandchild that draws past its parent's box by more than the margin breaks this rule.

Content that draws past its box by more than the margin shows one of two problems:

* It draws outside a clip container instead of being cut at its edge, because Gum skipped that container's scissor.
* It disappears near the edge of a clip container while part of it should still show, because the cull skipped it.

Raising `OffscreenCullMarginInPixels` to the largest distance your content draws past its box fixes both.

A `ClipMode.Bounds` container has no scissor to skip. Gum keeps the scissor of every container nested inside a `ClipMode.Bounds` container, and of every container while [BatchKeyGroupedOrderer](batchkeygroupedorderer.md) is the orderer.

{% hint style="info" %}
`OffscreenCullMarginInPixels` is available in January 2027, or now if building Gum from source. Before then the margin was a fixed 15 pixels. Setting it to 15, as shown above, keeps that behavior.
{% endhint %}

## Disabling the Cull

The cull is on by default. You can turn it off globally:

```csharp
// Initialize
RenderingLibrary.Graphics.Renderer.CullOffscreenWhenClipped = false;
```

Set it back to `true` to re-enable. The setting applies to the whole renderer, so set it once during initialization.

## When to Disable It

The cull decides what to skip from each renderable's *own* bounds. That is correct for self-contained content, but a renderable can intentionally draw outside its own bounds, for example:

* A child positioned outside a non-clipping parent's bounds (deliberate overflow).
* A large glow or shadow that extends well beyond the margin.

In those cases an item sitting just past the edge of a scrolled region could be culled even though part of it should still be visible. Raise `OffscreenCullMarginInPixels` first (see [Drawn Bounds and the Cull Margin](#drawn-bounds-and-the-cull-margin)). If content still disappears at the edge of a clipped area, either set `CullOffscreenWhenClipped` to `false`, or give the overflowing content a parent that clips it so its footprint stays within its bounds.

{% hint style="info" %}
Setting `CullOffscreenWhenClipped` to `false` is a diagnostic step, not a long-term fix. If disabling it changes what's visible in your project, please [report it](https://github.com/vchelaru/Gum/issues) so the underlying cull bounds can be fixed.
{% endhint %}

Use [Measuring Draw Calls](lastframedrawstates.md) to confirm the reduction in draw states with the cull on versus off.
