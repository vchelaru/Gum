# SkiaSharp (General Canvas)

## Introduction

This page is for projects that render with SkiaSharp but don't fit one of Gum's dedicated SkiaSharp hosts (see [Runtimes](../../../about/runtimes.md)). It assumes you already have your own `SKCanvas` rendering in your project, gotten however your platform requires. Skia itself is just a 2D graphics API, not a windowing or input system, so beyond "get an `SKCanvas` on screen," Gum can't offer platform-specific setup guidance here, that part is entirely up to your own project. To draw into an offscreen surface and read the pixels back instead, see [Rendering to an Image](skiasharp-rendering-to-an-image.md).

{% hint style="info" %}
If your engine or framework has its own page in [Adding/Initializing Gum](README.md), use that page instead. Each of those wires up a canvas view or window for you. This page is for everything else.
{% endhint %}

{% hint style="warning" %}
This setup is rendering and layout only. There is no supported way to wire mouse, keyboard, or Forms control interactivity (hover, click, focus) here, not even as DIY glue code. If you need interactive Forms controls on SkiaSharp, use the dedicated setup page for your engine or framework instead (see [Adding/Initializing Gum](README.md)).
{% endhint %}

## Adding Gum NuGet package

The easiest way to add Gum to your project is to use the NuGet package. Open your project in your preferred IDE, or add Gum through the command line.

