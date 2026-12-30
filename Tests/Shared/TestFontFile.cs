using System;
using System.Buffers.Binary;
using System.Linq;

namespace Gum.Tests.Shared;

/// <summary>Font files for tests that need a font with, or without, given letters.</summary>
internal static class TestFontFile
{
    /// <summary>
    /// A copy of <paramref name="font"/> that has only <paramref name="characters"/>, each with the shape of some other
    /// letter: its cmap table is replaced by a format 12 one that maps them to glyphs 36 and up.
    /// </summary>
    public static byte[] WithCharacters(byte[] font, string characters)
    {
        char[] sorted = characters.Order().ToArray();
        byte[] cmap = new byte[12 + 16 + sorted.Length * 12];
        Write16(cmap, 2, 1); // One subtable: platform 3, encoding 10, at offset 12.
        Write16(cmap, 4, 3);
        Write16(cmap, 6, 10);
        Write32(cmap, 8, 12);
        Write16(cmap, 12, 12);
        Write32(cmap, 16, (uint)(16 + sorted.Length * 12));
        Write32(cmap, 24, (uint)sorted.Length);
        for (int i = 0; i < sorted.Length; i++)
        {
            Write32(cmap, 28 + i * 12, sorted[i]);
            Write32(cmap, 32 + i * 12, sorted[i]);
            Write32(cmap, 36 + i * 12, (uint)(36 + i));
        }

        int start = (font.Length + 3) / 4 * 4;
        byte[] result = new byte[start + cmap.Length];
        font.CopyTo(result, 0);
        cmap.CopyTo(result, start);
        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(result.AsSpan(4));
        for (int entry = 12; entry < 12 + tableCount * 16; entry += 16)
        {
            if (result.AsSpan(entry, 4).SequenceEqual("cmap"u8))
            {
                Write32(result, entry + 8, (uint)start);
                Write32(result, entry + 12, (uint)cmap.Length);
            }
        }
        return result;

        static void Write16(byte[] data, int offset, ushort value) => BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(offset), value);
        static void Write32(byte[] data, int offset, uint value) => BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(offset), value);
    }
}
