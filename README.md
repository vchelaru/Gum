<div align="center">

<picture><source media="(prefers-color-scheme: dark)" srcset=".github/readme/gum-logo-dark.png"><img src=".github/readme/gum-logo.png" alt="Gum" width="150"></picture>

# The game UI framework for C#

Build menus, HUDs and inventories in a visual editor or in code.<br>Works with MonoGame, BRUTAL, raylib, KNI, FNA and more.

[**Get started**](#get-started-with-code) &nbsp;·&nbsp; [**Docs**](https://docs.flatredball.com/gum) &nbsp;·&nbsp; [**Discord**](https://discord.gg/uQSam6w36d)

[![NuGet version](https://img.shields.io/nuget/v/Gum.MonoGame?label=NuGet)](https://www.nuget.org/packages/Gum.MonoGame) [![MIT license](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

<br>

<img src=".github/readme/editor-item-card.png" alt="An item card for a sword, open in the Gum editor" width="830">

</div>

## Design your UI in the editor

Lay out a screen, try it in a live preview, then [load it in your game](https://docs.flatredball.com/gum/code/getting-started/setup/loading-a-gum-project-.gumx). The editor is free and runs on Windows, macOS and Linux.

[**Download the editor**](https://github.com/vchelaru/Gum/releases/latest)

To see it in use, watch the [video series](https://www.youtube.com/playlist?list=PLMXdwE8S8rfI) by Gum's creator on MonoGame's YouTube channel.

## Get started with code

Add the package for your engine. Each name links to its setup guide:

| Engine | Install |
|---|---|
| [MonoGame](https://docs.flatredball.com/gum/code/getting-started/setup/adding-initializing-gum/monogame-kni-fna) | `dotnet add package Gum.MonoGame` |
| [BRUTAL](https://docs.flatredball.com/gum/code/getting-started/setup/adding-initializing-gum/brutal) | `dotnet add package Gum.Brutal.OGL` (OpenGL)<br>`dotnet add package Gum.Brutal.Vulkan` (Vulkan) |
| [raylib](https://docs.flatredball.com/gum/code/getting-started/setup/adding-initializing-gum/raylib-raylib-cs) | `dotnet add package Gum.raylib` |
| [KNI](https://docs.flatredball.com/gum/code/getting-started/setup/adding-initializing-gum/monogame-kni-fna) | `dotnet add package Gum.KNI` |
| [FNA](https://docs.flatredball.com/gum/code/getting-started/setup/adding-initializing-gum/monogame-kni-fna) | `dotnet add package Gum.FNA` |
| [Silk.NET](https://docs.flatredball.com/gum/code/getting-started/setup/adding-initializing-gum/silk.net) | `dotnet add package Gum.SilkNet` |
| [Stride](https://docs.flatredball.com/gum/code/getting-started/setup/adding-initializing-gum/stride) | `dotnet add package Gum.Stride` |
| [Godot, Unity, SDL3, .NET MAUI and others](https://docs.flatredball.com/gum/code/getting-started/setup/adding-initializing-gum) | See the guides |

Then connect Gum to your game. Most engines use the same three calls:

```csharp
using Gum;
using Gum.Forms.Controls;
using Gum.Wireframe;

// In your game class
GumService GumUI => GumService.Default;
```

```csharp
GumUI.Initialize(this);   // once at startup (your setup guide shows what to pass)
GumUI.Update(gameTime);   // every frame
GumUI.Draw();             // every frame, after clearing the screen
```

Now build your UI, right after `GumUI.Initialize`. From here on, the code is the same on every engine:

```csharp
var menu = new StackPanel { Spacing = 10 };
menu.Anchor(Anchor.Center);
menu.AddToRoot();

var volume = new Slider { Width = 220, Value = 70 };
menu.AddChild(new Label { Text = "Music volume" });
menu.AddChild(volume);
menu.AddChild(new CheckBox { Width = 220, Text = "Fullscreen", IsChecked = true });

var reset = new Button { Width = 220, Text = "Reset" };
reset.Click += (_, _) => volume.Value = 50;
menu.AddChild(reset);

var close = new Button { Width = 220, Text = "Close" };
close.Click += (_, _) => menu.RemoveFromRoot();
menu.AddChild(close);
```

Run the game. There are no fonts or images to set up:

<p align="center"><img src=".github/readme/menu.png" alt="The finished menu, with a volume slider, a checkbox and two buttons" width="480"></p>

To keep going, follow the [code tutorial](https://docs.flatredball.com/gum/code/getting-started/tutorials/code-only-gum-forms-tutorial). Working with an AI assistant? Give it [Using Gum with AI](https://docs.flatredball.com/gum/using-gum-with-ai/ai).

## Change the whole look with one line

Gum comes with ready-made themes. Add the package for the theme you want, then apply it after `GumUI.Initialize` and before you create your controls:

```csharp
using Gum.Themes.Neon;

NeonTheme.Apply();
```

That theme's package is `Gum.Themes.Neon.MonoGame`. On other engines the ending changes: `.Kni` for KNI, `.Raylib` for raylib, and `.Skia` for BRUTAL, Silk.NET and Stride.

Here is the same menu in six of them:

<table>
  <tr>
    <td align="center"><img src=".github/readme/menu-neon.png" alt="Neon theme" width="250"><br>Neon</td>
    <td align="center"><img src=".github/readme/menu-forestglade.png" alt="Forest Glade theme" width="250"><br>Forest Glade</td>
    <td align="center"><img src=".github/readme/menu-hazard.png" alt="Hazard theme" width="250"><br>Hazard</td>
  </tr>
  <tr>
    <td align="center"><img src=".github/readme/menu-bubblegum.png" alt="Bubblegum theme" width="250"><br>Bubblegum</td>
    <td align="center"><img src=".github/readme/menu-meadow.png" alt="Meadow theme" width="250"><br>Meadow</td>
    <td align="center"><img src=".github/readme/menu-retro95.png" alt="Retro 95 theme" width="250"><br>Retro 95</td>
  </tr>
</table>

[Browse the themes or make your own](https://docs.flatredball.com/gum/code/styling/themes)

## Made with Gum

<p align="center">
  <a href="https://store.steampowered.com/app/2188930"><img src=".github/readme/battlecrypt-bombers.jpg" alt="BattleCrypt Bombers" width="32%"></a>
  <a href="https://store.steampowered.com/app/503050"><img src=".github/readme/joan-of-arc.jpg" alt="Heroes from the Past: Joan of Arc" width="32%"></a>
  <a href="https://wagenheimer.com/blog/kings-valley-ii-level-editor"><img src=".github/readme/kings-valley-2.jpg" alt="King's Valley II level editor" width="32%"></a>
</p>

BattleCrypt Bombers, Joan of Arc and the King's Valley II level editor. [See more in the showcase](https://docs.flatredball.com/gum/gum-tool/showcase).

## Open source

Gum is free under the [MIT license](LICENSE), with a new release every month. Found a bug or need a feature? [Open an issue](https://github.com/vchelaru/Gum/issues).

<a href="https://kaltinril.github.io/gum_stats/">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://kaltinril.github.io/gum_stats/stars-dark.svg">
    <img src="https://kaltinril.github.io/gum_stats/stars-light.svg" alt="Gum GitHub stars over time">
  </picture>
</a>

Built with help from these contributors:

<a href="https://github.com/vchelaru/Gum/graphs/contributors">
  <img src="https://contrib.rocks/image?repo=vchelaru/gum" alt="Gum's contributors on GitHub">
</a>
