using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.GueDeriving;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;
using XnaRectangle = Microsoft.Xna.Framework.Rectangle;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// A container faded by turning IsRenderTarget on only while its Alpha is below 255 switches between the
/// direct and the render-target path on the first and last frame of the fade. With point-sampled pixel art at
/// camera zoom 2 to 5 both paths must draw the same pixels, or the switch shows as a jump or a blur.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class RenderTargetZoomParityTests : BaseTestClass
{
    private const int ContainerWidth = 40;
    private const int ContainerHeight = 30;

    public enum Placement { Inside, PastTheRightEdge, WithAClip }

    public static TheoryData<int, Placement> ZoomsAndPlacements()
    {
        TheoryData<int, Placement> data = new();
        foreach (int zoom in new[] { 2, 3, 4, 5 })
        {
            data.Add(zoom, Placement.Inside);
            data.Add(zoom, Placement.PastTheRightEdge);
            data.Add(zoom, Placement.WithAClip);
        }
        return data;
    }

    // Every texel its own color, so a shift, a mirror or a resample changes pixels.
    private static Texture2D CreateTexture(GraphicsDevice graphicsDevice)
    {
        Texture2D texture = new(graphicsDevice, 8, 8);
        texture.SetData(Enumerable.Range(0, 64)
            .Select(i => new XnaColor(20 + (i % 8) * 30, 20 + (i / 8) * 30, (i % 8 + i / 8) % 2 * 200))
            .ToArray());
        return texture;
    }

    private static SpriteRuntime CreateSprite(Texture2D texture, float x, float y, float width, float height)
    {
        SpriteRuntime sprite = new();
        sprite.Texture = texture;
        sprite.WidthUnits = DimensionUnitType.Absolute;
        sprite.HeightUnits = DimensionUnitType.Absolute;
        sprite.X = x;
        sprite.Y = y;
        sprite.Width = width;
        sprite.Height = height;
        return sprite;
    }

    private static ContainerRuntime AddContainer(Texture2D texture, int zoom, Placement placement)
    {
        ContainerRuntime container = new();
        container.X = placement == Placement.PastTheRightEdge ? ZoomedCapture.Width / zoom - 25 : 10;
        container.Y = 8;
        container.Width = ContainerWidth;
        container.Height = ContainerHeight;
#pragma warning disable CS0618 // ColoredRectangleRuntime is obsolete; simplest opaque solid fill.
        container.AddChild(new ColoredRectangleRuntime
        {
            Width = ContainerWidth,
            Height = ContainerHeight,
            Color = new XnaColor(60, 90, 160),
        });
#pragma warning restore CS0618
        container.AddChild(CreateSprite(texture, 4, 4, 16, 16));
        container.AddChild(CreateSprite(texture, 24, 10, 8, 8));
        if (placement == Placement.WithAClip)
        {
            ContainerRuntime clip = new();
            clip.X = 8;
            clip.Y = 12;
            clip.Width = 21;
            clip.Height = 11;
            clip.ClipsChildren = true;
            clip.AddChild(CreateSprite(texture, -5, -3, 32, 24));
            container.AddChild(clip);
        }
        container.AddToManagers(SystemManagers.Default, null);
        container.UpdateLayout();
        return container;
    }

    private static List<(int X, int Y)> Differences(XnaColor[] expected, XnaColor[] actual) =>
        Enumerable.Range(0, expected.Length)
            .Where(i => expected[i] != actual[i])
            .Select(i => (i % ZoomedCapture.Width, i / ZoomedCapture.Width))
            .ToList();

    private static void ShouldBeIdentical(XnaColor[] expected, XnaColor[] actual)
    {
        List<(int X, int Y)> differences = Differences(expected, actual);
        differences.Count.ShouldBe(0, differences.Count == 0 ? "" : $"first at {differences[0]}");
    }

    [Theory]
    [MemberData(nameof(ZoomsAndPlacements))]
    public void RenderTargetContainer_AtCameraZoom_DrawsTheSamePixelsAsDirect(int zoom, Placement placement)
    {
        using ShapeGameLease game = new();
        using Texture2D texture = CreateTexture(game.GraphicsDevice);
        ContainerRuntime container = AddContainer(texture, zoom, placement);
        XnaColor[] direct = ZoomedCapture.Draw(game.GraphicsDevice, zoom, XnaColor.Black);

        container.IsRenderTarget = true;
        XnaColor[] throughTarget = ZoomedCapture.Draw(game.GraphicsDevice, zoom, XnaColor.Black);

        ShouldBeIdentical(direct, throughTarget);

        // Every pixel of the container is opaque and not black, so a fade changes all of them and no other.
        container.Alpha = 128;
        XnaColor[] faded = ZoomedCapture.Draw(game.GraphicsDevice, zoom, XnaColor.Black);

        List<(int X, int Y)> changed = Differences(direct, faded);
        XnaRectangle onCamera = XnaRectangle.Intersect(
            new XnaRectangle((int)container.X * zoom, (int)container.Y * zoom, ContainerWidth * zoom, ContainerHeight * zoom),
            new XnaRectangle(0, 0, ZoomedCapture.Width, ZoomedCapture.Height));
        changed.ShouldAllBe(pixel => onCamera.Contains(pixel.X, pixel.Y));
        changed.Count.ShouldBe(onCamera.Width * onCamera.Height);
        container.RemoveFromManagers();
    }

    [Theory]
    [InlineData(1, new[] { 0, 64, 128, 192 })]
    [InlineData(3, new[] { 0, 64, 128, 192 })]
    [InlineData(1, new[] { 192, 128, 192, 255 })]
    [InlineData(3, new[] { 192, 128, 192, 255 })]
    public void RenderTargetTurnedOffAfterAFade_DrawsLikeBeforeTheFade_AndReleasesItsTarget(int zoom, int[] alphas)
    {
        using ShapeGameLease game = new();
        using Texture2D texture = CreateTexture(game.GraphicsDevice);
        ContainerRuntime container = AddContainer(texture, zoom, Placement.WithAClip);
        Renderer renderer = SystemManagers.Default.Renderer;
        XnaColor[] before = ZoomedCapture.Draw(game.GraphicsDevice, zoom, XnaColor.Black);

        container.IsRenderTarget = true;
        foreach (int alpha in alphas)
        {
            container.Alpha = alpha;
            ZoomedCapture.Draw(game.GraphicsDevice, zoom, XnaColor.Black);
        }
        renderer.TryGetBakedRenderTargetFor(container).ShouldNotBeNull();

        container.IsRenderTarget = false;
        container.Alpha = 255;

        ShouldBeIdentical(before, ZoomedCapture.Draw(game.GraphicsDevice, zoom, XnaColor.Black));

        ZoomedCapture.Draw(game.GraphicsDevice, zoom, XnaColor.Black);
        ZoomedCapture.Draw(game.GraphicsDevice, zoom, XnaColor.Black);
        renderer.TryGetBakedRenderTargetFor(container).ShouldBeNull();
        container.RemoveFromManagers();
    }
}
