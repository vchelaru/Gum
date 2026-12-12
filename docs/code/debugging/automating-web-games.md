# Automating Web Games

## Introduction

A Gum UI in a KNI or MonoGame web build draws into one WebGL canvas, so [Playwright](https://playwright.dev/) sees no buttons or text, only pixels. An **automation bridge** fills the gap: a small file in your game that gives the page a `window.gumAutomation` object, so a test can find Gum elements by name, read and set their variables, and ask where they are on screen. Clicks and typing still go through the browser's real input.

{% hint style="info" %}
Available in January 2027, or now if building Gum from source. Before January 2027, Playwright's standard clicks and key presses do nothing in a KNI or MonoGame web build, because the press and release land between two frames. There, hold the mouse button or key down until Gum has read it, then release it.
{% endhint %}

The `KniGumInCode` sample is the working example. Its tests in [`Samples/KniGumInCode/KniGumInCode.PlaywrightTests`](https://github.com/vchelaru/Gum/tree/main/Samples/KniGumInCode/KniGumInCode.PlaywrightTests) run against both the KNI build and the MonoGame web build (`Samples/MonoGameGumInCode/MonoGameGumInCode.Web`).

For a desktop build, see [Automating Desktop Games](automating-desktop-games.md).

## Adding Automation to Your Game

Gum ships no package for the bridge. It is two files in the Gum repository that you copy into your game:

1. Copy [`Samples/KniGumInCode/KniGumInCode.BlazorGL/Automation/GumAutomationBridge.cs`](https://github.com/vchelaru/Gum/blob/main/Samples/KniGumInCode/KniGumInCode.BlazorGL/Automation/GumAutomationBridge.cs) and [`Tests/Gum.Automation/GumElementLookup.cs`](https://github.com/vchelaru/Gum/blob/main/Tests/Gum.Automation/GumElementLookup.cs) into your web project. The bridge sits inside `#if GUM_AUTOMATION`. `GumElementLookup.cs` only finds elements by name or text, and desktop automation uses the same file.
2. Add the following to your web project's `.csproj`. The bridge uses .NET's `[JSImport]`, which needs unsafe code allowed.

    ```xml
    <PropertyGroup>
      <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    </PropertyGroup>
    <PropertyGroup Condition="'$(GumAutomation)' == 'true'">
      <DefineConstants>$(DefineConstants);GUM_AUTOMATION</DefineConstants>
    </PropertyGroup>
    ```
3. Call `Install` once your `Game` object exists. In a KNI Blazor project, that is in `TickDotNet` in `Pages/Index.razor.cs`, right after the code that creates the game and calls `Run`. `KniGumInCode.Automation` is the namespace in the copied file, so change it to match yours.

    ```csharp
    // In TickDotNet, after _game.Run()
    #if GUM_AUTOMATION
    KniGumInCode.Automation.GumAutomationBridge.Install(_game);
    #endif
    ```
4. Give every element your tests use a `Name`.

{% hint style="warning" %}
The bridge can read and set any Gum object in the running game. Never ship it in a player build. It is compiled in only when you pass `-p:GumAutomation=true`, and every other build leaves it out.
{% endhint %}

## Building and Serving

Publish with the bridge turned on, to a folder outside your repository:

```
dotnet publish -c Release -p:GumAutomation=true -o <publish folder>
```

Then serve the `wwwroot` folder inside it with any static web server, for example:

```
python -m http.server 5088 --directory <publish folder>/wwwroot
```

Before a test uses the bridge, it waits until `window.gumAutomation.ready()` returns `true`. The web runtime downloads first, so this can take a while on the first load.

## The `window.gumAutomation` Calls

| Call | Returns |
|---|---|
| `ready()` | `true` once the game is running |
| `find(name)` | `{ name, type, visible }`; throws if there is no such element |
| `findByText(text)` | Same as `find`, for the Text element that shows `text` |
| `bounds(name)` | `{ left, top, width, height, centerX, centerY, visible }` in page pixels, ready for Playwright's mouse |
| `get(name, property)` | The variable's current value (enums come back as their name) |
| `set(name, property, value)` | `true`; `value` is a number, string, boolean or null |
| `cursor()` | `{ x, y, primaryDown, over }`: Gum's cursor as of the last frame, in canvas pixels; `over` is the name of the element under it |
| `ariaSnapshot()` | The UI as an [Accessibility Snapshot](aria-snapshot.md) |
| `focused()` | The name of the control that has keyboard focus, or `null` |
| `setKeepTabInGame(value)` | Sets `Keyboard.KeepTabInGame` |

A name is an element's `Name`, or a dotted path such as `OptionsComboBox.TextInstance` for a name inside a component. The bridge searches `ModalRoot` first, then `PopupRoot` (open drop-downs), then `Root`, and uses the first that has a match. When the closest matches tie, the command fails and lists every match with its position and size, so use a dotted path. `bounds` ignores rotation.

`findByText(text)` and `bounds({ text })` find the Text element that shows exactly `text`, ignoring case, and throw when several Text elements in the same root show it. Text targets break when the copy or the language changes, so prefer names in tests you keep.

## Clicking and Typing

Ask the bridge where an element is, then click its center with Playwright's standard mouse:

```csharp
// In a Playwright test
var box = await page.EvaluateAsync<GumBounds>(
    "name => window.gumAutomation.bounds(name)", "OptionsComboBox");
await page.Mouse.ClickAsync((float)box.CenterX, (float)box.CenterY);
await page.Keyboard.TypeAsync("hello");
```

`GumBounds` is a plain class with the fields `bounds` returns; the sample's [`GumPageExtensions.cs`](https://github.com/vchelaru/Gum/blob/main/Samples/KniGumInCode/KniGumInCode.PlaywrightTests/GumPageExtensions.cs) defines it along with one-line wrappers for the other calls.

Key presses (`page.Keyboard.PressAsync`) and typing (`page.Keyboard.TypeAsync`) also work as is.

Gum applies clicks, key presses and `set` calls on the game's next frame. Poll for the result instead of reading it straight after the action, as `WaitForAsync` in the sample's [`KniGumInCodeBrowserTests.cs`](https://github.com/vchelaru/Gum/blob/main/Samples/KniGumInCode/KniGumInCode.PlaywrightTests/KniGumInCodeBrowserTests.cs) does.

## A Complete Test

This test uses the `Microsoft.Playwright` and `xunit` packages, as the sample's tests do. Playwright's [.NET installation page](https://playwright.dev/dotnet/docs/intro) covers setting up a test project. The test opens the served `KniGumInCode` sample, clicks the combo box, and checks that its drop-down opened. `Channel = "chrome"` uses the installed Chrome, so Playwright downloads no browser.

```csharp
// In a Playwright test project
using Microsoft.Playwright;
using Xunit;

public record GumBounds
{
    public double CenterX { get; init; }
    public double CenterY { get; init; }
}

public class ComboBoxTests
{
    [Fact]
    public async Task Click_OpensTheDropDown()
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "chrome" });
        var page = await browser.NewPageAsync();
        await page.GotoAsync("http://localhost:5088/");

        // The web runtime downloads first, so allow up to two minutes.
        await page.WaitForFunctionAsync(
            "() => { try { return window.gumAutomation.ready(); } catch { return false; } }",
            null, new() { Timeout = 120_000 });

        var box = await page.EvaluateAsync<GumBounds>(
            "name => window.gumAutomation.bounds(name)", "OptionsComboBox");
        await page.Mouse.ClickAsync((float)box.CenterX, (float)box.CenterY);

        // Gum handles the click on its next frame, so wait for the result.
        await page.WaitForFunctionAsync("() => window.gumAutomation.find('ListBoxInstance').visible");
        Assert.True(await page.EvaluateAsync<bool>("() => window.gumAutomation.find('ListBoxInstance').visible"));
    }
}
```

## Checking the UI by Role and Name

`ariaSnapshot()` returns the UI as YAML lines such as `- button "Start"`, so a test can check which controls are on screen and their state without reading pixels:

```csharp
// In a Playwright test
string yaml = await page.EvaluateAsync<string>("() => window.gumAutomation.ariaSnapshot()");
Assert.Contains("- button \"Start\"", yaml);
```

[Accessibility Snapshot](aria-snapshot.md) lists the roles and states the snapshot contains, and why Playwright's `toMatchAriaSnapshot` does not apply.

## Running the Sample Tests

Publish and serve `Samples/KniGumInCode/KniGumInCode.BlazorGL` as shown in [Building and Serving](#building-and-serving), then run this from the repository root:

```
dotnet test Samples/KniGumInCode/KniGumInCode.PlaywrightTests
```

The tests expect the page at `http://localhost:5088/`. Set the `GUM_SAMPLE_URL` environment variable to use another address.
