# Drawing Project Sprites From an Atlas

### Introduction

Each Sprite in a Gum project points at an image file, such as `Icons/Sword.png`. A game that packs those images into one atlas for shipping can keep the project as it is and redirect each Sprite to the atlas when the project loads. Each Sprite then draws its file's region of the atlas.

This is an advanced sample. It replaces the object Gum creates for every Sprite and intercepts every `SourceFile` assignment, so read the limits below before using it.

### What It Covers

The redirect applies to Sprites created from a loaded [Gum project](../getting-started/setup/loading-a-gum-project-.gumx.md), including screens and components created through by-reference code generation. It follows:

* `SourceFile` values set in states and categories, and values inherited from a base component.
* `Custom` texture coordinates, which stay measured inside the original file.
* `Percentage of Source File` and `Maintain File Aspect Ratio` sizes, which use the original file's size.

It does not apply to:

* Fully generated code, which creates its Sprites in code rather than from the project.
* NineSlices.
* Sprites with `Wrap` enabled.
* Animation chains (`.achx`).

### The Atlas Sprite

`AtlasSprite` draws a region of the atlas while reporting the original file's size and coordinates to Gum. The samples on this page use these namespaces:

```csharp
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
```

```csharp
public class AtlasSprite : Sprite, ITextureCoordinate, IAspectRatio
{
    System.Drawing.Rectangle? region;
    System.Drawing.Rectangle? requested;

    public AtlasSprite() : base(null) { }

    // Where the original file sits in the atlas, or null if the file is not packed
    public System.Drawing.Rectangle? Region
    {
        get => region;
        set { region = value; UpdateSourceRectangle(); }
    }

    // Gum reads and writes texture coordinates here, measured inside the original file
    System.Drawing.Rectangle? ITextureCoordinate.SourceRectangle
    {
        get => requested;
        set { requested = value; UpdateSourceRectangle(); }
    }

    float? ITextureCoordinate.TextureWidth => region?.Width ?? TextureWidth;
    float? ITextureCoordinate.TextureHeight => region?.Height ?? TextureHeight;

    float IAspectRatio.AspectRatio => region is System.Drawing.Rectangle r
        ? r.Width / (float)r.Height
        : Texture != null ? Texture.Width / (float)Texture.Height : 1;

    // The sprite draws the requested coordinates moved into the region
    void UpdateSourceRectangle() => SourceRectangle = region is System.Drawing.Rectangle r
        ? requested is System.Drawing.Rectangle q
            ? new System.Drawing.Rectangle(r.X + q.X, r.Y + q.Y, q.Width, q.Height)
            : r
        : requested;
}
```

### Redirecting Source Files

The following code runs after `GumUI.Initialize` and before any screen or component is created. It makes every Sprite from the project an `AtlasSprite`, and swaps each packed `SourceFile` for the atlas file. Files missing from the dictionary load from their own file.

```csharp
// Initialize
// Fill this from your packer's output. Keys are SourceFile values as the Gum project stores them.
var atlasRegions = new System.Collections.Generic.Dictionary<string, System.Drawing.Rectangle>
{
    ["Icons/Sword.png"] = new System.Drawing.Rectangle(64, 32, 32, 32),
    ["Icons/Shield.png"] = new System.Drawing.Rectangle(96, 32, 64, 32),
};
const string atlasFile = "Atlas.png";

ElementSaveExtensions.RegisterGueInstantiation("Sprite", () =>
{
    var runtime = new SpriteRuntime(fullInstantiation: false);
    runtime.SetContainedObject(new AtlasSprite());
    runtime.Width = 100;
    runtime.Height = 100;
    runtime.WidthUnits = DimensionUnitType.PercentageOfSourceFile;
    runtime.HeightUnits = DimensionUnitType.PercentageOfSourceFile;
    return runtime;
}, overwriteIfAlreadyExists: true);

var defaultSetProperty = GraphicalUiElement.SetPropertyOnRenderable;
GraphicalUiElement.SetPropertyOnRenderable = (renderable, gue, name, value) =>
{
    if (name == "SourceFile" && renderable is AtlasSprite sprite)
    {
        if (value is string file && atlasRegions.TryGetValue(file, out var region))
        {
            sprite.Region = region;
            value = atlasFile;
        }
        else
        {
            sprite.Region = null;
        }
    }
    return defaultSetProperty(renderable, gue, name, value);
};
```

With this code, a Sprite whose `SourceFile` is `Icons/Sword.png` draws the 32x32 region at (64, 32) of `Atlas.png`, and a `Percentage of Source File` width of 100 makes it 32 pixels wide.
