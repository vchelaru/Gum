using System;
using System.Collections.Generic;
using System.Linq;
using Gum.Managers;
using ToolsUtilities;

namespace Gum.ProjectServices.Editing;

/// <summary>Which files a <c>SourceFile</c> can name, for the tool's Variables tab and <c>gumcli edit</c>.</summary>
public static class SourceFileRule
{
    /// <summary>The extensions the tool's Skia plugin adds, for Svg and LottieAnimation.</summary>
    public static IReadOnlyList<string> SkiaExtensions { get; } = new[] { "svg", "json" };

    /// <summary>Every extension accepted without other plugins.</summary>
    public static IReadOnlyList<string> SupportedExtensions =>
        ImageFileExtensions.AllSourceFileFormats.Concat(SkiaExtensions).Distinct().ToArray();

    /// <summary>Whether <paramref name="path"/> names an animation chain file.</summary>
    public static bool IsAnimation(string path) => FileManager.GetExtension(path) is "achx" or "achj";

    /// <summary>Why <paramref name="value"/> cannot be a source file, or null when it can. A URL always can.</summary>
    /// <param name="value">The file as the variable stores it.</param>
    /// <param name="restrictsNamesForAndroid">The project's setting of that name.</param>
    /// <param name="isAddedByPlugin">Whether a plugin supports an extension that Gum itself does not.</param>
    public static string? GetWhyInvalid(string value, bool restrictsNamesForAndroid, Func<string, bool> isAddedByPlugin)
    {
        if (FileManager.IsUrl(value))
        {
            return null;
        }

        string extension = FileManager.GetExtension(value);
        if (!ImageFileExtensions.Contains(extension) && !IsAnimation(value) && !isAddedByPlugin(extension))
        {
            return extension == "lottie"
                ? "The .lottie format is not supported. Please use a .json Lottie file instead."
                : "The extension " + extension + " is not supported";
        }

        string? whyInvalid = null;
        if (restrictsNamesForAndroid)
        {
            new NameRules().IsNameValidAndroidFile(FileManager.RemovePath(FileManager.RemoveExtension(value)), out whyInvalid);
        }
        return whyInvalid;
    }
}
