using System;
using System.Collections.Generic;
using Raylib_cs;

namespace RenderingLibrary;

/// <summary>
/// Finds what owns a <see cref="Font"/> that its font creator can grow. Growth gives a font new textures and glyph
/// arrays while copies of it still use the old ones, so <see cref="ManagedFont"/> disposes the owner, which frees all
/// of them, instead of unloading the one copy it holds.
/// </summary>
internal static class RaylibFontOwnerRegistry
{
    // The glyph array tells a font from another one that got its texture id after a game unloaded it with raylib.
    private static readonly Dictionary<(uint TextureId, nint Glyphs), IDisposable> _owners = new();

    public static void Register(Font font, IDisposable owner) => _owners[GetKey(font)] = owner;

    public static bool TryGet(Font font, out IDisposable? owner) => _owners.TryGetValue(GetKey(font), out owner);

    /// <summary>Whether both are copies of one font, which growth may have moved to a new texture in between.</summary>
    public static bool AreSameFont(Font first, Font second) =>
        first.Texture.Id == second.Texture.Id
        || (TryGet(first, out IDisposable? owner) && TryGet(second, out IDisposable? otherOwner) && owner == otherOwner);

    public static void Remove(Font font) => _owners.Remove(GetKey(font));

    private static unsafe (uint, nint) GetKey(Font font) => (font.Texture.Id, (nint)font.Glyphs);
}
