# Whole-Pixel Layout

## Introduction

Percentage, ratio and centered layouts often produce fractional positions and sizes. A ProgressBar fill that covers 10 percent of a 128 pixel track is 12.8 pixels wide, and a 10 pixel child centered in a 101 pixel parent sits at 45.5. In pixel-art games with a zoomed camera, these fractions place edges partway into an art pixel.

`SnapLayoutToWholePixels` rounds layout to whole pixels for an element and everything inside it.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

## Turning It On

`SnapLayoutToWholePixels` is off by default. Children use their parent's value unless they set their own. Popups and modal dialogs have their own roots, so setting it on all three roots covers the whole game:

```csharp
// Initialize
GumUI.Root.SnapLayoutToWholePixels = true;
GumUI.PopupRoot.SnapLayoutToWholePixels = true;
GumUI.ModalRoot.SnapLayoutToWholePixels = true;
```

If you load a Gum project, its **Snap Layout to Whole Pixels** setting turns snapping on for all three roots, so this code is not needed. See [Project Settings](../../gum-tool/project-properties.md). A value set in code wins over the project's setting.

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

Positions and sizes round to the nearest whole pixel, so moving an element never changes its size. A value exactly halfway between two pixels rounds right and down: a 10 pixel child centered in an 11 pixel parent sits at 1, and an 11 pixel child centered in a 10 pixel parent sits at 0. Sizes measured from children or text round up, so text never wraps because it lost a fraction of a pixel.

Children of a stack that does not wrap round their edges along the stack instead of their sizes, so children that fill the stack still fill it exactly. Three children with a `Ratio` width of 1 in a 100 pixel stack are 33, 34 and 33 pixels wide. This applies to children positioned in pixels from the stack's start with a left (or top) origin. A top-to-bottom stack with `UseFixedStackChildrenSize` and a horizontally flipped stack round sizes instead.

Children of an auto grid round their edges too, so cells fill the grid with no gaps or overlaps. A horizontally flipped grid rounds sizes instead, and so does a grid on an axis where it is sized by its children.

Positions are relative to the parent, so set the value on an element that itself sits on a whole pixel, such as the root. A rotated element and everything inside a rotated element keeps fractional layout.

## Zoomed Windows

A zoomed window is often not a whole number of units: 1366 pixels at zoom 3 is 455.33 units. With `SnapLayoutToWholePixels`, the roots round up to 456 units, so full-window elements always cover the window. Art on the right and bottom edges can lose up to zoom - 1 screen pixels.

To keep a thin border on those edges whole, place it one unit in from the edge, or use a window size that is a multiple of the zoom.
