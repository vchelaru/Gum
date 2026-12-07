using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// #8957: <c>gumcli check --warn-missing-textures</c> reports a visible Sprite or NineSlice with no texture; plain
/// <c>check</c> does not, because assigning textures in code is a normal pattern.
/// </summary>
public class CheckMissingTextureTests : CheckHandWrittenFileHarness
{
    private string CreateProjectWithEmptySprite()
    {
        string project = CreateProject("MissingTexture");
        AddScreen(project, "MainScreen", null, DefaultState() + Instance("Icon", "Sprite"));
        return project;
    }

    [Fact]
    public void Check_VisibleSpriteWithNoTexture_ShouldReportNothingWithoutTheFlag()
    {
        CheckRun run = Check(CreateProjectWithEmptySprite());

        run.Entries.ShouldNotContain(e => e.Code == "GUM0050");
        run.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void Check_VisibleSpriteWithNoTexture_ShouldWarnWithTheFlag()
    {
        CheckRun run = Check(CreateProjectWithEmptySprite(), "--warn-missing-textures");

        CheckEntry entry = run.Entries.Single(e => e.Code == "GUM0050");
        entry.Element.ShouldBe("MainScreen");
        entry.Severity.ShouldBe("Warning");
        run.ExitCode.ShouldBe(0);
    }
}
