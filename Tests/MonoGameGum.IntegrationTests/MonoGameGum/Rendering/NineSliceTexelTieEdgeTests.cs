using System.Collections.Generic;
using Gum.DataTypes;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// At a fractional zoom a NineSlice is drawn unsnapped, so a piece that starts on a half pixel puts its texel
/// boundaries exactly on pixel centers. Point sampling then settled each tie by float noise that changes along the
/// stretched middle pieces, and their edges stepped by a pixel ("----____----"). Every row of the bottom border and
/// every column of the right border must stay one color along the piece.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class NineSliceTexelTieEdgeTests : BaseTestClass
{
    private const int Border = 21;
    private const int TextureSize = Border * 3;
    private const int Capture = 256;

    // Each bottom-border row and each right-border column alternates color, so every texel boundary is a color change.
    private static Color TexelColor(int x, int y)
    {
        if (y >= TextureSize - Border)
        {
            return y % 2 == 0 ? new Color(255, 0, 0) : new Color(0, 0, 255);
        }
        if (x >= TextureSize - Border)
        {
            return x % 2 == 0 ? new Color(0, 255, 0) : new Color(255, 255, 0);
        }
        return new Color(128, 128, 128);
    }

    [Theory]
    // zoom, X, Y, width, height, camera X and Y
    [InlineData(1.5f, 21f, 21f, 116f, 60f, 0f)]
    [InlineData(1.5f, 23f, 23f, 116f, 60f, 0f)]
    [InlineData(1.25f, 21f, 21f, 116f, 60f, 0f)]
    [InlineData(1.25f, 20f, 60f, 106f, 60f, 0f)]
    [InlineData(1.25f, 21f, 60f, 105f, 60f, 0f)]
    [InlineData(1.25f, 22f, 60f, 104f, 60f, 0f)]
    [InlineData(1.25f, 23f, 60f, 103f, 60f, 0f)]
    [InlineData(1.25f, 23f, 60f, 107f, 60f, 0f)]
    [InlineData(1.5f, 21f, 21f, 116f, 60f, 0.1f)]
    [InlineData(1.5f, 21f, 21f, 116f, 60f, 0.2f)]
    [InlineData(1.5f, 21f, 21f, 116f, 60f, 0.3f)]
    [InlineData(1.5f, 21f, 21f, 116f, 60f, 0.4f)]
    [InlineData(1.5f, 21f, 21f, 116f, 60f, 0.5f)]
    [InlineData(1.5f, 21f, 21f, 116f, 60f, 0.6f)]
    [InlineData(1.75f, 21f, 21f, 116f, 60f, 0f)]
    public void Render_NineSlice_FractionalZoom_KeepsBorderEdgesStraight(float zoom, float positionX, float positionY,
        float width, float height, float cameraOffset)
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        GraphicsDevice graphicsDevice = game.GraphicsDevice;
        using Texture2D texture = new(graphicsDevice, TextureSize, TextureSize);
        Color[] texels = new Color[TextureSize * TextureSize];
        for (int y = 0; y < TextureSize; y++)
        {
            for (int x = 0; x < TextureSize; x++)
            {
                texels[(y * TextureSize) + x] = TexelColor(x, y);
            }
        }
        texture.SetData(texels);

        Color[] pixels = Render(graphicsDevice, texture, positionX, positionY, width, height, zoom, cameraOffset);

        // The camera is drawn at a whole screen pixel (Camera.GetTransformationMatrix truncates it).
        float cameraPixels = (int)(cameraOffset * zoom);
        int ScreenX(float worldX) => (int)((worldX * zoom) - cameraPixels);
        int ScreenY(float worldY) => (int)((worldY * zoom) - cameraPixels);

        // Pieces in screen pixels, kept clear of each piece's ends.
        int middleLeft = ScreenX(positionX + Border) + 2;
        int middleRight = ScreenX(positionX + width - Border) - 2;
        int middleTop = ScreenY(positionY + Border) + 2;
        int middleBottom = ScreenY(positionY + height - Border) - 2;
        int bottomTop = ScreenY(positionY + height - Border) + 1;
        int bottomBottom = ScreenY(positionY + height) - 1;
        int rightLeft = ScreenX(positionX + width - Border) + 1;
        int rightRight = ScreenX(positionX + width) - 1;

        List<string> stepped = new();
        for (int y = bottomTop; y < bottomBottom; y++)
        {
            Color first = pixels[(y * Capture) + middleLeft];
            for (int x = middleLeft; x <= middleRight; x++)
            {
                if (pixels[(y * Capture) + x] != first)
                {
                    stepped.Add($"bottom border row {y} changes at x {x}");
                    break;
                }
            }
        }
        for (int x = rightLeft; x < rightRight; x++)
        {
            Color first = pixels[(middleTop * Capture) + x];
            for (int y = middleTop; y <= middleBottom; y++)
            {
                if (pixels[(y * Capture) + x] != first)
                {
                    stepped.Add($"right border column {x} changes at y {y}");
                    break;
                }
            }
        }

        stepped.ShouldBeEmpty();
    }

    private static Color[] Render(GraphicsDevice graphicsDevice, Texture2D texture, float positionX, float positionY,
        float width, float height, float zoom, float cameraOffset)
    {
        SystemManagers managers = SystemManagers.Default;
        NineSliceRuntime nineSlice = new()
        {
            Texture = texture,
            TextureAddress = Gum.Managers.TextureAddress.EntireTexture,
            WidthUnits = DimensionUnitType.Absolute,
            HeightUnits = DimensionUnitType.Absolute,
            X = positionX,
            Y = positionY,
            Width = width,
            Height = height,
        };
        ContainerRuntime root = new();
        root.AddChild(nineSlice);
        root.AddToManagers(managers, null);
        root.UpdateLayout();

        Camera camera = managers.Renderer.Camera;
        CameraCenterOnScreen previousCenter = camera.CameraCenterOnScreen;
        float previousZoom = camera.Zoom;
        float previousX = camera.X;
        float previousY = camera.Y;
        camera.CameraCenterOnScreen = CameraCenterOnScreen.TopLeft;
        camera.X = cameraOffset;
        camera.Y = cameraOffset;
        camera.Zoom = zoom;
        try
        {
            using RenderTarget2D capture = new(graphicsDevice, Capture, Capture, false, SurfaceFormat.Color,
                DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
            for (int i = 0; i < 2; i++)
            {
                graphicsDevice.SetRenderTarget(capture);
                graphicsDevice.Clear(Color.Black);
                managers.Renderer.Draw(managers);
            }
            graphicsDevice.SetRenderTarget(null);

            Color[] pixels = new Color[Capture * Capture];
            capture.GetData(pixels);
            return pixels;
        }
        finally
        {
            camera.Zoom = previousZoom;
            camera.X = previousX;
            camera.Y = previousY;
            camera.CameraCenterOnScreen = previousCenter;
            root.RemoveFromManagers();
        }
    }

    private sealed class MinimalGame : SharedGameLease
    {
        public GumService GumService { get; } = new GumService();

        protected override void OnInitialize() => GumService.Initialize(Game, Gum.Forms.DefaultVisualsVersion.V3);

        protected override void OnDispose()
        {
            if (GumService.IsInitialized)
            {
                GumService.Uninitialize();
            }
        }
    }
}
