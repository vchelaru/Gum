# ArcRuntime

## Introduction

`ArcRuntime` draws part of a ring inside its `Width` × `Height` bounds. The arc starts at `StartAngle`, where `0` points to the right, and sweeps counter-clockwise by `SweepAngle` degrees. `Thickness` is the width of the band and `Color` is its color.

{% hint style="info" %}
On MonoGame, KNI, and FNA, rounded ends, gradient, drop shadow, dashes, `Blend`, and anti-aliasing draw only when the [shape support package](shapes-apos.shapes.md#adding-shape-support-recommended) is added.

Drawing an `ArcRuntime` without that package is available in January 2027, or now if building Gum from source.
{% endhint %}

### Code Example

The following code creates an arc that covers three quarters of a ring:

```csharp
// Initialize
var arc = new ArcRuntime();
arc.Width = 128;
arc.Height = 128;
arc.Color = Color.Green; // This is a Microsoft.Xna.Framework.Color
arc.Thickness = 20;
arc.StartAngle = 0;
arc.SweepAngle = 270;
container.Children.Add(arc);
```

For every property, see [Shapes](shapes-apos.shapes.md#arcruntime).
