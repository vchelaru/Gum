using Gum.DataTypes;
using Gum.Managers;
using GumRuntime;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// A row naming a member wins over a composite row that also writes it, whatever the order, for every composite
/// (#8975): <see cref="ElementSaveExtensions.ExpandCompositeReferenceLine(string, ElementSave?, System.Collections.IEnumerable?)"/>
/// drops the composite's line for that member.
/// </summary>
public class CompositeSpecificRowWinsTests : IDisposable
{
    private readonly string _directory;
    private readonly GumProjectSave _project;

    public CompositeSpecificRowWinsTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "GumSpecificWins_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        StandardElementsManager.Self.Initialize();
        string projectPath = Path.Combine(_directory, "Project.gumx");
        new ProjectCreator().Create(projectPath);
        _project = new ProjectLoader().Load(projectPath).Project!;
        ObjectFinder.Self.GumProjectSave = _project;
    }

    public void Dispose()
    {
        ObjectFinder.Self.GumProjectSave = null;
        try { Directory.Delete(_directory, true); } catch { }
    }

    [Theory]
    [InlineData("Rectangle", "CornerRadius = Other.CornerRadius", "CustomRadiusTopLeft = 3", true)]
    [InlineData("Rectangle", "CornerRadius = Other.CornerRadius", "CustomRadiusTopLeft = 3", false)]
    [InlineData("NineSlice", "BorderScale = Other.BorderScale", "CustomBorderScaleLeft = 2", true)]
    [InlineData("NineSlice", "BorderScale = Other.BorderScale", "CustomBorderScaleLeft = 2", false)]
    [InlineData("NineSlice", "CustomFrameTextureCoordinateWidth = Other.CustomFrameTextureCoordinateWidth",
        "CustomFrameTextureCoordinateLeft = 4", true)]
    [InlineData("NineSlice", "CustomFrameTextureCoordinateWidth = Other.CustomFrameTextureCoordinateWidth",
        "CustomFrameTextureCoordinateLeft = 4", false)]
    public void ExpandCompositeReferenceLine_MemberRow_BeatsItsComposite_InEitherOrder(string standard, string compositeRow,
        string memberRow, bool memberFirst)
    {
        ElementSave owner = _project.StandardElements.Single(element => element.Name == standard);
        string[] rows = memberFirst ? new[] { memberRow, compositeRow } : new[] { compositeRow, memberRow };
        string member = memberRow.Substring(0, memberRow.IndexOf('=')).Trim();

        List<string> fromComposite = ElementSaveExtensions.ExpandCompositeReferenceLine(compositeRow, owner, rows).ToList();
        List<string> unfiltered = ElementSaveExtensions.ExpandCompositeReferenceLine(compositeRow, owner).ToList();

        unfiltered.ShouldContain(line => line.StartsWith(member + " ="), "the composite writes the member without the list");
        fromComposite.ShouldNotContain(line => line.StartsWith(member + " ="));
        fromComposite.Count.ShouldBe(unfiltered.Count - 1);
        ElementSaveExtensions.ExpandCompositeReferenceLine(memberRow, owner, rows).ShouldBe(new[] { memberRow });
    }
}
