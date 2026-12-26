# Godot

## Introduction

This page assumes you have a C# project in the .NET edition of Godot 4.7.2 or newer, for Windows, Linux or macOS. Android, iOS and web are not supported. Gum draws over your game and gets its input from Godot.

{% hint style="info" %}
Godot support is in preview. The stable package comes in January 2027.
{% endhint %}

## Adding Gum NuGet package

Modify csproj:

```xml
<PackageReference Include="Gum.Godot" Version="*-*" /> <!-- *-* includes previews -->
```

Or add through command line:

```bash
dotnet add package Gum.Godot --prerelease
```

{% hint style="warning" %}
Don't name your project `GodotGum`, that's the assembly name inside the `Gum.Godot` package. The build fails with an error telling you to change it.
{% endhint %}

## Supported Renderers

Godot's default settings work. `Initialize` throws an exception that names the problem on anything not listed here.

| System | Forward+ and Mobile | Compatibility |
| --- | --- | --- |
| Windows | `d3d12`, `vulkan` | `opengl3` |
| Linux | `vulkan` | `opengl3` on X11 |
| macOS | `metal` | not supported |

Gum is tested on each of these on Windows (NVIDIA) and macOS (Apple silicon), and not yet on Linux.

Keep the project setting **Rendering** > **Driver** > **Threads** > **Thread Model** on its default, Safe.

## Adding Source (Optional)

To use Gum's source instead of the package, clone [https://github.com/vchelaru/Gum](https://github.com/vchelaru/Gum), remove the Gum package from your project, and add this to your csproj:

```xml
<ItemGroup>
    <ProjectReference Include="..\Gum\Runtimes\GodotGum\GodotGum.csproj" />
</ItemGroup>
<!-- Godot exports with configurations that Gum's projects don't have. -->
<ItemDefinitionGroup Condition="'$(Configuration)' != 'Debug'">
    <ProjectReference>
        <AdditionalProperties>Configuration=Release</AdditionalProperties>
    </ProjectReference>
</ItemDefinitionGroup>
```

## Initializing Gum

Initialize Gum in a node's `_Ready`, then update and draw it in `_Process`. `Update` takes Godot's `delta`.

```csharp
using Godot;
using Gum;

public partial class Main : Node2D
{
    static GumService GumUI => GumService.Default;

    public override void _Ready()
    {
        GumUI.Initialize(this);
        GumUI.UseKeyboardDefaults();
        MyScreen.Create();
    }

    public override void _Process(double delta)
    {
        GumUI.Update(delta);
        GumUI.Draw();
    }
}
```

Godot and Gum both have a `Button`, `Label` and other controls. Build your Gum UI in a file without `using Godot;`, so the names mean Gum's:

```csharp
using Gum.Forms.Controls;
using Gum.Wireframe;

public static class MyScreen
{
    public static void Create()
    {
        var button = new Button();
        button.AddToRoot();
        button.Width = 200;
        button.Anchor(Anchor.Center);
        button.Click += (_, _) => button.Text = $"Clicked\n{System.DateTime.Now}";
    }
}
```

The button in the center of the window confirms Gum works. Gum goes away with the node you pass to `Initialize`.

## Input

Handle your game's mouse and keyboard input in `_UnhandledInput`. Godot calls it only for input that neither Gum nor a Godot control used:

* Clicks and scrolling over Gum's UI stay with Gum.
* A focused `TextBox` keeps every key except the function keys.
* Any other focused Gum control keeps Tab, Enter, Space, the arrows, Home, End, Page Up and Page Down.

## Drawing Order

Gum draws on its own `CanvasLayer`, above your game. To put it above or below your other layers, set its `Layer`:

```csharp
// Initialize
GumUI.CanvasLayer.Layer = 5;
```

## Optional Extras

Each extra is a separate package. Add the package, then add its line right after `GumUI.Initialize`.

| Extra | Package | Line after `Initialize` |
| --- | --- | --- |
| [ShadowDusk](../../../standard-visuals/containerruntime.md#render-target-shaders-on-skiasharp): `.fx` and `.slang` shader files (without it, `SourceShaderFile` loads `.sksl` only) | `Gum.SkiaSharp.ShadowDusk` | none, the package sets itself up |
| [Expressions](../../../styling/runtime-variable-references.md): arithmetic in variable references | `Gum.Expressions` | none, the package sets itself up |
| [Design Tokens](../../../../gum-tool/design-tokens.md): token rows read from the project's `.tokens.json` files | `Gum.DesignTokens` | none, the package sets itself up |
| [Themes](../../../styling/themes/README.md): restyles Forms controls created in code | One package per theme, such as `Gum.Themes.DarkPro.Skia` | `Gum.Themes.DarkPro.DarkProTheme.Apply();` |

## Loading Your Gum Project

Put the Gum project in a folder of your Godot project and pass its path:

```csharp
// Initialize
GumUI.Initialize(this, "res://Gum/GumProject.gumj");
```

To create the Gum project and show its screens, see [Loading a Gum Project](../loading-a-gum-project-.gumx.md).

### Exporting

Godot leaves Gum's files out of an export unless you tell it to include them:

1. In **Project** > **Export**, open the **Resources** tab and add `Gum/*` to the filter for non-resource files.
2. Select the Gum project's images in Godot's FileSystem dock. In the **Import** dock, choose **Keep File (exported as is)** and click **Reimport**.

For signing on macOS, see [SkiaGameRendering's export notes](https://github.com/vchelaru/SkiaGameRendering/blob/master/docs/godot/quickstart.md#export).

## Sample Project

{% embed url="https://github.com/vchelaru/Gum/tree/main/Samples/GodotGum/GodotGumSample" %}

To start building UI, continue with the [code-only Forms tutorial](../../tutorials/code-only-gum-forms-tutorial/README.md).
