---
name: gum-runtime-fonts
description: Gum runtime font loading (MonoGame/KNI) — three loading paths (custom, font-property cache, in-memory generation), lookup cascade, FontCache naming. Triggers: TextRuntime font properties, BitmapFont loading, CustomSetPropertyOnRenderable.UpdateToFontValues, IInMemoryFontCreator.
---

# Runtime Font Loading

Gum renders text using **BitmapFont** — a `.fnt` descriptor file plus one or more `.png` texture atlases. There are three ways to get a BitmapFont onto a TextRuntime, each with different tradeoffs. Path 3 (in-memory generation, typically KernSmith) is the recommended route for new projects; pre-generated `.fnt` files on disk are the older path.

Landmine: a font file path in `Font` (`Fonts/LiberationSans-Regular.ttf`, the new-project default; `BmfcSave.ResolveTtfSourcePath` loads it) is Gum's normal font source, and system font names are discouraged. Never treat a font file path as an edge case or leave it out of a feature.

For crisp text under camera/layer zoom, see `docs/code/files-and-fonts/font-oversampling.md` — `TextRuntime.UseFontOversampling` rebuilds the font automatically once a zoom settles; unrelated to the three loading paths below.

The tool's canvas does not use that path. With the project's `UseFontOversampling` on (and KernSmith stored as the generator, `GumProjectSave.AppliesFontOversampling`), `CanvasZoomFontCache` (`Tool/EditorTabPlugin.Core/Services/`) hands `BitmapFont.DrawTextLineRange` a larger font through `SpriteRenderer.GlyphFontSource`. Layout never sees that font, so a zoom cannot move or rewrap text; keep it that way. These fonts hold only the characters shown at their size, and texts of one face share them across sizes, so never pick one by size alone: check that it has the text's letters.

Landmine: a font is never rebuilt while the zoom is changing. One rebuild costs tens of milliseconds, so rebuilding during a zoom stalls frames. Any gradual resize, zooming in or out, keeps the text's current font for the whole transition, so it never creates a run of "middle" fonts; once the zoom settles it rebuilds once to the settled size, up or down. A Font or FontSize change is not a zoom step: it rebuilds once at the current zoom, even mid-zoom. For a zoom-in whose end is known, build the end size before the zoom starts with the public `RegenerateOversampledFont(endZoom)`. `TextRuntime.UpdateAutomaticFontOversampling(float)` enforces this with a time-based settle (`OversamplingSettleDelay`, read through the `OversamplingClock` test seam); a frame-count settle would rebuild between wheel notches.

## GlobalFontScale is a font size

The normal font is made at `FontSize * GlobalFontScale` (`CustomSetPropertyOnRenderable.GetOrCreateScaledFont`, or `GetOrCreateBakedFont` on raylib). `Text.GlobalFontScaleInFont` says how much of the scale that font holds: all of it, or 1 when no such font was found and it is stretched. Each `[FontSize]` or style run keeps its own on `InlineVariable`. Skia sizes its text by the scale anyway, and FRB1 always stretches.

- Never multiply by `SystemManagers.GlobalFontScale` in text code. A font's metrics take `NominalFontScale`; a length in plain pixels (`LetterSpacing`, shadow offset) takes `PixelScale`. Oversampling starts from `TextRuntime.LayoutFontSize`, or the drawn and measured fonts disagree.
- Changing the static notifies nobody. `UpdateLayout` asks `IGlobalFontScaleText` whether the font is for another scale. A font assigned straight to `BitmapFont`, `Font` or `Typeface` is never replaced.
- In the tool, `FontService` would write the scaled font into the project, so `CanvasScaledFontMaker` makes it in memory, cached under a key that is not the file's.

## Oversampled font failures

What `TextRuntime` remembers matches what the creator said (`_oversampleFailures`). **Throws** (KernSmith, for a family that is not registered or installed): the whole family, reported once. **Returns null**: only that exact font, style and size, reported once, because a creator that serves pre-made sizes can lack one and have others. FontCache (not on raylib) is still checked once per exact font even when the family failed. Assigning `InMemoryFontCreator` clears everything; there is no timer. With no creator, a missing size is silent and FontCache is checked again after a second. Accepted gap: a creator that throws for one size only blocks the family.

## Oversampled font lifetime

Each text's `OversampledFontHold` counts as one user of its shared zoom fonts; the last release disposes them. No element is told that an ancestor was removed or hidden, so `TextRuntime.ReleaseOversampledFontsOfUnshownTexts` checks every hold a few times a second and puts a text that is out of the shown tree and undrawn for a second back on its normal font. "Not drawn lately" alone must never release: draw on demand and cached render targets leave shown text undrawn for minutes, and the release would change the picture and ask for a redraw, forever.

All texts at a settled zoom use fonts of one level, because each level has its own texture and mixed levels cost a draw call per switch. `TextRuntime.GetSettledLevel` decides it once per zoom, so never let one text choose its own size: one that moves less than the threshold has to follow a larger one that moves. At zoom 1 every text uses its normal font. The shared-font key includes the zoom for the same reason.

