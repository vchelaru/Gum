using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Gum.ProjectServices.Screenshot;

/// <summary>
/// Writes RGBA frames as a looping animated GIF (GIF89a). Each frame gets its own palette: its exact colors when it
/// has 256 or fewer, otherwise a median-cut reduction. GIF has one level of transparency, so a pixel under half
/// alpha is transparent and any other pixel is opaque.
/// </summary>
/// <remarks>
/// Written here rather than taken from a package: SkiaSharp, which the CLI already ships, decodes GIF but cannot
/// encode it.
/// </remarks>
public static class GifWriter
{
    private const int MaxColors = 256;
    private const int MaxCode = 4096;

    /// <summary>
    /// Writes <paramref name="frames"/> (each straight-alpha RGBA, top row first) to <paramref name="stream"/>, played
    /// at <paramref name="framesPerSecond"/> and repeated forever.
    /// </summary>
    public static void Write(Stream stream, int width, int height, IReadOnlyList<byte[]> frames, int framesPerSecond)
    {
        if (frames.Count == 0)
        {
            throw new ArgumentException("A GIF needs at least one frame.", nameof(frames));
        }

        using BinaryWriter writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write(Encoding.ASCII.GetBytes("GIF89a"));
        writer.Write((ushort)width);
        writer.Write((ushort)height);
        writer.Write((byte)0); // no global color table
        writer.Write((byte)0); // background color index
        writer.Write((byte)0); // pixel aspect ratio

        // NETSCAPE2.0 application extension: loop forever.
        writer.Write(new byte[] { 0x21, 0xFF, 0x0B });
        writer.Write(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
        writer.Write(new byte[] { 0x03, 0x01, 0x00, 0x00, 0x00 });

        int elapsedHundredths = 0;
        for (int i = 0; i < frames.Count; i++)
        {
            // Delays are whole hundredths of a second; carry the rounding so the total stays on time.
            int endHundredths = (int)Math.Round((i + 1) * 100.0 / framesPerSecond);
            int delay = endHundredths - elapsedHundredths;
            elapsedHundredths = endHundredths;
            WriteFrame(writer, width, height, frames[i], delay);
        }

        writer.Write((byte)0x3B);
    }

    private static void WriteFrame(BinaryWriter writer, int width, int height, byte[] rgba, int delay)
    {
        int pixelCount = width * height;
        bool hasTransparency = false;
        Dictionary<uint, int> colorCounts = new Dictionary<uint, int>();
        for (int i = 0; i < pixelCount; i++)
        {
            if (rgba[i * 4 + 3] < 128)
            {
                hasTransparency = true;
                continue;
            }
            uint color = Rgb(rgba, i);
            colorCounts[color] = colorCounts.TryGetValue(color, out int count) ? count + 1 : 1;
        }

        int opaqueSlots = hasTransparency ? MaxColors - 1 : MaxColors;
        List<uint> palette = colorCounts.Count <= opaqueSlots
            ? colorCounts.Keys.ToList()
            : MedianCut(colorCounts, opaqueSlots);
        int transparentIndex = palette.Count;
        int usedEntries = palette.Count + (hasTransparency ? 1 : 0);

        int bits = 1;
        while ((1 << bits) < usedEntries)
        {
            bits++;
        }

        Dictionary<uint, byte> indexOf = new Dictionary<uint, byte>(colorCounts.Count);
        foreach (uint color in colorCounts.Keys)
        {
            indexOf[color] = (byte)Nearest(palette, color);
        }

        byte[] indices = new byte[pixelCount];
        for (int i = 0; i < pixelCount; i++)
        {
            indices[i] = rgba[i * 4 + 3] < 128 ? (byte)transparentIndex : indexOf[Rgb(rgba, i)];
        }

        // Graphic control extension. Disposal 2 clears the frame before the next draws, so transparent pixels never
        // show the previous frame through them.
        writer.Write(new byte[] { 0x21, 0xF9, 0x04 });
        writer.Write((byte)((2 << 2) | (hasTransparency ? 1 : 0)));
        writer.Write((ushort)delay);
        writer.Write((byte)(hasTransparency ? transparentIndex : 0));
        writer.Write((byte)0);

        // Image descriptor with a local color table.
        writer.Write((byte)0x2C);
        writer.Write((ushort)0);
        writer.Write((ushort)0);
        writer.Write((ushort)width);
        writer.Write((ushort)height);
        writer.Write((byte)(0x80 | (bits - 1)));
        for (int i = 0; i < (1 << bits); i++)
        {
            uint color = i < palette.Count ? palette[i] : 0;
            writer.Write((byte)(color >> 16));
            writer.Write((byte)(color >> 8));
            writer.Write((byte)color);
        }

        int minimumCodeSize = Math.Max(2, bits);
        writer.Write((byte)minimumCodeSize);
        WriteSubBlocks(writer, LzwEncode(indices, minimumCodeSize));
        writer.Write((byte)0);
    }

    private static uint Rgb(byte[] rgba, int pixel) =>
        ((uint)rgba[pixel * 4] << 16) | ((uint)rgba[pixel * 4 + 1] << 8) | rgba[pixel * 4 + 2];

    private static int Nearest(List<uint> palette, uint color)
    {
        int r = (int)(color >> 16) & 0xFF;
        int g = (int)(color >> 8) & 0xFF;
        int b = (int)color & 0xFF;
        int best = 0;
        int bestDistance = int.MaxValue;
        for (int i = 0; i < palette.Count; i++)
        {
            int dr = r - (int)((palette[i] >> 16) & 0xFF);
            int dg = g - (int)((palette[i] >> 8) & 0xFF);
            int db = b - (int)(palette[i] & 0xFF);
            int distance = dr * dr + dg * dg + db * db;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
                if (distance == 0)
                {
                    break;
                }
            }
        }
        return best;
    }

