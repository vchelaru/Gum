using Gum.Content.AnimationChain;
using Gum.Logic;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ImportFromGumxPlugin.Services;

/// <summary>The textures an element reaches only through another file: an .achx/.achj's frames and a .fnt's pages.</summary>
internal static class LinkedTextureNames
{
    public static bool IsLinkingFile(string path) => AnimationChainTextureNames.IsChainFile(path) || IsFontFile(path);

    public static bool IsFontFile(string path) => Path.GetExtension(path).Equals(".fnt", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The texture names the file at <paramref name="fullPath"/> lists, and whether they are relative to that file
    /// (else to the project). Throws when the file cannot be read.
    /// </summary>
    public static (List<string> Names, bool FileRelative) Read(string fullPath)
    {
        if (IsFontFile(fullPath))
        {
            List<string> pages = new ParsedFontFile(File.ReadAllText(fullPath)).GetPagesAsArrayOfStrings
                .Where(page => !string.IsNullOrWhiteSpace(page))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            return (pages, true);
        }
        AnimationChainListSave list = AnimationChainListSave.FromFile(fullPath);
        return (AnimationChainTextureNames.Get(list), list.FileRelativeTextures);
    }

    /// <summary><see cref="Read"/>, or null when the file cannot be read.</summary>
    public static (List<string> Names, bool FileRelative)? TryRead(string fullPath)
    {
        try
        {
            return Read(fullPath);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