Add the Gum.SkiaSharp.Standalone NuGet package ([https://www.nuget.org/packages/Gum.SkiaSharp.Standalone](https://www.nuget.org/packages/Gum.SkiaSharp.Standalone))

Modify csproj:

```xml
<PackageReference Include="Gum.SkiaSharp.Standalone" />
```

Or add through command line:

```bash
dotnet add package Gum.SkiaSharp.Standalone
```

{% hint style="warning" %}
Don't name your project `SkiaGum`, that's the assembly name inside the `Gum.SkiaSharp` package. A same-named project produces a same-named output DLL that silently overwrites the runtime's copy in your `bin` folder, causing a `TypeLoadException` at runtime with no build warning. Gum's build now catches this for you: if your `AssemblyName` collides, the build fails with an error telling you to change it.
{% endhint %}

## Adding Source (Optional)

You can directly link your project to source instead of a NuGet package for improved debuggability, access to fixes and features before NuGet packages are published, or if you are interested in contributing.

To add source, first clone the Gum repository: [https://github.com/vchelaru/Gum](https://github.com/vchelaru/Gum)

If you have already added the Gum NuGet package to your project, remove it.

Add the following project to your solution:

* \<Gum Root>/Runtimes/SkiaGum.Standalone/SkiaGum.Standalone.csproj

`SkiaGum.Standalone.csproj` already references `SkiaGum` and `GumCommon` itself, so you do not need to add them separately.

Next, add SkiaGum.Standalone as a project reference in your game project. Your project might look like this depending on the location of the Gum repository relative to your game project:

```xml
<ProjectReference Include="..\Gum\Runtimes\SkiaGum.Standalone\SkiaGum.Standalone.csproj" />
```

## Initializing Gum

{% hint style="info" %}
`GumService` for this page's setup is available in `Gum.SkiaSharp.Standalone` starting September 2026, or now if building Gum from source. Before that, WPF and MAUI hosts still get their own copy of the same type through their dedicated packages (see [WPF](wpf.md) / [.NET MAUI](.net-maui.md)); this page's setup did not have one until now.
{% endhint %}

`Gum.SkiaSharp.Standalone` includes a render-only `GumService`, the same `Initialize`/`Update`/`Draw`/`HandleResize` API shape used by the dedicated SkiaSharp hosts, just without input. Call `GumUI.Initialize` once you have an `SKCanvas`, passing a `.gumj` project path only if you're loading one (omit it for a code-only setup):

```csharp
// Initialize
using Gum;
using SkiaSharp;

GumService GumUI = GumService.Default;

GumUI.Initialize(canvas, "Content/GumProject/GumProject.gumj");
```

`Initialize` reads the size from `canvas.DeviceClipBounds`. If your canvas's clip is not configured yet, pass the size yourself with `GumUI.Initialize(canvas, width, height, "Content/GumProject/GumProject.gumj")`.

Each frame, update and then draw:

```csharp
// Update
GumUI.Update(totalSecondsSinceStart);
```

```csharp
// Draw
GumUI.Draw();
```

Whenever your canvas is resized, tell Gum so layout re-runs against the new size:

```csharp
GumUI.HandleResize(newWidth, newHeight);
```

{% hint style="info" %}
Gum does not clear the canvas for you, so your own draw code is expected to clear or paint the background before calling `GumUI.Draw()`.
{% endhint %}

## Adding Shader Support (Optional)

`Gum.SkiaSharp.ShadowDusk` lets a render target container's `SourceShaderFile` point at an `.fx` or `.slang` shader file.

Add the NuGet package:

```bash
dotnet add package Gum.SkiaSharp.ShadowDusk
```

The package sets itself up when `GumUI.Initialize` runs.

If linking to source instead of NuGet, add `<Gum Root>/Runtimes/SkiaGum.ShadowDusk/SkiaGum.ShadowDusk.csproj` to your solution and import its targets file in the game `.csproj`, because a project reference does not apply a package's build files:

```xml
<Import Project="..\Gum\Runtimes\GumShadowDusk\build\GumShadowDusk.AutoRegister.targets" />
```

For loading, errors, and examples, see [Render Target Shaders on SkiaSharp](../../../standard-visuals/containerruntime.md#render-target-shaders-on-skiasharp). The supported formats are listed in [Shader Files](../../../files-and-fonts/supported-files.md#shader-files).

## Adding Expression Support (Optional)

If your Gum project uses arithmetic expressions in variable references (such as `Width = OtherInstance.Width + 20`), you can add the `Gum.Expressions` NuGet package for full expression evaluation at runtime. Without this package, simple variable references like `Width = OtherInstance.Width` still work.

Add the NuGet package:

```bash
dotnet add package Gum.Expressions
```

The package sets itself up when `GumUI.Initialize` runs, so no code is needed.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source. Before this, a game called `GumUI.UseExpressions();` after `GumUI.Initialize`.
{% endhint %}

If linking to source instead of NuGet, add `<Gum Root>/Runtimes/GumExpressions/GumExpressions.csproj` to your solution.

For more information, see the [Runtime Variable References](../../../styling/runtime-variable-references.md) page.

## Adding Design Token Support (Optional)

If your Gum project uses [design tokens](../../../../gum-tool/design-tokens.md), add the `Gum.DesignTokens` NuGet package. It sets itself up when `GumUI.Initialize` runs, so no code is needed.

```bash
dotnet add package Gum.DesignTokens
```

{% hint style="info" %}
Available in January 2027, or now if building Gum from source. Before this, design tokens were part of the core packages.
{% endhint %}

If linking to source instead of NuGet, add `<Gum Root>/Runtimes/GumDesignTokens/GumDesignTokens.csproj` to your solution and import `<Gum Root>/Runtimes/GumDesignTokens/build/Gum.DesignTokens.targets` in your game project.

## Adding a Circle and Text (Testing the Setup)

Gum can be tested by adding a couple of renderables after Gum is initialized:

```csharp
// Initialize
GumUI.Initialize(canvas, width, height);

var circle = new ColoredCircleRuntime();
circle.Color = SKColors.Red;
circle.Width = 200;
circle.Height = 200;
circle.AddToRoot();

var text = new TextRuntime();
text.Text = "SkiaGum on a general canvas!";
text.Dock(Gum.Wireframe.Dock.Top);
text.AddToRoot();
```

After adding these, trigger a redraw through whatever mechanism your host uses to repaint the canvas. You should see a red circle with text docked above it.
