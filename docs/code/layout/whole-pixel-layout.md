# Whole-Pixel Layout

## Introduction

Percentage, ratio and centered layouts often produce fractional positions and sizes. A ProgressBar fill that covers 10 percent of a 128 pixel track is 12.8 pixels wide, and a 10 pixel child centered in a 101 pixel parent sits at 45.5. In pixel-art games with a zoomed camera, these fractions place edges partway into an art pixel.

`SnapLayoutToWholePixels` rounds layout to whole pixels for an element and everything inside it.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

## Turning It On

`SnapLayoutToWholePixels` is off by default. Children use their parent's value unless they set their own, so setting it on the root covers the whole game:

```csharp
// Initialize
GumUI.Root.SnapLayoutToWholePixels = true;
```

A child can set `SnapLayoutToWholePixels = false` to keep fractional layout for itself and its children.

## ProgressBar and Slider Example

The following code creates a ProgressBar and a Slider whose fill and thumb land on whole pixels:

```csharp
// Initialize
GumUI.Root.SnapLayoutToWholePixels = true;

var progressBar = new ProgressBar();
progressBar.AddToRoot();
progressBar.Width = 128;
progressBar.Value = 10;

var slider = new Slider();
slider.AddToRoot();
slider.Y = 40;
slider.Width = 128;
slider.Value = 33;
```

## How Values Are Rounded

Positions and sizes round to the nearest whole pixel, so moving an element never changes its size. Sizes measured from children or text round up, so text never wraps because it lost a fraction of a pixel.

Children of a stack round their edges instead of their sizes, so children that fill a stack still fill it exactly. Three children with a `Ratio` width of 1 in a 100 pixel stack are 33, 34 and 33 pixels wide.

Positions are relative to the parent, so set the value on an element that itself sits on a whole pixel, such as the root. A rotated element and everything inside a rotated element keeps fractional layout.
