# Alpha

## Introduction

`Alpha` controls an instance's transparency. A fully opaque instance has an `Alpha` of 255. A fully transparent instance has an `Alpha` of 0.

<figure><img src="../../../.gitbook/assets/image (172).png" alt=""><figcaption><p>Sprites with Alpha of 255, 200, 150, 100, 50, and 0</p></figcaption></figure>

An object's transparency is a combination of its `Alpha`, [Blend](blend.md), and its [Source File](../sprite/source-file.md). Shapes may also have transparent portions due to their form (such as [ColoredCircle](../skia-standard-elements/coloredcircle.md) and [RoundedRectangle](../skia-standard-elements/roundedrectangle/)) as well as [dropshadows](../shape-properties/has-dropshadow.md).

## Alpha and Children

A Container's `Alpha` fades all of its children. Other parents, such as a ColoredRectangle or Sprite, do not pass their `Alpha` down. For example, the following shows a parent white ColoredRectangle with a child blue ColoredRectangle. If the white ColoredRectangle's `Alpha` property changes, the blue ColoredRectangle's opacity does not change.

<figure><img src="../../../.gitbook/assets/10_10 02 03.gif" alt=""><figcaption><p>Parent Alpha does not change child opacity</p></figcaption></figure>

If the white rectangle is added to a Container, the Container's `Alpha` makes its entire contents transparent.

<figure><img src="../../../.gitbook/assets/11_05 30 25.gif" alt=""><figcaption><p>Entire Container Alpha makes all children transparent</p></figcaption></figure>

{% hint style="info" %}
Available in January 2027, or now if building Gum from source. Before this, a Container's `Alpha` affected its children only when `Is Render Target` was set to true.
{% endhint %}

The fade multiplies through nested Containers, so a Container with an `Alpha` of `128` inside another Container with an `Alpha` of `128` draws its children at about one quarter opacity. A Container with an `Alpha` of `0` hides its children, but they still take up space in a stack.

Each child fades on its own, so overlapping children show through each other. A Container with `Is Render Target` set to true draws its children first and then fades the result once, so overlapping children do not show through.

Both Containers below have an `Alpha` of `128`, and each holds a red and a blue rectangle with an `Alpha` of `255`. The Container on the left has `Is Render Target` set to true.

<figure><img src="../../../.gitbook/assets/06_07 22 10.png" alt=""><figcaption><p>Render target Container on the left, regular Container on the right</p></figcaption></figure>

If your game draws its world before Gum and the world disappears when a container with `Alpha` set uses `Is Render Target`, see [The Scene Drawn Before Gum Disappears](../../../code/rendering/render-targets.md#the-scene-drawn-before-gum-disappears-monogame-kni-fna).
