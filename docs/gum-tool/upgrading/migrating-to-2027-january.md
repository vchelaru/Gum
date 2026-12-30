# Migrating to 2027 January

## Introduction

This page lists the changes that may need code updates when moving from `2026 December` to `2027 January`.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

## GumService

### GumService.Default Returns Gum.GumService

`GumService.Default` is now typed as `Gum.GumService` instead of the obsolete `MonoGameGum.GumService` or `RaylibGum.GumService`, so a variable of the old type no longer compiles when assigned from it.

In files that declare a `GumService` variable, replace `using MonoGameGum;` or `using RaylibGum;` with `using Gum;`.

❌ Old:

```csharp
using MonoGameGum;

// Class scope
GumService GumUI => GumService.Default;
```

✅ New:

```csharp
using Gum;

// Class scope
GumService GumUI => GumService.Default;
```

This lets `GumService.Default` hold any `GumService`, including one created with `new GumService()`.

### UseShadowDusk Is Obsolete

Every ShadowDusk package (`Gum.MonoGame.ShadowDusk`, `Gum.KNI.ShadowDusk`, `Gum.FNA.ShadowDusk`, `Gum.raylib.ShadowDusk` and `Gum.SkiaSharp.ShadowDusk`) now sets itself up when `GumUI.Initialize` runs, so `UseShadowDusk()` does nothing and gives an obsolete warning.

