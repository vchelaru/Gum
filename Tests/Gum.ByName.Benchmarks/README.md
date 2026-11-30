# By-name build benchmark

Times a by-name build of IGB4's `BallGum` (container, 3 circles, rectangle; from FlatRedBall2's `samples/IGB4`) on desktop and in the browser (interpreted WASM, headless Chrome). It compares two builds of the Gum libraries, alternating them, and prints the median and p25 per build plus the B/A ratio of each pair.

```
pwsh Tests/Gum.ByName.Benchmarks/run.ps1 -Target desktop
pwsh Tests/Gum.ByName.Benchmarks/run.ps1 -Target web
```

By default A is `Release` (FULL_DIAGNOSTICS on) and B is `Release_No_Diagnostics`. To measure a code change, build A and B from two configurations or two worktrees and call the runner directly:

```
Gum.ByName.Benchmarks desktop <folder A> <folder B> [pairs]
Gum.ByName.Benchmarks web <wwwroot A> <wwwroot B> [pairs] [?batches=8&builds=300&warmup=3]
Gum.ByName.Benchmarks bench [batches] [builds] [warmup]     one in-process run, prints JSON
```

| Path | What |
|---|---|
| `ByNameBench.cs` | The build being timed, shared by both hosts. Builds the way BallGum's generated `VisualTemplate` does: `ContainerRuntime`, `SetGraphicalUiElement`, then a color state. No Forms wrapper. |
| `GumProject/` | IGB4's `BallGum.gucj` and standards, embedded. `Fonts/` holds the Text standard's font so the CI project sweep can bake it on every OS; it is not embedded. |
| `Program.cs` | Desktop host and the runner. The web mode serves both publishes itself and starts installed Chrome headless with a private profile; the page posts its result back. |
| `../Gum.ByName.Benchmarks.Wasm` | Browser host (Blazor WebAssembly, no AOT). |

Headless: there is no graphics device, so `ShapeRenderer` is marked initialized (as the shape tests do) to get the Apos renderables IGB4 uses; they are created, never drawn. Desktop runs with tiered compilation off. Neither project is in a solution, so CI does not build them. Set `GUM_CHROME` if Chrome is not at its default Windows path.

Not measured:

- The Forms wrapper (`new BallGum(visual)`).
- Adding the build to managers.
- `SystemManagers`: it is null in `SetGraphicalUiElement` and the `RectangleRuntime` constructor.
- The by-name state lookup: the color state is applied directly, not found by name with `category.States.Find`.
