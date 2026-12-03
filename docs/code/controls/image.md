# Image

## Introduction

The Image control displays a texture. Its default size matches the size of its source file.

## Code Example: Showing an Image

```csharp
// Initialize
var image = new Image();
image.Source = "ProgressFill.png";
image.AddToRoot();
```

## Fill

`FillAmount` sets how much of the image draws, from `0` (nothing) to `1` (the whole image). `FillMode` sets the edge the drawn part starts from: `LeftToRight` (the default), `RightToLeft`, `TopToBottom` or `BottomToTop`. The image keeps its full size for layout and clicks, so the controls around it do not move as it fills.

<figure><img src="../../.gitbook/assets/02_19 52 00.png" alt=""><figcaption><p>Rows from top: <code>LeftToRight</code>, <code>RightToLeft</code>, <code>TopToBottom</code>, <code>BottomToTop</code>. Columns: <code>FillAmount</code> 0.25, 0.5, 0.75 and 1</p></figcaption></figure>

The following code makes a health bar that fills from the left:

```csharp
// Initialize
var healthBar = new Image();
healthBar.Source = "HealthBarFill.png";
healthBar.FillMode = ImageFillMode.LeftToRight;
healthBar.AddToRoot();

// Update
healthBar.FillAmount = currentHealth / (float)maxHealth;
```

The drawn part ends on a whole pixel of the source texture, so a small texture stretched across a large image fills in visible steps.

The fill draws only when the image has a parent, such as after `AddToRoot` or `AddChild`. An image added directly to a layer with `AddToManagers` draws unfilled.

{% hint style="info" %}
`FillAmount` and `FillMode` are available in January 2027, or now if building Gum from source.
{% endhint %}

### Radial Fill

`ImageFillMode.Radial` draws a wedge that sweeps clockwise from the top around the image's center, like a clock hand. A `FillAmount` of `0.125` reaches the top-right corner whatever the image's shape.

<figure><img src="../../.gitbook/assets/03_06 10 00.png" alt=""><figcaption><p><code>Radial</code> at <code>FillAmount</code> 0.1, 0.4, 0.625 and 0.875</p></figcaption></figure>

The following code makes a cooldown icon:

```csharp
// Initialize
var cooldown = new Image();
cooldown.Source = "AbilityIcon.png";
cooldown.FillMode = ImageFillMode.Radial;
cooldown.AddToRoot();

// Update
cooldown.FillAmount = 1 - (secondsLeft / cooldownSeconds);
```

On MonoGame and KNI, radial fill needs the `Gum.Shapes.MonoGame` or `Gum.Shapes.KNI` package with `GumUI.UseShapes()` called (see [Shapes](../standard-visuals/shapes-apos.shapes.md)). SkiaGum needs no extra package. raylib and FNA do not support radial fill. Where radial fill is not available, the image draws whole at any `FillAmount` above 0, nothing at 0, and Gum writes one warning to the console.

{% hint style="info" %}
`ImageFillMode.Radial` is available in January 2027, or now if building Gum from source.
{% endhint %}
