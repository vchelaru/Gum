# GumService (GumUI)

## Introduction

GumService provides access to common Gum objects and methods. It simplifies initialization, updating, and drawing the Gum system. Typically the Default instance is used in games, and a property can be created at class scope to reduce boilerplate code.

Many documentation pages create a property named GumUI as shown in the following code:

```csharp
GumService GumUI => GumService.Default;
```

## GumService and IGumService

`GumService` is the concrete service for your platform, and it is the most convenient choice for most games.

`IGumService` is the interface for code that should work on several runtimes, and for projects that expect to migrate between them. Both are supported.

## Update and Draw

Samples on other pages write the per-frame calls as `GumUI.Update(gameTime);` and `GumUI.Draw();`. The value of `gameTime` depends on your runtime, and its setup page shows where it comes from:

* MonoGame, KNI, and FNA pass the `GameTime` that the game's `Update` receives.
* Raylib passes the seconds from `Raylib.GetTime()` as a `double`.
* Silk.NET, SDL3, BRUTAL, and general SkiaSharp hosts pass the total seconds since the game started as a `double`.
* Godot passes the `delta` that `_Process` receives.
* Stride and Unity call `Update` and `Draw` for you, so skip both. See the [Stride](../../getting-started/setup/adding-initializing-gum/stride.md) and [Unity](../../getting-started/setup/adding-initializing-gum/unity.md) setup pages.

## Initialize

`Initialize` is called in all Gum projects. This method performs the following:

* Internally creates all Gum systems
* Optionally loads a Gum project (.gumj)
* Specifies the version of code-only visuals to use

`Initialize` is typically called in the Game class or other top-level class depending on your current platform.

### Loading a Gum Project (.gumj/.gumx)

To load a Gum project, pass its path to `Initialize` as shown on the [Loading a Gum Project](../../getting-started/setup/loading-a-gum-project-.gumx.md) page, such as `"GumProject/GumProject.gumj"`.

This path assumes that the Gum project is located in the following path relative to your .csproj file:

```
Content/GumProject/GumProject.gumj
```

If the Gum project is located outside of the Content folder, it can be loaded using a number of techniques:

1. Prefix the path with "../". For example the path `"../resources/GumProject/GumProject.gumj"` loads a Gum project located in a resources folder.
2. Set `FileManager.RelativeDirectory = "resources/";` prior to loading, then pass `"GumProject/GumProject.gumj"`.
3. Set an absolute path, such as `"c:/Gum/GumProject.gumj"`. Be careful specifying an absolute path as this may prevent your project from running on other machines.

## Batching Layout Changes

Every change to a visual, such as setting `Width` or adding a child, lays it out right away. To make many changes and lay them out once, call `SuspendLayout` before the changes and `ResumeLayout` after them:

```csharp
// Initialize
GumUI.SuspendLayout();

var child = new ColoredRectangleRuntime();
parent.Children.Add(child);
child.Width = 50;
child.Height = 30;

GumUI.ResumeLayout();
```

`ResumeLayout` lays out the elements whose layout was skipped while suspended, parents first, wherever they are in the UI. Elements that did not change are laid out only when a changed element's layout reaches them. Pairs can be nested: layout runs at the outermost `ResumeLayout`, so call `ResumeLayout` once for every `SuspendLayout`. If one is missed, layout stays off until you set `GraphicalUiElement.IsAllLayoutSuspended` to false. See [IsAllLayoutSuspended](../graphicaluielement/isalllayoutsuspended.md) for details and layout call counts.

{% hint style="info" %}
**Shipping after December 2026:** `GumService.SuspendLayout` and `ResumeLayout` ship in the first release after December 5, 2026, or now if building Gum from source. Before this, use `IsAllLayoutSuspended` followed by `UpdateLayout`.
{% endhint %}

## More Than One GumService

Most games use one GumService. If you create a second one with `new GumService()`, `IGumService.Default` (and `GumService.Default`) is the service that code runs as. The first service to call `Initialize` becomes the default and a second `Initialize` leaves it alone. `Update` and `Draw` make their own service the default for the length of the call, so event handlers see the service that raised them.

Assign the default yourself before you build or change another service's elements from outside its `Update`, for example `IGumService.Default = editorService;`. Changing a font or a source file on an element finds its own service, so those do not need the assignment.

All services share one content cache. `LoaderManager.Self.DisposeAndClear()` unloads the content for every service, and a service's `Uninitialize` only does this when it is the last one left. If you installed your own `SynchronizationContext`, see [Async Programming](../../async-programming.md) for how to keep `await` continuations on the right service.
