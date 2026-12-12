# Automating Desktop Games

## Introduction

`Gum.Automation` plays a script of clicks, key presses and checks against your running MonoGame, KNI Skia, raylib, Silk.NET, Stride or BRUTAL game, then exits with a pass or fail code. It feeds Gum a scripted cursor and keyboard instead of moving the real mouse, so a run can happen in a hidden window while you keep working, or on a build machine.

{% hint style="info" %}
raylib, Silk.NET, Stride and BRUTAL support is available in January 2027, or now if building Gum from source.
{% endhint %}

The `MonoGameGumInCode` and raylib samples are the working examples. Their scripts are [`Samples/MonoGameGumInCode/MonoGameGumInCode/Automation/smoke.ndjson`](https://github.com/vchelaru/Gum/blob/main/Samples/MonoGameGumInCode/MonoGameGumInCode/Automation/smoke.ndjson) and [`Samples/raylib/Automation/smoke.ndjson`](https://github.com/vchelaru/Gum/blob/main/Samples/raylib/Automation/smoke.ndjson).

For a KNI or MonoGame web build, see [Automating Web Games](automating-web-games.md).

## Adding Automation to Your Game

Gum ships no package for automation. The code is a few files in the Gum repository that you copy into your own solution:

1.  Create a class library named `GameAutomation` next to your game and copy these files from [`Tests/Gum.Automation`](https://github.com/vchelaru/Gum/tree/main/Tests/Gum.Automation) into it:

    * `AutomationWindowParker.cs`, `GumAutomationHost.cs`, `GumDriver.cs`, `GumElementLookup.cs`, `GumScriptRunner.cs` and `ScriptedInput.cs`, which every game uses.
    * `GumAutomation.Xna.cs` for MonoGame, or `GumAutomation.Raylib.cs` for raylib.
    * For KNI Skia, Silk.NET, Stride or BRUTAL, `GumAutomation.SkiaHost.cs` plus `GumAutomation.KniSkia.cs`, `GumAutomation.Silk.cs`, `GumAutomation.Stride.cs` or `GumAutomation.Brutal.cs`.

    Give the library the same packages as your game:

    {% tabs %}
    {% tab title="MonoGame" %}
    ```xml
    <ItemGroup>
      <PackageReference Include="MonoGame.Framework.DesktopGL" Version="<your MonoGame version>" />
      <PackageReference Include="Gum.MonoGame" Version="<your Gum version>" />
    </ItemGroup>
    ```

    For a KNI Skia game, reference KNI and KniSkiaGum instead, as [`Tests/Gum.Automation.KniSkia/Gum.Automation.KniSkia.csproj`](https://github.com/vchelaru/Gum/blob/main/Tests/Gum.Automation.KniSkia/Gum.Automation.KniSkia.csproj) does.
    {% endtab %}

    {% tab title="raylib" %}
    ```xml
    <ItemGroup>
      <PackageReference Include="Raylib-cs" Version="<your Raylib-cs version>" />
      <PackageReference Include="Gum.raylib" Version="<your Gum version>" />
    </ItemGroup>
    ```
    {% endtab %}

    {% tab title="Silk.NET, Stride, BRUTAL" %}
    Reference the Gum package your game uses. [`Tests/Gum.Automation.Silk`](https://github.com/vchelaru/Gum/tree/main/Tests/Gum.Automation.Silk), [`Tests/Gum.Automation.Stride`](https://github.com/vchelaru/Gum/tree/main/Tests/Gum.Automation.Stride) and [`Tests/Gum.Automation.Brutal`](https://github.com/vchelaru/Gum/tree/main/Tests/Gum.Automation.Brutal) show each project.
    {% endtab %}
    {% endtabs %}
2.  Reference the library from your game in Debug builds only:

    ```xml
    <ItemGroup Condition="'$(Configuration)' == 'Debug'">
      <ProjectReference Include="..\GameAutomation\GameAutomation.csproj" />
    </ItemGroup>
    ```
3.  Create the host at startup and call it at the top of your update:

    {% tabs %}
    {% tab title="MonoGame" %}
    ```csharp
    // Class scope
    #if DEBUG
    Gum.Automation.GumAutomationHost _automation;
    #endif

    // In the Game constructor
    #if DEBUG
    _automation = Gum.Automation.GumAutomationHost.FromArgs(
        System.Environment.GetCommandLineArgs(), this);
    #endif

    // Update, before GumUI.Update
    #if DEBUG
    _automation?.BeforeUpdate();
    #endif
    ```
    {% endtab %}

    {% tab title="raylib" %}
    ```csharp
    // Class scope
    #if DEBUG
    static Gum.Automation.GumAutomationHost _automation;
    #endif

    // Before InitWindow
    #if DEBUG
    _automation = Gum.Automation.GumAutomationHost.FromArgs(
        System.Environment.GetCommandLineArgs());
    #endif

    // Update, before GumUI.Update
    #if DEBUG
    _automation?.BeforeUpdate();
    #endif
    ```
    {% endtab %}

    {% tab title="Silk.NET, BRUTAL" %}
    ```csharp
    // Initialize, after GumUI.Initialize(window, ...)
    #if DEBUG
    var automation = Gum.Automation.GumAutomationHost.FromArgs(
        System.Environment.GetCommandLineArgs(), window);
    #endif

    // Update, before GumUI.Update
    #if DEBUG
    automation?.BeforeUpdate();
    #endif
    ```

    When the script ends, the host closes the window, so your loop ends. In a BRUTAL game, also call `Gum.Automation.GumAutomationHost.ApplyWindowHints(args)` just before `Glfw.CreateWindow` so a hidden run does not take focus.
    {% endtab %}

    {% tab title="Stride" %}
    ```csharp
    // Initialize, after GumUI.Initialize(game)
    #if DEBUG
    Gum.Automation.GumAutomationHost.FromArgs(
        System.Environment.GetCommandLineArgs(), game);
    #endif
    ```

    Stride updates Gum itself, so the host adds its own per-frame script and there is no `BeforeUpdate` call to make.
    {% endtab %}
    {% endtabs %}

    `FromArgs` returns `null` unless the game was launched with a script, so a normal run is unchanged.
4.  Give every element your scripts use a `Name`.

{% hint style="warning" %}
A script can click and type anywhere in your game. Keep the library out of player builds; the `Debug` condition above does this.
{% endhint %}

## Writing a Script

A script is an `.ndjson` file: one JSON command per line. Blank lines and lines starting with `//` are skipped. This script opens the sample's Forms page, checks a box, and confirms it is checked:

```
{"cmd":"click","target":"NavForms"}
{"cmd":"step","frames":2}
{"cmd":"click","target":"NormalCheckBox"}
{"cmd":"assert","target":"NormalCheckBox","property":"IsChecked","equals":true}
{"cmd":"screenshot","path":"forms.png"}
```

| Command | Example | Does |
|---|---|---|
| `step` | `{"cmd":"step","frames":3}` | Runs frames (default 1) |
| `move` | `{"cmd":"move","target":"OkButton"}` | Moves the cursor to an element's center, or to `x` and `y` |
| `click` | `{"cmd":"click","target":"OkButton"}` | Moves, presses and releases; `button` is `primary` (default), `secondary` or `middle`; `x` and `y` work instead of `target` |
| `down`, `up` | `{"cmd":"down"}` | Holds or releases `button` where the cursor is |
| `drag` | `{"cmd":"drag","target":"ThumbInstance","toX":300,"toY":40}` | Presses on `target`, moves to the point, releases |
| `scroll` | `{"cmd":"scroll","target":"List","detents":-2}` | Turns the mouse wheel over `target`; negative scrolls down |
| `type` | `{"cmd":"type","text":"hello"}` | Types into the focused control |
| `key` | `{"cmd":"key","key":"Enter"}` | Presses a key by its `Gum.Forms.Input.Keys` name; `"down":true` or `false` only holds or releases it |
| `assert` | `{"cmd":"assert","target":"AgreeBox","property":"IsChecked","equals":true}` | Reads the property from the Forms control, or from the visual if the control has none, and fails if it differs; `equals` is a string, number, bool or null |
| `until` | `{"cmd":"until","target":"MainMenu","visible":true,"within":10}` | Runs frames until the element and all its parents are visible, and fails if `within` seconds pass first; `"visible":false` waits until it is hidden or gone. Use `property` and `equals` instead of `visible` to wait until an `assert` would pass |
| `screenshot` | `{"cmd":"screenshot","path":"out.png"}` | Saves the Gum UI, drawn on black without your game's own scene, to a PNG relative to the working folder; see [Screenshots of the Whole Game](#screenshots-of-the-whole-game) |
| `quit` | `{"cmd":"quit"}` | Ends the run; later lines do not run |

`target` is an element's `Name`, or a dotted path such as `OptionsComboBox.TextInstance` for a name inside a component. Gum searches `ModalRoot` first, then `PopupRoot` (open drop-downs), then `Root`, and uses the first that has a match. When the closest matches tie, such as two buttons that each contain a `TextInstance`, the line fails and lists every match with its position and size, so use a dotted path. A `move`, `click`, `drag` or `scroll` on a hidden element, or on one inside a hidden parent, fails with `'<name>' is not visible` and sends no input. On an element partly cut off by a parent with `ClipsChildren`, input goes to the center of the part that shows; an element scrolled fully out of view, or one that crosses the edge of a parent whose `ClipMode` is `Bounds` while small enough to fit inside it, fails with `'<name>' is clipped out of view`. When another element with events is under the mouse there, such as a popup, a `click`, `drag` or `scroll` waits up to 10 frames for it to go, then fails with `'<name>' is covered by '<other>'` without pressing. `assert` still reads hidden elements.

Every command that takes `target` also takes `text` in its place, such as `{"cmd":"click","text":"New Game"}`. It picks the Text element that shows exactly that text, ignoring case, and clicking it clicks the button it sits in. The line fails when it gives both `target` and `text`, or when several Text elements in the same root show the text. Text targets break when the copy or the language changes, so prefer names in tests you keep.

Positions are pixels in the game window. Each input command waits until Gum has processed it, so an `assert` right after a `click` sees the result. Use `step` when your own code needs extra frames to react, such as a page that builds on the next frame. Use `until` when the wait depends on time rather than frames, such as a screen that appears after loading. `within` is required and counts real seconds, so a slow load gets its time however fast frames run. An element that does not exist yet, by `target` or by `text`, is not an error until time runs out, and the failure names the last state seen:

```
FAIL line 3: {"cmd":"until","target":"MainMenu","visible":true,"within":10} -> 'MainMenu' not visible after 10 s (found, hidden).
```

From code, `GumDriver.UntilVisible` and `GumDriver.UntilProperty` do the same.

## Running a Script

Launch the game with the script path:

```
dotnet run -- --gum-automation Automation/smoke.ndjson --gum-automation-hide --gum-automation-report report.txt
```

* `--gum-automation <path>` plays the script.
* `--gum-automation-hide` keeps the window off-screen and leaves keyboard focus with your current window. On other operating systems, Gum ignores it and the window shows normally.
* `--gum-automation-report <path>` also writes the report to a file.

The game exits when the script ends. Exit code `0` means every line passed and `1` means a line failed. The report lists each line that ran and stops at the first failure. If line 4 of the script above expected `false`, the report reads:

```
PASS line 1: {"cmd":"click","target":"NavForms"}
PASS line 2: {"cmd":"step","frames":2}
PASS line 3: {"cmd":"click","target":"NormalCheckBox"}
FAIL line 4: {"cmd":"assert","target":"NormalCheckBox","property":"IsChecked","equals":false} -> NormalCheckBox.IsChecked is True, expected false.
AUTOMATION FAILED
FOREGROUND UNCHANGED
```

`FOREGROUND UNCHANGED` appears in hidden runs and confirms the run did not take focus from your window.

If your game throws an exception during a frame the script runs, the line that ran the frame fails with the frame number, the exception and its stack trace. Gum writes the report, and the process ends with an exit code other than `0`.

On a build machine, run the built game with the same flags and fail the job when its exit code is not `0`.

### Stepping Frames Without Waiting

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

By default a script runs at your game's real frame rate. In a MonoGame game, `--gum-automation-step` runs frames back to back as fast as the computer allows instead, and each `Update` receives exactly 1/60 of a second of game time. The window is never shown, so `--gum-automation-hide` is not needed and several runs can happen at once.

To support it, start your game through the host instead of calling `Run`:

```csharp
// Program.cs
using var game = new Game1();
#if DEBUG
Gum.Automation.GumAutomationHost.Run(game, System.Environment.GetCommandLineArgs());
#else
game.Run();
#endif
```

Then add the flag:

```
dotnet run -- --gum-automation Automation/smoke.ndjson --gum-automation-step
```

Without the flag, `GumAutomationHost.Run` calls `game.Run()`, so normal runs are unchanged. Stepping also turns off vertical sync, which would otherwise hold each frame to the display's refresh rate. It sets private MonoGame fields, so it supports MonoGame only; on a MonoGame version without those fields the run fails with a message naming the missing field.

### Sending Commands One at a Time

{% hint style="info" %}
Available in January 2027, or now if building Gum from source.
{% endhint %}

`--gum-automation-serve <port>`, used instead of a script path, lets a tool or an AI agent look at the game, decide and act one line at a time. The game listens on `http://127.0.0.1:<port>/` and prints that address when it starts; port `0` picks a free port. Each POST body is one script line, and the response is that line's result:

```
dotnet run -- --gum-automation-serve 5123 --gum-automation-hide
curl -d '{"cmd":"click","target":"NavForms"}' http://127.0.0.1:5123/
{"ok":true,"line":1}
curl -d '{"cmd":"assert","target":"NormalCheckBox","property":"IsChecked","equals":true}' http://127.0.0.1:5123/
{"ok":false,"line":2,"error":"NormalCheckBox.IsChecked is False, expected true."}
curl -d '{"cmd":"quit"}' http://127.0.0.1:5123/
{"ok":true,"line":3}
```

A passing `assert` returns the value it read as `value`, and `screenshot` returns the file's full path as `screenshot`. A failing line does not end the session; `quit` ends it with exit code `0`. The game runs frames only while a line runs, so it waits between requests. If the game throws during a line, the response carries the error and the game exits. `--gum-automation-step` works with serving too.

## Routing Input Through Your Own Cursor

By default the host replaces Forms' cursor and keyboard with its own, so only Gum sees scripted input. If your game already feeds Gum through its own `Cursor` and `Keyboard` classes, give the driver a class that implements `Gum.Automation.IScriptedInput`. The host then leaves Forms' cursor and keyboard alone and sends every move, button, wheel, key and text to your class, so your gameplay input sees the script too.

```csharp
// Right after FromArgs
#if DEBUG
if (_automation != null)
{
    // MyScriptedInput is your class that implements Gum.Automation.IScriptedInput
    _automation.Driver.Input = new MyScriptedInput();
}
#endif
```

Positions arrive as pixels in the game window, the same values your cursor reads from the mouse.

{% hint style="info" %}
`IScriptedInput` is available in January 2027, or now if building Gum from source.
{% endhint %}

## Screenshots of the Whole Game

The built-in `screenshot` command clears to black and draws only Gum. To capture your game's own scene under the UI, replace the driver's `ScreenshotWriter` with a method that draws both and saves a PNG. The script runs on its own thread, so the writer passes its drawing to `RunOnGameThread`:

```csharp
// Right after FromArgs
#if DEBUG
if (_automation != null)
{
    _automation.Driver.ScreenshotWriter = path => _automation.RunOnGameThread(() =>
    {
        var parameters = GraphicsDevice.PresentationParameters;
        using var target = new Microsoft.Xna.Framework.Graphics.RenderTarget2D(
            GraphicsDevice, parameters.BackBufferWidth, parameters.BackBufferHeight);
        GraphicsDevice.SetRenderTarget(target);
        GraphicsDevice.Clear(Microsoft.Xna.Framework.Color.CornflowerBlue);
        DrawGameWorld(); // your own scene drawing
        GumUI.Draw();
        GraphicsDevice.SetRenderTarget(null);
        using var stream = System.IO.File.Create(path);
        target.SaveAsPng(stream, target.Width, target.Height);
    });
}
#endif
```

Other runtimes work the same way, with their own call to save the frame.

## Checking the UI by Role and Name

Scripts have no command for an [Accessibility Snapshot](aria-snapshot.md). To check which controls are on screen by role and name, call `GumUI.GetAriaSnapshot()` from your own code.
