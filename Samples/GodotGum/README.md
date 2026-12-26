# GodotGumSample

A Gum Forms screen over a Godot scene (`Runtimes/GodotGum`). WASD moves the orange player and a click outside the UI places it, so you can see which input Gum leaves to the game. Setup docs: [Godot](../../docs/code/getting-started/setup/adding-initializing-gum/godot.md).

## Run

Needs the .NET edition of Godot 4.7 or newer. From this folder:

```bash
dotnet build GodotGumSample/GodotGumSample.csproj
<path to Godot> --path GodotGumSample
```

`--rendering-driver vulkan`, `--rendering-driver d3d12` or `--rendering-method gl_compatibility` picks another driver than the default. macOS has only `metal`.

## Check Input and Drawing

```bash
<path to Godot> --path GodotGumSample -- --input-test --screenshots <folder>
```

This sends mouse, keyboard and text events through Godot and checks that Gum, Godot's own controls and the game react. Exit code 0 means pass. Don't touch the mouse or keyboard while it runs. Each picture names the driver it was drawn with.
