# PositionMapper

## Introduction

`PositionMapper` maps the mouse or first touch position, in window pixels, to the position Gum hit-tests against. It runs every frame before [TransformMatrix](transformmatrix.md), except on Godot while a Godot control covers the UI. Returning null means the pointer is not over the UI, so nothing is hovered, pushed or clicked. `XChange` and `YChange` are 0 on the frame the pointer moves onto or off the UI.

Use it when no 2D matrix can describe where the UI is drawn, such as UI on a quad under a perspective camera. See [UI on a 3D Surface](../../events-and-interactivity/ui-on-a-3d-surface.md) for a full example.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

## Code Example

```csharp
// Initialize
GumUI.Cursor.PositionMapper = screen =>
{
    // Returns the render-target pixel under the pointer, or null if the pointer misses the UI.
    return MyScreenToCanvas(screen);
};
```
