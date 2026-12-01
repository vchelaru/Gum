# Migrating to 2026 December

## Introduction

This page discusses breaking changes and other considerations when migrating from `2026 November` to `2026 December`. The December 2026 release is not out yet, so this page describes changes on the main branch and may grow before the release.

{% hint style="info" %}
Available in December 2026, or now if building Gum from source.
{% endhint %}

## Forms

### TextBox Text Is Not Reformatted While the User Types

A `TextBox` or `PasswordBox` bound with `UpdateSourceTrigger.PropertyChanged` now keeps the text the user types until editing ends (focus leaves or the user presses Enter). Previously the view model's value replaced the text after every keystroke, so typing `1.50` into a `float` box ended as `1.5`. A change the view model makes on its own still shows immediately.

You are affected if your view model reformats or clamps the value and you expect the box to show the result while the user is still typing.

### Multi-Line TextBox Selection Height Follows the Line Height

In a multi-line `TextBox`, the selection highlight's `Height` is now set to the font's line height when the selection instance's `HeightUnits` is `Absolute`. You are affected if you set a different absolute height on it on purpose. To keep control of the height, set its `HeightUnits` to a unit other than `Absolute`.

See [Properties Set by Forms Controls](../../code/styling/properties-set-by-forms-controls.md) for everything the control writes to its Visual.

### Thumb Members Moved From RangeBase to ThumbRangeBase

`SmallChange`, `LargeChange`, `IsMoveToPointEnabled`, `ValueChangeCompleted`, `ValueChangedByUi`, `Track` and the thumb drag methods moved from `RangeBase` to the new `ThumbRangeBase`, which `Slider` and `ScrollBar` derive from. If a variable of type `RangeBase` reads one of them, or you subclass `RangeBase` directly, change the type to `ThumbRangeBase`. Code that uses `Slider` or `ScrollBar` does not change.

### Text-Based Forms Components Build as DefaultFromFileTextRuntime

A Forms component whose base is Text (a Label, or any other control such as a Button) now builds by name as `DefaultFromFileTextRuntime<TControl>`, a `TextRuntime`, in place of `DefaultFromFileLabelTextRuntime` or `DefaultFromFile<Control>Runtime`. A StackPanel or Panel component whose base is Sprite, NineSlice or a shape builds as `DefaultFromFileRuntime<TControl>`. If your code casts such a visual to its old type, cast to the new type or to `TextRuntime`.

### TextBoxBase Word Helpers Replaced

If you subclass `TextBox` or `PasswordBox`, the protected `GetCtrlBeforeTarget`, `GetSpaceIndexBefore` and `GetSpaceIndexAfter` methods are removed. `GetPreviousWordStart(int index)` replaces `GetCtrlBeforeTarget`; it returns `int` and the start of the previous word rather than the index of a space. `GetSpaceIndexBefore` and `GetSpaceIndexAfter` have no replacement, so move any logic that depended on them into your subclass.

## Binding

Visuals (`GraphicalUiElement` and every `*Runtime`) now bind through the same engine as Forms controls, so the rules below apply to both.

### Bound Properties Reset When There Is No BindingContext

A bound property now shows the binding's `FallbackValue` (or the value it held before it was bound) whenever its element has no `BindingContext`. Previously it kept the last view model value. This happens when:

* `BindingContext` is set to null. Setting it to null now means "no view model", even when the parent has one.
* The element leaves the parent it inherited its context from.
* A `BindingContext` bound with `SetBinding(nameof(BindingContext), path)` resolves to null. The element no longer falls back to its parent's view model.
* A screen is removed from the root. It keeps its `BindingContext` but stops updating until `AddToRoot` is called again.

A bound `Items` collection on a `ListBox`, `ComboBox` or other items control empties the same way.

You are affected if:

* **A screen clears its context while still visible**, for example during a transition. Clear it after the screen is hidden, or set `FallbackValue`.
* **Code sets `BindingContext` to null so the element follows its parent again.** Call `ClearBindingContext()` instead:

  ```csharp
  // Initialize
  // Before
  label.BindingContext = null;
  // After
  label.ClearBindingContext();
  ```
