# ContainerRuntime

### Introduction

ContainerRuntime is a GraphicalUiElement-inheriting object used to organize and perform layout on a specific group of objects. Examples of when to use a container include:

* Providing margins inside the screen or another container
* Aligning or orienting children along a common position
* Changing children layout types, such as stacking children horizontally inside a parent container which stacks its children vertically
* To inject spacing between objects when using ratio width or height

ContainerRuntime instances have no visuals, so they cannot be directly observed in game.

### Example - Creating a ContainerRuntime

To create a ContainerRuntime, instantiate it and add it to the managers as shown in the following code:

```csharp
// Initialize
var container = new ContainerRuntime();
container.Width = 150; // by default, containers use absolute width...
container.Height = 150; // ...and height.
container.AddToManagers(SystemManagers.Default, null);
```

### Children (Containers as Parents)

Containers are usually used as parents for other runtime objects. To add another runtime instance to a container, add it to the Children list as shown in the following code:

```csharp
// Initialize
var parentContainer = new ContainerRuntime();
parentContainer.AddToManagers(SystemManagers.Default, null);

var childText = new TextRuntime();
childText.Text = "I am a child TextRuntime";
parentContainer.Children.Add(childText);
```

Notice that only the parent object needs to have its AddToManagers method called. Any child added to a parent which has been added to managers is automatically added as well. This membership is cascaded through all children, so if your project has a single root object, then only that root object needs to be added (or removed) from managers.

The following code shows a parent container added to managers. The child container and child text do not need to be added to managers:

```csharp
// Initialize
var parentContainer = new ContainerRuntime();
parentContainer.AddToManagers(SystemManagers.Default, null);

var childContainer = new ContainerRuntime();
// By adding the childContainer to the parentContainer, we do not need
// to call childContainer.AddToManagers
parentContainer.Children.Add(childContainer);

var textRuntime = new TextRuntime();
textRuntime.Text = "I do not need my AddToManagers method called either.";
childContainer.Children.Add(textRuntime);
```

### Render Target Shaders (RenderTargetEffect)

A ContainerRuntime can render its entire contents to a render target and then apply a shader (an `Effect`) when that render target is drawn back to the screen. Because the shader runs over the container's whole composited image, it acts as a post-process over everything inside the container — useful for grayscale, blur, glow, tint, and similar full-container effects.

This uses two properties together:

1. `IsRenderTarget` set to `true` — the container composites its children into a render target instead of drawing them directly.
2. `RenderTargetEffect` set to an `Effect` — the shader bound for the single draw that blits that render target to the screen.

