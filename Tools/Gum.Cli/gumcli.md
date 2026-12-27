# gumcli

Command-line tool for Gum UI projects. Creates and edits projects, checks for errors, and generates C# code without the Gum editor.

Every command that takes a project accepts a `.gumj` (JSON) or `.gumx` (XML) project file. `gumcli --help` lists every command. Full reference: <https://docs.flatredball.com/gum/cli>.

## Commands

### `gumcli new [path] [options]`

Creates a new Gum project. Everything is optional: with no arguments it creates a Forms-template project in a `GumProject` folder.

There are two modes:

- **Gum project only** (no `--platform`): creates just the Gum project, for use with the Gum tool or an existing game.
- **Full game** (`--platform`): creates a runnable game project for that platform, plus a Gum project inside it. Use this to try Gum on a platform without setting up a game project yourself. The Gum project gets the Forms template unless you pass `-t empty`.

| Argument / option | Default | Meaning |
|---|---|---|
| `path` | `GumProject` | Where to create the project. A name creates `<name>/<name>.gumj`; a path ending in `.gumj` or `.gumx` is used as is. With `--platform` it names the project folder instead. |
| `--template`, `-t` | `forms` | `forms` (all Forms controls, behaviors and assets) or `empty` (standard elements only). |
| `--theme` | none | With `forms`, start from a bundled theme such as `Meadow`. `list` prints the names and creates nothing. |
| `--platform`, `-p` | none | `monogame`, `kni`, `kniweb` (KNI in a web browser), `kniskia` (KNI drawn by Skia), `raylib`, `stride` (Windows only), `silknet` or `brutal` (Windows, Linux and macOS, OpenGL 3.3). Creates a full game project (not just a Gum project) that references Gum through NuGet, with the Gum project inside it. Leave it out for just a Gum project. |
| `--no-restore` | off | With `--platform`, skip the `dotnet restore` that runs after creation. |
| `--source-linked` | off | With `--platform`, reference the platform's runtime project in the Gum checkout instead of the NuGet package. The checkout is the one this gumcli was built from, or the one the current folder is in. For testing local Gum changes. |

Gum project only:

```
gumcli new                          # ./GumProject/GumProject.gumj, Forms template
gumcli new MyProject                # ./MyProject/MyProject.gumj
gumcli new path/to/MyProject.gumx   # XML format at exactly that path
gumcli new MyProject -t empty       # standard elements only
```

Game project and Gum project together:

```
gumcli new MyGame --platform monogame     # MonoGame DesktopGL
gumcli new MyGame -p kni                  # KNI DesktopGL
gumcli new MyGame -p kniweb               # KNI in a web browser
gumcli new MyGame -p kniskia              # KNI DesktopGL, Gum drawn by Skia
gumcli new MyGame -p raylib               # raylib-cs
gumcli new MyGame -p stride               # Stride 3D, Windows only
gumcli new MyGame -p silknet              # Silk.NET, Windows/macOS/Linux
gumcli new MyGame -p brutal               # BRUTAL, Windows, Linux and macOS (OpenGL 3.3)
gumcli new MyGame -p monogame -t empty    # no Forms controls in the Gum project
gumcli new MyGame -p monogame --no-restore
```

`--platform monogame` creates:

```
MyGame/
  MyGame.csproj                  Gum.MonoGame via NuGet
  Program.cs
  Game1.cs                       initializes Gum, loads the project, adds a test button
  Content/GumProject/
    GumProject.gumj
    ProjectCodeSettings.codsj    already points at MyGame.csproj
```

KNI is the same. raylib, Stride, Silk.NET and BRUTAL have no `Game1.cs`; everything is in `Program.cs`. The Stride project uses Stride's Windows host package, so it runs only on Windows, and it renders with Skia on the GPU. The project targets `net10.0-windows7.0`, which Direct3D11 and Direct3D12 require.

Then run it with `dotnet run --project MyGame/MyGame.csproj`. Add screens in the Gum tool by opening `MyGame/Content/GumProject/GumProject.gumj`, and generate code with `gumcli codegen`.

`dotnet restore` runs automatically so the first `gumcli codegen` can detect which Gum version the project uses. With `--no-restore`, run `dotnet restore` yourself before the first codegen. A restore failure only prints a warning. FNA isn't offered because it isn't on NuGet.

#### Template: `forms` (default)

Populates the project with the full Forms UI control set:

- All Forms behaviors (Button, CheckBox, ComboBox, ListBox, Slider, TextBox, etc.)
- All Forms components (controls and element variants)
- Standard elements and StandardGraphics
- Demo and keyboard screens
- `UISpriteSheet.png` and `ProjectCodeSettings.codsj`

#### Template: `empty`

Creates a minimal project with only the standard elements.

- Creates subfolders: Screens, Components, Standards, Behaviors
- Writes 9 standard elements (Circle, ColoredRectangle, Component, Container, NineSlice, Polygon, Rectangle, Sprite, Text)
- Copies `ExampleSpriteFrame.png` (default NineSlice texture)

