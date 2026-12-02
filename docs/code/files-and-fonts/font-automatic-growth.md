# Automatic Glyph Growth

## Introduction

A font only has the characters you baked into it. If your game shows text you didn't plan for ahead of time — a player's name, a localized string with an accented letter, a currency symbol — a character missing from the font draws as `?`. Automatic glyph growth fixes this: when `Text` is assigned a character the current font doesn't have, Gum adds that character to the live font's texture on the spot, and the text renders it immediately.

{% hint style="info" %}
Works on MonoGame, KNI, FNA, and Raylib.
{% endhint %}

## Enabling Automatic Growth

On MonoGame, KNI, and FNA, `UseKernSmith()` turns growth on:

{% hint style="info" %}
`UseKernSmith()` turns growth on starting in January 2027, or now if building Gum from source. Before that, set `TextRuntime.UseAutomaticFontGrowth = true` as shown for Raylib.
{% endhint %}

```csharp
// Initialize
GumUI.UseKernSmith();
```

On Raylib, also turn on the `static` switch, which is off by default:

```csharp
// Initialize
TextRuntime.UseAutomaticFontGrowth = true;
GumUI.UseKernSmith();
```

Setting `TextRuntime.UseAutomaticFontGrowth = false` after `UseKernSmith()` turns growth off.

{% hint style="info" %}
Available in preview NuGet packages (use a `-preview` version), or now if building Gum from source.
{% endhint %}

After that it runs on its own. Assigning `Text` (or `TextNoTranslate`) checks the new string against the font's known characters; anything missing is added to the live texture before the text wraps and measures, so there is no stale frame where the character is still missing.

## What Happens When a Character Can't Be Added

Two failure cases are both surfaced through the same `CustomSetPropertyOnRenderable.PropertyAssignmentError` event other font failures use — never a silent fallback to the space glyph:

* The character has no glyph in the font file at all (e.g. asking a Latin-only font for a CJK character).
* The atlas is full and can't grow or add a page: a region atlas (see [The Shared Glyph Atlas](font-strategies.md#the-shared-glyph-atlas)), or on Raylib, a font at `TextRuntime.MaxInMemoryFontAtlasSize`.

Subscribe once at startup if you want to see these:

```csharp
CustomSetPropertyOnRenderable.PropertyAssignmentError += message =>
    System.Diagnostics.Debug.WriteLine(message);
```

## Font Oversampling Interaction

If [`UseFontOversampling`](font-oversampling.md) is also on, a grown character is added to both the pinned measurement font and the current oversampled display font, so wrapping and drawing never disagree about whether it exists. A zoom change that rebuilds the oversampled font at a new raster size replays every character grown so far into the fresh font — nothing is lost when you zoom.

## Growth Ceiling

On MonoGame, KNI, and FNA, the [shared glyph atlas](font-strategies.md#the-shared-glyph-atlas) sets the ceiling and adds pages when full. On Raylib, `TextRuntime.MaxInMemoryFontAtlasSize` (default 4096) is the max page width/height, in pixels, for a font grown or oversampled in memory. It's separate from `BmfcSave.OutputWidth`/`OutputHeight`'s own 512x256 default, which is sized for a small disk-persisted `.fnt`/`.png` cache file and would otherwise cap growth at a handful of glyphs. Lower it for a tighter VRAM budget.

## Raylib: System Fonts vs. Registered `.ttf`

On Raylib, growth needs a real font file to pull new glyphs from. `Font` (or `CustomFontFile`) has to point at a registered `.ttf`, not just a font name like `"Arial"` resolved from the system. See [Font Strategies, System Fonts vs Registered Fonts](font-strategies.md#system-fonts-vs-registered-fonts).

## Related Pages

* [Font Oversampling](font-oversampling.md): rebuilding a font at a larger size for crisp text under zoom.
* [Font Strategies](font-strategies.md): building fonts with KernSmith and registering `.ttf` files.
