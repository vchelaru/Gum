using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.Content.AnimationChain;

namespace Gum.Logic;

/// <summary>
/// The texture names an .achx/.achj lists. A name is relative to the chain file when the chain sets
/// FileRelativeTextures, else to the project folder.
/// </summary>
public static class AnimationChainTextureNames
{
    /// <summary>True when <paramref name="path"/> names an .achx or .achj file.</summary>
    public static bool IsChainFile(string path)
    {
        string extension = Path.GetExtension(path);
        return extension.Equals(".achx", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".achj", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Each distinct, non-blank texture name the chains' frames list.</summary>
    public static List<string> Get(AnimationChainListSave list) =>
        list.AnimationChains
            .SelectMany(chain => chain.Frames)
            .Select(frame => frame.TextureName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>The texture names and FileRelativeTextures of a chain file on disk, or null when it cannot be read.</summary>
    public static (List<string> Names, bool FileRelative)? Read(string chainFullPath)
    {
        try
        {
            AnimationChainListSave list = AnimationChainListSave.FromFile(chainFullPath);
            return (Get(list), list.FileRelativeTextures);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