Delete the call. A game that references the ShadowDusk project from source instead of the package also imports its targets file, as [ContainerRuntime](../../code/standard-visuals/containerruntime.md#loading-shader-files-with-sourceshaderfile) shows.

❌ Old:

```csharp
// Initialize
GumUI.UseShadowDusk();
```

✅ New:

```csharp
// Initialize
```

A game that assigns its own `RenderTargetEffectResolver` keeps that line. ShadowDusk still reads its shader files first and passes other files to that resolver:

❌ Old:

```csharp
// Initialize
CustomSetPropertyOnRenderable.RenderTargetEffectResolver = MyResolver;
GumUI.UseShadowDusk();
```

✅ New:

```csharp
// Initialize
CustomSetPropertyOnRenderable.RenderTargetEffectResolver = MyResolver;
```

`RenderTargetEffectResolver` now holds only the game's own resolver, so code that calls it to load a shader through ShadowDusk gets `null` or the game's result. Call `ResolveRenderTargetEffect` instead, which tries ShadowDusk first and then the game's resolver:

❌ Old:

```csharp
// Initialize
var effect = CustomSetPropertyOnRenderable.RenderTargetEffectResolver("Shaders/Grayscale.fx");
```

✅ New:

```csharp
// Initialize
var effect = CustomSetPropertyOnRenderable.ResolveRenderTargetEffect(ShaderSource.FromFile("Shaders/Grayscale.fx"));
```

Referencing the package is enough, so there is no setup call to forget.

### UseShapes, UseKernSmith and UseExpressions Are Obsolete

The Shapes, KernSmith and `Gum.Expressions` packages now set themselves up when `GumUI.Initialize` runs, so `UseShapes()`, `UseKernSmith()` and `UseExpressions()` do nothing and give an obsolete warning. So does `ShapeRenderer.Self.Initialize()` after `GumUI.Initialize`.

Delete the calls. A game that sets `ShapeRenderer.Self.WarmupFeatures` now sets it before `GumUI.Initialize`. A game that never calls `GumUI.Initialize` calls `ShapeRenderer.Self.Initialize(GraphicsDevice, Content)` instead. `UseKernSmith` with a backend or an atlas still works, for a game that chooses its own, and a null backend keeps the automatic setup. A game that references these projects from source instead of the packages also imports their targets files, as the [MonoGame/KNI/FNA setup page](../../code/getting-started/setup/adding-initializing-gum/monogame-kni-fna/README.md) shows.

❌ Old:

```csharp
// Initialize
GumUI.UseShapes();
GumUI.UseKernSmith();
GumUI.UseExpressions();
ShapeRenderer.Self.Initialize();
```

✅ New:

```csharp
// Initialize
```

Referencing the package is enough, so there is no setup call to forget. In a browser, KernSmith now uses `StbTrueType` without a `KernSmith.Rasterizers.StbTrueType` reference or registration.

### Design Tokens Moved to the Gum.DesignTokens Package

Design token support moved out of the core runtime into the `Gum.DesignTokens` package, which sets itself up when `GumUI.Initialize` runs. A game whose project lists [design token files](../design-tokens.md) now fails in `GumUI.Initialize` until it references the package, with a message that starts `This Gum project uses design tokens (Brand), which need the Gum.DesignTokens NuGet package.`

Add the package to the game's csproj, at the same version as your other Gum packages. A game that references Gum from source adds a project reference to `Runtimes/GumDesignTokens/GumDesignTokens.csproj` and imports `Runtimes/GumDesignTokens/build/Gum.DesignTokens.targets`.

❌ Old:

```xml
<PackageReference Include="Gum.MonoGame" Version="2026.12.1.1" />
```

✅ New:

```xml
<PackageReference Include="Gum.MonoGame" Version="2027.1.1.1" />
<PackageReference Include="Gum.DesignTokens" Version="2027.1.1.1" />
```

Code that reads token values itself changes too: `DesignTokenFileSet` and `RuntimeDesignTokens` are in the package (same `GumRuntime` namespace), the `AmberIndex` library they use comes with the package instead of the core runtime, and `DesignTokenFileSet.CustomGetCurrent` is now `DesignTokenValues.CustomGetCurrent`, which returns an `IDesignTokenValues`.

Unity has no NuGet, so the Gum Unity package includes design tokens and `GumRenderer` turns them on. A Unity script that calls `GumService.Default.Initialize` itself calls `GumRuntime.RuntimeDesignTokens.Register();` first.

## Forms

### Cursor Event Arguments Are Reused

Gum now reuses the `InputEventArgs` passed to cursor events (`Click`, `DoubleClick`, `RightClick`, `ClickPreview`, `PushPreview` and `RollOff`), so the arguments are valid only while the handler runs and `InputDevice` is null afterwards.

If a handler stores the arguments or reads them after an `await`, copy the values it needs first.

❌ Old:

```csharp
// Initialize
button.Click += async (_, args) =>
{
    await System.Threading.Tasks.Task.Delay(100);
    object? device = ((InputEventArgs)args).InputDevice;
};
```

✅ New:

```csharp
// Initialize
button.Click += async (_, args) =>
{
    object? device = ((InputEventArgs)args).InputDevice;
    await System.Threading.Tasks.Task.Delay(100);
};
```

Reusing the arguments keeps clicks and hover changes from allocating memory every frame.

### TabItemVisual Subclasses Set Colors Instead of Selected and Unselected

`TabItem` now sets interaction states such as `EnabledOn` and `HighlightedOff`, so a `TabItemVisual` subclass that reassigns `States.Selected.Apply` or `States.Unselected.Apply` no longer controls how its tab looks. Set the visual's color properties instead, or override `ApplyColors` to color shapes the subclass added.

❌ Old:

```csharp
// Class scope
public class MyTabItemVisual : Gum.Forms.DefaultVisuals.V3.TabItemVisual
{
    public MyTabItemVisual()
    {
        States.Selected.Apply = () => Background.Color = new Microsoft.Xna.Framework.Color(0, 120, 215);
        States.Unselected.Apply = () => Background.Color = new Microsoft.Xna.Framework.Color(60, 60, 60);
    }
}
```

✅ New:

```csharp
// Class scope
public class MyTabItemVisual : Gum.Forms.DefaultVisuals.V3.TabItemVisual
{
    public MyTabItemVisual()
    {
        SelectedBackgroundColor = new Microsoft.Xna.Framework.Color(0, 120, 215);
        UnselectedBackgroundColor = new Microsoft.Xna.Framework.Color(60, 60, 60);
    }
}
```

Every tab state, including hover, pressed and disabled, derives its colors from these properties.

### Items Added to a Menu or TabControl Go Last

When a screen puts `MenuItem` instances in a `Menu`, or `TabItem` instances in a `TabControl`, items added in code with `Items.Add` now go after them. Before, they went before them.

If an item must stay first, insert its visual at the start of the panel instead. The control shows it, but it is not in `Items`.

❌ Old:

```csharp
// Initialize
menu.Items.Add(helpItem);
```

✅ New:

```csharp
// Initialize
menu.InnerPanel.Children.Insert(0, helpItem.Visual);
```

Every items control now adds an item in the same place.

### RefreshStyles Keeps Values Set in Code

`RefreshStyles` used to reset properties such as `IsChecked`, `Value` and `SelectedIndex` to the value in the Gum project. It now keeps the value set by your code or the player until the project's value changes. [Values Set by the Project and by Code](../../code/styling/runtime-variable-references.md#values-set-by-the-project-and-by-code) lists the properties.

If your game used `RefreshStyles` to reset a control, set the property instead.

❌ Old:

```csharp
// Update
GumUI.RefreshStyles();
```

✅ New:

```csharp
// Update
volumeSlider.Value = 50;
```

### A Horizontal ScrollBar Shows Its Own Height

A `ScrollBar` with `Orientation` set to `Horizontal` used to ignore a `Height` set on it in the Gum tool. It now shows that `Height` when the project loads, so a scroll bar can change size after updating. If your project generates code with **Fully In Code**, generate it again; its `Width` was ignored too.

A `TextBox` with `TextWrapping` or `AcceptsReturn` set changes the same way if its `LineModeCategory` state sets a size.

To get the old size back, right-click the variable on the scroll bar and select **Make Default**.

### Exposed Forms Properties Are in Generated Code

A component that exposes a property of a Forms control inside it, such as the `Orientation` of a `ScrollBar`, now gets that property in its generated class. Before, generated code left it out, and with **Fully In Code** the values set for it were lost.

If you wrote a property with the same name in the component's custom code file, delete it after generating code again, or rename the exposed variable if your property does more than pass the value on.

### Typed Characters on FNA Need a Focused Text Control

On FNA, Gum now turns on text input when a `TextBox` or `PasswordBox` gets focus and turns it off when it loses focus, so an on-screen keyboard no longer opens with nothing to type into. Before, it was on from startup.

If your FNA game reads typed characters without a focused text control, from `TextInputEXT.TextInput` or `GumUI.Keyboard.GetStringTyped()`, call `TextInputEXT.StartTextInput()` once at startup to keep the old behavior. Gum leaves text input on if your game turned it on before a text control got focus. If your game calls `StartTextInput` while a text control has focus, Gum still turns it off when that control loses focus. Key checks such as `KeyPushed` are not affected.

## Layout

### Whole-Pixel Layout Rounds the Canvas Up

This applies to games that already use `SnapLayoutToWholePixels` from a December 2026 preview. When the zoomed window is not a whole number of units, the canvas now rounds up instead of to the nearest unit, so right- and bottom-anchored elements can move by one unit and lose up to zoom - 1 screen pixels at the window edge. Auto grid cells now round their edges, so a cell can be one unit larger or smaller.

If a thin border on the right or bottom edge must stay whole, move it one unit in from the edge, or use a window size that is a multiple of the zoom.

Full-window elements now always cover the window, and everything stays on the art grid. See [Zoomed Windows](../../code/layout/whole-pixel-layout.md#zoomed-windows).

## Rendering

### Cull Margin Defaults to 0

The off-screen cull margin is now the renderer's `OffscreenCullMarginInPixels`, which defaults to 0 instead of the fixed 15 pixels it was before.

If your project has drop shadows, blur, thick strokes or children placed outside their parent near the edge of a clip container, set the margin to 15.

❌ Old:

```csharp
// Initialize
// No code: the margin was always 15
```

✅ New:

```csharp
// Initialize
GumUI.Renderer.OffscreenCullMarginInPixels = 15;
```

At 0, a clip container whose children all fit inside it draws without a scissor, which saves draw calls. See [Drawn Bounds and the Cull Margin](../../code/performance-and-optimization/culling-offscreen-renderables.md#drawn-bounds-and-the-cull-margin).

### Dashed Shapes Cast Dashed Shadows

On MonoGame, KNI and FNA, the shadow of an `ArcRuntime` with `StrokeDashLength` and `StrokeGapLength` set is now dashed, as on the other runtimes. Before, it was solid.

A blurred shadow of a dashed `ArcRuntime`, `CircleRuntime` or `RectangleRuntime` now keeps the gaps between the dashes. Before, the blur filled them.

### A Container's Alpha Now Fades Its Children

A Container's `Alpha` now fades all of its children, also when `Is Render Target` is false. Before, it changed nothing unless `Is Render Target` was true.

If a Container has an `Alpha` below 255 that was meant to do nothing, set it back to 255 in the Gum tool or in code.

❌ Old:

```csharp
// Initialize
// Alpha was ignored, so the children drew fully opaque
container.Alpha = 0;
```

✅ New:

```csharp
// Initialize
container.Alpha = 255;
```

This lets a Container fade a whole group without the cost of a render target. See [Alpha and Children](../gum-elements/general-properties/alpha.md#alpha-and-children).

### StrokeWidth Applies to Shapes Added With AddToManagers

On MonoGame, KNI and FNA without Gum.Shapes, a `RectangleRuntime` or `PolygonRuntime` added straight to a layer with the obsolete `AddToManagers` now draws its outline as thick as its `StrokeWidth`. Before, the outline was always 1 pixel thick. The outline of the `RectangleRuntime` also follows its `Width` and `Height` now. Before, it stayed 50 by 50.

To keep the thin outline, set `StrokeWidth` to `1` with `StrokeWidthUnits` at `Absolute`, the default. Shapes added with `AddToRoot` or as a child look the same.

### Shadows of Outlined Shapes on SkiaSharp Are Full Size

On SkiaSharp, a `RectangleRuntime` or `CircleRuntime` with a fill and an outline now casts a shadow as large as the shape, as on the other runtimes. Before, the shadow was smaller by the outline's width on each side. Shapes without an outline look the same.

### Thick Outlines on SkiaSharp Have Rounded Corners

On SkiaSharp, a `RectangleRuntime` with a `StrokeWidth` of at least twice its `CornerRadius` now has round outer corners, as on the other runtimes. Before, they were square. To keep square corners, set `CornerRadius` to 0.

### LottieAnimation on SkiaSharp Advances With Update

On SkiaSharp, a LottieAnimation now advances when Gum updates. Before, it followed the clock, so it also played while hidden and in projects that only draw Gum.

If your project draws Gum without updating it, call `Update` before `Draw`. For WPF's `GumSKElement`, see [Playing Animations](../../code/getting-started/setup/adding-initializing-gum/wpf.md#playing-animations).

❌ Old:

```csharp
// Draw
GumUI.Draw();
```

✅ New:

```csharp
// Draw
GumUI.Update(totalSecondsSinceStart);
GumUI.Draw();
```

LottieAnimations now play the same way on every platform.

### A Rotated Shape's Drop Shadow Turns With It

On MonoGame, KNI, FNA and raylib, the `DropshadowOffsetX` and `DropshadowOffsetY` of a rotated rectangle or circle now turn with the shape, as they do on Skia and for text. The same goes for an arc on MonoGame, KNI and FNA. Before, the shadow stayed on the same side of the screen.

To keep the old look, change the offsets of each rotated shape. Shapes without rotation look the same.

### A Rotated Circle's Dashes Turn With It

On MonoGame, KNI, FNA and raylib, the dashes of a `CircleRuntime` outline now turn with the circle, as they do on Skia. The dashes of its shadow turn too. Before, only the circle's position changed.

To keep the dashes still, set the `Rotation` of the circle and its parents to `0`. Solid circles look the same.

## Text

### Font Oversampling Ignores FontScale

With `TextRuntime.UseFontOversampling` on, Gum now builds the oversampled font without `FontScale`, so text with a `FontScale` other than 1 draws its glyphs slightly magnified.

For text that keeps a fixed `FontScale`, multiply it into `FontSize` and set `FontScale` back to 1.

❌ Old:

```csharp
// Initialize
text.FontSize = 20;
text.FontScale = 1.5f;
```

✅ New:

```csharp
// Initialize
text.FontSize = 30;
text.FontScale = 1;
```

Animating `FontScale` no longer rebuilds the font every frame. See [FontSize and FontScale](../../code/files-and-fonts/font-oversampling.md#fontsize-globalfontscale-and-fontscale).

### GlobalFontScale Works Like a Font Size

Text at a `GlobalFontScale` other than 1 now uses a font of the scaled size instead of a stretched one, so it is sharp but may wrap a little differently.

Check your screens at each `GlobalFontScale` your game offers. If your game loads its fonts from `FontCache` without a font creator, add a font for each `FontSize` times `GlobalFontScale` with [gumcli fonts](../../cli/fonts.md). Text without a font of that size is still stretched.

If your code copies `Typeface` from one text to another, copy `Font` and `FontSize` instead. `GlobalFontScale` stretches an assigned `Typeface`, and the copied one is already the scaled size.

See [FontSize, GlobalFontScale and FontScale](../../code/files-and-fonts/font-oversampling.md#fontsize-globalfontscale-and-fontscale).

### Oversampled Outlines and Shadow Blur Grow With the Font

With `TextRuntime.UseFontOversampling` on, `OutlineThickness` and `DropshadowBlur` now grow with the oversampled font. Before, a zoomed outline was drawn too thin and a zoomed shadow too sharp.

If your `FontCache` holds oversampled sizes of a font with an outline or a shadow, build them again with both multiplied by the zoom. At 2x, `_o1` in the file name becomes `_o2`, and `_ds2` becomes `_ds4`.

## raylib

### Loading on a Thread Without an OpenGL Context Throws

On raylib, creating a texture or font on a thread without a current OpenGL context now throws, whatever `MissingFileBehavior` is. Before, Gum kept an empty texture, so the image stayed missing even when the main thread loaded it later.

Load on the main thread. If the load follows an `await`, call `UseSingleThreadedAsync`.

❌ Old:

```csharp
// Initialize
GumUI.Initialize();
```

✅ New:

```csharp
// Initialize
GumUI.Initialize();
GumUI.UseSingleThreadedAsync();
```

See [Loading on Another Thread With raylib](../../code/async-programming.md#loading-on-another-thread-with-raylib).

### Rounded Outlines Draw Inside the Rectangle

The outline of a `RectangleRuntime` with a `CornerRadius` is now drawn inside the rectangle, so the shape is smaller by `StrokeWidth` on each side. Before, the outline was drawn around the rectangle.

To keep the old look, make the rectangle larger by `StrokeWidth` on each side and add `StrokeWidth` to `CornerRadius`.

This matches the other platforms, and raylib rectangles without a `CornerRadius`.

### Gradient Fills and Dashed Outlines Follow the Corner Radius

A `RectangleRuntime` with a `CornerRadius` now has round corners when its fill is a gradient or its outline is dashed. Before, those corners were square. Set `CornerRadius` to `0` to keep them square.

### Outlines Cast an Outline as Shadow

A `RectangleRuntime` or `CircleRuntime` with an outline and no fill now casts the shadow of its outline when `DropshadowBlur` is `0`. Before, that shadow was a filled shape. The shadow of a dashed outline is now dashed, with or without blur.

## States

### Empty Nullable Variables Set Null

Applying a state, in a game or in generated code, now sets a nullable variable such as `Max Height`, `Max Width`, `Max Letters To Show`, `Max Number Of Lines` or `Custom Radius` to null when the state sets it and leaves it empty (**Is Null** checked in the **Variables** tab). Before, Gum skipped it, so the property kept the value an earlier state or the default had set. Empty values in a standard element's states and empty non-nullable variables such as `X` and `Width` are still skipped.

If a component or screen state leaves one of these variables empty and relies on an earlier value carrying through, set that value explicitly in the state.

This makes games and generated code match what the Gum tool already showed.

## Variable References

### Parent Is the Parent Object

`Parent` on the right side of a variable reference is now the parent object, so a row reading `@Parent` or `Parent` with no variable after it is reported and not applied. Before, it gave the parent's name.

If a row reads the parent's name, add `.Name`.

❌ Old:

```csharp
Text = @Parent
Text = Parent
```

✅ New:

```csharp
Text = @Parent.Name
Text = Parent.Name
```

Reading `Parent` as an object lets a row use any of the parent's variables, such as `X = @Parent.X`. See [Reading the Parent](../gum-elements/general-properties/variable-references.md#reading-the-parent).

### A Leading ! Applies to One Value

`!A && B` and `!A || B` are now read as in C#, `(!A) && B` and `(!A) || B`, instead of `!(A && B)` and `!(A || B)`, so such a row can give another value with no error. To keep the old value, add the parentheses.

❌ Old:

```csharp
Visible = !IsBusy && IsReady
```

✅ New:

```csharp
Visible = !(IsBusy && IsReady)
```

This makes a row give the value C# gives. See [Variable References](../gum-elements/general-properties/variable-references.md).

## Shapes

### ArcRuntime No Longer Derives From AposShapeRuntime

`ArcRuntime` moved from the `Gum.Shapes` package to the core Gum package on MonoGame and KNI, and it no longer derives from `AposShapeRuntime`, so a cast from one to the other no longer compiles.

Update the core Gum package and `Gum.Shapes` to the same version together, and use `ArcRuntime` where the code used `AposShapeRuntime` for an arc.

❌ Old:

```csharp
// Initialize
var arc = (AposShapeRuntime)screen.GetGraphicalUiElementByName("ArcInstance");
arc.Color = Color.Red;
```

✅ New:

```csharp
// Initialize
var arc = (ArcRuntime)screen.GetGraphicalUiElementByName("ArcInstance");
arc.Color = Color.Red;
```

This lets a game draw an [ArcRuntime](../../code/standard-visuals/arcruntime.md) without `Gum.Shapes`.

A class derived from `ArcRuntime` no longer has `ContainedRenderable` or `SetContainedShape`. Set the arc's own properties, which have the same names, and replace `SetContainedShape` with `SetContainedObject`, passing an object that implements `IArcRenderable`.

❌ Old:

```csharp
public class ProgressArc : ArcRuntime
{
    public void ShowDone()
    {
        ContainedRenderable.Color = Color.Green;
    }
}
```

✅ New:

```csharp
public class ProgressArc : ArcRuntime
{
    public void ShowDone()
    {
        Color = Color.Green;
    }
}
```

### Create an ArcRuntime After Gum Is Initialized

An `ArcRuntime` created before `GumUI.Initialize` (or before `ShapeRenderer.Self.Initialize`, for a game that calls it) now stays a plain arc, without gradient, rounded ends or drop shadow, even with `Gum.Shapes`.

Create the arc after that call.

❌ Old:

```csharp
// Class scope
ArcRuntime arc = new ArcRuntime { IsEndRounded = true };
```

✅ New:

```csharp
// Class scope
ArcRuntime arc;

// Initialize
arc = new ArcRuntime { IsEndRounded = true };
```

`ArcRuntime` now chooses how it draws when it is created, as `CircleRuntime` and `RectangleRuntime` do.

## Bundles

### Old .gumpkg Files No Longer Load

Gum no longer reads `.gumpkg` files made by `gumcli` before version 2 of the format, and loading one throws an error that says to re-pack it.

Re-pack the project with [`gumcli pack`](../../cli/pack.md) using the current `gumcli`.

Dropping the old format removes the SharpCompress and BrotliSharpLib packages from Gum, so a game no longer ships their code or needs to include their licenses.