{% hint style="info" %}
`RenderTargetEffect` is available on the XNA-like runtimes (MonoGame, KNI, and FNA), where the effect is a `Microsoft.Xna.Framework.Graphics.Effect`, and on SkiaSharp, where it is an `SKRuntimeEffect`. See [Render Target Shaders on SkiaSharp](#render-target-shaders-on-skiasharp).
{% endhint %}

You can supply an already-constructed `Effect` yourself, loaded however you like: the MonoGame content pipeline, or `new Effect(graphicsDevice, bytes)` with precompiled shader bytes (no content pipeline required). To point at an `.fx` or `.slang` source file instead, see [Loading Shader Files With SourceShaderFile](#loading-shader-files-with-sourceshaderfile). The file formats each runtime accepts are in [Shader Files](../files-and-fonts/supported-files.md#shader-files).

#### Example - Applying a shader to a container

```csharp
// Initialize
var container = new ContainerRuntime();
container.Width = 200;
container.Height = 200;
container.IsRenderTarget = true;

// Load the Effect however you prefer - here through the MonoGame content pipeline.
container.RenderTargetEffect = Content.Load<Microsoft.Xna.Framework.Graphics.Effect>("Grayscale");

var bear = new SpriteRuntime();
bear.SourceFileName = "Bear.png";
container.Children.Add(bear);

container.AddToManagers(SystemManagers.Default, null);
```

The shader is applied to the container's render target as a whole, so every child inside the container (sprites, text, nested containers) is affected at once. The container can be nested anywhere in your layout — the effect is applied whether the render-target container is a root object or deeply nested inside other containers.

#### Shader requirements

The effect must follow the standard MonoGame 2D `SpriteBatch` shader convention: a pixel shader that samples the sprite texture, with the vertex transform supplied by `SpriteBatch` through the usual `MatrixTransform` parameter (the same shape used by the standard MonoGame 2D shader examples). An effect that hardcodes its own projection matrix will not position correctly.

#### Shader parameters

`SetShaderParameter` gives a container its own value for a shader parameter, such as an outline thickness or color. Gum applies the values to the shader just before it draws that container, so several containers can share one shader and each use different values. The same calls work on every runtime. A name the shader does not declare is ignored.

```csharp
// Initialize
container.SetShaderParameter("Thickness", 1f);
container.SetShaderParameter("OutlineColor", 0f, 0f, 0f, 1f);

// Update
container.SetShaderParameter("Thickness", pulse);
```

Overloads take a `float`, `int`, `bool`, two to four float components, or a `System.Numerics` vector. A color is passed as red, green, blue and alpha components from 0 to 1. Setting a name that already has a value does not allocate, so it is safe to call every frame. `ClearShaderParameters` removes every value.

{% hint style="info" %}
To instead display a container's render target as a regular Sprite (so it can be scaled, rotated, or stacked) rather than post-processing it in place, see [RenderTargetTextureSource](spriteruntime/rendertargettexturesource.md).
{% endhint %}

#### Loading Shader Files With SourceShaderFile

Setting `SourceShaderFile` to a shader file (for example `.fx` or `.slang`) makes Gum compile the shader at runtime and assign the result to the container. ShadowDusk detects the format from the file's contents, not its extension, except for SkSL, which is recognized by the `.sksl` extension. Gum loads no shader files by itself. A shader resolver must handle the file, and the optional ShadowDusk package for your runtime provides one:

| Runtime | Package |
|---|---|
| MonoGame | `Gum.MonoGame.ShadowDusk` |
| KNI | `Gum.KNI.ShadowDusk` |
| FNA | `Gum.FNA.ShadowDusk` |
| raylib | `Gum.raylib.ShadowDusk` |

On MonoGame, KNI and FNA, adding the package to the game project is all the setup it needs. ShadowDusk sets itself up when `GumUI.Initialize` runs and compiles for the graphics backend the game runs on:

```csharp
// Initialize
var container = new ContainerRuntime();
container.Width = 200;
container.Height = 200;
container.IsRenderTarget = true;
container.SourceShaderFile = "Shaders/Grayscale.fx";
container.AddToRoot();
```

{% hint style="info" %}
Available in January 2027, or now if building Gum from source. Before this, games called `GumUI.UseShadowDusk()` after `Initialize`; that call now does nothing and can be deleted.
{% endhint %}

KNI and MonoGame web builds compile shaders in the browser with no extra setup. The browser compiler loads in the background the first time a shader loads, so a container draws without its shader for a moment, then with it.

{% hint style="info" %}
Shader compiling in web builds is available in January 2027, or now if building Gum from source.
{% endhint %}

A game that references the ShadowDusk project from Gum source instead of the package also adds this line to its `.csproj`, because a project reference does not apply the package's build files:

```xml
<Import Project="..\Gum\Runtimes\GumShadowDusk\build\GumShadowDusk.AutoRegister.targets" />
```

ShadowDusk passes a file it does not read to the resolver that was registered before `GumUI.Initialize`. A game with its own `RenderTargetEffectResolver` assigns it before `Initialize`, because assigning it afterward replaces ShadowDusk.

On MonoGame, KNI and FNA, ShadowDusk also reads `.sksl` files, the same format SkiaGum loads, so one SkSL shader can run on all of these runtimes. The shader declares its input as `uniform shader SpriteTexture;`, takes a `float2` coordinate in pixels of the container, and returns a `half4`:

```csharp
// Initialize
container.SourceShaderFile = "Shaders/Grayscale.sksl";
```

Gum fills in the pixel coordinate and the size of the texture, so `SpriteTexture.eval(coord)` samples the container's pixels. Parameters the shader declares are set with `SetShaderParameter`. A `uniform int` or `uniform bool` reads as a number, so set it to a whole number, or 0 or 1 for a bool. Gum sets no time value; declare a `uniform float` and set it yourself each frame.

A file that uses something ShadowDusk cannot convert, such as `sk_FragCoord`, `layout(color)` or a color filter, throws an exception with the ShadowDusk error code, the line and the supported form of an SkSL shader.

On raylib, ShadowDusk converts the shader to GLSL, and any default values the shader declares (such as `float Thickness = 1.0;`) apply to containers that do not set that parameter with `SetShaderParameter`.

If no resolver handles the file, assigning `SourceShaderFile` fails like a missing file, and the message names the package to add. It follows `GraphicalUiElement.MissingFileBehavior`: by default the exception stops the screen or project from loading, and a resolver registered afterward does not retry the file. To render the container without the shader instead, set `MissingFileBehavior` to `ConsumeSilently` after Gum initializes. Gum then reports the error through `PropertyAssignmentError`:

```csharp
// Initialize
Gum.Wireframe.GraphicalUiElement.MissingFileBehavior =
    Gum.Wireframe.MissingFileBehavior.ConsumeSilently;
```

### Render Target Shaders on SkiaSharp

On [SkiaSharp-based runtimes](../about/runtimes.md), a render target container applies an `SKRuntimeEffect`, which is compiled from SkSL. Set `SourceShaderFile` to a `.sksl` file and Gum compiles it for you. The other formats are listed in [Shader Files](../files-and-fonts/supported-files.md#shader-files).

```csharp
// Initialize
var container = new ContainerRuntime();
container.Width = 200;
container.Height = 200;
container.IsRenderTarget = true;
container.SourceShaderFile = "Shaders/Grayscale.sksl";
GumUI.Root.Children.Add(container);
```

The shader declares one input, named `SpriteTexture`, which holds the container's rendered image:

```
uniform shader SpriteTexture;
half4 main(float2 coord) {
    half4 texel = SpriteTexture.eval(coord);
    half gray = dot(texel.rgb, half3(0.299, 0.587, 0.114));
    return half4(gray, gray, gray, texel.a);
}
```

A shader that fails to compile throws an exception that includes the SkSL compiler errors. To compile the shader yourself, call `SKRuntimeEffect.CreateShader` and assign the result to `RenderTargetEffect`.

#### Using .fx and .slang files

To share one shader file between MonoGame and SkiaSharp, add the `Gum.SkiaSharp.ShadowDusk` package to your project. It sets itself up when `GumUI.Initialize` runs, and then `SourceShaderFile` also accepts `.fx` and `.slang` files, and `.sksl` files keep working. The package converts the shader to SkSL when it loads.

The shader can sample at most one texture, named `SpriteTexture`, the same name MonoGame shaders use. A procedural shader that samples no texture is fine too. Shaders that read the sprite's vertex color or the size of the drawn image also work, because Gum supplies a white tint and the container's size for those. Values you set with `SetShaderParameter` apply to the container. A parameter you do not set reads as the default a `.fx` or `.slang` file declares, or as zero in an `.sksl` file.

