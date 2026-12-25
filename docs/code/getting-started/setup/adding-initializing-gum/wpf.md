# WPF

## Introduction

This page assumes you have an existing WPF project. This can be a new or existing project.

## Adding Source

There is no Gum NuGet package for WPF, so projects must link directly to source.

To add source, first clone the Gum repository: [https://github.com/vchelaru/Gum](https://github.com/vchelaru/Gum)

If you have already added the Gum NuGet package to your project, remove it.

Add the following projects to your solution:

* \<Gum Root>/Runtimes/SkiaGum.Wpf.csproj
* \<Gum Root>/SkiaGum/SkiaGum.csproj
* \<GumRoot>/GumCommon/GumCommon.csproj

Next, add SkiaGum.Wpf as a project reference in your game project. Your project might look like this depending on the location of the Gum repository relative to your game project:

```xml
<ProjectReference Include="..\Gum\Runtimes\SkiaGum.Wpf.csproj" />
```

## Adding a ColoredCircle (Testing the Setup)

You can add `GumSKElement` instances to any page or component. GumSKElement is a view which inherits from `SKElement` so it can be used as a regular Skia canvas, but it also allows adding of Gum runtime elements. To add a `GumSKElement`:

UNDER CONSTRUCTION

## Playing Animations

`GumSKElement` doesn't advance animations by itself. To play .achx, Lottie and state animations, call `AnimateSelf` on its children and redraw it, for example from a timer:

```csharp
// Initialize
var stopwatch = System.Diagnostics.Stopwatch.StartNew();
var timer = new System.Windows.Threading.DispatcherTimer { Interval = System.TimeSpan.FromMilliseconds(16) };
timer.Tick += (_, _) =>
{
    double seconds = stopwatch.Elapsed.TotalSeconds;
    stopwatch.Restart();
    foreach (var child in SkiaElement.Children)
    {
        child.AnimateSelf(seconds);
    }
    SkiaElement.InvalidateSurface();
};
timer.Start();
```
