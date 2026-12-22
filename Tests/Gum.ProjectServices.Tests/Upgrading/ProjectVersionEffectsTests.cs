using Gum.DataTypes;
using Gum.ProjectServices.Upgrading;
using Shouldly;

namespace Gum.ProjectServices.Tests.Upgrading;

public class ProjectVersionEffectsTests
{
    [Fact]
    public void All_EveryVersion_HasEitherACheckOrTheReasonItChangesNothing()
    {
        foreach (GumProjectSave.GumxVersions version in Enum.GetValues<GumProjectSave.GumxVersions>())
        {
            ProjectVersionEffects.All.TryGetValue(version, out ProjectVersionEffect? effect).ShouldBeTrue(
                $"{version} needs an entry in ProjectVersionEffects: a check that finds what it changes in a project, or the reason nothing changes.");

            bool hasCheck = effect!.FindWarnings != null;
            bool hasReason = effect.ChangesNothingBecause.Length > 0;
            (hasCheck ^ hasReason).ShouldBeTrue($"{version} must have a check or a reason, and not both.");
        }
    }
}
