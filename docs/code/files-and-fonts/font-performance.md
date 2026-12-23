# Font Performance

## Introduction

Fonts are unusual in a Gum UI: they can be the cheapest thing on screen (a few labels with a small Latin atlas) or the most expensive (a CJK atlas getting generated for the first time on a mobile device). This page describes where the costs live so you can decide which to spend.

This page is qualitative on purpose. Actual numbers depend on character set, platform, GPU, and how your game uses text — measure on your target hardware rather than trusting a number from a doc.

## Where the Costs Live

There are three costs to think about:

1. **Atlas generation cost (CPU)** — the one-time work of rasterizing glyphs into a texture. Applies to KernSmith whenever a new `(font, size, style)` combination is first needed at runtime.
2. **Atlas memory cost (VRAM and RAM).** Each atlas page is a texture. More pages means more texture memory.
3. **Draw call cost (GPU)** — text and non-text alternation on the same screen costs one draw call per alternation. The default orderer draws in visual tree order without grouping by texture; the opt-in [Batch Key Grouped Orderer](../performance-and-optimization/batchkeygroupedorderer.md) groups draws by texture.

The next sections cover each in turn.

## Atlas Generation Cost (KernSmith)

KernSmith rasterizes every glyph in the requested character set into an atlas. The cost scales with the number of glyphs.

* **Small charsets (Latin, Cyrillic, Greek, and similar).** Generation is fast enough that most projects can absorb it during normal play without a perceptible hitch.
* **Large charsets (CJK — Chinese, Japanese Kanji, Korean Hangul).** Generation can be slow enough that the player sees a frame hitch, sometimes a full pause. Plan to do this work behind a loading screen.

The rule of thumb: if your charset is "everything in this language", treat each new `(font, size, style)` combination as expensive. See [Font Preloading](font-preloading.md) for moving that cost off the gameplay path.

[Automatic Glyph Growth](font-automatic-growth.md) is a different, cheaper cost: adding one new character updates the live texture's atlas in a small sub-rectangle, not a full regenerate. Only a texture reallocation (the atlas outgrowing its current page size) approaches full-regenerate cost.

## Batching Font Property Changes

Every font-related setter on a `TextRuntime` (`Font`, `FontSize`, `IsBold`, `IsItalic`, `OutlineThickness`, `UseFontSmoothing`) creates the font for the new combination immediately when it runs. Setting four of these in a row rasterizes four fonts, and three of them are immediately thrown away. With a small Latin charset this is hard to notice. With a CJK charset on KernSmith it can be a multi-second hit per setter.

On MonoGame, KNI, and FNA the thrown-away fonts also cost atlas space. Their glyphs stay in the shared atlas until the game exits, because the shared atlas never frees space. Setting the same combination again later reuses those glyphs.

Attachment state does not change this. A freshly-constructed `TextRuntime` that has not been added to any parent still creates a font on every font-property setter. There is no "construct first, attach later" pattern that avoids the cost.

The way to avoid this waste is to set `GraphicalUiElement.IsAllLayoutSuspended` to `true` before changing font properties, then clear it and trigger a single layout pass:

```csharp
GraphicalUiElement.IsAllLayoutSuspended = true;

textRuntime.Font = "MyFont";
textRuntime.FontSize = 32;
textRuntime.IsBold = true;

GraphicalUiElement.IsAllLayoutSuspended = false;
textRuntime.UpdateLayout();
```

While the flag is set, the font-property setters mark the element as needing a font refresh but skip creating the font. When layout resumes, the font is created once instead of once per setter.

Calling `SuspendLayout()` on the text (or an element above it with `recursive: true`) defers font creation the same way, and `ResumeLayout()` creates the font once.

This same flag also reduces general layout call counts. See [Measuring Layout Calls](../performance-and-optimization/measuring-layout-calls.md) for that side of the story.

## Atlas Memory Cost

On MonoGame, KNI, and FNA, KernSmith packs every `(font, size, style, outline, smoothing)` combination into one shared atlas. Its first page grows up to 4096x4096, then more 4096x4096 pages are added. Glyphs stay in the atlas until the game exits, including glyphs of fonts no text uses anymore. Fonts built for a zoom level by [font oversampling](font-oversampling.md) are the exception: each zoom level has its own atlas, which is freed when no text uses any of its fonts.

{% hint style="info" %}
The shared atlas is available in January 2027, or now if building Gum from source.
{% endhint %}

Memory cost scales with two things:

* **Atlas page dimensions** — usually a power-of-two square.
* **Number of pages** — a charset that doesn't fit on one page spills onto additional pages.

Small charsets tend to fit on a single page. Each `(font, size, style)` combination rasterizes its own copy of every glyph it uses, so a large charset such as CJK used at several sizes adds up quickly: budget for `sizes × styles` copies of the charset.

For a game with many text sizes and styles, consider whether you actually need all of them. A handful of distinct sizes (small/medium/large) often looks better than a long ladder of subtly different sizes and uses a fraction of the memory.

## Draw Call Cost

Gum renders text in its own atlas and UI art in its own atlas (or atlases). When the renderer encounters a different texture than the last draw, it has to start a new draw call.

This matters most for **text-interleaved lists**: a long list where each row alternates a background image with a text label costs roughly one draw call per row alternation. On desktop this is rarely a problem. On mobile or web it can be.

On MonoGame, KNI, and FNA, the default font (Arial 18 in regular, bold, italic, and bold italic) is part of the sprite sheet the code-only Forms controls use, so text in that font and the default control art draw from one texture.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

Workarounds you can apply today:

* **Group draws by texture.** The default orderer follows the visual tree, so rows alternate textures; the opt-in [Batch Key Grouped Orderer](../performance-and-optimization/batchkeygroupedorderer.md) draws all backgrounds together and all text together.
* **Pack glyphs into your UI sprite sheet.** On MonoGame, KNI, and FNA, KernSmith can write glyphs into a free region of your sprite sheet, so text and art draw from one texture. See [The Shared Glyph Atlas](font-strategies.md#the-shared-glyph-atlas).
* **Use fewer distinct fonts on the same screen.** A small number of atlases batches better than many.
* **Accept the cost on text-heavy screens.** Loading screens, dialogue boxes, and menus tend not to be frame-budget-critical.

## Cost by Strategy

A quick reference of which costs apply to which [font strategy](font-strategies.md):

| Cost | Dynamic KernSmith | Custom Font File | Direct BitmapFont | Build-Time FontCache |
|---|---|---|---|---|
| Atlas generation (CPU) | Yes | No | No | No |
| Atlas memory (VRAM) | Yes | Yes | Yes | Yes |
| Draw call alternation | Yes | Yes | Yes | Yes |

## Related Pages

* [Font Preloading](font-preloading.md) — move generation cost off the gameplay path.
* [Fonts on Web](fonts-web.md) — for web targets the bandwidth/CPU tradeoff is different.
* [Font Strategies](font-strategies.md) — what each strategy actually does.
* [Automatic Glyph Growth](font-automatic-growth.md) — adding characters to a live font without a full regenerate.
