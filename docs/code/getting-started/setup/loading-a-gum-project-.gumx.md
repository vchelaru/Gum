# Loading a Gum Project (.gumj/.gumx)

## Introduction

Gum projects can be loaded in a game project. Gum projects are made up of multiple files including:

* .gumj - the main Gum project
* .gusx - Gum screen files
* .gucx - Gum component files
* .gutx - Gum standard element files
* .png - image files
* .fnt - font files

{% hint style="info" %}
You are not required to use the Gum tool or .gumj projects - you are free to do everything in code if you prefer. Of course using the Gum tool can make it much easier to iterate quickly and experiment.
{% endhint %}

{% hint style="info" %}
FlatRedBall 2 games create, place and load their Gum project differently. Follow the [FlatRedBall 2](adding-initializing-gum/flatredball2.md) page instead of this page.
{% endhint %}

## Creating a Gum Project

Before creating a Gum project, it is recommended that you already have a functional Game project. Next, create the Gum project in the Gum tool:

1. Open the Gum tool
2. Select File > New Project
3. Enter a **Project name**, such as `GumProject`. Leave **Create C# project** unchecked, since you already have a game project.
4. Set the **Location** to the folder that holds your game's content. Gum creates a new folder named after the project inside it. See below for recommended locations:

{% tabs %}
{% tab title="MonoGame/KNI/FNA" %}
Set the **Location** to your game's `Content` folder. The project is created in `Content/GumProject`.
{% endtab %}

{% tab title="raylib" %}
Set the **Location** to your game's `Content` folder. The project is created in `Content/GumProject`.
{% endtab %}

{% tab title="Silk.NET" %}
Set the **Location** to your game's `Content` folder. The project is created in `Content/GumProject`.
{% endtab %}

{% tab title="BRUTAL" %}
Set the **Location** to your game's `Content` folder. The project is created in `Content/GumProject`.
{% endtab %}

{% tab title="MonoGame/KNI Web" %}
Web targets (KNI BlazorGL, MonoGame web, and other WebAssembly hosts) must serve the Gum project from `wwwroot`. Set the **Location** to your web project's `wwwroot/Content` folder. The project is created in `wwwroot/Content/GumProject`.

Files placed anywhere else are not published as static web assets and will fail to load at runtime with a 404.
{% endtab %}

{% tab title=".NET MAUI" %}
Set the **Location** to your project's folder. The project is created in `GumProject`.
{% endtab %}
{% endtabs %}

It's best to put your Gum project in a folder that is not shared with any other content that it stays organized from the rest of your content files. Remember, Gum creates lots of files.

For every option in the dialog, see [Creating a Project](../../../gum-tool/setup/creating-a-project.md). To start without an existing game project, check **Create C# project** and Gum creates a runnable game with the Gum project inside it.

## Adding the Gum Project to your .csproj

To add the Gum files to your csproj:

1. Open your .csproj in a text editor
2. Add a line to copy all files in the Gum project folder including the .gumj file itself. For example, your .csproj might look this (see tabs below)

{% tabs %}
{% tab title="MonoGame/KNI/FNA Desktop" %}
```xml
<ItemGroup>
    <None Update="Content\GumProject\**\*.*">
        <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
    </None>
</ItemGroup>
```