    // Splits the color set at the weighted median of its widest channel until there are maxColors boxes, then
    // takes each box's weighted average.
    private static List<uint> MedianCut(Dictionary<uint, int> colorCounts, int maxColors)
    {
        List<List<KeyValuePair<uint, int>>> boxes = new List<List<KeyValuePair<uint, int>>> { colorCounts.ToList() };
        while (boxes.Count < maxColors)
        {
            int boxIndex = -1;
            int widestRange = 0;
            int widestShift = 0;
            for (int i = 0; i < boxes.Count; i++)
            {
                if (boxes[i].Count < 2)
                {
                    continue;
                }
                foreach (int shift in new[] { 16, 8, 0 })
                {
                    int min = 255;
                    int max = 0;
                    foreach (KeyValuePair<uint, int> entry in boxes[i])
                    {
                        int channel = (int)(entry.Key >> shift) & 0xFF;
                        min = Math.Min(min, channel);
                        max = Math.Max(max, channel);
                    }
                    if (max - min > widestRange)
                    {
                        widestRange = max - min;
                        widestShift = shift;
                        boxIndex = i;
                    }
                }
            }
            if (boxIndex < 0)
            {
                break;
            }

            int splitShift = widestShift;
            List<KeyValuePair<uint, int>> box = boxes[boxIndex];
            box.Sort((a, b) => ((int)(a.Key >> splitShift) & 0xFF).CompareTo((int)(b.Key >> splitShift) & 0xFF));
            long total = box.Sum(entry => (long)entry.Value);
            long running = 0;
            int splitAt = 1;
            for (int i = 0; i < box.Count - 1; i++)
            {
                running += box[i].Value;
                splitAt = i + 1;
                if (running * 2 >= total)
                {
                    break;
                }
            }
            boxes[boxIndex] = box.GetRange(0, splitAt);
            boxes.Add(box.GetRange(splitAt, box.Count - splitAt));
        }

        List<uint> palette = new List<uint>(boxes.Count);
        foreach (List<KeyValuePair<uint, int>> box in boxes)
        {
            long r = 0, g = 0, b = 0, weight = 0;
            foreach (KeyValuePair<uint, int> entry in box)
            {
                r += ((entry.Key >> 16) & 0xFF) * (long)entry.Value;
                g += ((entry.Key >> 8) & 0xFF) * (long)entry.Value;
                b += (entry.Key & 0xFF) * (long)entry.Value;
                weight += entry.Value;
            }
            palette.Add(((uint)(r / weight) << 16) | ((uint)(g / weight) << 8) | (uint)(b / weight));
        }
        return palette;
    }

    // Variable-length LZW as GIF uses it: codes start at minimumCodeSize + 1 bits, grow to 12, and a clear code
    // restarts the table when it fills.
    private static byte[] LzwEncode(byte[] indices, int minimumCodeSize)
    {
        int clearCode = 1 << minimumCodeSize;
        int endCode = clearCode + 1;
        int nextCode = endCode + 1;
        int codeSize = minimumCodeSize + 1;
        Dictionary<int, int> table = new Dictionary<int, int>();

        List<byte> output = new List<byte>();
        int bitBuffer = 0;
        int bitCount = 0;
        void Emit(int code)
        {
            bitBuffer |= code << bitCount;
            bitCount += codeSize;
            while (bitCount >= 8)
            {
                output.Add((byte)bitBuffer);
                bitBuffer >>= 8;
                bitCount -= 8;
            }
        }

        Emit(clearCode);
        int prefix = indices[0];
        for (int i = 1; i < indices.Length; i++)
        {
            int key = (prefix << 8) | indices[i];
            if (table.TryGetValue(key, out int code))
            {
                prefix = code;
                continue;
            }

            Emit(prefix);
            if (nextCode < MaxCode)
            {
                table[key] = nextCode++;
                if (nextCode > (1 << codeSize) && codeSize < 12)
                {
                    codeSize++;
                }
            }
            else
            {
                Emit(clearCode);
                table.Clear();
                nextCode = endCode + 1;
                codeSize = minimumCodeSize + 1;
            }
            prefix = indices[i];
        }
        Emit(prefix);
        Emit(endCode);
        if (bitCount > 0)
        {
            output.Add((byte)bitBuffer);
        }
        return output.ToArray();
    }

    private static void WriteSubBlocks(BinaryWriter writer, byte[] data)
    {
        for (int offset = 0; offset < data.Length; offset += 255)
        {
            int length = Math.Min(255, data.Length - offset);
            writer.Write((byte)length);
            writer.Write(data, offset, length);
        }
    }
}
