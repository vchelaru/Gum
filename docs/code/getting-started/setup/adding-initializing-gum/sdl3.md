# SDL3

## Introduction

This page assumes you have a C# project that uses SDL3 through the [SDL3-CS](https://github.com/edwardgushchin/SDL3-CS) binding and draws with SDL's 2D renderer (`SDL_Renderer`). Your game keeps its window, renderer and event loop, and Gum draws into the renderer each frame.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

## Adding Gum NuGet package

Add the `Gum.Sdl3` package, plus SDL3's native library if your project doesn't have it yet.

Modify csproj:

```xml
<PackageReference Include="Gum.Sdl3" Version="*" />
<PackageReference Include="SDL3-CS.Native" Version="3.4.2" /> <!-- SDL3's native library -->
```

Or add through command line:

```bash
dotnet add package Gum.Sdl3
dotnet add package SDL3-CS.Native --version 3.4.2
```

`Gum.Sdl3` brings in `SDL3-CS` and renders through SkiaSharp on the GPU. Extra features come as separate packages, listed in [Optional Extras](#optional-extras).

{% hint style="warning" %}
Don't name your project `Sdl3Gum`, that's the assembly name inside the `Gum.Sdl3` package. The build fails with an error telling you to change it.
{% endhint %}

## Supported Renderers

Gum draws on SDL's `direct3d11` and `opengl` renderers. These are SDL's defaults on Windows and Linux. On other platforms, pass `"opengl"` when you create the renderer:

```csharp
// Initialize
IntPtr renderer = SDL.CreateRenderer(window, "opengl");
```

Any other renderer makes `Initialize` throw a `NotSupportedException`. Support for more renderers, and for SDL's GPU API, is planned as users need it. If your game needs one, let us know on Discord or GitHub issues so we can prioritize it.

## Adding Source (Optional)

You can directly link your project to source instead of a NuGet package for improved debuggability, access to fixes and features before NuGet packages are published, or if you are interested in contributing.

To add source, first clone the Gum repository: [https://github.com/vchelaru/Gum](https://github.com/vchelaru/Gum)

If you have already added the Gum NuGet package to your project, remove it.

Add the following project to your solution:

* \<Gum Root>/Runtimes/Sdl3Gum/Sdl3Gum.csproj

`Sdl3Gum.csproj` already references `GumCommon` and `SkiaGum` itself, so you do not need to add either separately.

Next, add a project reference in your game project. Your project might look like this depending on the location of the Gum repository relative to your game project:

```xml
<ProjectReference Include="..\Gum\Runtimes\Sdl3Gum\Sdl3Gum.csproj" />
```

## Initializing Gum

Pass your window and renderer to `Initialize`, then give Gum every event from your `SDL.PollEvent` loop with `HandleEvent`. Call `Draw` between your own `RenderClear` and `RenderPresent`. The following is a complete `Program.cs` that also shows a button. It needs only the packages above and builds its UI in code, so it runs without a Gum project.

```csharp
using System.Diagnostics;
using Gum;
using Gum.Forms.Controls;
using Gum.Wireframe;
using SDL3;

SDL.Init(SDL.InitFlags.Video);
IntPtr window = SDL.CreateWindow("My Game", 800, 450, SDL.WindowFlags.Resizable);
IntPtr renderer = SDL.CreateRenderer(window, null);

GumUI.Initialize(window, renderer);
GumUI.UseKeyboardDefaults();

var button = new Button();
button.AddToRoot();
button.Width = 200;
button.Anchor(Anchor.Center);
button.Click += (_, _) => button.Text = $"Clicked\n{System.DateTime.Now}";

Stopwatch clock = Stopwatch.StartNew();
bool running = true;

while (running)
{
    while (SDL.PollEvent(out SDL.Event e))
    {
        if ((SDL.EventType)e.Type == SDL.EventType.Quit)
        {
            running = false;
        }
        GumUI.HandleEvent(e);
    }

    GumUI.Update(clock.Elapsed.TotalSeconds);

    SDL.SetRenderDrawColor(renderer, 100, 149, 237, 255);
    SDL.RenderClear(renderer);
    GumUI.Draw();
    SDL.RenderPresent(renderer);
}

GumUI.Uninitialize();
SDL.DestroyRenderer(renderer);
SDL.DestroyWindow(window);
SDL.Quit();

partial class Program
{
    static GumService GumUI => GumService.Default;
}
```

Call `GumUI.Uninitialize` before you destroy the renderer. The button in the center of the window confirms Gum works. Delete it once you start building your game.

## Reading Typed Text Yourself

SDL reports typed characters only while text input is on. Gum turns it on when a `TextBox` or `PasswordBox` gets focus and off when focus leaves, so an on-screen keyboard opens only when there is something to type into.

If your game also reads typed characters without a Gum text control, such as in its own chat box, turn text input on once at startup. Gum then leaves it on.

```csharp
// Initialize
SDL.StartTextInput(window);
```

If your game calls `StartTextInput` while a text control has focus, Gum still turns it off when that control loses focus. Key events are not affected.

## Optional Extras

Each extra is a separate package. Add the package, then add its line right after `GumUI.Initialize`.

| Extra | Package | Line after `Initialize` |
| --- | --- | --- |
| [ShadowDusk](../../../standard-visuals/containerruntime.md#render-target-shaders-on-skiasharp): `.fx` and `.slang` shader files (without it, `SourceShaderFile` loads `.sksl` only) | `Gum.SkiaSharp.ShadowDusk` | none, the package sets itself up |
| [Expressions](../../../styling/runtime-variable-references.md): arithmetic in variable references | `Gum.Expressions` | none, the package sets itself up |
| [Design Tokens](../../../../gum-tool/design-tokens.md): token rows read from the project's `.tokens.json` files | `Gum.DesignTokens` | none, the package sets itself up |
| [Themes](../../../styling/themes/README.md): restyles Forms controls created in code | One package per theme, such as `Gum.Themes.DarkPro.Skia` | `Gum.Themes.DarkPro.DarkProTheme.Apply();` |

## Loading Your Gum Project

To load a Gum project, pass its `.gumj` path to `Initialize`:

```csharp
// Initialize
GumUI.Initialize(window, renderer, "Content/GumProject/GumProject.gumj");
```

Then copy the Gum project to the output folder by adding this to your `.csproj`:

```xml
<ItemGroup>
    <None Update="Content\GumProject\**\*.*">
        <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
    </None>
</ItemGroup>
```

To create the Gum project and show its screens, see [Loading a Gum Project](../loading-a-gum-project-.gumx.md).

## Sample Project

For a working project with every Gum feature screen, see the Gum SDL3 sample:

{% embed url="https://github.com/vchelaru/Gum/tree/main/Samples/Sdl3Gum/Sdl3GumRendererSample" %}

To start building UI, continue with the [code-only Forms tutorial](../../tutorials/code-only-gum-forms-tutorial/README.md).
