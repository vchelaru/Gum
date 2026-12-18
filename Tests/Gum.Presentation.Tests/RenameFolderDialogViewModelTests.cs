using Gum.Commands;
using Gum.DataTypes;
using Gum.Dialogs;
using Gum.Logic;
using Gum.Managers;
using Gum.Services;
using Gum.ToolStates;
using Gum.Undo;
using Moq;
using Shouldly;
using System;
using System.IO;
using ToolsUtilities;

namespace Gum.Presentation.Tests;

/// <summary>
/// Characterization (pinning) tests for RenameFolderDialogViewModel. Folder nodes are mocked as
/// ITreeNode, which carries the Text setter the rename needs, so these run without a real tree.
/// </summary>
public class RenameFolderDialogViewModelTests : BaseTestClass
{
    private readonly Mock<INameVerifier> _nameVerifier;
    private readonly Mock<IRenameLogic> _renameLogic;
    private readonly Mock<IGuiCommands> _guiCommands;
    private readonly Mock<IFileCommands> _fileCommands;
    private readonly Mock<IFileLocations> _fileLocations;
    private readonly Mock<IProjectState> _projectState;
    private RenameFolderDialogViewModel _sut;

    public RenameFolderDialogViewModelTests()
    {
        _nameVerifier = new Mock<INameVerifier>();
        _renameLogic = new Mock<IRenameLogic>();
        _guiCommands = new Mock<IGuiCommands>();
        _fileCommands = new Mock<IFileCommands>();
        _fileLocations = new Mock<IFileLocations>();
        _projectState = new Mock<IProjectState>();

        _sut = new RenameFolderDialogViewModel(
            _nameVerifier.Object,
            _renameLogic.Object,
            _guiCommands.Object,
            _fileLocations.Object,
            _fileCommands.Object,
            _projectState.Object,
            new PathCaseSensitivity(),
            new Mock<IUndoManager>().Object,
            new Mock<ISelectedState>().Object);
    }

    [Fact]
    public void FolderNode_WhenSet_ShouldPopulateValueWithCurrentFolderName()
    {
        Mock<ITreeNode> treeNode = new();
        treeNode.Setup(x => x.Text).Returns("MyFolder");

        _sut.FolderNode = treeNode.Object;

        _sut.Value.ShouldBe("MyFolder");
    }

    [Fact]
    public void FolderNode_WhenSetToNull_ShouldClearValue()
    {
        Mock<ITreeNode> treeNode = new();
        treeNode.Setup(x => x.Text).Returns("MyFolder");
        _sut.FolderNode = treeNode.Object;

        _sut.FolderNode = null;

        _sut.Value.ShouldBeNull();
    }

