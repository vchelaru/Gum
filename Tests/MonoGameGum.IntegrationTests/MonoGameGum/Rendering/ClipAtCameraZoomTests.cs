using System.Linq;
using Gum.DataTypes;
using Gum.GueDeriving;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using Shouldly;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// ClipsChildren cuts exactly at the container's edges times the camera zoom: no sliver past them and no lost
/// inner pixel.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class ClipAtCameraZoomTests : BaseTestClass
{
    // Covers x 10 to 30 and y 10 to 17.
    private static ContainerRuntime CreateClip()
    {
        ContainerRuntime clip = new();
        clip.X = 10;
        clip.Y = 10;
        clip.Width = 20;
        clip.Height = 7;
        clip.ClipsChildren = true;
        return clip;
    }

    private static XnaColor[] Draw(ShapeGameLease game, ContainerRuntime clip, int zoom)
    {
        clip.AddToManagers(SystemManagers.Default, null);
        clip.UpdateLayout();
        XnaColor[] pixels = ZoomedCapture.Draw(game.GraphicsDevice, zoom, XnaColor.Black);
        clip.RemoveFromManagers();
        return pixels;
    }

    private static void ShouldBeCutTo(XnaColor[] pixels, int zoom, int right, System.Func<int, XnaColor> colorAtWorldY)
    {
        for (int i = 0; i < pixels.Length; i++)
        {
            int x = i % ZoomedCapture.Width;
            int y = i / ZoomedCapture.Width;
            bool isInside = x >= 10 * zoom && x < right * zoom && y >= 10 * zoom && y < 17 * zoom;
            XnaColor expected = isInside ? colorAtWorldY(y / zoom) : XnaColor.Black;
            if (pixels[i] != expected)
            {
                pixels[i].ShouldBe(expected, $"at ({x}, {y})");
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void ClipsChildren_AtCameraZoom_CutsAtTheClipEdgesInScreenPixels(int zoom)
    {
        using ShapeGameLease game = new();
        ContainerRuntime clip = CreateClip();
#pragma warning disable CS0618 // ColoredRectangleRuntime is obsolete; simplest opaque solid fill.
        clip.AddChild(new ColoredRectangleRuntime { X = -5, Y = -5, Width = 40, Height = 40, Color = XnaColor.White });
#pragma warning restore CS0618

        XnaColor[] pixels = Draw(game, clip, zoom);

        ShouldBeCutTo(pixels, zoom, right: 30, _ => XnaColor.White);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void ClipsChildren_AtCameraZoom_CutsThroughAScrolledSprite(int zoom)
    {
        using ShapeGameLease game = new();
        // One color per row.
        XnaColor[] rows = Enumerable.Range(0, 16).Select(row => new XnaColor(row * 15 + 20, 255 - row * 15, 100)).ToArray();
        using Texture2D texture = new(game.GraphicsDevice, 1, 16);
        texture.SetData(rows);
        SpriteRuntime sprite = new();
        sprite.Texture = texture;
        sprite.WidthUnits = DimensionUnitType.Absolute;
        sprite.HeightUnits = DimensionUnitType.Absolute;
        sprite.Width = 16;
        sprite.Height = 16;
        ContainerRuntime innerPanel = new() { Y = -3, Width = 20, Height = 40 };
        innerPanel.AddChild(sprite);
        ContainerRuntime clip = CreateClip();
        clip.AddChild(innerPanel);

        XnaColor[] pixels = Draw(game, clip, zoom);

        // The sprite is 16 wide and starts at world y 7.
        ShouldBeCutTo(pixels, zoom, right: 26, worldY => rows[worldY - 7]);
    }
}
