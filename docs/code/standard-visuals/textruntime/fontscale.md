# FontScale

## Introduction

FontScale is used to multiply the size of text. By default FontScale is set to 1. Setting FontScale to 2 doubles its size.

Setting FontScale on Skia-based platforms is similar to setting FontSize, although slight kerning differences may exist.&#x20;

Setting FontScale on XNA-like platforms and FlatRedBall changes the size of the Text and can result in pixelated or blurry fonts. Unlike FontSize, changing FontScale never builds a new font, including with [font oversampling](../../files-and-fonts/font-oversampling.md), so it suits animation. Text that should stay sharp sets FontSize. Animated text (popups, bounces, scale-ins) sets FontSize to the largest size the animation reaches and animates FontScale at or below 1.

{% hint style="info" %}
**As of January 2027:** font oversampling ignores FontScale. Before this, changing FontScale while oversampling was on built a new font. Available in January 2027, or now if building Gum from source.
{% endhint %}

## Example - Setting FontScale

The following code shows how to assign FontScale.

```csharp
// Initialize
MyText.FontScale = 2; // A value of 2 doubles the text's size
```
