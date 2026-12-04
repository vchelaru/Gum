using Gum.DataTypes;
using Gum.DataTypes.Serialization.Json;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

public class ElementAnimationFilesTests : BaseTestClass
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ElementAnimationFilesTests_" + Guid.NewGuid().ToString("N"));

    public ElementAnimationFilesTests()
    {
        Project.FullFileName = Path.Combine(_directory, "Project.gumx").Replace('\\', '/');
        Project.Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences;
    }

    [Fact]
    public void UpdateReference_AddsProjectRelativePath_WhenElementHasAnimations()
    {
        ComponentSave popup = EditingTestProject.AddComponent(Project, "Menus/Popup");

        bool changed = ElementAnimationFiles.UpdateReference(popup, Project, hasAnimations: true);

        changed.ShouldBeTrue();
        popup.AnimationFiles.ShouldBe(new[] { "Components/Menus/PopupAnimations.ganx" });
        ElementAnimationFiles.UpdateReference(popup, Project, hasAnimations: true).ShouldBeFalse();
    }

    [Fact]
    public void UpdateReference_RemovesPath_WhenElementHasNoAnimations()
    {
        ComponentSave popup = EditingTestProject.AddComponent(Project, "Popup");
        ElementAnimationFiles.UpdateReference(popup, Project, hasAnimations: true);

        bool changed = ElementAnimationFiles.UpdateReference(popup, Project, hasAnimations: false);

        changed.ShouldBeTrue();
        popup.AnimationFiles.ShouldBeEmpty();
    }

    [Fact]
    public void UpdateReference_DoesNothing_ForProjectBelowExplicitReferenceVersion()
    {
        Project.Version = (int)GumProjectSave.GumxVersions.PolygonFillExpansion;
        ComponentSave popup = EditingTestProject.AddComponent(Project, "Popup");

        ElementAnimationFiles.UpdateReference(popup, Project, hasAnimations: true).ShouldBeFalse();

        popup.AnimationFiles.ShouldBeEmpty();
    }

    [Fact]
    public void RetargetReference_ReplacesTheOldNamesPathWithTheNewOne()
    {
        ComponentSave popup = EditingTestProject.AddComponent(Project, "Popup");
        popup.AnimationFiles.Add("Components/OldPopupAnimations.ganx");

        bool changed = ElementAnimationFiles.RetargetReference(popup, Project, "OldPopup");

        changed.ShouldBeTrue();
        popup.AnimationFiles.ShouldBe(new[] { "Components/PopupAnimations.ganx" });
    }

    [Fact]
    public void RetargetReference_LeavesAnElementWithoutTheOldPathAlone()
    {
        ComponentSave popup = EditingTestProject.AddComponent(Project, "Popup");

        ElementAnimationFiles.RetargetReference(popup, Project, "OldPopup").ShouldBeFalse();

        popup.AnimationFiles.ShouldBeEmpty();
    }

    [Fact]
    public void ListExistingSidecars_ListsASidecarOnDisk_ThatTheElementDoesNotList()
    {
        ComponentSave popup = EditingTestProject.AddComponent(Project, "Menus/Popup");
        ComponentSave plain = EditingTestProject.AddComponent(Project, "Plain");
        WriteSidecar("Components/Menus/PopupAnimations.ganx");

        IReadOnlyList<ElementSave> changed = ElementAnimationFiles.ListExistingSidecars(Project);

        changed.ShouldBe(new ElementSave[] { popup });
        popup.AnimationFiles.ShouldBe(new[] { "Components/Menus/PopupAnimations.ganx" });
        plain.AnimationFiles.ShouldBeEmpty();
        ElementAnimationFiles.ListExistingSidecars(Project).ShouldBeEmpty();
    }

    [Fact]
    public void ListExistingSidecars_DoesNothing_ForProjectBelowExplicitReferenceVersion()
    {
        Project.Version = (int)GumProjectSave.GumxVersions.PolygonFillExpansion;
        ComponentSave popup = EditingTestProject.AddComponent(Project, "Popup");
        WriteSidecar("Components/PopupAnimations.ganx");

        ElementAnimationFiles.ListExistingSidecars(Project).ShouldBeEmpty();

        popup.AnimationFiles.ShouldBeEmpty();
    }

    private void WriteSidecar(string relativePath)
    {
        string path = Path.Combine(_directory, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "<ElementAnimationsSave />");
    }

    [Fact]
    public void AnimationFiles_IsLeftOutOfJson_WhenEmpty()
    {
        string json = GumJsonFileSerializer.SerializeElement(new ComponentSave { Name = "Popup" });

        json.ShouldNotContain("AnimationFiles");
        GumJsonFileSerializer.DeserializeElement<ComponentSave>(json).AnimationFiles.ShouldBeEmpty();
    }

    [Fact]
    public void AnimationFiles_RoundTripsThroughJson()
    {
        ComponentSave popup = new ComponentSave { Name = "Popup" };
        popup.AnimationFiles.Add("Components/PopupAnimations.ganj");

        ComponentSave loaded = GumJsonFileSerializer.DeserializeElement<ComponentSave>(GumJsonFileSerializer.SerializeElement(popup));

        loaded.AnimationFiles.ShouldBe(new[] { "Components/PopupAnimations.ganj" });
    }

    [Fact]
    public void AnimationFiles_RoundTripsThroughXml()
    {
        Directory.CreateDirectory(_directory);
        string fileName = Path.Combine(_directory, "Popup.gucx");
        ComponentSave popup = new ComponentSave { Name = "Popup" };
        popup.AnimationFiles.Add("Components/PopupAnimations.ganx");

        popup.Save(fileName);
        ComponentSave loaded = ToolsUtilities.FileManager.XmlDeserialize<ComponentSave>(fileName);

        File.ReadAllText(fileName).ShouldContain("<AnimationFile>Components/PopupAnimations.ganx</AnimationFile>");
        loaded.AnimationFiles.ShouldBe(new[] { "Components/PopupAnimations.ganx" });
    }

    public override void Dispose()
    {
        base.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
