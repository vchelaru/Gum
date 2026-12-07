# NineSliceRuntime

### Introduction

The NineSliceRuntime object is used to draw a visual object which references a Texture2D, but which does not stretch the corner pieces of a texture, and which only stretches the edges between the corners along their axis. In other words, the NineSlice (sometimes also referred to as a sprite frame) is used to draw frames in UI which can stretch without introducing visual artifacts.

For more information about the NineSlice type, see the [NineSlice page](../../gum-tool/gum-elements/nineslice/).

### Code Example

The following code can be used to instantiate a NineSliceRuntime which uses a Texture (png file) named Frame.png.

{% hint style="info" %}
**NOTE:** The Frame.png file must have the `Copy to Output Directory` set to either `Copy always` or `Copy if newer`.  Otherwise you will get an error: System.IO.IOException 'Could not get the stream for the file C:\path\to\file\Frame.png'
{% endhint %}

```csharp
// Initialize
var nineSlice = new NineSliceRuntime();
nineSlice.SourceFileName = "Frame.png";
nineSlice.Width = 256;
nineSlice.Height = 48;
container.Children.Add(nineSlice);
```

<figure><img src="../../.gitbook/assets/image (3) (1) (1) (1) (1) (1) (1) (1) (1) (1) (1).png" alt=""><figcaption><p>NineSlice using Frame.png</p></figcaption></figure>

### Assigning NineSlice Texture

NineSlice textures can be assigned using a string property or Texture2D instance. When assigning using a string, the `ToolsUtilities.FileManager.RelativeDirectory` is used to determine the file's directory.

For example, consider a file called Frame.png which is located in the Content directory:

<figure><img src="../../.gitbook/assets/image (4) (1) (1) (1).png" alt=""><figcaption><p>Frame.png in Content</p></figcaption></figure>

This file can be used as a texture by assigning the RelativeDirectory and then loading Frame.png. Note that RelativeDirectory is usually set to Content, or to the location of the .gumj file.

```csharp
// Initialize
ToolsUtilities.FileManager.RelativeDirectory = "Content";
nineSlice.SourceFileName = "Frame.png";
```

Alternatively, a Texture2D can be assigned directly

```csharp
// Initialize
// assuming MyTexture is a valid Texture2D
nineSlice.Texture = MyTexture;
```

Once a SourceFileName is assigned, the Texture property references a valid Texture2D which can be reused.

```csharp
// Initialize
// assigning SourceFileName results in Texture also being set
firstNineSlice.SourceFileName = "Frame.png";
secondNineSlice.Texture = firstNineSlice.Texture;
```

