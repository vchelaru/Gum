using Gum.GueDeriving;
using RenderingLibrary;
using Shouldly;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// A filled RectangleRuntime with no stroke and a FillAlpha below 255 dims what is under it by that alpha,
/// edge to edge.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class ShapeFillAlphaTests : BaseTestClass
{
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void FilledRectangle_WithFillAlpha_CompositesStraightOverTheBackdrop(int zoom)
    {
        using ShapeGameLease game = new();
        RectangleRuntime rectangle = new();
        rectangle.X = 10;
        rectangle.Y = 10;
        rectangle.Width = 40;
        rectangle.Height = 20;
        rectangle.IsFilled = true;
        rectangle.StrokeWidth = 0;
        rectangle.FillColor = XnaColor.Black;
        rectangle.FillAlpha = 140;
        rectangle.AddToManagers(SystemManagers.Default, null);
        rectangle.UpdateLayout();

        XnaColor[] pixels = ZoomedCapture.Draw(game.GraphicsDevice, zoom, XnaColor.White);

        rectangle.RemoveFromManagers();
        for (int i = 0; i < pixels.Length; i++)
        {
            int x = i % ZoomedCapture.Width;
            int y = i / ZoomedCapture.Width;
            bool isInside = x >= 10 * zoom && x < 50 * zoom && y >= 10 * zoom && y < 30 * zoom;
            // Black at alpha 140 over white: 255 * (1 - 140 / 255).
            int expected = isInside ? 115 : 255;
            if (System.Math.Abs(pixels[i].R - expected) > 1)
            {
                ((int)pixels[i].R).ShouldBe(expected, $"at ({x}, {y})");
            }
        }
    }
}
