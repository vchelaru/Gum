using Gum.Commands;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Plugins.ProjectUpgrade;
using Gum.ProjectServices;
using Gum.ProjectServices.Upgrading;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests.Plugins;

/// <summary>Content > Upgrade Project to Version N (#9460).</summary>
public class ProjectUpgradeLogicTests
{
    private const string ProjectPath = "/Projects/Game.gumx";

    private readonly GumProjectSave _project = new GumProjectSave { FullFileName = ProjectPath, Version = 5 };
    private readonly Mock<IProjectState> _projectState = new();
    private readonly Mock<IProjectManager> _projectManager = new();
    private readonly Mock<IProjectUpgradeChecker> _checker = new();
    private readonly Mock<IProjectVersionUpgrader> _upgrader = new();
    private readonly Mock<IFileCommands> _fileCommands = new();
    private readonly Mock<IDialogService> _dialogService = new();
    private readonly Mock<IGuiCommands> _guiCommands = new();
    private readonly Mock<IFileSystemRevealService> _reveal = new();
    private readonly ProjectUpgradeLogic _logic;

    public ProjectUpgradeLogicTests()
    {
        _projectState.Setup(x => x.GumProjectSave).Returns(_project);
        _fileCommands.Setup(x => x.SaveUnsavedChangesBefore(It.IsAny<string>())).Returns(true);
        _checker.Setup(x => x.Check(_project, GumProjectSave.NativeVersion)).Returns(CreateReport());
        SetUpConfirmation(confirmed: true);
        _logic = new ProjectUpgradeLogic(_projectState.Object, _projectManager.Object, _checker.Object, _upgrader.Object,
            _fileCommands.Object, _dialogService.Object, _guiCommands.Object, _reveal.Object);
    }

    private static ProjectUpgradeReport CreateReport(params ProjectUpgradeWarning[] warnings) => new ProjectUpgradeReport(warnings, "");

    private void SetUpConfirmation(bool confirmed) =>
        _dialogService.Setup(x => x.Show(It.IsAny<ProjectUpgradeDialogViewModel>())).Returns(confirmed);

    private void VerifyNothingChanged()
    {
        _upgrader.Verify(x => x.Upgrade(It.IsAny<string>(), It.IsAny<int>()), Times.Never);
        _fileCommands.Verify(x => x.LoadProjectAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void CanUpgrade_OnlyForASavedProjectBelowTheNewestVersion()
    {
        _logic.CanUpgrade.ShouldBeTrue();

        _project.Version = GumProjectSave.NativeVersion;
        _logic.CanUpgrade.ShouldBeFalse();

        _project.Version = 5;
        _project.FullFileName = null;
        _logic.CanUpgrade.ShouldBeFalse();

        _projectState.Setup(x => x.GumProjectSave).Returns((GumProjectSave?)null);
        _logic.CanUpgrade.ShouldBeFalse();
    }

    [Fact]
    public async Task Upgrade_Confirmed_UpgradesTheFilesAndOpensTheProjectAgain()
    {
        await _logic.UpgradeCurrentProjectAsync();

        _upgrader.Verify(x => x.Upgrade(ProjectPath, GumProjectSave.NativeVersion), Times.Once);
        _fileCommands.Verify(x => x.LoadProjectAsync(ProjectPath), Times.Once);
    }

    [Fact]
    public async Task Upgrade_Canceled_ChangesNothing()
    {
        SetUpConfirmation(confirmed: false);

        await _logic.UpgradeCurrentProjectAsync();

        VerifyNothingChanged();
    }

    [Fact]
    public async Task Upgrade_UnsavedEditsNotSaved_StopsBeforeTheConfirmation()
    {
        _fileCommands.Setup(x => x.SaveUnsavedChangesBefore(It.IsAny<string>())).Returns(false);

        await _logic.UpgradeCurrentProjectAsync();

        _dialogService.Verify(x => x.Show(It.IsAny<ProjectUpgradeDialogViewModel>()), Times.Never);
        VerifyNothingChanged();
    }

    [Fact]
    public async Task Upgrade_AProjectThatLoadedWithErrors_IsRefused()
    {
        _projectManager.Setup(x => x.HaveErrorsOccurredLoadingProject).Returns(true);

        await _logic.UpgradeCurrentProjectAsync();

        _dialogService.Verify(x => x.ShowMessage(It.Is<string>(text => text.Contains("errors")), ProjectUpgradeLogic.CommandName, null), Times.Once);
        VerifyNothingChanged();
    }

    [Fact]
    public async Task Upgrade_Fails_ShowsTheReason_AndDoesNotReload()
    {
        _upgrader.Setup(x => x.Upgrade(ProjectPath, GumProjectSave.NativeVersion)).Returns("The disk is full.");

        await _logic.UpgradeCurrentProjectAsync();

        _dialogService.Verify(x => x.ShowMessage(It.Is<string>(text => text.Contains("not upgraded") && text.Contains("The disk is full.")),
            ProjectUpgradeLogic.CommandName, null), Times.Once);
        _fileCommands.Verify(x => x.LoadProjectAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Upgrade_ALongList_IsShortInTheDialog_AndCompleteInOutput_EvenWhenCanceled()
    {
        ProjectUpgradeWarning warning = new ProjectUpgradeWarning("These texts change", Enumerable.Range(1, 100).Select(i => $"Line{i}"));
        _checker.Setup(x => x.Check(_project, GumProjectSave.NativeVersion)).Returns(CreateReport(warning));
        ProjectUpgradeDialogViewModel? shown = null;
        _dialogService.Setup(x => x.Show(It.IsAny<ProjectUpgradeDialogViewModel>()))
            .Callback((ProjectUpgradeDialogViewModel dialog) => shown = dialog).Returns(false);

        await _logic.UpgradeCurrentProjectAsync();

        shown!.Warnings.ShouldHaveSingleItem().ShouldBe("These texts change: Line1, Line2, Line3, Line4, Line5 and 95 more");
        shown.HasFullListNote.ShouldBeTrue();
        _guiCommands.Verify(x => x.PrintOutput(It.Is<string>(text => text.EndsWith("Line100"))), Times.Once);
    }

    [Fact]
    public void Dialog_AlwaysSaysToBackUp_AndThatTeamAndGameNeedANewEnoughGum_AndLinksToTheDocs()
    {
        ProjectUpgradeDialogViewModel dialog = new ProjectUpgradeDialogViewModel("Game.gumx", 5, 12, CreateReport(), _reveal.Object);

        dialog.Requirements.ShouldContain("back up");
        dialog.Requirements.ShouldContain("team");
        dialog.Requirements.ShouldContain("version 12");
        dialog.HasWarnings.ShouldBeFalse();
        dialog.OpenDocsCommand.Execute(null);
        _reveal.Verify(x => x.OpenUrl(ImportVersionGate.UpgradeDocsUrl), Times.Once);
    }
}
