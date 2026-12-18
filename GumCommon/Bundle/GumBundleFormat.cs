namespace Gum.Bundle;

/// <summary>
/// Constants describing the on-disk layout of a `.gumpkg` bundle file:
/// 4-byte magic ("GUMP") + 1-byte version + payload. The payload is a zip archive
/// with one Deflate-compressed entry per file.
/// </summary>
public static class GumBundleFormat
{
    /// <summary>The four magic bytes that prefix every bundle file: ASCII "GUMP".</summary>
    public static readonly byte[] MagicBytes = new byte[] { 0x47, 0x55, 0x4D, 0x50 };

    /// <summary>The bundle format version this implementation writes, and the only one it reads.</summary>
    public const byte CurrentVersion = 0x02;

    /// <summary>Total length of the fixed header (magic bytes + version byte).</summary>
    public const int HeaderLength = 5;
}
