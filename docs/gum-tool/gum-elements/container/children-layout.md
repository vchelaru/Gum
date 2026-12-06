# Children Layout

## Introduction

**`Children Layout`** determines how a container positions its children. The default value is `Regular` which means that children are positioned according to their [X Units](../general-properties/x-units.md) and [Y Units](../general-properties/y-units.md).

<figure><img src="../../../.gitbook/assets/image (47).png" alt=""><figcaption><p>Children Layout with Regular selected</p></figcaption></figure>

`Top to Bottom Stack` results in the children stacking one on top of another, from top to bottom.

`Left to Right Stack` results in the children stacking one beside another, from left to right.

`Auto Grid Horizontal` results in the children being placed in a grid, filling in horizontally first before wrapping to the next row.

`Auto Grid Vertical` results in the children being placed in a grid, filling in vertically first before wrapping to a new column.

## Example

The following animation shows how to use the `ChildrenLayout` variable to change the default position of a Container's children:

<figure><img src="../../../.gitbook/assets/04_14 25 58.gif" alt=""><figcaption><p>Changing Children Layout updates the position of all contained children</p></figcaption></figure>

## Regular

`Regular` layout positions each child independent of every other child. The position of one child does not affect the position other children. This is the default layout for containers.

<figure><img src="../../../.gitbook/assets/08_06 25 43.png" alt=""><figcaption><p>Two ColoredRectangles using Regular layout</p></figcaption></figure>

## Top to Bottom Stack

`Top to Bottom Stack` results in each child being positioned after its previous sibling vertically. This can be used to create horizontal stacks.

<figure><img src="../../../.gitbook/assets/08_06 28 12.png" alt=""><figcaption><p>Text Instances in a top to bottom stack</p></figcaption></figure>

`Top to Bottom Stack` behaves similarly to `Left to Right Stack`. For a detailed discussion see the `Left to Right Stack` section below.

## Left to Right Stack

`Left to Right Stack` results in each child being positioned after its previous sibling horizontally. This can be used to create vertical stacks.

<figure><img src="../../../.gitbook/assets/08_06 31 34.png" alt=""><figcaption><p>Sprites in a Left to Right Stack</p></figcaption></figure>

### Stacking and Container Height Units and Width Units

A container can stack its children and also have its size based on its children. This results in the container growing as children are added.

For example, the following shows a container with its `Height Units` set to `Relative To Children` and its `Children Layout` set to **Top To Bottom Stack**. As more children are added the container grows vertically.

<figure><img src="../../../.gitbook/assets/03_19 05 40.gif" alt=""><figcaption><p>Top To Bottom Stack can be used with Height Units of Relative To Children to grow the container as children are added</p></figcaption></figure>

If the container also has a `Max Height` (or a `Max Width` in a `Left to Right Stack`), it grows until it reaches that value. A child that crosses the max stays in the stack and extends past the container's edge. If `Wraps Children` is checked, that child moves to a new column (or row) instead, so the container stops at the last child that fits. For more information see the [Wraps Children](wraps-children.md) page.

{% hint style="warning" %}
**Breaking change in November 2026:** Before this version, a stack without `Wraps Children` stopped growing at the last child that fit under its max, the same as a wrapping stack, so it could end up smaller than its max. Available in November 2026, or now if building Gum from source. For more information see [Migrating to 2026 November](../../upgrading/migrating-to-2026-november.md).
{% endhint %}

Invisible children are ignored in the stack, so toggling the Visible property removes a child from the stack.

<figure><img src="../../../.gitbook/assets/01_04 31 05.gif" alt=""><figcaption><p>Visible set to false removes an item from stacking</p></figcaption></figure>

### Stacking and X/Y Values

When children stack, each child's X or Y depends on the boundary of its previous sibling. When stacking vertically, the child's Y value begins at the bottom side of the previous item. Similarly, when stacking horizontally, the child's X value begins at the right side of the previous item.

