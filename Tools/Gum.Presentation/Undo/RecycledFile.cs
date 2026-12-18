using System;
using System.IO;
using System.Linq;
using Gum.Managers;
using Gum.Logic.FileWatch;
using ToolsUtilities;

namespace Gum.Undo;

/// <summary>
/// A file an undoable edit moved to the recycle bin, kept as its bytes. Undo writes them back; redo recycles the
/// file again. Recorded by <see cref="Gum.Commands.IFileCommands.RecordRecyclesForUndo"/>.
/// </summary>
public class RecycledFile
{
    private readonly FilePath _file;
    private byte[] _contents;

    private RecycledFile(FilePath file, byte[] contents)
    {
        _file = file;
        _contents = contents;
    }

    /// <summary>The file's bytes, or null when there is no file to recycle.</summary>
    public static RecycledFile? Capture(FilePath file) =>
        file.Exists() ? new RecycledFile(file, File.ReadAllBytes(file.FullPath)) : null;

    /// <summary>
    /// Writes the bytes back. A file that exists again with other bytes is someone's newer file: it is left alone and
    /// Output says so.
    /// </summary>
    public void Restore(IFileWatchIgnoreList fileWatchIgnoreList, IOutputManager outputManager)
    {
        if (_file.Exists())
        {
            if (!File.ReadAllBytes(_file.FullPath).SequenceEqual(_contents))
            {
                outputManager.AddOutput($"Undo did not restore \"{_file.FullPath}\": a different file is there now.");
            }
            return;
        }

        fileWatchIgnoreList.IgnoreNextChangeUntil(_file);
        Directory.CreateDirectory(Path.GetDirectoryName(_file.FullPath)!);
        File.WriteAllBytes(_file.FullPath, _contents);
        fileWatchIgnoreList.RecordWrittenContent(_file, _contents);
    }

    /// <summary>Recycles the file again, keeping its current bytes for the next undo. Does nothing when it is gone.</summary>
    public void RecycleAgain(Action<FilePath> moveToRecycleBin)
    {
        RecycledFile? current = Capture(_file);
        if (current == null)
        {
            return;
        }
        _contents = current._contents;
        moveToRecycleBin(_file);
    }
}
