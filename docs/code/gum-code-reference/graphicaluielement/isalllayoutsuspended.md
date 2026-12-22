# IsAllLayoutSuspended

## Introduction

The static `IsAllLayoutSuspended` property skips layout for every `GraphicalUiElement`. While it is true, `UpdateLayout` returns right away, whether you call it yourself or a property change such as `Width` calls it. Each skipped layout is remembered on the element, and font loading is deferred until the next layout.

This property is false by default, which means layout is not suspended. It applies only to the thread that sets it, so a screen built on a background thread does not stop layout on the main thread.

To batch a layout change, call `GumService.SuspendLayout` and `ResumeLayout` instead of setting this property yourself. They set and clear it, and `ResumeLayout` lays out the skipped elements for you.

{% hint style="info" %}
**Shipping after December 2026:** `GumService.SuspendLayout` and `ResumeLayout` ship in the first release after December 5, 2026, or now if building Gum from source. Before this, use `IsAllLayoutSuspended` followed by `UpdateLayout` as shown below.
{% endhint %}

## Common Usage

By default changes to Gum immediately result in a layout. For example, consider the following code:

```csharp
// Initialize
var child = new ColoredRectangleRuntime();
parent.Children.Add(child);

child.X = 100;
child.Y = 200;
child.Width = 50;
child.Height = 30;
```

The parent in the code above may be sized according to its children. If so, any change to the child (X, Y, Width, and Height) cause the parent to update its layout. In addition, adding the child to the parent also results in a layout call. Furthermore, the parent may contain other children which would be updated in response to the parent. This code could result in hundreds or even thousands of layout calls.

However, typically a layout is not needed until all objects have been added and after all of their variables have been modified. Therefore, the following modifications could be made:

```csharp
// Initialize
GumUI.SuspendLayout();

var child = new ColoredRectangleRuntime();
parent.Children.Add(child);

child.X = 100;
child.Y = 200;
child.Width = 50;
child.Height = 30;

// Lays out every element whose layout was skipped while suspended
GumUI.ResumeLayout();
```

`ResumeLayout` lays out only the elements that changed while layout was suspended, wherever they are, parents first. An element that did not change is laid out only when a changed element's layout reaches it, such as a sibling in the same stack, so the same calls also suit changing a few elements in a large existing tree.

`GumUI` is the `GumService` property described on the [GumService](../gumservice-gumui/README.md) page. Code written against `IGumService` has the same two methods.

## Setting IsAllLayoutSuspended Directly

Setting the property yourself also suspends layout, but nothing is laid out when it is set back to false:

```csharp
// Initialize
GraphicalUiElement.IsAllLayoutSuspended = true;

var child = new ColoredRectangleRuntime();
parent.Children.Add(child);

child.X = 100;
child.Y = 200;
child.Width = 50;
child.Height = 30;

GraphicalUiElement.IsAllLayoutSuspended = false;
// after resuming layouts, explicitly call layout at the top level:
parent.UpdateLayout();
```

Elements keep their old positions and sizes until you call `UpdateLayout`, which must come after the flag is false. `parent.UpdateLayout()` lays out `parent` and every element below it, including elements that did not change, and misses elements outside `parent` that changed, which `GumService.ResumeLayout` lays out.

A `GumService.SuspendLayout` and `ResumeLayout` pair called while the flag is true leaves it true, and its changes wait for your `UpdateLayout` too.

Without any suspension, each change also lays out only what it affects, so a few changes are often cheaper with layout left running. [Updating UI Every Frame](../../performance-and-optimization/updating-ui-every-frame.md#batch-changes-that-resize-elements) compares the two.

## Text While Layout Is Suspended

Changing a text's `Text` wraps the new text right away, using the width from the last layout. A change to the text's width is part of layout, so the text wraps again for its new width when layout runs.

## Code Example - Measuring Layout Calls

The UpdateLayoutCallCount property can be used to measure the number of UpdateLayout calls. It can be used to compare the number of layout calls reduced by suspending layout.

For example, the following code can be used to display layout calls:

```csharp
// Initialize
var layoutCountBefore = GraphicalUiElement.UpdateLayoutCallCount;
var stackingContainer = new ContainerRuntime();

stackingContainer.Width = 200;
stackingContainer.ChildrenLayout = Gum.Managers.ChildrenLayout.LeftToRightStack;
stackingContainer.StackSpacing = 3;
stackingContainer.WrapsChildren = true;
stackingContainer.Y = 10;
stackingContainer.Height = 10;
stackingContainer.HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;

for (int i = 0; i < 70; i++)
{
    var rectangle = new ColoredRectangleRuntime();
    stackingContainer.Children.Add(rectangle);
    rectangle.Width = 7;
    rectangle.Height = 7;
}

Root.Children.Add(stackingContainer);
var layoutCountAfter = GraphicalUiElement.UpdateLayoutCallCount;
System.Diagnostics.Debug.WriteLine($"Number of layout calls: {layoutCountAfter - layoutCountBefore}");
```

This produces a large number of layouts:

```
Number of layout calls: 919
```

We can add additional code to suppress layouts until we are finished adding all children:

```csharp
// Initialize
var layoutCountBefore = GraphicalUiElement.UpdateLayoutCallCount;
var stackingContainer = new ContainerRuntime();

GumUI.SuspendLayout(); // <---------New
stackingContainer.Width = 200;
stackingContainer.ChildrenLayout = Gum.Managers.ChildrenLayout.LeftToRightStack;
stackingContainer.StackSpacing = 3;
stackingContainer.WrapsChildren = true;
stackingContainer.Y = 10;
stackingContainer.Height = 10;
stackingContainer.HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;

for (int i = 0; i < 70; i++)
{
    var rectangle = new ColoredRectangleRuntime();
    stackingContainer.Children.Add(rectangle);
    rectangle.Width = 7;
    rectangle.Height = 7;
}

Root.Children.Add(stackingContainer);
GumUI.ResumeLayout(); // <---------New
var layoutCountAfter = GraphicalUiElement.UpdateLayoutCallCount;
System.Diagnostics.Debug.WriteLine($"Number of layout calls: {layoutCountAfter - layoutCountBefore}");
```

This results in far fewer layout calls:

```
Number of layout calls: 144
```

This flag also defers font atlas generation when font properties are set on a `TextRuntime`; see [Font Performance](../../files-and-fonts/font-performance.md) for that application.