    // Pins the case-only-rename bug reported by a user whose project moved from Windows to
    // Linux: Windows' Directory.Exists is case-insensitive, so renaming a folder to a name that
    // differs only by case is misdiagnosed as "already exists" and the rename never happens -
    // even though the on-disk folder name is never actually corrected to match what the
    // .gumx / element names reference, which then breaks the project on a case-sensitive
    // filesystem (Linux/macOS). Uses a real temp directory so Directory.Exists is genuinely
    // exercised rather than trivially returning false for a mocked path.
    [Fact]
    public void OnAffirmative_WhenNewFolderNameDiffersOnlyByCase_ShouldRenameFolderOnDisk()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "GumRenameCaseTest_" + Guid.NewGuid());
        string screensFolder = Path.Combine(tempRoot, "Screens");
        string oldFolder = Path.Combine(screensFolder, "GameMenuScreens");
        Directory.CreateDirectory(oldFolder);

        try
        {
            GumProjectSave project = new() { FullFileName = Path.Combine(tempRoot, "Project.gumx") };

            Mock<ITreeNode> screensRoot = new();
            screensRoot.Setup(x => x.Text).Returns("Screens");
            screensRoot.Setup(x => x.Parent).Returns((ITreeNode?)null);

            Mock<ITreeNode> folderNode = new();
            folderNode.Setup(x => x.Text).Returns("GameMenuScreens");
            folderNode.Setup(x => x.Parent).Returns(screensRoot.Object);
            folderNode.Setup(x => x.GetFullFilePath()).Returns(new FilePath(oldFolder + "\\"));

            string? whyNotValid = null;
            _nameVerifier
                .Setup(x => x.IsFolderNameValid(It.IsAny<string?>(), out whyNotValid))
                .Returns(true);
            _projectState.Setup(x => x.GumProjectSave).Returns(project);
            _fileLocations.Setup(x => x.ScreensFolder).Returns(screensFolder + "\\");

            _sut.FolderNode = folderNode.Object;
            _sut.Value = "gamemenuscreens";

            _sut.OnAffirmative();

            _sut.Error.ShouldBeNull();
            _fileCommands.Verify(
                x => x.MoveDirectory(
                    It.Is<string>(s => s.Contains("GameMenuScreens")),
                    It.Is<string>(s => s.Contains("gamemenuscreens"))),
                Times.Once);
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    // Pins the FolderNode.Text update that keeps the tree label in sync immediately after rename,
    // without going through a full RefreshElementTreeView.
    [Fact]
    public void OnAffirmative_SetsFolderNodeTextToNewValue()
    {
        string screensFolder = "c:\\Project\\Screens\\";
        string oldFolderPath = screensFolder + "OldFolder\\";

        GumProjectSave project = new() { FullFileName = "c:\\Project\\Project.gumx" };

        Mock<ITreeNode> screensRoot = new();
        screensRoot.Setup(x => x.Text).Returns("Screens");
        screensRoot.Setup(x => x.Parent).Returns((ITreeNode?)null);

        Mock<ITreeNode> folderNode = new();
        folderNode.Setup(x => x.Text).Returns("OldFolder");
        folderNode.Setup(x => x.Parent).Returns(screensRoot.Object);
        folderNode.Setup(x => x.GetFullFilePath()).Returns(new FilePath(oldFolderPath));

        string? whyNotValid = null;
        _nameVerifier
            .Setup(x => x.IsFolderNameValid(It.IsAny<string?>(), out whyNotValid))
            .Returns(true);
        _projectState.Setup(x => x.GumProjectSave).Returns(project);
        _fileLocations.Setup(x => x.ScreensFolder).Returns(screensFolder);

        _sut.FolderNode = folderNode.Object;
        _sut.Value = "NewFolder";

        _sut.OnAffirmative();

        _sut.Error.ShouldBeNull();
        folderNode.VerifySet(x => x.Text = "NewFolder", Times.Once);
    }

    // Where the file system keeps Foo and foo apart, a case-only rename onto an existing foo is a
    // collision like any other. Returns early where no case-sensitive directory can be made.
    [Fact]
    public void OnAffirmative_WhenCaseOnlyDifferentFolderIsASeparateFolder_ShouldReportItExists()
    {
        string? tempRoot = CaseSensitiveTempDirectory.TryCreate();
        if (tempRoot == null)
        {
            return;
        }
        try
        {
            string screensFolder = Path.Combine(tempRoot, "Screens") + Path.DirectorySeparatorChar;
            Directory.CreateDirectory(screensFolder + "Foo");
            Directory.CreateDirectory(screensFolder + "foo");
            ScreenSave screen = new() { Name = "Foo/Title" };
            SetUpScreensFolderRename(tempRoot, screensFolder, "Foo", screen);

            _sut.Value = "foo";
            _sut.OnAffirmative();

            _sut.Error.ShouldBe("Folder foo already exists.");
            screen.Name.ShouldBe("Foo/Title");
            _fileCommands.Verify(x => x.MoveDirectory(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    // Where the file system keeps Foo and foo apart, renaming Foo leaves the elements in foo alone.
    [Fact]
    public void OnAffirmative_WhenACaseOnlyDifferentFolderExists_ShouldRenameOnlyTheRenamedFoldersElements()
    {
        string? tempRoot = CaseSensitiveTempDirectory.TryCreate();
        if (tempRoot == null)
        {
            return;
        }
        try
        {
            string screensFolder = Path.Combine(tempRoot, "Screens") + Path.DirectorySeparatorChar;
            Directory.CreateDirectory(screensFolder + "Foo");
            Directory.CreateDirectory(screensFolder + "foo");
            ScreenSave renamed = new() { Name = "Foo/Title" };
            ScreenSave untouched = new() { Name = "foo/Options" };
            SetUpScreensFolderRename(tempRoot, screensFolder, "Foo", renamed, untouched);

            _sut.Value = "Bar";
            _sut.OnAffirmative();

            _sut.Error.ShouldBeNull();
            renamed.Name.ShouldBe("Bar/Title");
            untouched.Name.ShouldBe("foo/Options");
        }
        finally
        {
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    private void SetUpScreensFolderRename(string projectFolder, string screensFolder, string folderName, params ScreenSave[] screens)
    {
        GumProjectSave project = new() { FullFileName = Path.Combine(projectFolder, "Project.gumx") };
        project.Screens.AddRange(screens);

        Mock<ITreeNode> screensRoot = new();
        screensRoot.Setup(x => x.Text).Returns("Screens");
        screensRoot.Setup(x => x.Parent).Returns((ITreeNode?)null);

        Mock<ITreeNode> folderNode = new();
        folderNode.SetupProperty(x => x.Text, folderName);
        folderNode.Setup(x => x.Parent).Returns(screensRoot.Object);
        folderNode.Setup(x => x.GetFullFilePath())
            .Returns(() => new FilePath(screensFolder + folderNode.Object.Text + Path.DirectorySeparatorChar));

        string? whyNotValid = null;
        _nameVerifier
            .Setup(x => x.IsFolderNameValid(It.IsAny<string?>(), out whyNotValid))
            .Returns(true);
        _projectState.Setup(x => x.GumProjectSave).Returns(project);
        _fileLocations.Setup(x => x.ScreensFolder).Returns(screensFolder);

        _sut.FolderNode = folderNode.Object;
    }
}
