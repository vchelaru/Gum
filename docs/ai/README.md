# Using Gum with AI

This page is written for you, the AI agent. Gum is a UI framework for C# games. You can build UI as a Gum project (screens and components in files, which you edit with the `gumcli` command-line tool or a person edits in the **Gum** tool) or in C# code only.

{% hint style="info" %}
**If you are a developer:** give your assistant this page's address, connect it to the [MCP Documentation Server](mcp-server.md), and copy the [AI Skills](ai-skills.md) into your project.
{% endhint %}

## Make a Game With a Title Screen

Install `gumcli` and create a runnable game. [new](../cli/new.md) lists the other platforms and options.

```
dotnet tool install -g GumCli
gumcli new MyGame --platform monogame
```

Save this as `title-ops.json`. It adds a screen with a centered stack holding a title and two buttons.

```json
{
  "version": 1,
  "operations": [
    { "op": "addScreen", "name": "TitleScreen" },
    { "op": "addInstance", "element": "TitleScreen", "name": "Menu", "type": "Container" },
    { "op": "setVariable", "element": "TitleScreen", "name": "Menu.XUnits", "value": "PixelsFromCenterX" },
    { "op": "setVariable", "element": "TitleScreen", "name": "Menu.XOrigin", "value": "Center" },
    { "op": "setVariable", "element": "TitleScreen", "name": "Menu.YUnits", "value": "PixelsFromCenterY" },
    { "op": "setVariable", "element": "TitleScreen", "name": "Menu.YOrigin", "value": "Center" },
    { "op": "setVariable", "element": "TitleScreen", "name": "Menu.Width", "value": 220 },
    { "op": "setVariable", "element": "TitleScreen", "name": "Menu.HeightUnits", "value": "RelativeToChildren" },
    { "op": "setVariable", "element": "TitleScreen", "name": "Menu.Height", "value": 0 },
    { "op": "setVariable", "element": "TitleScreen", "name": "Menu.ChildrenLayout", "value": "TopToBottomStack" },
    { "op": "setVariable", "element": "TitleScreen", "name": "Menu.StackSpacing", "value": 16 },
    { "op": "addInstance", "element": "TitleScreen", "name": "Title", "type": "Text", "parent": "Menu" },
    { "op": "setVariable", "element": "TitleScreen", "name": "Title.Text", "value": "My Game" },
    { "op": "setVariable", "element": "TitleScreen", "name": "Title.FontSize", "value": 48 },
    { "op": "setVariable", "element": "TitleScreen", "name": "Title.WidthUnits", "value": "RelativeToParent" },
    { "op": "setVariable", "element": "TitleScreen", "name": "Title.Width", "value": 0 },
    { "op": "setVariable", "element": "TitleScreen", "name": "Title.HorizontalAlignment", "value": "Center" },
    { "op": "addInstance", "element": "TitleScreen", "name": "PlayButton", "type": "Controls/ButtonStandard", "parent": "Menu" },
    { "op": "setVariable", "element": "TitleScreen", "name": "PlayButton.Text", "value": "Play" },
    { "op": "setVariable", "element": "TitleScreen", "name": "PlayButton.WidthUnits", "value": "RelativeToParent" },
    { "op": "setVariable", "element": "TitleScreen", "name": "PlayButton.Width", "value": 0 },
    { "op": "setVariable", "element": "TitleScreen", "name": "PlayButton.Height", "value": 16 },
    { "op": "addInstance", "element": "TitleScreen", "name": "QuitButton", "type": "Controls/ButtonStandard", "parent": "Menu" },
    { "op": "setVariable", "element": "TitleScreen", "name": "QuitButton.Text", "value": "Quit" },
    { "op": "setVariable", "element": "TitleScreen", "name": "QuitButton.WidthUnits", "value": "RelativeToParent" },
    { "op": "setVariable", "element": "TitleScreen", "name": "QuitButton.Width", "value": 0 },
    { "op": "setVariable", "element": "TitleScreen", "name": "QuitButton.Height", "value": 16 }
  ]
}
```

Apply it, check the project, generate the missing fonts, and render the screen:

