# Skipping Idle Frames

## Introduction

A menu or a paused game often shows the same picture for many frames in a row. `GumService.IsRedrawNeeded` reports whether Gum changed anything on screen since the last `Draw`, so a game can skip drawing until something changes. This page is for MonoGame, KNI and FNA, which skip a frame with `Game.SuppressDraw`.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

## Skipping Draw When Nothing Changed

`IsRedrawNeeded` is true when what Gum would draw differs from what the last `Draw` showed. Any visible change counts, including `Color`, `Alpha` or text set in code. Changes to hidden elements, or to elements clipped out of view, do not.

Report anything your game draws outside Gum yourself. A texture whose pixels you change in place (`SetData`, or a render target you draw into) also needs reporting, because Gum sees the same texture. Hot reload reports the images it replaces itself.

The game below draws only when Gum or its own drawing changed, and paces itself with one sleep per frame so a skipped frame uses almost no CPU:

```csharp
// Class scope
const double FrameMilliseconds = 1000.0 / 60.0;
System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
double nextFrameMilliseconds;

// In the Game constructor
IsFixedTimeStep = false;
graphics.SynchronizeWithVerticalRetrace = true;

// Update
GumUI.Update(gameTime);

bool gameChangedVisuals = UpdateMyGame(); // true when something your game draws outside Gum changed
if (!GumUI.IsRedrawNeeded && !gameChangedVisuals)
{
    SuppressDraw();
}

// Sleep until the next 60 Hz frame
double now = clock.Elapsed.TotalMilliseconds;
if (nextFrameMilliseconds < now - FrameMilliseconds)
{
    nextFrameMilliseconds = now;
}
int remaining = (int)(nextFrameMilliseconds - now);
if (remaining > 0)
{
    System.Threading.Thread.Sleep(remaining);
}
nextFrameMilliseconds += FrameMilliseconds;
```

`IsFixedTimeStep = false` lets the sleep set the frame rate, because MonoGame's fixed time step waits by spinning the CPU. Vertical sync stays on so drawn frames do not tear.

Reading `IsRedrawNeeded` costs a walk over everything Gum draws, a fraction of a full draw, so read it once per frame. While a `LineRuntime`, a filled `PolygonRuntime`, an `SvgRuntime` or text using a registered `[Custom]` function is on screen, `IsRedrawNeeded` is always true. Text with a built-in effect such as `[Wave]` needs a redraw on every frame where the game time advances.

`Samples/RedrawOnDemandSample` in the Gum repository runs this recipe with a label that counts once per second.

## Skipping Draw on the Web

In a KNI or MonoGame web game the browser already paces the game, so leave out the sleep. Keep `IsFixedTimeStep = false`, because a fixed time step waits inside the frame.

```csharp
// In the Game constructor
IsFixedTimeStep = false;

// Update
GumUI.Update(gameTime);

bool gameChangedVisuals = UpdateMyGame(); // true when something your game draws outside Gum changed
if (!GumUI.IsRedrawNeeded && !gameChangedVisuals)
{
    SuppressDraw();
}
```
