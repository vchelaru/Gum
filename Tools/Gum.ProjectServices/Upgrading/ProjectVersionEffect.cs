using System;
using System.Collections.Generic;
using Gum.DataTypes;

namespace Gum.ProjectServices.Upgrading;

/// <summary>
/// What one project version changes in a game that already ran on the version before it: either a check that finds
/// the affected parts of a project, or the reason nothing changes.
/// </summary>
internal sealed class ProjectVersionEffect
{
    private ProjectVersionEffect(Func<GumProjectSave, IEnumerable<ProjectUpgradeWarning>>? findWarnings, string changesNothingBecause, string codeSubject)
    {
        FindWarnings = findWarnings;
        ChangesNothingBecause = changesNothingBecause;
        CodeSubject = codeSubject;
    }

    /// <summary>Returns the warnings for a project below this version, or null when nothing changes.</summary>
    public Func<GumProjectSave, IEnumerable<ProjectUpgradeWarning>>? FindWarnings { get; }

    /// <summary>Why a project looks and plays the same after this version, or empty when there is a check.</summary>
    public string ChangesNothingBecause { get; }

    /// <summary>What this version also affects when a game's code sets it, such as "text", or empty.</summary>
    public string CodeSubject { get; }

    /// <summary>A version whose effect on a project <paramref name="findWarnings"/> finds.</summary>
    public static ProjectVersionEffect Checked(Func<GumProjectSave, IEnumerable<ProjectUpgradeWarning>> findWarnings, string codeSubject = "") =>
        new ProjectVersionEffect(findWarnings, "", codeSubject);

    /// <summary>A version that changes nothing a game shows, because of <paramref name="reason"/>.</summary>
    public static ProjectVersionEffect ChangesNothing(string reason) => new ProjectVersionEffect(null, reason, "");
}
