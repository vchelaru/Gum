using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Gum.ProjectServices;
using Gum.ProjectServices.Upgrading;
using Gum.Services;
using Gum.Services.Dialogs;

namespace Gum.Plugins.ProjectUpgrade;

/// <summary>
/// The "Upgrade Project" confirmation: what the upgrade changes in this project, and what to do before it.
/// </summary>
public partial class ProjectUpgradeDialogViewModel : DialogViewModel
{
    private readonly IFileSystemRevealService _fileSystemRevealService;

    /// <summary>Creates the dialog for upgrading <paramref name="projectFileName"/> between two versions.</summary>
    public ProjectUpgradeDialogViewModel(string projectFileName, int oldVersion, int newVersion, ProjectUpgradeReport report,
        IFileSystemRevealService fileSystemRevealService)
    {
        _fileSystemRevealService = fileSystemRevealService;
        AffirmativeText = "Upgrade";
        NegativeText = "Cancel";

        Title = $"Upgrade Project to Version {newVersion}";
        Message = $"This upgrades {projectFileName} from version {oldVersion} to version {newVersion}.";
        Warnings = report.Warnings.Select(warning => warning.Text).ToList();
        FullListNote = report.Warnings.Any(warning => warning.IsShortened) ? "The Output tab has the full list." : "";
        FindingsHeading = report.Warnings.Count > 0
            ? "This upgrade affects your game:"
            : "Gum found nothing in this project that will look or play differently.";
        UncheckedNote = report.UncheckedNote;
        Requirements = "You can't undo this, so commit or back up the project first. " +
            $"Your team and your game need a Gum version that supports project version {newVersion}.";
    }

    /// <summary>The window title.</summary>
    public string Title { get; }

    /// <summary>Which project goes from which version to which.</summary>
    public string Message { get; }

    /// <summary>The line above <see cref="Warnings"/>, or the one that says there are none.</summary>
    public string FindingsHeading { get; }

    /// <summary>What changes in this project, one sentence each.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>Whether there is a warning to show.</summary>
    public bool HasWarnings => Warnings.Count > 0;

    /// <summary>Where to read the names <see cref="Warnings"/> leaves out, or empty when it has them all.</summary>
    public string FullListNote { get; }

    /// <summary>Whether <see cref="FullListNote"/> has text.</summary>
    public bool HasFullListNote => FullListNote.Length > 0;

    /// <summary>What Gum could not check, or empty.</summary>
    public string UncheckedNote { get; }

    /// <summary>Whether <see cref="UncheckedNote"/> has text.</summary>
    public bool HasUncheckedNote => UncheckedNote.Length > 0;

    /// <summary>What every upgrade needs: a backup, and a Gum version that reads the result.</summary>
    public string Requirements { get; }

    /// <summary>Opens the docs page that lists each version.</summary>
    [RelayCommand]
    private void OpenDocs() => _fileSystemRevealService.OpenUrl(ImportVersionGate.UpgradeDocsUrl);
}