* **A panel bound to a property such as `SelectedItem` showed the parent's values while that property was null.** Bind its children to the parent's view model directly, or set `FallbackValue`.
* **A hidden screen must keep up with its view model.** Keep it in the root and set `Visible` to `false` instead of removing it.
* **You move a control with bound `Items` by removing it from one parent and adding it to another.** It loses its selection and scroll position. Assign its `Parent` directly instead.

`ClearBinding` also restores the value the property held before it was bound, where it used to set null, `0` or `false`. Assign the value you want after `ClearBinding` if you relied on that.

### Missing or Unconvertible Values Set the Default

A binding path naming a member the view model does not have, or a value that does not convert to the property's type (such as `"yes"` bound to `Visible`), now sets the property to `FallbackValue` or its default, with one `[Gum]` warning. Previously the first kept the current value and the second threw. A number outside a `byte` property's range now sets `0` instead of clamping, so an alpha computed slightly above 255 makes the element invisible. A `decimal` bound to an `int` now rounds instead of truncating.

You are affected if you relied on any of the old results. Fix the path, convert or clamp the value in the view model, or use a `Converter`.

### Two Bindings to One ViewModel Property Both Stay

Binding two properties of one visual to the same view model property now keeps both bindings. Previously the second removed the first. If you relied on that, remove the first binding.

### PushValueToViewModel Follows the Forms Rules

`PushValueToViewModel` in a derived visual now skips a view model property with no setter or a field (with one `[Gum]` warning) instead of throwing, writes the item for a path ending in an index such as `Names[0]`, and writes nothing when the binding's `Mode` is `OneWay`. If a view model relied on the exception or on the indexed item staying unchanged, bind that property with `Mode = BindingMode.OneWay`.

### Forms Controls Read ViewModel Fields

A Forms control binding now reads a public view model field, as a visual binding already did. If a field's name matches a binding path that used to show its `FallbackValue`, rename the field or bind to a property.

### ViewModel Events Follow BindingContext Changes

A view model event bound to a method now moves to the new `BindingContext` whenever it changes. Remove any code that subscribes to the new view model's event by hand, or the method runs twice.

### Obsolete Members

`GraphicalUiElement.PropertyUnsubscribeCallCount` and `GetTypeCallCount` are obsolete and always `0`; delete references to them. `GraphicalUiElement.ConvertValue` is obsolete; use a `Converter` on the `Binding` instead.

## Raylib

### Gum Draws With Normal Blending

Gum now draws every element with `Normal` blending unless the element's `Blend` says otherwise, and `Draw()` leaves Raylib in `Normal` blending. Previously an element with no `Blend` set used whatever blend mode your game had set.

If you wrap Gum drawing in your own blend mode, set `Blend` on the Gum elements instead, such as `sprite.Blend = Blend.Additive`. Call `BeginBlendMode` again after `Draw()` for your own drawing.

### Color Operation Shader Classes Merged

`AdditiveColorOverlayShader` and `ColorTextureAlphaShader` are replaced by one class, `ColorOperationShader`, and `Renderer.AdditiveColorOverlayShader` and `BatchDrawCallCounter.BeginBlendModeAddColorPreserveDestinationAlpha` are removed. Gum binds these shaders itself, so delete any code that binds them around a draw. `Renderer.ColorTextureAlphaShader` keeps its name but is now a `ColorOperationShader`.

## Silk.NET

### Initialize Takes the Window

