# Migrating to 2026 December

## Introduction

This page lists the changes that may need code updates when moving from `2026 November` to `2026 December`.

{% hint style="info" %}
Available in December 2026, or now if building Gum from source.
{% endhint %}

## Forms

### TextBox Text Is Not Reformatted While the User Types

A `TextBox` or `PasswordBox` bound with `UpdateSourceTrigger.PropertyChanged` now keeps the typed text until editing ends (focus leaves or Enter), instead of showing the view model's value after every keystroke.

If your view model reformats or clamps the value, the box shows the result when editing ends. A change the view model makes on its own still shows immediately.

Previously, typing `1.50` into a `float` box turned into `1.5` while the user was still typing.

### Multi-Line TextBox Selection Height Follows the Line Height

In a multi-line `TextBox`, the selection highlight's `Height` is now set to the font's line height when its `HeightUnits` is `Absolute`.

To keep your own height, set the selection instance's `HeightUnits` to a unit other than `Absolute`.

See [Properties Set by Forms Controls](../../code/styling/properties-set-by-forms-controls.md) for everything the control writes to its Visual.

### Thumb Members Moved From RangeBase to ThumbRangeBase

`SmallChange`, `LargeChange`, `IsMoveToPointEnabled`, `ValueChangeCompleted`, `ValueChangedByUi`, `Track` and the thumb drag methods moved from `RangeBase` to `ThumbRangeBase`.

Change a variable or base class of type `RangeBase` that uses them to `ThumbRangeBase`. Code typed as `Slider` or `ScrollBar` does not change.

❌ Old:

```csharp
// Initialize
RangeBase range = slider;
range.SmallChange = 5;
```

✅ New:

```csharp
// Initialize
ThumbRangeBase range = slider;
range.SmallChange = 5;
```

`ProgressBar` also derives from `RangeBase` but has no thumb, so these members now live only on `Slider` and `ScrollBar`.

### Text-Based Forms Components Build as DefaultFromFileTextRuntime

A Forms component whose base is Text now builds by name as `DefaultFromFileTextRuntime<TControl>` (a `TextRuntime`). A StackPanel or Panel component whose base is Sprite, NineSlice or a shape builds as `DefaultFromFileRuntime<TControl>`.

Cast to the new type, or to `TextRuntime`:

❌ Old:

```csharp
// Initialize
var visual = (DefaultFromFileLabelTextRuntime)label.Visual;
```

✅ New:

```csharp
// Initialize
var visual = (TextRuntime)label.Visual;
```

### TextBoxBase Word Helpers Replaced

The protected `GetCtrlBeforeTarget`, `GetSpaceIndexBefore` and `GetSpaceIndexAfter` methods are removed from `TextBox` and `PasswordBox`.

In a subclass, call `GetPreviousWordStart(int index)` in place of `GetCtrlBeforeTarget`. It returns the start of the previous word (`int`) rather than the index of a space. `GetSpaceIndexBefore` and `GetSpaceIndexAfter` have no replacement, so move that logic into your subclass.

## Binding

Visuals (`GraphicalUiElement` and every `*Runtime`) now bind through the same engine as Forms controls, so these rules apply to both.

### Bound Properties Reset When There Is No BindingContext

A bound property (or bound `Items` collection) now shows its `FallbackValue`, or the value it held before binding, whenever its element has no `BindingContext`. This happens when `BindingContext` is set to null, the element leaves the parent it inherited from, a bound `BindingContext` resolves to null, or a screen is removed from the root.

What to do depends on what your code relied on:

* **Setting `BindingContext` to null to follow the parent again:** call `ClearBindingContext()`.

  ```csharp
  // Initialize
  // Before
  label.BindingContext = null;
  // After
  label.ClearBindingContext();
  ```
* **A screen clears its context while still visible:** clear it after hiding the screen, or set `FallbackValue`.
* **A panel bound to a property such as `SelectedItem` showed the parent's values while it was null:** bind its children to the parent's view model directly, or set `FallbackValue`.
* **A hidden screen must keep up with its view model:** keep it in the root and set `Visible` to `false`.
* **A control with bound `Items` moves by removing and re-adding:** assign its `Parent` directly, or it loses its selection and scroll position.
* **Code after `ClearBinding` expected null, `0` or `false`:** assign that value yourself. `ClearBinding` now restores the value from before binding.

Previously the property kept the last view model value, so a cleared screen showed stale data.

### Missing or Unconvertible Values Set the Default

