# Sdl3GumRendererSample

Gum's feature gallery on SDL3 and SDL's 2D renderer (`Runtimes/Sdl3Gum`). It runs the same screens as `Samples/SilkNetGum`. Setup docs: [SDL3](../../../docs/code/getting-started/setup/adding-initializing-gum/sdl3.md).

`Samples/Sdl3Gum/Sdl3GumSample` is a different sample: a minimal renderer written from scratch on GumCommon.

## Run

```bash
dotnet run
```

| Flag | Effect |
| --- | --- |
| `--driver opengl` | Uses SDL's `opengl` renderer. Without it SDL picks its default. Gum supports `direct3d11` and `opengl` today; ask on Discord or GitHub issues if you need another. |
| `--screen <name>` | Starts on a gallery screen, such as `Forms`, `Sprite` or `Text`. |
| `--screenshot <png> [--label <text>]` | Renders a few frames in a hidden window, saves the PNG and exits. |
| `--input-test` | Pushes SDL input events through `SDL_PushEvent` in a hidden window and checks the Forms controls react. Exit code 0 means pass. |

Esc quits.

## The Game Loop

The game owns the SDL window, renderer and event loop and passes each SDL event to Gum:

```csharp
GumUI.Initialize(window, renderer, "Content/GumProject/GumProject.gumx");

while (SDL.PollEvent(out SDL.Event e))
{
    GumUI.HandleEvent(e);
}
GumUI.Update(seconds);

SDL.RenderClear(renderer);
GumUI.Draw();
SDL.RenderPresent(renderer);
```

See `Program.cs` for the full loop.
