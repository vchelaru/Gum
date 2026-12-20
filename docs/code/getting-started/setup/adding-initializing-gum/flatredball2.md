# FlatRedBall 2

## Introduction

This page assumes you have a game created from the FRB2 templates. To create one, see the [FlatRedBall 2](../empty-project-before-adding-gum/flatredball2.md) page.

FRB2 games already reference Gum, and `FlatRedBallService.Initialize` initializes it. You never call `GumUI.Initialize`, `GumUI.Update` or `GumUI.Draw`. When you follow the rest of the Gum docs in an FRB2 game:

* `// Initialize` code goes in your FRB2 screen's `CustomInitialize`.
* `// Update` code goes in your FRB2 screen's `CustomActivity`.
* Calls to `AddToRoot()` become `Add(...)` on your FRB2 screen, and `RemoveFromRoot()` becomes `Remove(...)`, as shown below.

## Creating a Gum Project

Save your Gum project inside the `Content` folder of your `.Common` project, such as `MyGame.Common/Content/GumProject/GumProject.gumj`. Both the desktop and web projects copy this folder to their output, so you don't need to change any `.csproj`.

To create the project in the Gum tool, select **File** > **New Project** and leave **Create C# project** unchecked. See [Creating a Project](../../../../gum-tool/setup/creating-a-project.md). To create it from the command line instead, run this from the `MyGame.Common` folder:

```bash
dotnet gumcli new Content/GumProject/GumProject.gumj --demo
```

The `--demo` option adds `DemoScreenGum`, which the snippets on this page use.

## Loading Your Gum Project

Pass the project path to `EngineInitSettings.GumProjectFile` in `Game1.Initialize`. The path is relative to the `Content` folder, so it does not start with `Content/`:

```csharp
// In Game1.Initialize, replacing the existing Initialize call
FlatRedBallService.Default.Initialize<GameScreen>(this, new EngineInitSettings
{
    GumProjectFile = "GumProject/GumProject.gumj"
});
```

## Showing Gum Screens and Components

`Add` on an FRB2 screen shows a Gum screen or component in screen space. FRB2 removes it when the FRB2 screen ends. This code creates the screen by name, so it works without code generation:

```csharp
using Gum;
using Gum.Managers;

// In your FRB2 screen's CustomInitialize
var gumScreen = ObjectFinder.Self.GetScreen("DemoScreenGum").ToGraphicalUiElement();
Add(gumScreen);
```

Once you set up [Code Generation](#code-generation), `new DemoScreenGum()` creates the same screen as a typed class.

`Add` on an entity shows the element in world space. The element follows the entity and moves with the camera:

```csharp
// In your entity's CustomInitialize
var nameLabel = new Label { Text = "Player" };
Add(nameLabel);
```

FRB2 removes the element when the entity is destroyed.

## Removing Gum Screens and Components

You don't need to remove anything when you change FRB2 screens or destroy entities. To remove an element earlier, such as closing a popup, call `Remove` on the same screen or entity that added it:

```csharp
// In your FRB2 screen
Remove(gumScreen);
```

## Code Generation

Code generation works as described in the [Gum Screens and Code Generation](../../tutorials/gum-project-forms-tutorial/gum-screens.md) tutorial, with these differences:

*   Generate code with a `gumcli` whose version matches the `Gum.MonoGame` package your game uses. A different version generates code that does not compile against your Gum runtime. To find the version, run this from your solution folder:

    ```bash
    dotnet list MyGame.Common package --include-transitive
    ```

    Then install `gumcli` as a local tool at that version and generate code:

    ```bash
    dotnet new tool-manifest
    dotnet tool install GumCli --version <Gum.MonoGame version>
    dotnet gumcli codegen-init MyGame.Common/Content/GumProject/GumProject.gumj
    dotnet gumcli codegen MyGame.Common/Content/GumProject/GumProject.gumj
    ```
* Add `Gum` to the end of Gum screen and component names, such as `TitleScreenGum`. Generated classes go in the same namespace as your FRB2 screens, so a Gum screen named `TitleScreen` collides with an FRB2 screen class named `TitleScreen`.
* The generated Gum class has its own `CustomInitialize` in its custom code file. This method is separate from your FRB2 screen's `CustomInitialize`, and either one can hold code that works with the Gum screen.

To keep building your UI, continue with the [Gum UI Tool and Code Tutorial](../../tutorials/gum-project-forms-tutorial/README.md).
