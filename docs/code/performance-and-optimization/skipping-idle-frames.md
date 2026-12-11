# Skipping Idle Frames

## Introduction

A menu or a paused game often shows the same picture for many frames in a row. `GumService.IsRedrawNeeded` reports whether Gum changed anything on screen since the last `Draw`, so a game can skip drawing until something changes. This page is for MonoGame, KNI and FNA, which skip a frame with `Game.SuppressDraw`.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

## Skipping Draw When Nothing Changed

`IsRedrawNeeded` is true when, since the last `Draw`, Gum ran a layout, applied a state (hover, pressed, focus, or a state your code applied), or ran an animation. Changes that need neither a layout nor a state, such as setting `Color`, `Alpha` or texture coordinates in code, are yours to report.

The game below draws only when Gum or its own code changed something, and paces itself with one sleep per frame so a skipped frame uses almost no CPU:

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

bool gameChangedVisuals = UpdateMyGame(); // true when your code changed Color, Alpha and the like
if (!gameChangedVisuals && !GumUI.IsRedrawNeeded)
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

`IsFixedTimeStep = false` lets the sleep set the frame rate. Vertical sync stays on so drawn frames do not tear.

`Samples/RedrawOnDemandSample` in the Gum repository runs this recipe with a counter that changes once per second.
