using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using RaylibGum.Tests.Helpers;
using Raylib_cs;
using static Raylib_cs.Raylib;
using RaylibImage = Raylib_cs.Image;
using RaylibSprite = Gum.Renderables.Sprite;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// A filled Forms <see cref="Gum.Forms.Controls.Image"/> crops the side of its texture that the raylib
/// sprite actually draws, which combines the sprite's own horizontal flip with its parents'.
/// </summary>
public class ImageFillFlipTests : BaseTestClass
{
    [Fact]
    public void Draw_HalfFilledImageUnderFlippedParent_ShowsTheDrawnSidesTexture()
    {
        // Left half red, right half blue.
        RaylibImage source = GenImageColor(4, 4, Color.Blue);
        ImageDrawRectangle(ref source, 0, 0, 2, 4, Color.Red);
        Texture2D texture = LoadTextureFromImage(source);
        UnloadImage(source);
        try
        {
            PixelGrid pixels = RaylibPixelHarness.Render(16, 8, Color.Black, container =>
            {
                ContainerRuntime flippedParent = new()
                {
                    Width = 16,
                    Height = 8,
                    WidthUnits = DimensionUnitType.Absolute,
                    HeightUnits = DimensionUnitType.Absolute,
                    FlipHorizontal = true,
                };
                container.Children.Add(flippedParent);

                Gum.Forms.Controls.Image image = new();
                ((RaylibSprite)image.Visual.RenderableComponent).Texture = texture;
                image.Visual.WidthUnits = DimensionUnitType.Absolute;
                image.Visual.HeightUnits = DimensionUnitType.Absolute;
                image.Visual.Width = 16;
                image.Visual.Height = 8;
                image.FillAmount = .5f;
                flippedParent.Children.Add(image.Visual);
            });

            // The parent's flip mirrors the sprite, so the drawn left half is the texture's right (blue) half.
            pixels.ShouldMatchPixel(3, 4, Color.Blue);
            pixels.ShouldMatchPixel(12, 4, Color.Black);
        }
        finally
        {
            UnloadTexture(texture);
        }
    }
}
