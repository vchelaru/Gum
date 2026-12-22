using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Upgrading;

/// <summary>What raising a project's version changes in how it looks or plays, for the user to read first.</summary>
public class ProjectUpgradeReport
{
    /// <summary>Creates a report.</summary>
    public ProjectUpgradeReport(IReadOnlyList<ProjectUpgradeWarning> warnings, string uncheckedNote)
    {
        Warnings = warnings;
        UncheckedNote = uncheckedNote;
    }

    /// <summary>One sentence for each change found, naming the elements and instances it affects.</summary>
    public IReadOnlyList<ProjectUpgradeWarning> Warnings { get; }

    /// <summary>What Gum cannot see from the project's files, or empty when the upgrade has no such change.</summary>
    public string UncheckedNote { get; }

    /// <summary>This report followed by <paramref name="later"/>, for a version raised in two steps.</summary>
    public ProjectUpgradeReport Append(ProjectUpgradeReport later) => new ProjectUpgradeReport(
        Warnings.Concat(later.Warnings).ToList(),
        string.Join(" ", new[] { UncheckedNote, later.UncheckedNote }.Where(note => note.Length > 0)));
}
