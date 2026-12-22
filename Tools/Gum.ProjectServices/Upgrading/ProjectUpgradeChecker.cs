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

        List<string> codeSubjects = crossed.Select(effect => effect.CodeSubject).Where(subject => subject.Length > 0).OrderBy(subject => subject).ToList();
        string uncheckedNote = codeSubjects.Count switch
        {
            0 => "",
            1 => $"Gum can't check {codeSubjects[0]} set in your game's code.",
            _ => $"Gum can't check {string.Join(", ", codeSubjects.SkipLast(1))} or {codeSubjects[^1]} set in your game's code.",
        };
        return new ProjectUpgradeReport(warnings, uncheckedNote);
    }
}
