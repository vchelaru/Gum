using System;
using System.Runtime.InteropServices;

namespace Gum.ProjectServices.Screenshot;

/// <summary>
/// Enlarges RGBA pixels by a whole-number factor with nearest-neighbor sampling, so each source pixel
/// becomes a square block of identical pixels.
/// </summary>
public static class PngUpscaler
{
    /// <summary>
    /// Returns a copy of the <paramref name="width"/> by <paramref name="height"/> RGBA pixels in
    /// <paramref name="rgba"/> that is <paramref name="scale"/> times as wide and tall. A scale of 1 returns
    /// <paramref name="rgba"/> itself.
    /// </summary>
    public static byte[] Scale(byte[] rgba, int width, int height, int scale)
    {
        if (scale < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "Scale must be 1 or more.");
        }
        if (scale == 1)
        {
            return rgba;
        }

        int scaledWidth = width * scale;
        int scaledHeight = height * scale;
        byte[] scaled = new byte[scaledWidth * scaledHeight * 4];
        ReadOnlySpan<uint> from = MemoryMarshal.Cast<byte, uint>(rgba.AsSpan());
        Span<uint> to = MemoryMarshal.Cast<byte, uint>(scaled.AsSpan());
        for (int y = 0; y < scaledHeight; y++)
        {
            ReadOnlySpan<uint> sourceRow = from.Slice(y / scale * width, width);
            Span<uint> scaledRow = to.Slice(y * scaledWidth, scaledWidth);
            for (int x = 0; x < scaledWidth; x++)
            {
                scaledRow[x] = sourceRow[x / scale];
            }
        }
        return scaled;
    }
}
