# Gum.Themes.Mainframe

An amber terminal theme for Gum UI Forms controls: amber on near-black, square corners, 1px lines, and solid amber blocks with dark text for buttons and selected rows. Every control is drawn with shapes, so the theme uses no textures.

## Install

Pick the package matching your runtime:

- MonoGame: `dotnet add package Gum.Themes.Mainframe.MonoGame`
- KNI: `dotnet add package Gum.Themes.Mainframe.Kni`
- raylib: `dotnet add package Gum.Themes.Mainframe.Raylib`
- Skia (Silk.NET, KNI with Skia, BRUTAL, Stride): `dotnet add package Gum.Themes.Mainframe.Skia`

## Usage

Call `MainframeTheme.Apply()` once after initializing Gum:

```csharp
using Gum.Themes.Mainframe;

protected override void Initialize()
{
    GumService.Default.Initialize(this);
    MainframeTheme.Apply();
    base.Initialize();
}
```

Clear the screen to the theme's background color:

```csharp
GraphicsDevice.Clear(MainframeStyling.ActiveStyle.Colors.Background);
```

To change colors or the font, set them before calling `Apply`:

```csharp
MainframeStyling.ActiveStyle.Colors.Accent = Color.LimeGreen;
MainframeStyling.ActiveStyle.Text.FontFamily = "My Font";
MainframeTheme.Apply();
```

## Licensing

- Theme code: MIT (same as Gum).
- Share Tech Mono: SIL Open Font License (see `ShareTechMono-LICENSE.txt`).