## Oversampled text positions

While oversampled, a Text draws from the bigger display font but lays out with the pinned native font, and the two fonts' whole-pixel advances add up to different widths. Layout (wrapping, sizing) uses `MeasureString`; a position within a line (caret, selection, click, alignment offset) uses `IFormsText.MeasureDrawnString` or `GetDrawnCharacterAdvance`. Never fit the drawn glyphs to the measured width: the exact inverse raster ratio keeps each atlas pixel on one screen pixel.

Landmine: on MonoGame `IText.FontScale` includes the oversampling shrink. Layout scales a font metric such as `DescenderHeight` by `IWrappedText.WordWrapFontScale` (`GraphicalUiElement.GetScaledDescender`), the scale `WrappedTextHeight` is in.

Everything else about oversampled text is the normal font's: line tops, baseline, shadow offset, outline and run sizes. `Text.ResolveRunFont` maps a normal font to the one drawn, and `BmfcSave.AtSize` scales what is baked into it (the canvas uses it too). Go through those two instead of applying `OversampleCompensationScale` to an effect. This holds at every `FontScale`; a condition on it makes text jump while `FontScale` animates.

## Outlines lie behind all letters

A font with a black outline draws each text twice in one premultiplied blend: every outline in black, then every letter with a vertex alpha of 0, which adds it. Start at `OutlinedLetterQueue` in `BitmapFont.cs` (MonoGame) and `DrawOutlineAndLetters` in raylib's `Text.cs`. `ParsedFontFile.IsOutlineMask` decides which atlases can be split this way; one recolored by hand cannot, and draws each glyph once.

Landmine: a new font creator that bakes an outline has to use the `BitmapFont` constructor with `isOutlineBlack` or call `RaylibFontOutlineRegistry.SetIsOutlineMask`. MonoGame otherwise reads the pages back for every font, and raylib draws outlines over the neighboring letters. Pages are read when they are assigned, never while drawing: on OpenGL ES, `GetData` unbinds the active render target.

## `.fnt` encodings

BMFont defines three encodings for the same data, and `ParsedFontFile` picks a branch off the first character. Gum's tool and KernSmith both emit **text**, so that is the only branch normal users reach. XML requires hand-authoring a file from BMFont's XML export and is read with `System.Xml.Linq`, which works under Native AOT; binary throws outright. Treat gaps confined to the XML or binary branch as near-zero user impact.

## Three Font Loading Paths

### Path 1: Custom Font File (UseCustomFont = true)

User provides a pre-built `.fnt` file directly:
```
textRuntime.UseCustomFont = true;
textRuntime.CustomFontFile = "fonts/MyFont.fnt";
```

- File path resolves relative to `FileManager.RelativeDirectory` (typically `Content/`)
- Loaded via `new BitmapFont(path)`, cached in `LoaderManager`
- If the file doesn't exist, load silently skips — element gets `DefaultBitmapFont`
- No property-to-filename mapping; user controls the exact file

### Path 2: Font Property Cache Lookup (UseCustomFont = false, the default)

Six properties combine into a deterministic filename in `FontCache/`:

| Property | Default | Effect on filename |
|----------|---------|-------------------|
| Font / FontFamily | "Arial" | Base name (spaces → underscores) |
| FontSize | 18 | Base size number |
| OutlineThickness | 0 | `_o{N}` suffix if non-zero |
| UseFontSmoothing | true | `_noSmooth` suffix if false |
| IsItalic | false | `_Italic` suffix if true |
| IsBold | false | `_Bold` suffix if true |

**Naming formula:** `FontCache/Font{size}{name}[_o{N}][_noSmooth][_Italic][_Bold].fnt`

Examples: `FontCache/Font18Arial.fnt`, `FontCache/Font24Times_New_Roman_o1_Bold.fnt`. A font file adds `_ttf` and, in a project at `Version` 6 or later, a path hash after it; see `gum-tool-font-generation`.

`BmfcSave.GetFontCacheFileNameFor()` produces this name. Every property setter on TextRuntime (Font, FontSize, etc.) calls `UpdateToFontValues()`, which regenerates the filename and attempts to load. The load happens at assignment, before layout, because layout measures the text from the loaded font; see "Layout Runs on Every Assignment" in **gum-property-assignment**.

**Key gotcha:** Unless an `IInMemoryFontCreator` or `IRuntimeFontService` is registered, the `.fnt` file must already exist in `FontCache/`. Users often set `FontSize = 24` expecting it to work, but silently get `DefaultBitmapFont` because `Font24Arial.fnt` was never generated. There is no error or warning — the text just renders in the default font. A font that was missing is remembered as unresolvable (`_knownUnresolvableFontKeys` in `GetOrCreateBakedFont`) only while its file is still missing; the mark is dropped when the file appears.

**A missing font must never throw, whatever `MissingFileBehavior` says.** Each font property assignment can create or look up a font, so a combination that does not exist is normal until the last property is set. This is by design: do not file or fix it as a difference from missing textures.

