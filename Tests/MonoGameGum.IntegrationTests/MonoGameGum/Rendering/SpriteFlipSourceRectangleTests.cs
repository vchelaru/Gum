using System.Linq;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using Shouldly;
using Xunit;
using static MonoGameGum.IntegrationTests.MonoGameGum.Rendering.SpriteAnimationFlipDiagonalTests;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// A sprite with no animation frames that flips a Custom rect of a larger texture draws that rect mirrored
/// inside its own bounds, with nothing from the regions next to it.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class SpriteFlipSourceRectangleTests : BaseTestClass
{
    [Fact]
    public void Render_FlipVerticalOnSourceRect_MirrorsTheRectInPlace() =>
        ShouldDraw(flipHorizontal: false, flipVertical: true, "YRG" + "GBW");

    [Fact]
    public void Render_FlipHorizontalOnSourceRect_MirrorsTheRectInPlace() =>
        ShouldDraw(flipHorizontal: true, flipVertical: false, "WBG" + "GRY");

    [Fact]
    public void Render_BothFlipsOnSourceRect_RotatesTheRectHalfATurn() =>
        ShouldDraw(flipHorizontal: true, flipVertical: true, "GRY" + "WBG");

    // Draws the 3x2 rect at (1, 0), "GBW" over "YRG", as a 30x20 sprite at (10, 10), and checks every pixel.
    private static void ShouldDraw(bool flipHorizontal, bool flipVertical, string expectedCells)
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        using Texture2D texture = CreateTexture(game.GraphicsDevice, 6, 2, "RGBWCM" + "KYRGBW");
        SpriteRuntime sprite = new();
        sprite.Texture = texture;
        sprite.TextureAddress = TextureAddress.Custom;
        sprite.TextureLeft = 1;
        sprite.TextureWidth = 3;
        sprite.TextureHeight = 2;
        sprite.FlipHorizontal = flipHorizontal;
        sprite.FlipVertical = flipVertical;
        sprite.WidthUnits = DimensionUnitType.Absolute;
        sprite.HeightUnits = DimensionUnitType.Absolute;
        sprite.X = 10;
        sprite.Y = 10;
        sprite.Width = 30;
        sprite.Height = 20;
        sprite.AddToManagers(SystemManagers.Default, null);
        sprite.UpdateLayout();
        (int X, int Y)[] everyPixel = Enumerable.Range(0, 60 * 60).Select(i => (i % 60, i / 60)).ToArray();

        Color[] pixels = RenderAndSample(game.GraphicsDevice, SystemManagers.Default.Renderer, SystemManagers.Default, everyPixel);

        sprite.RemoveFromManagers();
        for (int i = 0; i < pixels.Length; i++)
        {
            (int x, int y) = everyPixel[i];
            bool isInside = x >= 10 && x < 40 && y >= 10 && y < 30;
            Color expected = isInside ? ColorFor(expectedCells[(y - 10) / 10 * 3 + (x - 10) / 10]) : Color.Black;
            if (pixels[i] != expected)
            {
                pixels[i].ShouldBe(expected, $"at ({x}, {y})");
            }
        }
    }
}
