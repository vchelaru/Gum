using Gum.DataTypes;
using Gum.GueDeriving;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using SkiaSharp;

namespace SkiaGum.Tests.Renderables;

/// <summary>
/// A RelativeToChildren Text with a negative Width draws its line past the box (#8993). The line is aligned in the
/// box the way a line too wide for an Absolute box already is (a single letter, which cannot wrap), as on MonoGame
/// and raylib, which align each line in the box width.
/// </summary>
public class TextRelativeToChildrenNegativeWidthAlignmentTests : BaseTestClass
{
    [Theory]
    [InlineData(HorizontalAlignment.Left)]
    [InlineData(HorizontalAlignment.Center)]
    [InlineData(HorizontalAlignment.Right)]
    public void Render_SpilledLine_IsPlacedLikeAnOverflowingLineInAnAbsoluteBox(HorizontalAlignment alignment)
    {
        TextRuntime relative = new();
        relative.X = 60;
        relative.WidthUnits = DimensionUnitType.RelativeToChildren;
        relative.Width = -12;
        relative.HorizontalAlignment = alignment;
        relative.Text = "W";
        relative.UpdateLayout();
        float boxWidth = relative.GetAbsoluteWidth();

        TextRuntime absolute = new();
        absolute.X = 60;
        absolute.WidthUnits = DimensionUnitType.Absolute;
        absolute.Width = boxWidth;
        absolute.HorizontalAlignment = alignment;
        absolute.Text = "W";
        absolute.UpdateLayout();

        ((float)InkLeft(relative)).ShouldBe(InkLeft(absolute), tolerance: 1);
    }

    private static int InkLeft(TextRuntime runtime)
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 60));
        surface.Canvas.Clear(SKColors.Transparent);
        SystemManagers managers = new() { Canvas = surface.Canvas };
        ((IRenderable)runtime.RenderableComponent).Render(managers);

        using SKImage image = surface.Snapshot();
        using SKBitmap bitmap = SKBitmap.FromImage(image);
        for (int x = 0; x < bitmap.Width; x++)
        {
            for (int y = 0; y < bitmap.Height; y++)
            {
                if (bitmap.GetPixel(x, y).Alpha > 128)
                {
                    return x;
                }
            }
        }
        throw new ShouldAssertException("the text drew no pixels");
    }
}
