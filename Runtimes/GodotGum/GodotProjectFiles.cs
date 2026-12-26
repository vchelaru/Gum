#nullable enable

using Godot;
using System;
using System.IO;
using ToolsUtilities;
using FileAccess = Godot.FileAccess;

namespace Gum;

/// <summary>
/// Makes Gum resolve file names from the Godot project's folder, <c>res://</c>. An exported game has no such folder
/// on disk, so there Gum reads the files from the game's pack.
/// </summary>
internal sealed class GodotProjectFiles : IDisposable
{
    private const string ResourcePrefix = "res://";

    private readonly string _relativeDirectoryBefore = FileManager.RelativeDirectory;
    private readonly Func<string, Stream>? _hookBefore = FileManager.CustomGetStreamFromFile;
    private readonly Func<string, Stream>? _hook;

    public GodotProjectFiles()
    {
        bool isExported = OS.HasFeature("template");
        // In an exported game any absolute folder does: OpenPacked turns it back into res://.
        string root = isExported ? OS.GetExecutablePath().GetBaseDir() : ProjectSettings.GlobalizePath(ResourcePrefix);
        FileManager.RelativeDirectory = root.TrimEnd('/') + "/";

        if (isExported)
        {
            _hook = path => OpenPacked(root, path) ?? _hookBefore?.Invoke(path)!;
            FileManager.CustomGetStreamFromFile = _hook;
        }
    }

    /// <summary>The path Gum loads a file by: <c>res://Gum/Game.gumx</c> becomes <c>Gum/Game.gumx</c>.</summary>
    public static string? ToGumPath(string? path) =>
        path != null && path.StartsWith(ResourcePrefix, StringComparison.Ordinal) ? path.Substring(ResourcePrefix.Length) : path;

    // Null for a file that isn't in the pack, which Gum then looks for on disk.
    private static Stream? OpenPacked(string root, string path)
    {
        string packed = ResourcePrefix + Path.GetRelativePath(root, path).Replace('\\', '/');
        return FileAccess.FileExists(packed) ? new MemoryStream(FileAccess.GetFileAsBytes(packed)) : null;
    }

    public void Dispose()
    {
        FileManager.RelativeDirectory = _relativeDirectoryBefore;
        if (_hook != null && FileManager.CustomGetStreamFromFile == _hook)
        {
            FileManager.CustomGetStreamFromFile = _hookBefore;
        }
    }
}