For example, the following image shows a Text object with a Y value of 20. Notice that it is positioned 20 units below the item above it.

<figure><img src="../../../.gitbook/assets/image (3) (1) (1) (1) (1) (1) (1) (1) (1) (1) (1) (1) (1).png" alt=""><figcaption><p>A Text's Y value can be used to separate it from its previous sibling in a Top to Bottom Stack</p></figcaption></figure>

This effect is easy to notice when dragging an object inside a stack, as shown in the following animation:

<figure><img src="../../../.gitbook/assets/01_09 00 19.gif" alt=""><figcaption><p>As a Y value changes, all following siblings move too</p></figcaption></figure>

### Stacking and Units

If instances are stacked in a container, the stacking controls the instance values based on the direction of the stack.

* `Top to Bottom Stack` containers control the Y value of their children.
* `Left to Right Stack` containers control the X value of their children.

The position value which is not controlled by the stack can be changed freely without any impact on the stacking.

The first child in a stack uses its units and origin on the stacking axis like any other child. Every child after the first ignores them, so the stack always places it right after its previous sibling:

* In a `Top to Bottom Stack`, later children measure `Y` from the bottom of the previous sibling whatever their `Y Units`, and treat `Y Origin` as `Top`.
* In a `Left to Right Stack`, later children measure `X` from the right side of the previous sibling whatever their `X Units`, and treat `X Origin` as `Left`.

The child's `X` or `Y` value still applies, and adds space between the child and its previous sibling. For more information see the [Stacking and Children Origin](#stacking-and-children-origin) section below.

For example, if a container stacks its children using a `Top to Bottom Stack`, the children in the stack are free to change their X values. The following animation shows how children can be left, center, or right anchored (which changes their `X Units` and `X Origin`) without affecting the other children in the stack.

<figure><img src="../../../.gitbook/assets/01_10 09 47.gif" alt=""><figcaption><p>Changing horizontal layout values does not affect siblings in a Top to Bottom Stack</p></figcaption></figure>

### Stack Spacing

`Top to Bottom Stack` and `Left to Right Stack` separate their children using the `Stack Spacing` value. For more information, see the [Stack Spacing](stack-spacing.md) page.

### Stacking and Children Origin

The position of a child in a stack is determined by the size of the previous item in the stack. Consider a container with a blue rectangle which stacks horizontally. The blue occupies some space according to its absolute width. The next instance after the blue rectangle is placed relative to the right side of the blue rectangle.

<figure><img src="../../../.gitbook/assets/05_19 39 30.png" alt=""><figcaption><p>The next item's position is based on the right side of the blue rectangle</p></figcaption></figure>

For example, if a red rectangle (partially transparent to make it easier to see when overlapping) is added to the container, the stack creates a layout similar to the following image:

![Red rectangle is positioned relative to the right side of the blue rectangle.](<../../../.gitbook/assets/03_05 28 05.png>)

The red rectangle stays in this position even if its [X Origin](../general-properties/x-origin.md) is `Center` or `Right`. A child after the first ignores its origin on the stacking axis, so it never overlaps its previous sibling. Its origin on the other axis works normally, so a child in a `Top to Bottom Stack` can still center itself horizontally.

The first child in a stack uses its origin on both axes.

{% hint style="warning" %}
**Breaking change in November 2026:** Before this version, a later child's `X Origin` (in a `Left to Right Stack`) or `Y Origin` (in a `Top to Bottom Stack`) moved it back over its previous sibling. A `Center` origin overlapped the previous sibling by half the child's size, and a `Right` or `Bottom` origin overlapped it completely. Available in November 2026, or now if building Gum from source. For more information see [Migrating to 2026 November](../../upgrading/migrating-to-2026-november.md).
{% endhint %}

### Stacking and Rotation

