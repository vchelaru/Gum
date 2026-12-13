# Animation Chains

## Introduction

An `.achx` file is an FRB-style (FlatRedBall) XML animation chain — a list of named animations, where each animation is a sequence of frames that swap texture, source rectangle, and flip state over time. This is frame-by-frame "flipbook" animation, the kind you'd use for a walk cycle or an explosion sprite sheet. Gum's runtime can load an `.achx` and play it back on a `SpriteRuntime` or a `NineSliceRuntime`. You create `.achx` files with the [AnimationEditor](https://github.com/vchelaru/FlatRedBall2/releases/tag/animationeditor-latest).

{% hint style="info" %}
Don't confuse animation chains with the [Animation](../animationruntime.md) (`AnimationRuntime`) system. `AnimationRuntime` plays back keyframed *property* animations authored in the Gum tool (position, color, visibility, and so on) on any `GraphicalUiElement`. Animation chains are texture-swapping animations authored in an external FRB-format `.achx` file and only apply to `Sprite` and `NineSlice`. The two systems are unrelated and can be used together.
{% endhint %}

## From `.achx` to `AnimationChainList`

An `.achx` file deserializes into an `AnimationChainListSave` (namespace `Gum.Content.AnimationChain`) — an XML-serializable, disk-shaped representation. Calling `.ToAnimationChainList()` converts it into the runtime representation:

* `AnimationChainList` (namespace `Gum.Graphics.Animation`) — a `List<AnimationChain>`.
* `AnimationChain` — a `List<AnimationFrame>`, one per named animation (for example `"Walk"` or `"Explode"`).
* `AnimationFrame` — one frame: its `Texture`, a source rectangle (`LeftCoordinate`/`RightCoordinate`/`TopCoordinate`/`BottomCoordinate`, stored as UV), `FrameLength`, `FlipHorizontal`/`FlipVertical`, and optional `RelativeX`/`RelativeY` offsets and [trim](#trimmed-atlas-frames-sprite-only) values.

You can index an `AnimationChainList` by chain name (`chains["Walk"]`) to get the `AnimationChain` directly.

### TextureCoordinateType: Pixel vs. UV

`AnimationFrame`'s source-rectangle fields are always stored as UV coordinates (0–1) at runtime, but the `.achx` file itself can author frames in either coordinate space via `AnimationChainListSave.CoordinateType`:

* **UV** (the default) — coordinates in the XML are already 0–1 and are copied verbatim.
* **Pixel** — coordinates in the XML are pixel values against the frame's texture. These are divided by the texture's width/height and converted to UV **at load time**, inside `AnimationFrameSave.ToAnimationFrame()`.

This conversion happens once, when the `.achx` loads — not every frame during rendering. If you ever see an animation frame showing the wrong region of a texture, check whether the `.achx`'s `CoordinateType` matches what the tool that authored it intended.

## Loading in Code

There are two ways to get an `.achx` onto a `SpriteRuntime` or `NineSliceRuntime`. Both work the same way on either type, and both work on every [runtime](../about/runtimes.md).

### Auto-Load via SourceFileName

The simplest path is to assign `SourceFileName` to a path ending in `.achx`, the same way you'd assign a `.png`. Gum detects the extension, loads and converts the `.achx`, populates `AnimationChains`, and advances to the first frame automatically:

```csharp
// Initialize
var sprite = new SpriteRuntime();
sprite.SourceFileName = "MyAnimation.achx";
sprite.CurrentChainName = "Animation1";
sprite.Animate = true;
```

This is the same `SourceFileName` property documented on the [File Loading](file-loading.md) page — the `.achx` extension is just one more file type it recognizes.

### Manual Construction via AnimationChainListSave

If you want the `AnimationChainList` object itself — to inspect it, or to build/modify chains in code before handing them to a runtime object — load it directly instead of going through `SourceFileName`:

```csharp
// Initialize
using Gum.Content.AnimationChain;
using Gum.Graphics.Animation;

AnimationChainListSave save = AnimationChainListSave.FromFile("AnimatedFrame1.achx");
AnimationChainList chains = save.ToAnimationChainList();

// The AnimationChainList is a plain object you can inspect or modify before assigning it.
chains["Animation1"].FrameTime = 0.1f;

sprite.AnimationChains = chains;
sprite.CurrentChainName = "Animation1";
sprite.Animate = true;
```

### Frame Textures That Fail to Load

A frame texture that cannot be loaded, whether the file is missing or the image cannot be decoded, follows `GraphicalUiElement.MissingFileBehavior` the same way on every runtime. See [Migrating to 2026 October](../../gum-tool/upgrading/migrating-to-2026-october.md#raylib-throws-when-a-file-is-missing) for the defaults.

* With `ConsumeSilently`, the frame has a null `Texture` and draws nothing, the rest of the `.achx` loads, and `CustomSetPropertyOnRenderable.PropertyAssignmentError` is raised with the texture name. Frames that share a texture that fails raise it once per load, not once per frame.
* With `ThrowException`, loading throws on the first texture that failed. The outer exception does not name the texture; its `InnerException` is a `FileNotFoundException` that does.

### File Caching

Both loading paths go through `LoaderManager`, so an `.achx` loaded from the same path more than once is only read from disk once when `LoaderManager.Self.CacheTextures` is `true` (the default). See [File Loading](file-loading.md#file-caching) for the general caching rules, which apply here the same way they do to textures and fonts.

## Building an `AnimationChainList` in Code

No `.achx` file is required to play back an animation chain. `AnimationChainList`, `AnimationChain`, and `AnimationFrame` are plain classes with public constructors — you can build a chain entirely in code, with no XML file and no `AnimationChainListSave` involved. This is useful for procedurally generated animations, for splitting a single loaded texture into frames without authoring an `.achx`, or for generating chains from data at runtime.

The most common reason to build a chain by hand is splitting one sprite sheet texture into a grid of equal-sized frames. The following example is for MonoGame, KNI, and FNA, where the texture type is `Texture2D`. It builds a 4-frame walk cycle from a single row of a sprite sheet:

```csharp
// Initialize
using Gum.Graphics.Animation;

var texture = GumUI.ContentLoader.LoadContent<Texture2D>("WalkSpriteSheet.png");

const int frameCount = 4;
float frameWidth = texture.Width / (float)frameCount;

var chain = new AnimationChain();
chain.Name = "Walk";

for (int i = 0; i < frameCount; i++)
{
    var frame = new AnimationFrame();
    frame.Texture = texture;
    frame.LeftCoordinate = i * frameWidth / texture.Width;
    frame.RightCoordinate = (i + 1) * frameWidth / texture.Width;
    // TopCoordinate/BottomCoordinate default to 0/1, which is correct for a single-row sheet.

    chain.Add(frame);
}

// Setting FrameTime after all frames are added stamps FrameLength onto every
// frame currently in the chain. Frames added afterward won't get it.
chain.FrameTime = 0.1f;

var chains = new AnimationChainList();
chains.Add(chain);

sprite.AnimationChains = chains;
sprite.CurrentChainName = "Walk";
sprite.Animate = true;
```

* `AnimationFrame.LeftCoordinate`/`RightCoordinate`/`TopCoordinate`/`BottomCoordinate` are UV coordinates, the same representation described above under [TextureCoordinateType: Pixel vs. UV](#texturecoordinatetype-pixel-vs-uv). If you're working from a pixel-space rectangle instead — for example a grid cell from a sprite sheet — divide by the texture's width/height to convert, as the loop above does.
* `AnimationChainList` indexes by chain name (`chains["Walk"]`), which is why `AnimationChain.Name` must be set if you rely on that lookup.
* `AnimationFrame` also supports `FlipHorizontal`/`FlipVertical`, and the same optional `RelativeX`/`RelativeY` offsets described under [Per-Frame Position Offsets](#per-frame-position-offsets).

Texture loading works the same as anywhere else in Gum — see [File Loading](file-loading.md) for `LoaderManager`, caching, and the `RelativeDirectory` rules that apply here too.

## Playback

Once `AnimationChains` is populated, set `Animate` to `true` to play it. The first chain plays unless `CurrentChainName` names a different one. Setting `CurrentChainName` to a different chain starts that chain from the beginning; setting it to the chain already playing changes nothing. From there, the chain advances on its own — every call to `GumUI.Update` drives the animation for the entire visual tree, so you don't need to advance frames yourself.

{% hint style="warning" %}
Screenshot/GIF needed: an animated GIF showing a `SpriteRuntime` playing back an `.achx` chain frame-by-frame.
{% endhint %}

If you need lower-level control — for example, driving animation outside of `GumUI.Update` — see the [AnimateSelf](../gum-code-reference/graphicaluielement/animateself.md) page.

### PingPong and Reverse

A chain in an `.achx`/`.achj` file can set `PingPong` and `Reverse` (`pingPong`/`reverse` in `.achj`). Reverse plays the chain last frame to first. PingPong plays it forward then backward, so one cycle is twice the chain's length, and the end frames show for double their length across the turnaround. With both, the backward half plays first. `AnimationChainCycled` is raised once per full cycle, and a non-looping PingPong chain stops after one full cycle. Frame changes are only reported when the shown frame changes, so the turnaround raises nothing.

### Looping and End of Chain Events

A chain loops by default. `IsAnimationChainLooping` controls whether it starts over after its last frame. Each chain in an `.achx` file can set its own default, which applies when you set `CurrentChainName`.

`AnimationChainCycled` is raised each time a looping chain wraps around. `AnimationChainFinished` is raised once when a chain that does not loop reaches its end. At that point `Animate` becomes `false` and the chain holds its last frame. A chain playing backward (negative `AnimationChainSpeed`) finishes at its first frame instead.

The following code removes a sprite after its animation plays once:

```csharp
// Initialize
sprite.CurrentChainName = "Explode";
sprite.IsAnimationChainLooping = false;
sprite.Animate = true;
sprite.AnimationChainFinished += () => sprite.RemoveFromRoot();
```

## Per-Frame Position Offsets

Each `AnimationFrame` carries optional `RelativeX`/`RelativeY` values, and `Sprite` and `NineSlice` apply them as a position offset on every render while an animation with those values is playing.

These offsets are authored against FlatRedBall's center-anchored `Sprite`, while Gum positions from a configurable origin (top-left by default). For a `SpriteRuntime` with a fixed size this difference doesn't matter, but on a sprite whose size tracks its source rectangle (for example `HeightUnits = PercentageOfSourceFile`), the offset can visibly drift from what the [AnimationEditor](https://github.com/vchelaru/FlatRedBall2/releases/tag/animationeditor-latest) previewed.

## Trimmed Atlas Frames (Sprite Only)

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

Atlas packers such as TexturePacker, Aseprite and libGDX trim the transparent border off each frame. A frame can record its untrimmed size and where the packed pixels sat in it with four whole-texel values, top-left origin:

```xml
<Frame>
  <!-- texture and coordinates of the packed pixels as usual -->
  <OriginalWidth>32</OriginalWidth>
  <OriginalHeight>32</OriginalHeight>
  <TrimX>3</TrimX>
  <TrimY>7</TrimY>
</Frame>
```

In `.achj` the keys are `originalWidth`, `originalHeight`, `trimX` and `trimY`. Set all four or none; a frame with only some of them draws untrimmed.

In code, set the same four fields on `AnimationFrame`, here for the potion packed as 14x22 pixels at (64, 0) in the atlas:

```csharp
// Initialize
using Gum.Graphics.Animation;

var texture = GumUI.ContentLoader.LoadContent<Texture2D>("Atlas.png");

var frame = new AnimationFrame();
frame.Texture = texture;
frame.LeftCoordinate = 64f / texture.Width;
frame.RightCoordinate = 78f / texture.Width;
frame.BottomCoordinate = 22f / texture.Height;
frame.OriginalWidth = 32;
frame.OriginalHeight = 32;
frame.TrimX = 3;
frame.TrimY = 7;

var chain = new AnimationChain();
chain.Name = "Potion";
chain.Add(frame);

var chains = new AnimationChainList();
chains.Add(chain);

// SpriteRuntime defaults to 100% PercentageOfSourceFile, so this lays out at 32x32.
var sprite = new SpriteRuntime();
sprite.AnimationChains = chains;
sprite.CurrentChainName = "Potion";
```

A `Sprite` showing a trimmed frame lays out at the original size, so `PercentageOfSourceFile` at 100% is 32x32 above, and `MaintainFileAspectRatio` uses the original aspect ratio. The packed pixels draw at their trim offset inside the sprite, scale with it, and mirror within the frame when flipped. For a single trimmed image, use a chain with one frame.

`NineSlice` ignores the trim, since its corners and edges are cut from the packed pixels. A `Sprite` with `Wrap` also ignores it.

## Related Pages

* [File Loading](file-loading.md) — `RelativeDirectory`, file caching, and general file loading rules that also apply to `.achx` files.
* [AnimateSelf](../gum-code-reference/graphicaluielement/animateself.md) — the method that advances animation chain playback each frame.
* [SpriteRuntime](../standard-visuals/spriteruntime/README.md) and [NineSliceRuntime](../standard-visuals/ninesliceruntime.md) — the two runtime types that can play animation chains.
* [Animation](../animationruntime.md) — Gum's separate, unrelated keyframed property-animation system.