### `gumcli check <project.gumj> [--json]`

Loads a project and reports all errors, including malformed XML in element files, missing referenced files, and semantic errors (invalid base types, missing behavior instances, etc.).

```
gumcli check MyProject.gumj
gumcli check MyProject.gumj --json
```

- Human-readable output by default
- `--json` outputs a JSON array of `{ element, message, severity }` objects — all error types use this same format
- Exit code `0` = no errors, `1` = errors found, `2` = project file could not be loaded

### `gumcli check-references <project.gumj> [--json] [--fix]`

Detects (and optionally fixes) `VariableReferences` rows whose left-hand-side scalars are not materialized into the owning state's `Variables`. This is the inconsistent shape commonly produced by AI agents and hand edits that write the references row without running the propagation Gum normally performs when references are authored interactively.

```
gumcli check-references MyProject.gumj
gumcli check-references MyProject.gumj --json
gumcli check-references MyProject.gumj --fix
```

- Scans `Screens` and `Components` only — `StandardElements` are skipped because their references commonly evaluate to default values (the save pipeline correctly elides default-valued scalars)
- `--fix` runs the same propagation the Gum tool performs at author time and saves the affected element files
- `--json` outputs `[{ element, states[] }]` (or for `--fix`: `{ fixedElements[], stillBroken[] }`)
- Exit code `0` = clean (or all fixed), `1` = unpropagated references remain, `2` = project file could not be loaded

### `gumcli codegen-init <project.gumj> [--force]`

Auto-configures code generation settings for a Gum project by walking up from the project file's folder to find the nearest `.csproj`.

```
gumcli codegen-init MyProject.gumj
gumcli codegen-init path/to/MyProject.gumj --force
```

- Writes `ProjectCodeSettings.codsj` next to the project file
- Derives `CodeProjectRoot` as a relative path from the project file's folder to the `.csproj` directory
- Sets `ObjectInstantiationType` to `FindByName`
- Detects MonoGame/KNI package references and sets `OutputLibrary` to `GumForms` when found
- Extracts `RootNamespace` from the `<RootNamespace>` tag in the `.csproj`, or falls back to the `.csproj` filename (with `.`, `-`, spaces replaced by `_`)
- If `ProjectCodeSettings.codsj` already exists, prints a warning and exits without overwriting — pass `--force` to overwrite
- Exit code `0` = success, `2` = `.csproj` not found, settings file already exists, or other error

### `gumcli codegen <project.gumj> [--element <name>...] [--prune]`

Generates C# code for elements in a Gum project.

```
gumcli codegen MyProject.gumj
gumcli codegen MyProject.gumj --element Button
gumcli codegen MyProject.gumj --element Button --element Slider
gumcli codegen MyProject.gumj --prune
```

- Requires `ProjectCodeSettings.codsj` with `CodeProjectRoot` configured
- Without `--element`, generates all elements not set to `NeverGenerate`
- `--element` filters to specific elements (case-insensitive, supports folder-qualified names like `Controls/Button`)
- Runs error checks before generating each element; errors block generation for that element
- Warnings are printed to stderr but do not block generation
- `--prune` deletes `.Generated.cs` files under `CodeProjectRoot` that no element accounts for. Orphaned custom `.cs` files and per-element `.codsj` settings files are listed but never deleted
- Exit code `0` = success, `1` = elements blocked by errors, `2` = load failure or missing configuration

### `gumcli screenshot <project.gumj> <element> [--output <path>] [--width <px>] [--height <px>] [--size <WxH>]... [--zoom] [--backend <name>]`

Renders a Gum Screen or Component to a PNG file, producing pixel-accurate output that matches a live game using that backend.

```
gumcli screenshot MyProject.gumj MainMenu
gumcli screenshot MyProject.gumj MainMenu --output screenshots/MainMenu.png
gumcli screenshot MyProject.gumj MainMenu --width 1280 --height 720
gumcli screenshot MyProject.gumj MainMenu --zoom --size 1280x720 --size 2560x1080
gumcli screenshot MyProject.gumj MainMenu --backend raylib
gumcli screenshot MyProject.gumj Popup --animation FadeIn --output fadein.gif --fps 20
```

- `<element>` is the Screen or Component name (without folder prefix or extension, e.g. `MainMenu` not `Screens/MainMenu.gusx`)
- `--output` path for the PNG file; defaults to `<element>.png` in the current directory
- `--animation <name>` renders that animation of the element frame by frame, to an animated `.gif` or, when `--output` has no extension, a folder of numbered PNGs; `--fps` (1-50, default 20) sets the frame rate
- `--width` / `--height` override the render dimensions; default to the project canvas size (800×600 if canvas size is not set)
- `--size` replaces `--width` and `--height`; repeated, it writes one PNG per size with the size in the file name
- `--zoom` zooms the UI from the project canvas size to the given size, as `GumUI.EnableZoomToWindow()` does
- `--backend` selects the rendering backend: `monogame` (default, DesktopGL) or `raylib`. Fonts, textures, and anti-aliasing match a live game using that same backend
- Exit code `0` = success, `1` = render error, `2` = project file not found or unknown `--backend` value

