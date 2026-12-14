using Gum.ProjectServices.Screenshot;
using Shouldly;
using SkiaSharp;

namespace Gum.ProjectServices.Tests;

public class GifWriterTests
{
    [Fact]
    public void Write_FrameWithMoreThan256Colors_DecodesCloseToTheSource()
    {
        // 128x128 with every pixel a different color: forces the palette reduction and enough LZW codes to fill
        // and clear the code table several times.
        const int size = 128;
        byte[] frame = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int i = (y * size + x) * 4;
                frame[i] = (byte)(x * 2);
                frame[i + 1] = (byte)(y * 2);
                frame[i + 2] = (byte)((x + y) % 256);
                frame[i + 3] = 255;
            }
        }

        SKBitmap decoded = EncodeAndDecode(size, size, frame);

        using (decoded)
        {
            foreach ((int x, int y) in new[] { (0, 0), (64, 10), (127, 127), (30, 100) })
            {
                SKColor color = decoded.GetPixel(x, y);
                Math.Abs(color.Red - x * 2).ShouldBeLessThan(24);
                Math.Abs(color.Green - y * 2).ShouldBeLessThan(24);
                color.Alpha.ShouldBe((byte)255);
            }
        }
    }

    [Fact]
    public void Write_PixelUnderHalfAlpha_IsTransparent()
    {
        byte[] frame = { 255, 0, 0, 255, 0, 255, 0, 100, 0, 0, 255, 200, 0, 0, 0, 0 };

        using SKBitmap decoded = EncodeAndDecode(4, 1, frame);

        decoded.GetPixel(0, 0).ShouldBe(SKColors.Red);
        decoded.GetPixel(1, 0).Alpha.ShouldBe((byte)0);
        decoded.GetPixel(2, 0).ShouldBe(SKColors.Blue);
        decoded.GetPixel(3, 0).Alpha.ShouldBe((byte)0);
    }

    [Fact]
    public void Write_FpsThatDoesNotDivide100_KeepsTheTotalDuration()
    {
        byte[] frame = new byte[4];
        using MemoryStream stream = new MemoryStream();

        GifWriter.Write(stream, 1, 1, new[] { frame, frame, frame }, framesPerSecond: 30);

        stream.Position = 0;
        using SKCodec codec = SKCodec.Create(stream);
        codec.FrameInfo.Select(info => info.Duration).ShouldBe(new[] { 30, 40, 30 });
    }

    private static SKBitmap EncodeAndDecode(int width, int height, byte[] frame)
    {
        using MemoryStream stream = new MemoryStream();
        GifWriter.Write(stream, width, height, new[] { frame }, framesPerSecond: 10);
        stream.Position = 0;
        using SKCodec codec = SKCodec.Create(stream);
        SKImageInfo info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        SKBitmap bitmap = new SKBitmap(info);
        codec.GetPixels(info, bitmap.GetPixels()).ShouldBe(SKCodecResult.Success);
        return bitmap;
    }
}
