using System;
using System.IO;
using System.Linq;
using System.Text;

namespace CodeOutputPlugin.Manager;

/// <summary>
/// A source file's text and the encoding it is stored in, so rewriting part of a user's file leaves the bytes of
/// the rest as they were.
/// </summary>
public sealed record SourceFileText(string Contents, Encoding Encoding)
{
    /// <summary>Reads a file, which another program may have open.</summary>
    public static SourceFileText Read(string path)
    {
        using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using MemoryStream copy = new MemoryStream();
        stream.CopyTo(copy);
        byte[] bytes = copy.ToArray();

        foreach (Encoding marked in new[] { new UTF8Encoding(true), Encoding.Unicode, Encoding.BigEndianUnicode })
        {
            byte[] mark = marked.GetPreamble();
            if (bytes.AsSpan().StartsWith(mark))
            {
                return new SourceFileText(marked.GetString(bytes, mark.Length, bytes.Length - mark.Length), marked);
            }
        }

        try
        {
            return new SourceFileText(new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes), new UTF8Encoding(false));
        }
        catch (DecoderFallbackException)
        {
            // A legacy code page. Latin-1 maps every byte to one character and back.
            return new SourceFileText(Encoding.Latin1.GetString(bytes), Encoding.Latin1);
        }
    }

    /// <summary>The bytes of <paramref name="contents"/> in this file's encoding, byte order mark included.</summary>
    public byte[] GetBytes(string contents) => Encoding.GetPreamble().Concat(Encoding.GetBytes(contents)).ToArray();
}
