---
name: gum-drawn-bounds
description: Where a Gum element actually draws versus its layout box. Triggers: deciding whether content fits inside a clip, skipping a scissor, culling, overlap tests for batching, drop shadows, strokes, glyph overhang, children placed outside their parent, OffscreenCullMarginInPixels, IDrawnBoundsRenderable.
---

# Drawn Bounds vs Layout Bounds

**Layout bounds never prove where something draws.** Drop shadows, blur, strokes, glyph overhang and children placed outside their parent all draw past the box, at any depth of the subtree.

A containment decision (cull, skip a scissor, reorder past an overlap) needs one of two things:

- **A deep query of drawn extents:** `IDrawnBoundsRenderable.TryGetLocalDrawnBounds` (`RenderingLibrary/Graphics/IRenderableIpso.cs`). A renderable without it, or returning false, counts as unbounded. `BatchKeyGroupedOrderer` works this way.
- **The margin contract:** the renderer instance property `OffscreenCullMarginInPixels` (MonoGame, raylib and Skia renderers, default 0), carried into the orderers by the internal `ClipBoundsSource.OffscreenCullMarginInPixels`, promises every subtree draws within its box plus the margin. Because the promise is hierarchical, checking direct children is enough. The off-screen cull and the scissor skip in `HierarchicalOrderer.AppendRenderables` (#8673) rely on it.

A fixed padding chosen by the code ("15px should cover shadows") is a stated assumption, not proof; tie it to the contract or say so.

Prefer one concentrated check at the decision point (a clip container, the walk that already computes bounds) over cached per-element state or new interface members, which every element pays for every frame.
