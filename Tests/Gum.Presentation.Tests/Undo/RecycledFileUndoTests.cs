using System;
using System.Collections.Generic;
using System.IO;
using Gum.Commands;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Undo;
using Moq;
using Moq.AutoMock;
using Shouldly;
using ToolsUtilities;

namespace Gum.Presentation.Tests.Undo;

/// <summary>
/// A file moved to the recycle bin inside <see cref="IFileCommands.RecordRecyclesForUndo"/> is part of the edit's undo
/// step: undo writes its bytes back, redo recycles it again.
/// </summary>
public class RecycledFileUndoTests : BaseTestClass
{
    private readonly FileCommands _fileCommands;
    private readonly UndoManager _undoManager;
    private readonly List<string> _output = new List<string>();
    private readonly string _directory;
    private readonly Mock<IFileWatchIgnoreList> _fileWatchIgnoreList;

    public RecycledFileUndoTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "RecycledFileUndoTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);

        AutoMocker mocker = new AutoMocker();
        mocker.Use<Gum.ProjectServices.Editing.ICategoryVariablePropagator>(new Gum.ProjectServices.Editing.CategoryVariablePropagator());
        _undoManager = mocker.CreateInstance<UndoManager>();
        mocker.Use(new Lazy<IUndoManager>(() => _undoManager));
        mocker.GetMock<IRecycleBinService>()
            .Setup(x => x.MoveToRecycleBin(It.IsAny<FilePath>()))
            .Callback<FilePath>(file => File.Delete(file.FullPath));
        mocker.GetMock<IOutputManager>()
            .Setup(x => x.AddOutput(It.IsAny<string>()))
            .Callback<string>(_output.Add);
        _fileWatchIgnoreList = mocker.GetMock<IFileWatchIgnoreList>();
        _fileCommands = mocker.CreateInstance<FileCommands>();
    }

    public override void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
        base.Dispose();
    }

    private FilePath WriteFile(string name, string contents)
    {
        string path = Path.Combine(_directory, name);
        File.WriteAllText(path, contents);
        return new FilePath(path);
    }

    private void RecycleUndoably(FilePath file)
    {
        using UndoLock undoLock = _undoManager.RequestLock();
        using IDisposable recycles = _fileCommands.RecordRecyclesForUndo();
        _fileCommands.MoveToRecycleBin(file);
    }

    [Fact]
    public void Undo_WritesTheRecycledBytesBack_AndRedoRecyclesTheFileAgain()
    {
        FilePath file = WriteFile("Card.cs", "// my code");

        RecycleUndoably(file);
        File.Exists(file.FullPath).ShouldBeFalse();
        _undoManager.PerformUndo();

        File.ReadAllText(file.FullPath).ShouldBe("// my code");
        _undoManager.PerformRedo();
        File.Exists(file.FullPath).ShouldBeFalse();
        _undoManager.PerformUndo();
        File.ReadAllText(file.FullPath).ShouldBe("// my code");
    }

    [Fact]
    public void CollectRecycles_LeavesTheFilesItsFilterKeeps_AndCollectsTheRest()
    {
        FilePath kept = WriteFile("CardAnimations.ganx", "the user's animations");
        FilePath recycled = WriteFile("Card.gucx", "the add's file");
        List<ProjectUndoChange> changes = new List<ProjectUndoChange>();

        using (_fileCommands.CollectRecycles(changes, file => file == kept))
        {
            _fileCommands.MoveToRecycleBin(kept);
            _fileCommands.MoveToRecycleBin(recycled);
        }

        File.ReadAllText(kept.FullPath).ShouldBe("the user's animations");
        File.Exists(recycled.FullPath).ShouldBeFalse();
        changes.ShouldHaveSingleItem().Undo();
        File.ReadAllText(recycled.FullPath).ShouldBe("the add's file");
    }

    [Fact]
    public void Undo_TellsFileWatchToIgnoreTheFileItWrites()
    {
        FilePath file = WriteFile("Card.ganx", "animations");
        RecycleUndoably(file);

        _undoManager.PerformUndo();

        _fileWatchIgnoreList.Verify(x => x.IgnoreNextChangeUntil(file, null), Times.Once);
    }

    [Fact]
    public void Undo_LeavesAFileThatExistsAgainWithOtherBytes_AndSaysSoInOutput()
    {
        FilePath file = WriteFile("Card.codsj", "old settings");
        RecycleUndoably(file);
        File.WriteAllText(file.FullPath, "new settings");

        _undoManager.PerformUndo();

        File.ReadAllText(file.FullPath).ShouldBe("new settings");
        _output.ShouldHaveSingleItem().ShouldContain(file.FullPath);
    }

    [Fact]
    public void ARecycleOutsideTheScope_IsNoUndoStep()
    {
        FilePath file = WriteFile("Orphan.cs", "orphan");

        using (_undoManager.RequestLock())
        {
            _fileCommands.MoveToRecycleBin(file);
        }

        _undoManager.History.Actions.ShouldBeEmpty();
    }
}
