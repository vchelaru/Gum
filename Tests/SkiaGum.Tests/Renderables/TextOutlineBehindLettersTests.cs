using RenderingLibrary;
using Shouldly;
using SkiaGum;
using SkiaSharp;

namespace SkiaGum.Tests.Renderables;

/// <summary>
/// Issue #10040: a text's whole outline lies behind all of its letters. The outline is black, so over a black background
/// only the letters show.
/// </summary>
public class TextOutlineBehindLettersTests
{
    [Theory]
    [InlineData("Restart", 1)]
    [InlineData("Restart", 2)]
    [InlineData("Restart", 3)]
    // Each run is drawn on its own.
    [InlineData("Re[Color=Red]st[/Color]art", 3)]
    public void Letters_AreTheSame_WithAndWithoutOutline(string rawText, int thickness)
    {
        Text plain = CreateText(rawText, 0);
        Text outlined = CreateText(rawText, thickness);

        // A text's first frame and its later frames are drawn by different code.
        for (int frame = 0; frame < 3; frame++)
        {
            byte[] expected = Render(plain);
            expected.ShouldContain((byte)255, "the plain text drew");
            CountDifferences(expected, Render(outlined)).ShouldBe(0, $"frame {frame}");
        }
    }

    private static int CountDifferences(byte[] expected, byte[] actual)
    {
        int count = 0;
        for (int i = 0; i < expected.Length; i++)
        {
            if (Math.Abs(expected[i] - actual[i]) > 2)
            {
                count++;
            }
        }
        return count;
    }

    private static Text CreateText(string rawText, int thickness)
    {
        Text text = new();
        text.RawText = rawText;
        text.FontSize = 16;
        text.Width = 200;
        text.Height = 40;
        text.Color = SKColors.White;
        text.OutlineThickness = thickness;
        text.OutlineColor = SKColors.Black;
        return text;
    }

    private static byte[] Render(Text text)
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(200, 40));
        SystemManagers managers = new() { Canvas = surface.Canvas };
        surface.Canvas.Clear(SKColors.Black);
        text.Render(managers);
        using SKImage image = surface.Snapshot();
        using SKBitmap bitmap = SKBitmap.FromImage(image);
        return bitmap.Bytes;
    }
}
