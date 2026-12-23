using ImportFromGumxPlugin.Services;
using Shouldly;
using System;
using System.IO;

namespace Gum.Presentation.Tests.Plugins.ImportFromGumxPlugin;

/// <summary>How the import writes one file of the project (#9529).</summary>
public class ImportFileTests : IDisposable
{
    private readonly string _root;
    private readonly string _file;

    public ImportFileTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "GumImportFileTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _file = Path.Combine(_root, "Card.gucx");
        File.WriteAllText(_file, "old");
    }

    public void Dispose()
    {
        File.SetAttributes(_file, FileAttributes.Normal);
        Directory.Delete(_root, recursive: true);
    }

    // Unix would replace and delete it, since only the folder has to be writable there.
    [Fact]
    public void ReadOnlyFile_IsNeitherReplacedNorDeleted_OnEveryOperatingSystem()
    {
        File.SetAttributes(_file, FileAttributes.ReadOnly);

        ImportFile.TryWrite(_file, path => File.WriteAllText(path, "new")).ShouldBe("\"Card.gucx\" is read-only, so it was left as it is");
        ImportFile.TryDelete(_file).ShouldBe("\"Card.gucx\" is read-only, so it was left as it is");

        File.ReadAllText(_file).ShouldBe("old");
        ImportFile.TryWrite(_file, path => File.WriteAllText(path, "old")).ShouldBeNull();
        Directory.GetFiles(_root).ShouldBe(new[] { _file });
    }

    // A full disk, for example.
    [Fact]
    public void TryWrite_ThatFailsPartway_KeepsTheOldFile()
    {
        string? failure = ImportFile.TryWrite(_file, path =>
        {
            File.WriteAllText(path, "ha");
            throw new IOException("No space left on device");
        });

        failure.ShouldBe("\"Card.gucx\" could not be written (No space left on device)");
        File.ReadAllText(_file).ShouldBe("old");
        Directory.GetFiles(_root).ShouldBe(new[] { _file });
    }

    // A virus scanner or a sync client opens files this way.
    [Fact]
    public void TryWrite_ReplacesAFileHeldByAProgramThatAllowsIt()
    {
        using (new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            ImportFile.TryWrite(_file, path => File.WriteAllText(path, "new")).ShouldBeNull();
        }

        File.ReadAllText(_file).ShouldBe("new");
        Directory.GetFiles(_root).ShouldBe(new[] { _file });
    }

    [Fact]
    public void TryWrite_NamesAFileHeldByAProgramThatDoesNotAllowIt()
    {
        // Only Windows locks a file against being replaced.
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string? failure;
        using (new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            failure = ImportFile.TryWrite(_file, path => File.WriteAllText(path, "new"));
        }

        failure.ShouldNotBeNull().ShouldStartWith("\"Card.gucx\" could not be written (");
        failure.ShouldContain(_file);
        File.ReadAllText(_file).ShouldBe("old");
        Directory.GetFiles(_root).ShouldBe(new[] { _file });
    }
}
