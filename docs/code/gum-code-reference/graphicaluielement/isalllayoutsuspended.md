# IsAllLayoutSuspended

## Introduction

The static `IsAllLayoutSuspended` property skips layout for every `GraphicalUiElement`. While it is true, `UpdateLayout` returns right away, whether you call it yourself or a property change such as `Width` calls it. Each skipped layout is remembered on the element, and font loading is deferred until the next layout.

This property is false by default, which means layout is not suspended. It applies only to the thread that sets it, so a screen built on a background thread does not stop layout on the main thread.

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

Setting `IsAllLayoutSuspended` back to false does not lay anything out. Elements keep their old positions and sizes until you call `UpdateLayout`, which must come after the flag is false.

## What the Final UpdateLayout Costs

`parent.UpdateLayout()` lays out `parent` and every element below it, including elements that did not change. This suits building new UI, where every element needs a first layout anyway.

To change a few elements in a large existing tree, use `SuspendLayout` and `ResumeLayout` on the element instead. `ResumeLayout` lays out only the elements that changed while suspended:

```csharp
// Update
parent.SuspendLayout(recursive: true);

child.Width = 60;
child.Height = 40;

// Lays out only child and what it affects, such as a parent sized by its children
parent.ResumeLayout(recursive: true);
```

## Text While Layout Is Suspended

Changing a text's `Text` wraps the new text right away, using the width from the last layout. A change to the text's width is part of layout, so the text wraps again for its new width when layout runs.

## Code Example - Measuring Layout Calls

The UpdateLayoutCallCount property can be used to measure the number of UpdateLayout calls. It can be used to compare the number of layout calls reduced by using IsAllLayoutSuspended.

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
Number of layout calls: 5749
```

We can add additional code to suppress layouts until we are finished adding all children:

```csharp
// Initialize
var layoutCountBefore = GraphicalUiElement.UpdateLayoutCallCount;
var stackingContainer = new ContainerRuntime();

GraphicalUiElement.IsAllLayoutSuspended = true;// <---------New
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
GraphicalUiElement.IsAllLayoutSuspended = false; // <---------New
stackingContainer.UpdateLayout(); // <---------New
var layoutCountAfter = GraphicalUiElement.UpdateLayoutCallCount;
System.Diagnostics.Debug.WriteLine($"Number of layout calls: {layoutCountAfter - layoutCountBefore}");
```

This results in far fewer layout calls:

```
Number of layout calls: 141
```

This flag also defers font atlas generation when font properties are set on a `TextRuntime`; see [Font Performance](../../files-and-fonts/font-performance.md) for that application.
