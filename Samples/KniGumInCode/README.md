# KniGumInCode: driving the browser build from Playwright

This sample's browser builds include the Gum **automation bridge**, and `KniGumInCode.PlaywrightTests` drives them from Playwright. [Testing Web Builds With Playwright](../../docs/code/debugging/testing-web-builds-with-playwright.md) explains the bridge, its `window.gumAutomation` calls and how to use them from a test. This file covers only running the sample.

## What is where

| Path | What |
|---|---|
| `KniGumInCode.BlazorGL/Automation/GumAutomationBridge.cs` | The bridge. The whole file sits inside `#if GUM_AUTOMATION`. |
| `KniGumInCode.BlazorGL/KniGumInCode.BlazorGL.csproj` | Defines `GUM_AUTOMATION` when `-p:GumAutomation=true`. |
| `KniGumInCode.BlazorGL/Pages/Index.razor.cs` | Calls `GumAutomationBridge.Install` under `#if GUM_AUTOMATION`. |
| `../MonoGameGumInCode/MonoGameGumInCode.Web/` | The MonoGame web build of the same game. It links the bridge file and calls `Install` in `Program.cs`. |
| `KniGumInCode.PlaywrightTests/` | C# Playwright tests that use the bridge. They run against either build. |
| `KniGumInCodeCommon/KniGumInCodeGame.cs` | The game. Elements the tests use are given a `Name`. |

## Build and serve

KNI, from `Samples/KniGumInCode/KniGumInCode.BlazorGL`:

```
dotnet publish -c Release -p:GumAutomation=true -o <publish folder>
python -m http.server 5088 --directory <publish folder>/wwwroot
```

MonoGame web, from `Samples/MonoGameGumInCode/MonoGameGumInCode.Web` (needs the `wasm-tools` workload): the same two commands.

Pick a publish folder outside the repo.

## Run the Playwright tests

The tests use the Chrome that is installed on the machine (`Channel = "chrome"`), so there is no browser download and no `playwright install`.

```
dotnet test Samples/KniGumInCode/KniGumInCode.PlaywrightTests
```

They expect the page at `http://localhost:5088/`; set `GUM_SAMPLE_URL` to use another address, and `GUM_HEADED=1` to watch the browser. They run headless Chrome with software WebGL (`--enable-unsafe-swiftshader`); if your machine renders blank, run with `GUM_HEADED=1`.
