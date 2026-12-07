# Slider

## Introduction

A Slider lets the user pick a value by dragging its thumb along a track. `Minimum`, `Maximum`, and `Value` on a Slider instance are in the Behavior category of the **Variables** tab, and the canvas moves the thumb to match `Value`.

For using a Slider in code, see [Slider](../../code/controls/slider.md).

## Value Fill

The Slider has no part that fills the track up to the thumb. A [variable reference](../gum-elements/general-properties/variable-references.md) adds one to the Slider component that the Add Forms dialog creates. The thumb's `X` is the value's percentage of the track, so a fill whose `Width` copies it ends at the thumb's center.

1. Add a NineSlice named `FillInstance` to the Slider component, and set its `Parent` to `TrackInstance`.
2. Set its `Width Units` to `PercentageOfParent`.
3. Add this line to its `Variable References`: `Width = ThumbInstance.X`

The fill follows `Value` on the canvas, and in a game as `Value` changes. The line needs no Gum.Expressions package.

{% hint style="info" %}
The canvas preview of `Value` is available in January 2027, or now if building Gum from source.
{% endhint %}

<figure><img src="../../.gitbook/assets/07_05 10 29.png" alt=""><figcaption><p>A Slider instance with <code>Value</code> set to 40 fills the track up to the thumb</p></figcaption></figure>
