using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.Managers;

namespace Gum.ProjectServices.Upgrading;

/// <inheritdoc/>
public class ProjectUpgradeChecker : IProjectUpgradeChecker
{
    /// <inheritdoc/>
    public ProjectUpgradeReport Check(GumProjectSave project, int version)
    {
        List<ProjectVersionEffect> crossed = ProjectVersionEffects.All
            .Where(pair => (int)pair.Key > project.Version && (int)pair.Key <= version)
            .OrderBy(pair => pair.Key)
            .Select(pair => pair.Value)
            .ToList();

        List<ProjectUpgradeWarning> warnings = new List<ProjectUpgradeWarning>();
        using (ObjectFinder.UseOnThisThread(new ObjectFinder { GumProjectSave = project }))
        {
            foreach (ProjectVersionEffect effect in crossed)
            {
                if (effect.FindWarnings != null)
                {
                    warnings.AddRange(effect.FindWarnings(project));
                }
            }
        }

        List<string> codeSubjects = crossed.Select(effect => effect.CodeSubject).Where(subject => subject.Length > 0).ToList();
        string uncheckedNote = codeSubjects.Count == 0
            ? ""
            : $"Gum can't check {string.Join(" or ", codeSubjects)} set in your game's code.";
        return new ProjectUpgradeReport(warnings, uncheckedNote);
    }
}