### `gumcli layout <project.gumj> <element> [--size <WxH>]... [--zoom] [--set <Name=Value>]... [--backend <name>] [--json]`

Prints the final position and size of each instance, laid out as `screenshot` does, and names the ones that reach outside the canvas or their parent and the texts with a broken word, a cut off end, or more text than their box or parent holds.

```
gumcli layout MyProject.gumj MainMenu
gumcli layout MyProject.gumj MainMenu --size 1280x720 --size 2560x1080 --json
gumcli layout MyProject.gumj MainMenu --zoom --size 2532x1170
```

- Exit code `0` = printed, also when something is outside, `1` = unknown element or a `--set` that cannot apply, `2` = project file not found or invalid option

### `gumcli diff-screenshots <project.gumj> [--output <dir>] [--tolerance <0-255>] [--proximity <px>] [--json]`

Renders every Screen and Component in a project via both MonoGame and raylib and reports any pixel-level mismatch between the two, catching raylib rendering that silently diverges from the tool's MonoGame-based preview.

```
gumcli diff-screenshots MyProject.gumj
gumcli diff-screenshots MyProject.gumj --output diffs/
gumcli diff-screenshots MyProject.gumj --tolerance 4 --proximity 2
gumcli diff-screenshots MyProject.gumj --json
```

- Renders each element through both backends into `<output>/A/` (MonoGame) and `<output>/B/` (raylib), then compares the two PNGs
- A pixel only counts as a real mismatch if no pixel within `--proximity` pixels of it (default `1`) matches within `--tolerance` (default `2`, max per-channel difference), absorbing the few-pixel positional jitter different renderers' antialiasing/rounding produces at edges, without masking pixels that are actually wrong. The output states both values, and `--tolerance 0 --proximity 0` compares exactly
- Writes a side-by-side HTML report (`report.html` in the output directory) with MonoGame on the left and raylib on the right, mismatched elements listed first
- Human-readable output lists each element's match/mismatch status, the mismatched pixel count/percentage, and the bounding box of the mismatched region; `--json` outputs the same data as a JSON document
- `--output` defaults to a new temp directory when omitted (the path is always printed)
- Exit code `0` = every element matched, `1` = at least one element mismatched or failed to render, `2` = project file not found or could not be loaded

### `gumcli fonts <project.gumj>`

Generates all missing bitmap font files (.fnt + .png) referenced by text elements in a Gum project.

```
gumcli fonts MyProject.gumj
gumcli fonts path/to/MyProject.gumj
```

- Scans all elements and states for font references (Font + FontSize variable pairs)
- Creates missing `.fnt` and `.png` files in the project's `FontCache/` folder
- Skips fonts whose output files already exist
- A project set to BMFont runs `bmfont.exe` on Windows; on Linux and macOS its fonts are generated with KernSmith instead
- Exit code `0` = success, `1` = error during generation, `2` = project could not be loaded

### `gumcli edit <project.gumj> <operations.json> [--json]`

Applies a JSON file of operations (add screens, components, instances and states, set variables, rename, remove) through the same code the Gum tool runs, then saves. Nothing is saved if an operation fails or the edit adds an error. `setVariables` sets several variables on several instances at once. `gumcli edit --help` shows a complete operations file, and `gumcli edit --schema` prints every operation and its fields. See [edit](https://docs.flatredball.com/gum/cli/edit).

### `gumcli mock <operations.json> [<element>] [--output <path>] [--keep <folder>] [--size <WxH>]... [--background <hex>]`

Turns an operations file into a picture without a project. `--keep` saves the project it made in a new or empty folder. See [mock](https://docs.flatredball.com/gum/cli/mock).

### `gumcli describe <project.gumj> [<element>] [--instance <name>] [--state <category/state>] [--short] [--json]`

Lists the variables `edit`'s `setVariable` accepts for an element or instance, with their types, allowed values, current values and where each value comes from, plus the element's states, categories, instances and behaviors. `--state` lists what one state sets, `--short` only what the element itself sets, and a behavior name what a component needs to have it. Without an element, lists the project's elements. See [describe](https://docs.flatredball.com/gum/cli/describe).

### `gumcli pack <project.gumj> [-o <path>]`

Bundles the project and the files it references into one `.gumpkg` file, by default `<ProjectName>.gumpkg` next to the project file. `pack` creates the output folder if it does not exist. See [pack](https://docs.flatredball.com/gum/cli/pack).

### `gumcli svg <project.gumj> <element> [--output <path>]`

Renders a Screen or Component to an SVG file. See [svg](https://docs.flatredball.com/gum/cli/svg).

## Exit Codes

| Code | Meaning |
|------|---------|
| 0 | Success |
| 1 | Errors found (check) or elements blocked (codegen) or font generation error or render error (screenshot) or a mismatch/render failure (diff-screenshots) |
| 2 | Project could not be loaded, invalid arguments, project file not found (screenshot, diff-screenshots), or unknown `--backend` (screenshot) |
