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
