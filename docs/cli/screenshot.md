# screenshot

```
gumcli screenshot <project.gumj> <element> [--output <path>] [--width <px>] [--height <px>] [--size <WxH>]... [--zoom] [--backend <name>] [--background <hex>] [--scale <n>] [--set <Name=Value>]... [--animation <name> [--fps <n>]]
```

Renders a Gum Screen or Component to a PNG file, or one of its animations to an animated GIF. The element is laid out and drawn using the same backend a shipped game would use, so the output is pixel-accurate and suitable for visual regression testing, documentation screenshots, or asset pipelines.

## Arguments

- `<project.gumj>`: Path to the `.gumj` or `.gumx` project file.
- `<element>`: Name of the Screen or Component to render (for example, `MainMenu` or `Controls/Button`).

## Options

- `--output`: Path for the output PNG file. Defaults to `<element>.png` in the current directory.
- `--width`: Width of the output image in pixels. Defaults to the project canvas width.
- `--height`: Height of the output image in pixels. Defaults to the project canvas height.
- `--size`: Size of the output image as `WIDTHxHEIGHT`, instead of `--width` and `--height`. Repeat it to write one image per size, each with the size in its file name, such as `MainMenu_1280x720.png`.
- `--zoom`: Shows the element as a game that calls [`GumUI.EnableZoomToWindow()`](../code/layout/resizing-the-game-window.md) does in a window of the given size: zoomed by height from the project canvas size. Without it, the UI keeps its pixel size and a larger image has more room. Needs `--size`, or `--width` and `--height`.
- `--backend`: Rendering backend to use: `monogame` (default, DesktopGL), `raylib`, or `skia` (SkiaGum, for games that draw with Skia).
- `--background`: Background color to clear to before rendering, as 6-digit (`RRGGBB`) or 8-digit (`RRGGBBAA`) hex, with or without a leading `#`. Defaults to fully transparent.
- `--scale`: Whole number of 1 or more that enlarges the finished image with nearest-neighbor sampling, so pixel art stays sharp. The element lays out at the canvas size (or `--width` and `--height`) first, so `--width 256 --scale 3` writes a 768-pixel-wide image. Defaults to `1`.
- `--set`: Sets a variable for this render only, as `Name=Value`. Repeat it to set several. Use `Instance.Variable` for an instance's variable and the bare name for the rendered element's own (`Width=300`). A longer path reaches an instance inside a component instance: `Hud.Bar.Visible=false` hides `Bar` inside `Hud`. States work the same way: `Hud.BossState=Visible` sets the `Boss` category's state on `Hud`. Values convert like [`edit`](edit.md)'s `setVariable`. Variable references that read an overridden variable update. Nothing is saved to the project.
- `--animation`: Renders this animation of the element frame by frame. `--output` must be a `.gif` file, which gets an animated GIF that loops, or a folder (a path with no extension), which gets numbered PNGs such as `FadeIn_000.png`. Without `--output`, it writes `<element>.gif`. `--scale`, `--background` and `--set` apply to every frame.
- `--fps`: Frames per second for `--animation`, from 1 to 50. Defaults to `20`. A looping animation gets its length times this many frames; a non-looping one gets one more, showing where it ends.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

## Examples

```
gumcli screenshot MyProject/MyProject.gumj MainMenu
gumcli screenshot MyProject/MyProject.gumj Controls/Button --output button.png
gumcli screenshot MyProject/MyProject.gumj MainMenu --width 1920 --height 1080
gumcli screenshot MyProject/MyProject.gumj MainMenu --zoom --size 1280x720 --size 2560x1080
gumcli screenshot MyProject/MyProject.gumj MainMenu --backend raylib
gumcli screenshot MyProject/MyProject.gumj MainMenu --background 1E2A38
gumcli screenshot MyProject/MyProject.gumj GameScreen --scale 3
gumcli screenshot MyProject/MyProject.gumj GameScreen --set Hud.Score=99999 --set Hud.BossState=Visible --set Hud.Bar.Visible=false
gumcli screenshot MyProject/MyProject.gumj Popup --animation FadeIn --output fadein.gif --background 1E2A38
gumcli screenshot MyProject/MyProject.gumj Popup --animation FadeIn --output fadein-frames --fps 10
```

Output on success:

```
Screenshot written to: /full/path/to/MainMenu.png
```

With `--animation`:

```
Animation written to: /full/path/to/fadein.gif
```

## Notes

- Works cross-platform. The default `monogame` backend uses DesktopGL, not a Windows-specific rendering path.
- Any fonts referenced by the element must already exist in the project's `FontCache/` folder. Run [`gumcli fonts`](fonts.md) first if fonts are missing. When the render hits missing fonts, the command ends with one `hint:` line on stderr naming the files and the `gumcli fonts` command to run; the exit code and the PNG are unchanged.
- Bitmap content (sprites, nine-slices, text) is rasterized into the PNG at the requested resolution.
- With `--zoom`, text is the project's font scaled up or down. If the project has [`UseFontOversampling`](edit.md#setprojectproperty) on and `FontGenerator` set to `KernSmith`, text is drawn at its zoomed size and is sharp, as in a game that uses KernSmith.
- To see positions and sizes as numbers, use [`layout`](layout.md).
- To compare the two backends' output for every element in a project at once, see [`diff-screenshots`](diff-screenshots.md).
- Rendering against the default transparent background can make some visual differences (a semi-transparent panel or border, for example) hard to see once the image is opened in isolation. Use `--background` to composite against an opaque color, ideally the same clear color your game actually uses, for a more representative comparison.
- GIF has no partial transparency: a pixel under half alpha is transparent and every other pixel is opaque. Use `--background` for a faithful GIF, or a folder output for exact PNG frames. A frame with more than 256 colors is reduced to 256.

## Exit Codes

| Code | Meaning |
|------|---------|
| 0 | Screenshot or animation written successfully |
| 1 | Rendering failed (for example, the named element does not exist, or a `--set` names an unknown instance, variable or state, or has a value that does not convert, or the element has no animation named by `--animation`) |
| 2 | Project file not found, `--backend` is not `monogame`, `raylib`, or `skia`, `--background` is not a valid hex color, `--scale` is not a whole number of 1 or more, `--size` is not a size or is combined with `--width` or `--height`, `--zoom` has no size, a `--set` value has no `=`, `--fps` is not a whole number from 1 to 50, or `--animation` is given with an `--output` that is neither a `.gif` file nor a folder |
