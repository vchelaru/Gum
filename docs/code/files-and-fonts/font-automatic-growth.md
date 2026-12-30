# Automatic Glyph Growth

## Introduction

A font only has the characters you baked into it. If your game shows text you didn't plan for ahead of time — a player's name, a localized string with an accented letter, a currency symbol — a character missing from the font draws as `?`. Automatic glyph growth fixes this: when `Text` is assigned a character the current font doesn't have, Gum adds that character to the live font's texture on the spot, and the text renders it immediately.

{% hint style="info" %}
Works on MonoGame, KNI, FNA, and Raylib.
{% endhint %}

## Enabling Automatic Growth

You need two things, the same shape as [Font Oversampling](font-oversampling.md):

1. Turn on the flag: `TextRuntime.UseAutomaticFontGrowth = true`. One `static` switch for the whole game, off by default.
2. Give Gum a way to build and grow fonts while the game runs. Referencing a KernSmith package does this, see [Dynamic KernSmith Generation](font-strategies.md#dynamic-kernsmith-generation).

```csharp
// Initialize
TextRuntime.UseAutomaticFontGrowth = true;
```

{% hint style="info" %}
On MonoGame, KNI, and FNA, the KernSmith package turns the flag on by itself starting in January 2027, or now if building Gum from source.
{% endhint %}

After that it runs on its own. Assigning `Text` (or `TextNoTranslate`) checks the new string against the font's known characters; anything missing is added to the live texture before the text wraps and measures, so there is no stale frame where the character is still missing.

Assigning `Font` checks the current text the same way. To change both without checking the old text against the new font, suspend the text's layout while you set them, in either order:

```csharp
text.SuspendLayout();
text.Font = "Arial";
text.Text = "Hello";
text.ResumeLayout();
```

{% hint style="info" %}
Before January 2027, a character missing from the old font can still be reported while layout is suspended. The fix is available now if building Gum from source.
{% endhint %}

## What Happens When a Character Can't Be Added

Two failure cases are both surfaced through the same `CustomSetPropertyOnRenderable.PropertyAssignmentError` event other font failures use — never a silent fallback to the space glyph:

* The character has no glyph in the font file at all (e.g. asking a Latin-only font for a CJK character).
* The atlas is full and can't grow or add a page.

Subscribe once at startup if you want to see these:

```csharp
CustomSetPropertyOnRenderable.PropertyAssignmentError += message =>
    System.Diagnostics.Debug.WriteLine(message);
```

## Fallback Fonts

A Latin font has no Japanese letters, so a Japanese name in it draws as `?`. `UseFallbackFonts` names the fonts to take such letters from:

```csharp
// Initialize
KernSmithFontCreator.RegisterFont("Noto Sans JP", "Fonts/NotoSansJP-Regular.ttf");
GumUI.UseFallbackFonts("Noto Sans JP");

var text = new TextRuntime();
text.Font = "Arial";
text.FontSize = 24;
text.Text = "The sesame ones are 最高.";
text.AddToRoot();
```

Call it after `Initialize`. It also turns on `TextRuntime.UseAutomaticFontGrowth`. The list applies to every text, including the text of Forms controls. Pass several fonts to try them in order. The letters sit on the main font's baseline, and the line height stays the main font's. Texts already showing a `?` for a letter the list has are updated.

On Raylib, register the font with `KernSmithRaylibFontCreator.RegisterFont` instead.

A second call replaces the list, but letters already added to a font stay as they are. `Uninitialize` clears the list. A family that is neither registered nor installed throws an exception.

A fallback font is loaded once for each size and style that uses it. For a 7.8 MB Japanese font registered with `RegisterFont`, that is about 9 MB each time. Passing the font's path to `UseFallbackFonts` instead takes about twice that. On Raylib this is also once for each main font that uses it. A font takes the letters of its [character ranges](font-strategies.md#character-ranges) that it lacks from the fallbacks as soon as it is created. Other letters are added when a text needs them.

{% hint style="info" %}
`UseFallbackFonts` works on MonoGame, KNI, FNA, and Raylib. It is available in January 2027, or now if building Gum from source.
{% endhint %}

## Font Oversampling Interaction

If [`UseFontOversampling`](font-oversampling.md) is also on, a grown character is added to both the pinned measurement font and the current oversampled display font, so wrapping and drawing never disagree about whether it exists. A zoom change that rebuilds the oversampled font at a new raster size replays every character grown so far into the fresh font — nothing is lost when you zoom.

## Growth Ceiling

On MonoGame, KNI, and FNA, the [shared glyph atlas](font-strategies.md#the-shared-glyph-atlas) sets the ceiling and adds pages when full. On Raylib, `TextRuntime.MaxInMemoryFontAtlasSize` (default 4096) is the largest width and height, in pixels, a font's texture grows to, or the GPU's own limit when that is smaller. Lower it for a tighter VRAM budget. A font whose [character ranges](font-strategies.md#character-ranges) alone need more still loads, in a texture as large as they need, which then does not grow. The setting therefore limits growth, and only the GPU limits the ranges.

{% hint style="info" %}
The MonoGame, KNI, and FNA behavior is available in January 2027, or now if building Gum from source.
{% endhint %}

## System Fonts vs. Registered `.ttf`

A system font name like `"Arial"` grows like a font file. See [Font Strategies, System Fonts vs Registered Fonts](font-strategies.md#system-fonts-vs-registered-fonts).

{% hint style="info" %}
Growing a system font is available in January 2027, or now if building Gum from source.
{% endhint %}

## Related Pages

* [Font Oversampling](font-oversampling.md): rebuilding a font at a larger size for crisp text under zoom.
* [Font Strategies](font-strategies.md): building fonts with KernSmith and registering `.ttf` files.