All platforms (MonoGame/KNI/FNA and Raylib) raise `CustomSetPropertyOnRenderable.PropertyAssignmentError` when a wired `InMemoryFontCreator` or `FontService` throws, or when nothing resolves a usable font. Every raise also goes to `Console.Error`; the event itself has no default subscriber (the tool's `EditorTabPluginBase` forwards it to the Output window). Every raise, on every platform, goes through `ElementSaveExtensions.RaisePropertyAssignmentError`, which also catches a subscriber that throws and writes it to `Console.Error`, so a throwing handler never breaks the assignment (`PropertyAssignmentErrorThrowingSubscriberTests`).

A `.fnt` that loads but names a page PNG that is missing or undecodable is a different failure: `BitmapFont.LoadPageTextureOrPlaceholder` swaps in `Sprite.InvalidTexture` (red X) and raises the same event once per page path. A missing `.fnt` is never reported this way; that is the normal "not generated yet" case above.

### Raylib `.fnt` loading

`RaylibGum`'s `ContentLoader.LoadFont` parses every `.fnt` with Gum's `ParsedFontFile`, whether it comes from the `CustomGetStreamFromFile` hook or a loose file; `Raylib.LoadFont` is never called, because it can't see the hook and crashes the process on a `.fnt` it can't parse. A raylib `Font` holds one texture, so a multi-page font's pages are stacked vertically into one texture (`BitmapFontAtlasMerger`, pure and unit-tested) and each glyph's rec Y is shifted by its page's offset. A `.fnt` that fails to parse, or whose page can't be read, raises `PropertyAssignmentError` and yields an empty `Font` (`BaseSize == 0`). Binary `.fnt` is unsupported (see encodings above). `RaylibGum.Tests` needs a GL context: Windows CI supplies it with Mesa, and on macOS it uses the real GPU through the main-thread test host.

### Path 3: In-Memory Font Creation (IInMemoryFontCreator) — New

Generates a `BitmapFont` entirely in memory at runtime — no pre-built `.fnt` files needed. The loading code already checks for this; it slots into the cascade between embedded resources and disk-based generation.

When registered on `CustomSetPropertyOnRenderable.InMemoryFontCreator`, font-property changes (Path 2) automatically create fonts on demand. This eliminates the FontCache pre-population requirement.

## Lookup Cascade

When `UseCustomFont = false` and a font property changes, `UpdateToFontValues` tries these sources in order:

1. **LoaderManager cache** — already-loaded BitmapFont by full path
2. **Embedded resource** — MonoGameGum ships `Font18Arial` (plus Bold/Italic/Bold_Italic variants) as embedded resources; these are the default fonts. Their glyphs live in cells of the embedded V3 `UISpriteSheet.png` (`MonoGameGum/Content/BakedV3Sheet/`), so default-font text and V3 frames share one texture. Those files are generated: after changing the template sheet or a `MonoGameGum/Content/Font18Arial*` page, rerun `Tools/BakeV3FontSheet/BakeV3FontSheet.cs`
3. **IInMemoryFontCreator** — generates BitmapFont in memory, no disk I/O
4. **IRuntimeFontService** — generates `.fnt`/`.png` files on disk, then falls through to step 5 (typically tool-only, not used in game code)
5. **Disk load** — `new BitmapFont(fullPath)` if the file exists
6. **DefaultBitmapFont fallback** — `Text.DefaultBitmapFont` (Font18Arial, set during `SystemManagers` initialization)

The result is cached in `LoaderManager` so subsequent lookups for the same font properties hit step 1.

## Wiring

`SystemManagers` initialization (called by `GumService.Initialize`) sets up the font system:
- Loads embedded Font18Arial as `Text.DefaultBitmapFont`
- Wires `GraphicalUiElement.UpdateFontFromProperties` → `CustomSetPropertyOnRenderable.UpdateToFontValues`

Game code can optionally set `CustomSetPropertyOnRenderable.InMemoryFontCreator` to enable Path 3.

## Key Files

| File | Purpose |
|------|---------|
| `MonoGameGum/GueDeriving/TextRuntime.cs` | User-facing font properties; each setter calls `UpdateToFontValues()` |
| `RenderingLibrary/Graphics/Text.cs` | Renderable; holds `BitmapFont` instance and static `DefaultBitmapFont` |
| `RenderingLibrary/Graphics/Fonts/BitmapFont.cs` | Loads `.fnt` + `.png` textures; stores character metrics |
| `RenderingLibrary/Graphics/Fonts/BmfcSave.cs` | `GetFontCacheFileNameFor()` — deterministic cache filename from properties |
| `Gum/Wireframe/CustomSetPropertyOnRenderable.cs` | `UpdateToFontValues()` — orchestrates the lookup cascade |
| `RenderingLibrary/Graphics/Fonts/IInMemoryFontCreator.cs` | Interface for runtime font generation without disk I/O |
| `RenderingLibrary/Graphics/Fonts/IRuntimeFontService.cs` | Interface for disk-based font generation (typically tool-only) |
| `RenderingLibrary/SystemManagers.cs` | Wires font delegates and loads default embedded font |