{% hint style="info" %}
If you are using the Contentless project ([https://github.com/Ellpeck/Contentless](https://github.com/Ellpeck/Contentless)) , you need to explicitly exclude Gum and all of its files by adding and modifying `Content/Contentless.json` .
{% endhint %}
{% endtab %}

{% tab title="MonoGame/KNI Android" %}
```xml
<ItemGroup>
    <AndroidAsset Include="Content\GumProject\**\*.*" />
</ItemGroup>
```
{% endtab %}

{% tab title="raylib" %}
```xml
<ItemGroup>
    <None Update="Content\GumProject\**\*.*">
        <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
    </None>
</ItemGroup>
```
{% endtab %}

{% tab title="Silk.NET" %}
```xml
<ItemGroup>
    <None Update="Content\GumProject\**\*.*">
        <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
    </None>
</ItemGroup>
```
{% endtab %}

{% tab title="BRUTAL" %}
```xml
<ItemGroup>
    <None Update="Content\GumProject\**\*.*">
        <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
    </None>
</ItemGroup>
```
{% endtab %}

{% tab title="MonoGame/KNI Web" %}
The `Microsoft.NET.Sdk.BlazorWebAssembly` SDK automatically publishes everything under `wwwroot` as static web assets, so a Gum project saved into `wwwroot/Content/GumProject` requires no additional `<ItemGroup>` entry to ship. MonoGame web needs no entry either: its web host copies every file under `wwwroot/Content` into the game's file system before `Main` runs.

If you keep your Gum project outside `wwwroot` and want to include it via a wildcard, you can copy the files into `wwwroot` at build time:

```xml
<ItemGroup>
    <Content Include="..\Shared\GumProject\**\*.*"
             Link="wwwroot\Content\GumProject\%(RecursiveDir)%(Filename)%(Extension)"
             CopyToOutputDirectory="PreserveNewest" />
</ItemGroup>
```

{% hint style="warning" %}
The Gum project files must end up under `wwwroot` in the published output. Files placed anywhere else are not served by the WebAssembly host and `GumUI.Initialize` will fail to load the `.gumj`.
{% endhint %}
{% endtab %}

{% tab title=".NET MAUI" %}
.NET MAUI projects do not currently reference Gum projects so the file does not need to be added ot the game project. Currently .NET MAUI projects must use full code generation to reference a Gum project.
{% endtab %}
{% endtabs %}

For more information about wildcard support in .csproj files, see this page on how to include wildcards in your .csproj:

[https://learn.microsoft.com/en-us/visualstudio/msbuild/how-to-select-the-files-to-build?view=vs-2022#specify-inputs-with-wildcards](https://learn.microsoft.com/en-us/visualstudio/msbuild/how-to-select-the-files-to-build?view=vs-2022#specify-inputs-with-wildcards)

### Sharing a .gumj File

If your game targets multiple platforms, you may have multiple .csproj files. A single .csproj file can be linked by multiple projects. One way to achieve this is to create a linked wildcard include. For example, Gum files which are relative to a DesktopGL project can be included in an Android project using the following item in a .csproj file:

```xml
<ItemGroup>
    <AndroidAsset Include="..\DesktopGL\Content\GumProject\**\*.*" Link="Content\GumProject\%(RecursiveDir)%(Filename)%(Extension)" />
</ItemGroup>
```

## Loading a Gum Project

To load a Gum Project:

1. Make sure that your Gum project has at least one Screen
2. Open your file that has your Gum initialization code, such as Game1.cs or Project.cs
3. Modify the Initialize method by passing it a Gum project file path

{% tabs %}
{% tab title="MonoGame/KNI/FNA" %}
```csharp
GumService GumUI => GumService.Default;

protected override void Initialize()
{
    GumUI.Initialize(
        this, 
        "GumProject/GumProject.gumj");

    // This assumes that your project has at least 1 screen
    if(ObjectFinder.Self.GumProjectSave.Screens.Count == 0)
    {
        throw new Exception(
            "No screen found in the Gum project, " + 
            "did you add a Screen in the Gum tool?");
    }
    var screen = ObjectFinder.Self.GumProjectSave.Screens[0]
        .ToGraphicalUiElement();          
    screen.AddToRoot();
    
    base.Initialize();
}
```

By default the Gum path is relative to your game's Content folder. On KNI BlazorGL, MonoGame web, and other WebAssembly hosts this resolves under `wwwroot/Content`, so the same `"GumProject/GumProject.gumj"` value works on web as long as the project lives at `wwwroot/Content/GumProject/GumProject.gumj`.

{% hint style="info" %}
On web, the browser can serve a cached copy of your `.gumj` project, so changes may not appear after a rebuild. If your content looks stale, see [Clearing Browser Cache (Web)](../../files-and-fonts/troubleshooting.md#clearing-browser-cache-web).
{% endhint %}

If your Gum project is not part of the the folder you can still load it by using the "../" prefix to step out of the Content folder. For example, the following code would load a Gum project located at `<exe location>/GumProject/GumProject.gumj`:

```csharp
// Initialize
GumUI.Initialize(
    this, "../GumProject/GumProject.gumj");
```
{% endtab %}

{% tab title="raylib" %}
```csharp
static GumService GumUI => GumService.Default;

public static void Main()
{
    // Additional code needed to initialize your raylib project goes here
    GumUI.Initialize(
        "Content/GumProject/GumProject.gumj");
    
    // This assumes that your project has at least 1 screen
    if(ObjectFinder.Self.GumProjectSave.Screens.Count == 0)
    {
        throw new Exception(
            "No screen found in the Gum project, " + 
            "did you add a Screen in the Gum tool?");
    }    
    var screen = ObjectFinder.Self.GumProjectSave.Screens[0]
        .ToGraphicalUiElement();
    screen.AddToRoot();
    
    // Additional initialization logic goes here
}
```
{% endtab %}

{% tab title="Silk.NET" %}
```csharp
// Initialize
GumUI.Initialize(window, "Content/GumProject/GumProject.gumj");

// This assumes that your project has at least 1 screen
if (ObjectFinder.Self.GumProjectSave.Screens.Count == 0)
{
    throw new Exception(
        "No screen found in the Gum project, " +
        "did you add a Screen in the Gum tool?");
}
var screen = ObjectFinder.Self.GumProjectSave.Screens[0]
    .ToGraphicalUiElement();
screen.AddToRoot();
```

See the [Silk.NET setup page](adding-initializing-gum/silk.net.md) for how to create `window`.
{% endtab %}

{% tab title=".NET MAUI" %}
.NET MAUI projects do not currently support loading .gumj projects.
{% endtab %}
{% endtabs %}

The code above loads the Gum project using the desired file path, such as `"GumProject/GumProject.gumj"`.

## ToGraphicalUiElement

Once a Gum project is loaded, all of its screens and components can be accessed through the `ObjectFinder.Self.GumProjectSave` property. Any screen or component can be converted to a GraphicalUiElement, which is the visual object that displays in game.

The code in the previous section creates a `GraphicalUiElement` from the first screen in the project.&#x20;

Note that calling ToGraphicalUiElement creates a [GraphicalUiElement](../../gum-code-reference/graphicaluielement/) (Gum object) from the first screen. You can access any screen in the the Gum project if your project has multiple Screens.

You can get a reference to elements within the screen by calling `GetGraphicalUiElementByName`, as shown in the following code:

```csharp
// Initialize
// Load the gum project (see code above)
var screenRuntime = ObjectFinder.Self.GumProject.Screens[0]
    .ToGraphicalUiElement();
screenRuntime.AddToRoot();

// Items in the screen can be accessed using the GetGraphicalUiElementByName method:
var child = screenRuntime.GetGraphicalUiElementByName("TitleInstance");

// All GraphicalUiElements have common properties, like X:
child.X += 30;

// you can also set properties which may not be common to all GraphicalUiElements,
// like Text:
child.SetProperty("Text", "Hello world");
```

## ToForms

A component that wraps a Forms control, such as a Button, can be created directly as the Forms control with `ToForms`. `ToForms` creates the same visual as `ToGraphicalUiElement` and returns its `FrameworkElement`, so you do not need to read `FormsControlAsObject` and cast it yourself.

```csharp
// Initialize
// Load the gum project (see code above)
var button = ObjectFinder.Self.GumProjectSave.Components
    .First(item => item.Name == "ConfirmButton")
    .ToForms<Button>();

// ToForms returns null if the component has no Forms control, or if the control is not a Button
if (button != null)
{
    button.Click += (_, _) => button.Text = "Clicked";
    button.AddToRoot();
}
```

`ToForms` returns `null` for elements that have no Forms control, such as a plain container or a screen. The non-generic `ToForms()` returns a `FrameworkElement?`, and `ToForms<T>()` returns `T?`, which is also `null` when the control is a different type. Like `ToGraphicalUiElement`, `ToForms` does not add the result to the root, so call `AddToRoot` when you want it displayed.