```
gumcli edit MyGame/Content/GumProject/GumProject.gumj title-ops.json
gumcli check MyGame/Content/GumProject/GumProject.gumj
gumcli fonts MyGame/Content/GumProject/GumProject.gumj
gumcli screenshot MyGame/Content/GumProject/GumProject.gumj TitleScreen --output title.png --background 6495ED
```

Open `title.png` and look at it. The picture has the project's canvas size, so add `--width 800 --height 450`, for example, to see it at your game's window size. To change something, write another operations file with only the new changes and repeat these commands. When it looks right, generate the C# classes:

```
gumcli codegen MyGame/Content/GumProject/GumProject.gumj
```

This creates `MyGame/Screens/TitleScreen.cs`, which is yours to edit, and `TitleScreen.Generated.cs`, which `codegen` overwrites. Handle the buttons in `TitleScreen.cs`:

```csharp
// In CustomInitialize
PlayButton.Click += (_, _) => Title.Text = "Playing";
```

Show the screen after the last `GumUI` setup line, where the comment says `new MyScreen().AddToRoot()`. That is in `MyGame/Game1.cs` for MonoGame and KNI, and in `MyGame/Program.cs` for the other platforms:

```csharp
// Initialize
new MyGame.Screens.TitleScreen().AddToRoot();
```

Then build the game:

```
dotnet build MyGame/MyGame.csproj
```

## Trust the Installed Version

`gumcli <command> --help` and `gumcli edit --schema` are the truth for the installed version. These docs can describe options that are not released yet.

To get exact variable names, types and allowed values, run `gumcli describe <project.gumj> <element>`.

## Find What You Need

* Add Gum to an existing game: [setup for each engine](../code/getting-started/setup/adding-initializing-gum/README.md)
* Create a Gum project for an existing game: `gumcli new Content/GumProject/GumProject.gumj`, then [load it](../code/getting-started/setup/loading-a-gum-project-.gumx.md)
* Build UI in code only: [code-only tutorial](../code/getting-started/tutorials/code-only-gum-forms-tutorial/setup.md)
* Understand the files: [project files](../gum-tool/project-files/README.md)
* Position and size things: [introduction to layout](../code/layout/introduction-to-gum-layout.md), [Anchor, Dock and margins](../code/layout/anchor-and-dock.md), and [window resizing and zoom](../code/layout/resizing-the-game-window.md)
* Use buttons, lists, text boxes and other controls: [controls](../code/controls/README.md) and [events](../code/events-and-interactivity/README.md)
* Change the look: [themes](../code/styling/themes/README.md) and [styling](../code/styling/README.md)
* Connect UI to data: [binding and MVVM](../code/binding-viewmodels/README.md)
* Use other commands: [GumCli for Agents](gumcli-for-agents.md) for the workflow, [GumCli](../cli/README.md) for the reference
* Read the running UI by role and name: [accessibility snapshot](../code/debugging/aria-snapshot.md)

## Search the Docs

With MCP, connect to the [documentation server](mcp-server.md) at `https://docs.flatredball.com/gum/~gitbook/mcp`.

Without MCP, add `.md` to the address of any docs page to get it as Markdown. [llms.txt](https://docs.flatredball.com/gum/llms.txt) lists every page.

## Read a Skill

Each skill is one Markdown file with the rules and common mistakes of its topic:

* [gum-overview](https://raw.githubusercontent.com/vchelaru/Gum/main/gum-skills/gum-overview/SKILL.md): how Gum fits into a game
* [gumcli](https://raw.githubusercontent.com/vchelaru/Gum/main/gum-skills/gumcli/SKILL.md): building and checking UI from the command line
* [gum-layout](https://raw.githubusercontent.com/vchelaru/Gum/main/gum-skills/gum-layout/SKILL.md): positions, sizes and stacking
* [gum-forms-controls](https://raw.githubusercontent.com/vchelaru/Gum/main/gum-skills/gum-forms-controls/SKILL.md): controls and their states
* [gum-styling](https://raw.githubusercontent.com/vchelaru/Gum/main/gum-skills/gum-styling/SKILL.md): colors, fonts and the look of single controls
* [gum-theming](https://raw.githubusercontent.com/vchelaru/Gum/main/gum-skills/gum-theming/SKILL.md): ready-made themes
* [gum-file-format](https://raw.githubusercontent.com/vchelaru/Gum/main/gum-skills/gum-file-format/SKILL.md): editing project files by hand