On SkiaSharp-based runtimes, a texture Gum loads is shared; editing its pixels changes it for every visual that uses it. See [Editing a Loaded Texture on SkiaSharp](../files-and-fonts/file-loading.md#editing-a-loaded-texture-on-skiasharp) before changing its pixels.

### Border Width in the Texture

`CustomFrameTextureCoordinateWidth` sets how many texture pixels every border takes from the texture. When it is `null`, each border takes a third of the texture. `CustomFrameTextureCoordinateLeft`, `CustomFrameTextureCoordinateTop`, `CustomFrameTextureCoordinateRight`, and `CustomFrameTextureCoordinateBottom` override it for one side. Each corner and edge keeps its pixels at their own size, and only the middle stretches.

```csharp
// Initialize
// The texture has a 6 pixel border on the left, 8 on top, 2 on the right and 3 on the bottom
nineSlice.CustomFrameTextureCoordinateLeft = 6;
nineSlice.CustomFrameTextureCoordinateTop = 8;
nineSlice.CustomFrameTextureCoordinateRight = 2;
nineSlice.CustomFrameTextureCoordinateBottom = 3;
```

### Border Scale

`BorderScale` multiplies the thickness of every border. `CustomBorderScaleLeft`, `CustomBorderScaleTop`, `CustomBorderScaleRight`, and `CustomBorderScaleBottom` override it for one side. A side left `null` uses `BorderScale`, and a side set to `0` draws no border.

```csharp
// Initialize
nineSlice.BorderScale = 2;
// The left border is drawn at 4x, and the top border is not drawn
nineSlice.CustomBorderScaleLeft = 4;
nineSlice.CustomBorderScaleTop = 0;
```

### Animating a NineSlice

A NineSliceRuntime can also play back a frame-by-frame animation from an `.achx` file. Setting `SourceFileName` to a path ending in `.achx` is auto-detected the same way as a texture file:

```csharp
// Initialize
var nineSlice = new NineSliceRuntime();
nineSlice.SourceFileName = "MyAnimation.achx";
nineSlice.CurrentChainName = "Animation1";
nineSlice.Animate = true;
```

Unlike SpriteRuntime, NineSliceRuntime does not apply a frame's `RelativeX`/`RelativeY` offset. For the full explanation of animation chains, see [Animation Chains](../files-and-fonts/animation-chains.md).

### TextureAddressMode and Texture Coordinates

By default a NineSlice uses it entire texture. This can be customized using texture coordinate and TextureAddress properties.

For example, consider drawing a portion of the following texture:

<figure><img src="../../.gitbook/assets/FrameSheet.png" alt=""><figcaption><p>Kenney sprite sheet</p></figcaption></figure>

We can obtain a portion of this texture by assigning the coordinate values. Before doing so, find the coordinates of the area you would like to draw. For example, we can use Paint.NET to find the coordinates of a frame in the image.

<figure><img src="../../.gitbook/assets/25_09 26 44.png" alt=""><figcaption></figcaption></figure>

We can use these values to set `TextureLeft`, `TextureTop`, `TextureWidth`, and `TextureHeight` values as shown in the following code:

```csharp
// Initialize
nineSlice.TextureAddress = Gum.Managers.TextureAddress.Custom;
nineSlice.TextureLeft = 438;
nineSlice.TextureTop = 231;
nineSlice.TextureWidth = 41;
nineSlice.TextureHeight = 42;
```

<figure><img src="../../.gitbook/assets/25_09 28 13.png" alt=""><figcaption><p>Portion of texture drawn by a NineSlice</p></figcaption></figure>

Note that if TextureAddress isn't set to Custom, then the four coordinate values are ignored and the entire texture is used.

### Textured Line Between Two Elements

A NineSlice can draw a line with its own art between two elements, such as the links in a skill tree or a path on a map. The connector starts at the center of the first element, its `Width` reaches the second element, and its `Rotation` points it there. The texture's middle stretches along the length while its left and right edges stay as end caps.

The following code connects `skillA` and `skillB`. They can have different parents, since the connector is placed using absolute positions. `UpdateConnector` runs every frame so the line follows either element when it moves.

```csharp
// Class scope
static void UpdateConnector(NineSliceRuntime connector, GraphicalUiElement from, GraphicalUiElement to)
{
    float startX = from.AbsoluteLeft + from.AbsoluteWidth / 2;
    float startY = from.AbsoluteTop + from.AbsoluteHeight / 2;
    float endX = to.AbsoluteLeft + to.AbsoluteWidth / 2;
    float endY = to.AbsoluteTop + to.AbsoluteHeight / 2;
    float deltaX = endX - startX;
    float deltaY = endY - startY;

    // X and Y are relative to the connector's parent
    connector.X = startX - (connector.Parent?.AbsoluteLeft ?? 0);
    connector.Y = startY - (connector.Parent?.AbsoluteTop ?? 0);
    connector.Width = System.MathF.Sqrt(deltaX * deltaX + deltaY * deltaY);
    // Positive Rotation turns counterclockwise and Y points down, so the angle is negated
    connector.Rotation = -System.MathF.Atan2(deltaY, deltaX) * 180 / System.MathF.PI;
}

// Initialize
var connector = new NineSliceRuntime();
// A horizontal strip, such as a rope or a chain
connector.SourceFileName = "Connector.png";
// Rotation turns the connector around its origin, so the origin goes at the start of the line
connector.XOrigin = HorizontalAlignment.Left;
connector.YOrigin = VerticalAlignment.Center;
// The strip's thickness. Match the texture height so only the length stretches.
connector.Height = 16;
connector.AddToRoot();

// Update
UpdateConnector(connector, skillA, skillB);
```

Gum draws the connector behind the elements when it is added to the root before them.

<figure><img src="../../.gitbook/assets/07_07 11 34.png" alt=""><figcaption><p>Textured connectors between elements in two different containers</p></figcaption></figure>
