# Animations

The **Animations** tab lets you create state-based animations — timelines that move an element between its [States](../tutorials-and-examples/intro-tutorials/states.md) over time. An animation is a sequence of keyframes, where each keyframe applies one of the element's states at a particular point in time, and Gum interpolates between them during playback.

By default the **Animations** tab is hidden. To show it, select **View** ▸ **View Animations** from the main menu.

{% hint style="warning" %}
**TODO:** Screenshot of the **Animations** tab.
{% endhint %}

## Creating Animations

Animations are defined per element (Screen, Component, or Standard element) and are saved alongside that element. For a step-by-step walkthrough of creating an animation, adding keyframes, looping, and nesting animations inside one another, see the [Animation Tutorials](../tutorials-and-examples/animation-tutorials/README.md).

## Named Events

The **Named Event** item in the keyframe **+** menu places a named marker at a point in time on an animation. When the animation plays in your game, Gum raises an event each time playback passes the marker, so your code can react by playing a sound or enabling a hitbox. See [Named Events](../../code/animationruntime.md#named-events) for handling it in code.