`GumService.Default.Initialize` for Silk.NET now takes the `IWindow`, and Gum owns the SkiaSharp surface, the input context, and resize handling. `Draw()` resets Skia's GL state and flushes itself.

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
// ... each frame:
GumUI.Draw();
```

Add `GumUI.UseGamepadDefaults();` after `Initialize`. Delete your `GRGlInterface`, `GRContext`, `GRBackendRenderTarget`, and `SKSurface` setup, your `window.Resize` handling, the `FrameworkElement.GamePadsForUiControl` wiring, and the manual `GraphicalUiElement.CanvasWidth`/`CanvasHeight` assignment. Your game still clears the framebuffer before `Draw()` and calls `window.GLContext.SwapBuffers()` after it.

See [Silk.NET setup](../../code/getting-started/setup/adding-initializing-gum/silk.net.md).

## KNI with Skia

### Initialize and Draw Take No Canvas

`GumService.Default.Initialize(this)` and `Draw()` take no canvas. Gum owns the Skia render target, resizes it with the back buffer, and composites it onto the back buffer in `Draw()`. The `Initialize` overloads taking an `SKCanvas` or a fixed width and height are removed.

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

Delete your `SkiaRenderTarget2D`, your `SkiaRenderer.Initialize` call, and your resize code. Clear the back buffer yourself before `Draw()`, since Gum draws over it. If you draw with `GumBatch`, call `Begin` and `End` before or after `GumUI.Draw()`, never around it.

See [KNI with Skia setup](../../code/getting-started/setup/adding-initializing-gum/kni-skia.md).

## BRUTAL

### Package and Initialize

The preview package `Gum.Brutal` is replaced by `Gum.Brutal.OGL` (OpenGL) and `Gum.Brutal.Vulkan`. Reference one of them. `Initialize` takes the window (OpenGL) or the window plus your Vulkan objects, and Gum owns the Skia context and render target.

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

Delete your Skia context and render target, and clear the framebuffer yourself before `Draw()`. For Vulkan, the `Initialize` arguments are in the setup page.

See [BRUTAL setup](../../code/getting-started/setup/adding-initializing-gum/brutal.md).

## Stride

### Direct3D Needs net10.0-windows7.0

A project that uses Direct3D11 or Direct3D12 must target `net10.0-windows7.0`. On plain `net10.0` only Vulkan works, and `Initialize` throws a `NotSupportedException`.

See [Stride setup](../../code/getting-started/setup/adding-initializing-gum/stride.md#skia-render-path).

## Unity

### GumRenderer Draws Only on the GPU

`GumRenderer.ForceCpu` and `IsUsingGpu` are removed. Delete any code that sets or reads them.

## Skia Hosts

### UseKeyboardDefaults, UseGamepadDefaults and UseSingleThreadedAsync Need `using Gum;`

On the Skia hosts these three calls are now extension methods in the `Gum` namespace. Add `using Gum;` to any file that calls them, or the call fails with CS1061.

### Theme Packages Renamed to `.Skia`

The `Gum.Themes.<Name>.SilkNet` and `Gum.Themes.<Name>.KniSkia` packages are replaced by one `Gum.Themes.<Name>.Skia` package per theme. Replace the old package with the `.Skia` one, for example `Gum.Themes.DarkPro.Skia` in place of `Gum.Themes.DarkPro.SilkNet`.

See [Themes](../../code/styling/themes/README.md).

### Blend Defaults to Normal

The Skia renderables (shapes, `Sprite`, `NineSlice` and `Text`) now default `Blend` to `Normal` instead of `null`, and draw the same as before. If your code checks `renderable.Blend != null` to find out whether a blend was set, compare against `Gum.RenderingLibrary.Blend.Normal` instead.

### Loaded Textures Are Shared

Every sprite and nine slice that uses a loaded texture shares one copy of its pixels, so editing them in place changes all of them. Edit a copy and assign the copy to `Texture` instead.

See [Editing a Loaded Texture on SkiaSharp](../../code/files-and-fonts/file-loading.md#editing-a-loaded-texture-on-skiasharp).

## KNI

### KNI 4.3 Is Required

`Gum.KNI`, `Gum.KniSkia` and `Gum.Shapes.KNI` now need KNI `4.3.9001`. Update every `nkast.Xna.Framework*` and `nkast.Kni.Platform.*` package reference from `4.2.9001` to `4.3.9001`, then follow [KNI's 4.2 to 4.3 migration guide](https://github.com/kniEngine/kni/blob/main/Documentation/articles/migrate_4_2.md) for your platform.

## BBCode

### Tag Names Are PascalCase

`BbCodeParser.KnownTags` now holds PascalCase names such as `Color` and `IsBold`, and `TextTagSpan.Name` and `FoundTag.Name` report that spelling, not the casing typed in the text. Tags render the same. If your code compares a tag name to a lowercase literal, compare without case:

```csharp
// Update
if (string.Equals(tag.Name, "link", System.StringComparison.OrdinalIgnoreCase))
{
}
```
