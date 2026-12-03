using Shouldly;

namespace Gum.Cli.Tests;

public class ProjectArgumentHelpTests : BaseTestClass
{
    [Theory]
    [InlineData("check")]
    [InlineData("check-references")]
    [InlineData("codegen")]
    [InlineData("codegen-init")]
    [InlineData("describe")]
    [InlineData("diff-screenshots")]
    [InlineData("diff-standards")]
    [InlineData("edit")]
    [InlineData("fonts")]
    [InlineData("import-screen")]
    [InlineData("pack")]
    [InlineData("resave")]
    [InlineData("screenshot")]
    [InlineData("svg")]
    public void Help_ShouldNameBothProjectFormats(string command)
    {
        CliTestHelper result = CliTestHelper.Run(command, "--help");

        result.StandardOutput.ShouldContain("Path to the .gumj or .gumx project file.");
    }

    [Fact]
    public void PackHelp_ShouldPlaceDefaultOutputNextToProjectFile()
    {
        CliTestHelper result = CliTestHelper.Run("pack", "--help");

        result.StandardOutput.ShouldContain("next to the project file");
    }
}
