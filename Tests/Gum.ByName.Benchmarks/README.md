# By-name build benchmark

Times building IGB4's `BallGum` (container, 3 circles, rectangle; from FlatRedBall2's `samples/IGB4`) on desktop and in the browser (interpreted WASM, headless Chrome), three ways:

| Row | Build |
|---|---|
| by-name | `ContainerRuntime`, `SetGraphicalUiElement` from the loaded `ElementSave`, then a color state, as the FindByName `VisualTemplate` does. No Forms wrapper. |
| generated | `new BallGum()` from the FullyInCode class in `Generated/`, then `BallColorCategoryState`. Includes the Forms wrapper. |
| floor | The same visuals and values set by hand as typed properties: no `ElementSave`, states or standard defaults. |

Each run interleaves the rows batch by batch, starting from a different row each round. The runner compares two builds of the Gum libraries, alternating them, and prints per row the median and p25 time and the bytes allocated per build (`GC.GetAllocatedBytesForCurrentThread`), plus the B/A ratio of each pair.

```
pwsh Tests/Gum.ByName.Benchmarks/run.ps1 -Target desktop     about 30 s
pwsh Tests/Gum.ByName.Benchmarks/run.ps1 -Target web         about 75 s
```

By default A is `Release` (FULL_DIAGNOSTICS on) and B is `Release_No_Diagnostics`. To measure a code change, build A and B from two configurations or two worktrees and call the runner directly:

```
Gum.ByName.Benchmarks desktop <folder A> <folder B> [pairs]
Gum.ByName.Benchmarks web <wwwroot A> <wwwroot B> [pairs] [?batches=8&builds=300&warmup=3]
Gum.ByName.Benchmarks bench [batches] [builds] [warmup]     one in-process run, prints JSON
```

Results on 2026-11-30 (main at 1fe40a799, Windows, `Release`, 6 pairs; ms per build, bytes per build):

| Row | Desktop | Web |
|---|---|---|
| by-name | 0.0283 ms, 16,656 B | 0.534 ms, 12,873 B |
| generated | 0.0115 ms, 16,760 B | 0.222 ms, 12,889 B |
| floor | 0.0068 ms, 13,752 B | 0.128 ms, 10,784 B |

| Path | What |
|---|---|
| `ByNameBench.cs` | The three builds being timed, shared by both hosts. |
| `Generated/` | `BallGum`'s FullyInCode class, written by `gumcli codegen`. Checked in so the bench builds without gumcli. |
| `GumProject/` | IGB4's `BallGum.gucj` and standards, embedded, plus the code settings for `Generated/` (not embedded). `Fonts/` holds the Text standard's font so the CI project sweep can bake it on every OS; it is not embedded. |
| `Program.cs` | Desktop host and the runner. The web mode serves both publishes itself and starts installed Chrome headless with a private profile; the page posts its result back. |
| `../Gum.ByName.Benchmarks.Wasm` | Browser host (Blazor WebAssembly, no AOT). |

Regenerate `Generated/` after changing the codegen or `BallGum.gucj`, from the repo root:

```
dotnet run --project Tools/Gum.Cli -- codegen Tests/Gum.ByName.Benchmarks/GumProject/GumProject.gumj
```

The generated namespace is `BenchGenerated`, not `Gum.ByName.Benchmarks`: a root namespace starting with `Gum.` makes the generated code's unqualified `RenderingLibrary.` names resolve inside `Gum` (until #8649 merges).

Headless: there is no graphics device, so `ShapeRenderer` is marked initialized (as the shape tests do) to get the Apos renderables IGB4 uses; they are created, never drawn. Desktop runs with tiered compilation off. Neither project is in a solution, so CI does not build them. Set `GUM_CHROME` if Chrome is not at its default Windows path.

Not measured:

- Adding the build to managers.
- `SystemManagers`: it is null in `SetGraphicalUiElement` and the `RectangleRuntime` constructor.
- The by-name state lookup: the color state is applied directly, not found by name with `category.States.Find`.
