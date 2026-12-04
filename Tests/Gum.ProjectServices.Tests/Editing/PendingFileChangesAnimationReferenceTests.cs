using Gum.DataTypes;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

/// <summary>
/// <c>gumcli edit</c>'s rename and duplicate keep the element's <see cref="ElementSave.AnimationFiles"/> pointed at
/// its own sidecar (#7981). The list changes when the edit is recorded, so the project save that follows writes it.
/// </summary>
public class PendingFileChangesAnimationReferenceTests : BaseTestClass
{
    public PendingFileChangesAnimationReferenceTests()
    {
        Project.FullFileName = Path.Combine(Path.GetTempPath(), "PendingFileChangesAnimationReferenceTests", "Project.gumx").Replace('\\', '/');
        Project.Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences;
    }

    [Fact]
    public void ElementDuplicated_PointsTheCopyAtItsOwnSidecar()
    {
        ComponentSave card = new ComponentSave { Name = "Card" };
        card.AnimationFiles.Add("Components/CardAnimations.ganx");
        ComponentSave copy = ElementDuplication.CopyComponent(card, "CardCopy");
        PendingFileChanges changes = new PendingFileChanges(Project);

        changes.ElementDuplicated(card, copy);

        copy.AnimationFiles.ShouldBe(new[] { "Components/CardCopyAnimations.ganx" });
        card.AnimationFiles.ShouldBe(new[] { "Components/CardAnimations.ganx" });
    }

    [Fact]
    public void ElementRenamed_PointsTheElementAtItsNewSidecar()
    {
        ComponentSave card = new ComponentSave { Name = "Card" };
        card.AnimationFiles.Add("Components/CardAnimations.ganx");
        PendingFileChanges changes = new PendingFileChanges(Project);

        card.Name = "Panel";
        changes.ElementRenamed(card, "Card");
        card.Name = "Panel2";
        changes.ElementRenamed(card, "Panel");

        card.AnimationFiles.ShouldBe(new[] { "Components/Panel2Animations.ganx" });
    }
}