A binding path the view model lacks, or a value that does not convert (such as `"yes"` bound to `Visible`), now sets `FallbackValue` or the property's default and logs one `[Gum]` warning.

Fix the path, convert the value in the view model, or use a `Converter`. Clamp values bound to a `byte` property such as alpha, since an out-of-range number now sets `0`. A `decimal` bound to an `int` now rounds instead of truncating.

Previously a missing member kept the old value and a bad conversion threw.

### Two Bindings to One ViewModel Property Both Stay

Binding two properties of one visual to the same view model property now keeps both bindings. Previously the second replaced the first.

If you relied on that, remove the first binding.

### PushValueToViewModel Follows the Forms Rules

`PushValueToViewModel` in a derived visual now skips read-only properties and fields with a warning instead of throwing, writes the item for an indexed path such as `Names[0]`, and writes nothing for a `OneWay` binding.

If you relied on the exception or on the indexed item staying unchanged, bind that property with `Mode = BindingMode.OneWay`.

### Forms Controls Read ViewModel Fields

A Forms control binding now reads a public view model field, as visual bindings already did.

If a field's name matches a path that used to show its `FallbackValue`, rename the field or bind to a property.

### ViewModel Events Follow BindingContext Changes

A view model event bound to a method now moves to the new `BindingContext` when it changes.

Remove code that subscribes to the new view model's event by hand, or the method runs twice.

### Obsolete Members

`GraphicalUiElement.PropertyUnsubscribeCallCount` and `GetTypeCallCount` always return `0`; delete references to them. `GraphicalUiElement.ConvertValue` is obsolete; use a `Converter` on the `Binding`.

## Raylib

### Gum Draws With Normal Blending

Gum now draws each element with `Normal` blending unless its `Blend` says otherwise, and `Draw()` leaves Raylib in `Normal` blending.

Set `Blend` on the Gum elements instead of wrapping Gum drawing in your own blend mode, and call `BeginBlendMode` again after `Draw()` for your own drawing.

❌ Old:

```csharp
// Draw
Raylib.BeginBlendMode(BlendMode.Additive);
GumUI.Draw();
Raylib.EndBlendMode();
```

✅ New:

```csharp
// Initialize
sprite.Blend = Blend.Additive;

// Draw
GumUI.Draw();
```

Gum now looks the same whatever blend mode your game left set.

### Color Operation Shader Classes Merged

`AdditiveColorOverlayShader` and `ColorTextureAlphaShader` are now one class, `ColorOperationShader`. `Renderer.AdditiveColorOverlayShader` and `BatchDrawCallCounter.BeginBlendModeAddColorPreserveDestinationAlpha` are removed.

Delete any code that binds these shaders around a draw, since Gum binds them itself. `Renderer.ColorTextureAlphaShader` keeps its name and is now a `ColorOperationShader`.

## Silk.NET

### Initialize Takes the Window

`GumService.Default.Initialize` for Silk.NET now takes the `IWindow`. Gum owns the SkiaSharp surface, input context and resize handling, and `Draw()` resets Skia's GL state and flushes.

❌ Old:

```csharp
GumUI.Initialize(surface.Canvas, window.CreateInput(), "Content/GumProject/GumProject.gumj");
// ... on resize: recreate surface, GumUI.SystemManagers.Canvas = ..., GumUI.HandleResize(...)
// ... each frame:
grContext.ResetContext();
GumUI.Draw();
surface.Canvas.Flush();
```

✅ New:

```csharp
GumUI.Initialize(window, "Content/GumProject/GumProject.gumj");
GumUI.UseGamepadDefaults();
// ... each frame:
GumUI.Draw();
```

Delete your `GRGlInterface`, `GRContext`, `GRBackendRenderTarget` and `SKSurface` setup, your `window.Resize` handling, the `FrameworkElement.GamePadsForUiControl` wiring, and the `GraphicalUiElement.CanvasWidth`/`CanvasHeight` assignment. Your game still clears the framebuffer before `Draw()` and calls `window.GLContext.SwapBuffers()` after it.

See [Silk.NET setup](../../code/getting-started/setup/adding-initializing-gum/silk.net.md).

## KNI with Skia

### Initialize and Draw Take No Canvas

`GumService.Default.Initialize(this)` and `Draw()` take no canvas. Gum owns the Skia render target, resizes it with the back buffer, and draws it onto the back buffer in `Draw()`.

❌ Old:

```csharp
// Initialize
base.Initialize();
GumService.Default.Initialize(this);
// ... in Draw: create or resize a SkiaRenderTarget2D, then
_canvas.Begin();
GumService.Default.HandleResize(width, height); // only after a resize
GumService.Default.Draw(_canvas.Canvas);
_canvas.End();
```

