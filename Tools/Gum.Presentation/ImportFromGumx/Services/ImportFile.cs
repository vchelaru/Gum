using System;
using System.IO;
using ToolsUtilities;

namespace ImportFromGumxPlugin.Services;

/// <summary>
/// How the import writes and deletes a file of the destination project. One that is read-only, in use or in the way, or a
/// full disk, is a returned reason naming the file rather than an exception, and leaves the file as it was.
/// </summary>
internal static class ImportFile
{
    /// <summary>Whether a failure concerns one file, so the import reports it and goes on.</summary>
    public static bool IsFileFailure(Exception exception) => exception is IOException or UnauthorizedAccessException;

    /// <summary>Unix replaces and deletes a read-only file in a writable folder, so the import asks this itself.</summary>
    public static bool IsReadOnly(string path) => File.Exists(path) && new FileInfo(path).IsReadOnly;

    public static string FirstLine(Exception exception) => exception.Message.Split('\n')[0].Trim();

    /// <param name="write">
    /// Writes the content to the path it is given: a temporary file with the same extension, moved over
    /// <paramref name="path"/> once complete, so a failed write leaves no partial file.
    /// </param>
    /// <returns>Null when the file has the content, or why it does not.</returns>
    public static string? TryWrite(string path, Action<string> write)
    {
        string directory = Path.GetDirectoryName(path)!;
        // The tool's file watch ignores names with ".tmp.".
        string temporary = Path.Combine(directory, ".gum.tmp." + Guid.NewGuid().ToString("N") + Path.GetExtension(path));
        try
        {
            Directory.CreateDirectory(directory);
            write(temporary);
            if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(File.ReadAllBytes(temporary)))
            {
                return null;
            }
            if (IsReadOnly(path))
            {
                return ReadOnlyReason(path);
            }
            MoveOver(temporary, path);
            return null;
        }
        catch (Exception exception) when (IsFileFailure(exception))
        {
            return IsReadOnly(path)
                ? ReadOnlyReason(path)
                : $"\"{Path.GetFileName(path)}\" could not be written ({FirstLine(exception).Replace(temporary, path)})";
        }
        finally
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception exception) when (IsFileFailure(exception))
            {
                // The write's own outcome is the one to report.
            }
        }
    }

    /// <returns>Null when the file is gone, or why it is not.</returns>
    public static string? TryDelete(string path)
    {
        if (IsReadOnly(path))
        {
            return ReadOnlyReason(path);
        }
        try
        {
            File.Delete(path);
            return null;
        }
        catch (Exception exception) when (IsFileFailure(exception))
        {
            return $"\"{Path.GetFileName(path)}\" could not be deleted ({FirstLine(exception)})";
        }
    }

    private static void MoveOver(string temporary, string path)
    {
        try
        {
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception exception) when (IsFileFailure(exception) && File.Exists(path))
        {
            // Windows moves nothing over a file another program has open, even one it lets others delete and write.
            FileManager.WriteBytesIfChanged(path, File.ReadAllBytes(temporary));
        }
    }

    private static string ReadOnlyReason(string path) => $"\"{Path.GetFileName(path)}\" is read-only, so it was left as it is";
}
