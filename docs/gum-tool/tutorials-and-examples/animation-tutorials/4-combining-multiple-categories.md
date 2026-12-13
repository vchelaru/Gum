# 4 - Combining Multiple Categories

## Introduction

One animation can use states from more than one category. Gum tweens each category's keyframes on their own track, so both tracks play at the same time. This tutorial builds on the TextComponent from [the second tutorial](creating-an-animation.md), adding a spin to its Show animation.

## Creating the Second Category

1. Select **TextComponent**
2. Right-click in the States list box and select **Add Category**
3. Enter the name **Spin**
4. Right-click on the **Spin** folder, select **Add State**, and name it **Start**
5. Add a second state to **Spin** named **End**
6. Select **TextInstance**, select the **End** state, and set **Rotation** to 360

The **Start** state keeps **Rotation** at 0.

## Adding the Keyframes

1. In the **Animations** tab, select the **Show** animation
2. Click the keyframe **+** button, select **State**, then select **Spin/Start** and click **OK**
3. Set the new keyframe's **Time** to 0
4. Click the keyframe **+** button again, select **State**, then select **Spin/End** and click **OK**
5. Verify its **Time** is 1

Playing the animation now grows the Text from **Hidden** to **Shown** while it spins from **Start** to **End**. Each keyframe tweens toward the next keyframe in its own category, so the **HideShow** and **Spin** keyframes do not interfere with each other.