✅ New:

```csharp
// Initialize
GumUI.Initialize(this);
base.Initialize();

// Draw
GraphicsDevice.Clear(Color.CornflowerBlue);
GumUI.Draw();
```

Delete your `SkiaRenderTarget2D`, `SkiaRenderer.Initialize` call and resize code. If you draw with `GumBatch`, call `Begin` and `End` before or after `GumUI.Draw()`, never around it.

See [KNI with Skia setup](../../code/getting-started/setup/adding-initializing-gum/kni-skia.md).

## BRUTAL

### Package and Initialize

The preview package `Gum.Brutal` is replaced by `Gum.Brutal.OGL` (OpenGL) and `Gum.Brutal.Vulkan`, and Gum now owns the Skia context and render target.

Reference one of the new packages and pass the window to `Initialize`:

❌ Old:

```csharp
GumService.Default.Initialize(window, 800, 450, "Content/GumProject/GumProject.gumj");
// ... each frame: your own SkiaRenderTarget2D, then
GumService.Default.Draw(target.Canvas);
```

✅ New (OpenGL):

```csharp
GumUI.Initialize(window, "Content/GumProject/GumProject.gumj");
// ... each frame:
GumUI.Draw();
window.SwapBuffers();
```

Delete your Skia context and render target, and clear the framebuffer before `Draw()`. The Vulkan `Initialize` arguments are on the setup page.

See [BRUTAL setup](../../code/getting-started/setup/adding-initializing-gum/brutal.md).

## Stride

### Direct3D Needs net10.0-windows7.0

A project using Direct3D11 or Direct3D12 must target `net10.0-windows7.0`. On plain `net10.0` only Vulkan works, and `Initialize` throws `NotSupportedException`.

See [Stride setup](../../code/getting-started/setup/adding-initializing-gum/stride.md#skia-render-path).

## Unity

### GumRenderer Draws Only on the GPU

`GumRenderer.ForceCpu` and `IsUsingGpu` are removed. Delete any code that sets or reads them.

## Skia Hosts

### UseKeyboardDefaults, UseGamepadDefaults and UseSingleThreadedAsync Need `using Gum;`

These three calls are now extension methods in the `Gum` namespace. Add `using Gum;` to any file that calls them, or the call fails with CS1061.

### Theme Packages Renamed to `.Skia`

The `Gum.Themes.<Name>.SilkNet` and `Gum.Themes.<Name>.KniSkia` packages are now one `Gum.Themes.<Name>.Skia` package per theme. Replace the old reference, for example `Gum.Themes.DarkPro.Skia` in place of `Gum.Themes.DarkPro.SilkNet`.

See [Themes](../../code/styling/themes/README.md).

### Blend Defaults to Normal

Skia shapes, `Sprite`, `NineSlice` and `Text` now default `Blend` to `Normal` instead of `null`, and draw the same as before.

To find out whether a blend was set, compare against `Normal` instead of `null`:

❌ Old:

```csharp
// Update
if (renderable.Blend != null)
```

✅ New:

```csharp
// Update
if (renderable.Blend != Gum.RenderingLibrary.Blend.Normal)
```

### Loaded Textures Are Shared

Every sprite and nine slice using a loaded texture shares one copy of its pixels, so editing them in place changes all of them.

Edit a copy and assign the copy to `Texture`. See [Editing a Loaded Texture on SkiaSharp](../../code/files-and-fonts/file-loading.md#editing-a-loaded-texture-on-skiasharp).

## KNI

### KNI 4.3 Is Required

`Gum.KNI`, `Gum.KniSkia` and `Gum.Shapes.KNI` now need KNI `4.3.9001`.

Update every `nkast.Xna.Framework*` and `nkast.Kni.Platform.*` reference from `4.2.9001` to `4.3.9001`, then follow [KNI's 4.2 to 4.3 migration guide](https://github.com/kniEngine/kni/blob/main/Documentation/articles/migrate_4_2.md).

## BBCode

### Tag Names Are PascalCase

`BbCodeParser.KnownTags`, `TextTagSpan.Name` and `FoundTag.Name` now use PascalCase names such as `Color` and `IsBold`, whatever casing the text used. Tags render the same.

Compare tag names without case:

❌ Old:

```csharp
// Update
if (tag.Name == "link")
```

✅ New:

```csharp
// Update
if (string.Equals(tag.Name, "link", System.StringComparison.OrdinalIgnoreCase))
```
