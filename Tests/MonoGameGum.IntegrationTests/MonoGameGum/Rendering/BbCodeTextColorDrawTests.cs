using System.Linq;
using Gum.GueDeriving;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using Shouldly;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// A [Color] run draws in its own color and alpha, whatever the text's color and Alpha are; only the
/// container's alpha fades it.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class BbCodeTextColorDrawTests : BaseTestClass
{
    [Theory]
    [InlineData(255, 255, 255, 209)]
    [InlineData(128, 255, 255, 209)]
    [InlineData(255, 128, 128, 105)]
    public void ColorRun_ReplacesTheTextColorAndAlpha_AndFadesWithTheContainer(
        int textAlpha, int containerAlpha, int expectedRed, int expectedGreen)
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        ContainerRuntime container = new() { X = 10, Y = 10, Width = 150, Height = 60, Alpha = containerAlpha };
        TextRuntime text = new() { Red = 0, Green = 0, Blue = 255, Alpha = textAlpha, Text = "[Color=0xFFFFD100]MMMM[/Color]" };
        container.AddChild(text);
        container.AddToManagers(SystemManagers.Default, null);
        try
        {
            container.UpdateLayout();
            GraphicsDevice device = game.GraphicsDevice;
            using RenderTarget2D capture = new(device, 200, 100, false, SurfaceFormat.Color, DepthFormat.None, 0,
                RenderTargetUsage.PreserveContents);
            device.SetRenderTarget(capture);
            device.Clear(XnaColor.Black);
            SystemManagers.Default.Renderer.Draw(SystemManagers.Default);
            device.SetRenderTarget(null);
            XnaColor[] pixels = new XnaColor[200 * 100];
            capture.GetData(pixels);

            // The brightest pixel is one a letter covers completely.
            XnaColor inside = pixels.MaxBy(pixel => pixel.R);
            ((int)inside.R).ShouldBeInRange(expectedRed - 1, expectedRed + 1);
            ((int)inside.G).ShouldBeInRange(expectedGreen - 1, expectedGreen + 1);
            pixels.ShouldAllBe(pixel => pixel.B == 0);
        }
        finally
        {
            container.RemoveFromManagers();
        }
    }

    private sealed class MinimalGame : SharedGameLease
    {
        protected override void OnInitialize() =>
            Gum.GumService.Default.Initialize(Game, Gum.Forms.DefaultVisualsVersion.V3);

        protected override void OnDispose()
        {
            if (Gum.GumService.Default.IsInitialized)
            {
                Gum.GumService.Default.Uninitialize();
            }
        }
    }
}
