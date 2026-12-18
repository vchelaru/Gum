using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace Gum.Bundle;

/// <summary>
/// Reads a `.gumpkg` bundle stream into a <see cref="GumBundle"/>: validates the header,
/// unzips the payload, and materializes every entry into memory. Only the current zip format
/// (version 2) is read; older bundles must be re-packed with <c>gumcli pack</c>.
/// </summary>
public static class GumBundleReader
{
    /// <summary>
    /// Reads a bundle from <paramref name="input"/>. Throws <see cref="GumBundleFormatException"/>
    /// for bad magic, unsupported version, or truncated/corrupt payload.
    /// </summary>
    public static GumBundle Read(Stream input)
    {
        if (input == null)
        {
            throw new ArgumentNullException(nameof(input));
        }

        byte[] header = new byte[GumBundleFormat.HeaderLength];
        int read = ReadFully(input, header, 0, header.Length);
        if (read < GumBundleFormat.HeaderLength)
        {
            throw new GumBundleFormatException(
                $"Bundle stream is too short to contain a header (expected {GumBundleFormat.HeaderLength} bytes, got {read}).");
        }

        for (int i = 0; i < GumBundleFormat.MagicBytes.Length; i++)
        {
            if (header[i] != GumBundleFormat.MagicBytes[i])
            {
                throw new GumBundleFormatException(
                    "Bundle stream does not begin with the expected 'GUMP' magic bytes.");
            }
        }

        byte version = header[4];
        if (version > GumBundleFormat.CurrentVersion)
        {
            throw new GumBundleFormatException(
                $"Bundle version {version} is newer than the highest supported version {GumBundleFormat.CurrentVersion}.");
        }

        // Version 1 (brotli over tar) is no longer read. Reading it needed SharpCompress and
        // BrotliSharpLib, and every game that ships Gum must carry each runtime dependency's
        // license and size (SharpCompress alone was about 2.2 MB, which hurts web builds).
        if (version < GumBundleFormat.CurrentVersion)
        {
            throw new GumBundleFormatException(
                $"Bundle version {version} uses an old format that Gum no longer reads. Re-pack the project with 'gumcli pack'.");
        }

        Dictionary<string, byte[]> entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        List<string> orderedPaths = new List<string>();

        try
        {
            ReadZipPayload(input, entries, orderedPaths);
        }
        catch (GumBundleFormatException)
        {
            throw;
        }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException or IOException or FormatException)
        {
            throw new GumBundleFormatException(
                $"Bundle payload is truncated or corrupt; failed to decode the version {version} payload.", ex);
        }

        return new GumBundle(version, entries, orderedPaths);
    }

    private static void ReadZipPayload(Stream input, Dictionary<string, byte[]> entries, List<string> orderedPaths)
    {
        // ZipArchive reads the central directory at the end, so it needs a seekable stream whose
        // offsets start at the payload.
        MemoryStream payload = new MemoryStream();
        input.CopyTo(payload);
        payload.Position = 0;

        using ZipArchive zip = new ZipArchive(payload, ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            if (entry.FullName.EndsWith("/", StringComparison.Ordinal))
            {
                continue;
            }

            byte[] content;
            using (Stream entryStream = entry.Open())
            using (MemoryStream buffer = new MemoryStream())
            {
                entryStream.CopyTo(buffer);
                content = buffer.ToArray();
            }

            entries[entry.FullName] = content;
            orderedPaths.Add(entry.FullName);
        }
    }

    private static int ReadFully(Stream stream, byte[] buffer, int offset, int count)
    {
        int total = 0;
        while (total < count)
        {
            int n = stream.Read(buffer, offset + total, count - total);
            if (n <= 0)
            {
                break;
            }
            total += n;
        }
        return total;
    }
}