A stack places the next child after a rotated child as if the rotated child were not rotated. With the default `Top` and `Left` origin, a rotated child turns about its top-left corner, so it can overlap its neighbors or leave gaps.

With another origin, such as `Center`, the rotation also shifts where the next child starts. A rotated child in an `Auto Grid Horizontal` or `Auto Grid Vertical` container turns within its own cell and never moves the other cells.

{% hint style="warning" %}
Stacking with rotation may become more sophisticated in a future version of Gum, so this behavior may change.
{% endhint %}

### Wraps Children

The [Wraps Children](wraps-children.md) property controls how stacking behaves beyond boundaries. For more information, see the [Wraps Children](wraps-children.md) page. In a wrapping stack, each row or column is the parent of its children on the other axis for positioning, so a centered child centers in its row. For more information see [Positioning Children Within a Row or Column](wraps-children.md#positioning-children-within-a-row-or-column).

### Reordering Children

Children of a container which uses the `Top To Bottom Stack` or `Left To Right Stack` are ordered according to their order in the tree view on the left. By default this is the order in which the children are added to a parent container.

<figure><img src="../../../.gitbook/assets/01_05 25 04.png" alt=""><figcaption><p>Item order in the Project tab determines the order of items in a stacked container</p></figcaption></figure>

Children can be reordered using the right-click menu on an instance.

![](<../../../.gitbook/assets/ReorderStackedChildren (1).gif>)

Alternatively, children order can be changed by clicking on the item in the tree view, holding down the ALT key, then pressing the up or down arrows.

<figure><img src="../../../.gitbook/assets/15_08 09 38.gif" alt=""><figcaption><p>Changing order with ALT+Arrow hotkey</p></figcaption></figure>

For more information on ordering, see the [Order](../general-properties/order.md) page.

### Leaving a Child Out of the Stack or Grid

A child with `Ignored By Parent Layout` set to true is skipped by its parent's stack or grid. It is positioned by its own `X` and `Y` as in a `Regular` container, and its siblings are placed as if it were not there. This is useful for a background or outline that covers a stacked component. For more information, see the [Ignored By Parent Layout](../general-properties/ignored-by-parent-layout.md) page.

## Auto Grid Horizontal and Auto Grid Vertical

`Auto Grid Horizontal` and `Auto Grid Vertical` layouts result in each child of the container being placed in its own cell. All position and size values are relative to the entire cell, so children can expand to fill their cell or be positioned according to any side or corner.

The following image shows a container with 4x4 auto grid. Each child is positioned relative to the top-left corner of each grid. In this case, each child has an `Absolute` `Width` and `Height` of `50` and the parent container is sized `256x256`. This results in each rectangle leaving a gap between itself and its neighbor.

<figure><img src="../../../.gitbook/assets/08_06 36 05.png" alt=""><figcaption><p>Blue ColoredRectangles in a Container using Children Layout of Auto Grid Horizontal</p></figcaption></figure>

The following shows a container with an `Auto Grid Horizontal` and `Vertical Cells` of 2, resulting in a 2x2 grid. As children are added to the container through copy/paste, each child is placed in its own cell.

<figure><img src="../../../.gitbook/assets/30_15 23 20.gif" alt=""><figcaption><p>Container using Auto Grid Horizontal creating a 2x2 grid</p></figcaption></figure>

The number of cells is controlled by the `Auto Grid Horizontal Cells` and `Auto Grid Vertical Cells`. Increasing the number of cells results in the rows or columns adjusting automatically.

<figure><img src="../../../.gitbook/assets/30_15 24 39.gif" alt=""><figcaption><p>Increasing Auto Grid Horizontal Cells adds additional columns</p></figcaption></figure>

Each child occupies one cell, and the order of the children controls the order of the placement in grids. The first child occupies the top-left row. If using `Auto Grid Horizontal`, each child is placed to the right of its preceding sibling, wrapping to the next line when reaching the end of a row. If using `Auto Grid Vertical`, each child is placed below its preceding sibling, wrapping to the next column when reaching the end of a column.

<figure><img src="../../../.gitbook/assets/30_15 29 21.gif" alt=""><figcaption><p>Auto Grid Vertical and Horizontal change the ordering of children</p></figcaption></figure>

Children can be reordered by using the alt+arrow key in the tree view, resulting in reordering just like when using a stacking `Children Layout`.

<figure><img src="../../../.gitbook/assets/30_15 26 55.gif" alt=""><figcaption><p>Alt+arrow changes the order of the selected item in the tree view, updating the positions in the grid</p></figcaption></figure>

Children treat their particular cell in the grid as their parent, so any sizes or positions will be based on their parent cell. In other words, if a child's `Width Units` is set to `Relative To Parent`, the parent in this case is the cell, not the entire Container instance.

<figure><img src="../../../.gitbook/assets/30_15 33 38.gif" alt=""><figcaption><p>Changing Anchor and Dock values results in children being placed relative to their particular cell</p></figcaption></figure>

The number of cells in a grid is determined by multiplying `Auto Grid Cells Horizontal` by `Auto Grid Cells Vertical`. If a container has more children than its total cells and if the container's size does not depend on its children, additional children spill over the bounds of the grid. The following animation shows a 3x3 grid using `Auto Grid Horizontal`. As more children are added, additional rows are added below the bounds of the grid.

<figure><img src="../../../.gitbook/assets/30_15 39 54.gif" alt=""><figcaption><p>Additional children can create rows or columns outside of the bounds of the grid.</p></figcaption></figure>

If the container has its `Width Units` or `Height Units` set to `Relative To Children`, then its size may adjust in response to adding more children. For more information, see the [Width Units](../general-properties/width-units.md#relative-to-children-and-auto-grid-horizontal) and [Height Units](../general-properties/height-units.md#relative-to-children-and-auto-grid-vertical) pages.

When using `Auto Grid Horizontal`, the number of columns is fixed, but additional rows can be added beyond the bounds of the container.

When using `Auto Grid Vertical`, the number of rows is fixed, but additional columns can be added beyond the bounds of the container.

### Stack Spacing

{% hint style="info" %}
Stack Spacing was added to Auto Grid in the January 2026 version of the Gum tool.
{% endhint %}

`Stack Spacing` can be used to separate cells in a grid. This is most commonly used when the grid's children use `Width Units` or `Height Units` of `Relative to Parent`.

The following shows a grid with children which fill their cells. Changing the `Stack Spacing` adds gaps between each child.

<figure><img src="../../../.gitbook/assets/14_06 11 58.gif" alt=""><figcaption><p>Stack Spacing in an Auto Grid</p></figcaption></figure>

### Auto Grid and Width/Height Units

If a container's `Children Layout` is set to `Auto Grid Horizontal` or `Auto Grid Vertical`, it can size itself according to the largest cell by using `Width Units` or `Height Units` of `Relative To Children`. For more information see the [Width Units](../general-properties/width-units.md#relative-to-children-and-auto-grid-horizontal) and [Height Units](../general-properties/height-units.md#relative-to-children-and-auto-grid-vertical) pages.

## Reverses Children

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

`Reverses Children` fills the children from the opposite end. A `Top to Bottom Stack` places its first child at the bottom and each next child above it. A `Left to Right Stack` places its first child at the right and each next child to its left. A wrapping stack, `Auto Grid Horizontal`, and `Auto Grid Vertical` start at the bottom-right corner.

<figure><img src="../../../.gitbook/assets/06_06 50 12.png" alt=""><figcaption><p>Text Instances in a reversed Top to Bottom Stack</p></figcaption></figure>

A child's `X` or `Y` value still adds space between the child and its previous sibling, and `Stack Spacing` still separates the children. The first child measures its `Y` from the bottom edge (or its `X` from the right edge).
