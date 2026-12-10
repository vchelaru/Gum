using Gum.DataTypes;
using Gum.Managers;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>GUM0053: a token file the project lists that is missing, cannot be read, or has a broken token (#9018).</summary>
public class HeadlessErrorCheckerDesignTokenFileTests : BaseTestClass
{
    private readonly string _directory;
    private readonly GumProjectSave _project;
    private readonly HeadlessErrorChecker _sut = new HeadlessErrorChecker(new DefaultTypeResolver());

    public HeadlessErrorCheckerDesignTokenFileTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "GumTokenFileErrors_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _project = Project;
        _project.FullFileName = Path.Combine(_directory, "Project.gumx");
        _project.Version = GumProjectSave.NativeVersion;
        ObjectFinder.Self.GumProjectSave = _project;
    }

    public override void Dispose()
    {
        try { Directory.Delete(_directory, true); } catch { }
        base.Dispose();
    }

    private void List(string alias, string path, string? content)
    {
        if (content != null)
        {
            File.WriteAllText(Path.Combine(_directory, path), content);
        }
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = alias, Path = path });
    }

    private List<ErrorResult> TokenFileErrors() => _sut.GetProjectErrors(_project).Where(error => error.Code == "GUM0053").ToList();

    [Fact]
    public void AFileThatCannotBeParsed_ShouldBeReportedWithItsLine()
    {
        List("Design", "Design.tokens.json", "{\n  \"colors\": { \"primary\": { \"$value\": \"#2255ff\" }\n");

        ErrorResult error = TokenFileErrors().ShouldHaveSingleItem();

        error.ElementName.ShouldBe("Design.tokens.json");
        error.Message.ShouldStartWith("Design.tokens.json, line ");
        error.Severity.ShouldBe(ErrorSeverity.Warning);
        DesignTokenFileDetails details = error.Details.ShouldBeOfType<DesignTokenFileDetails>();
        details.Alias.ShouldBe("Design");
        details.Path.ShouldBe("Design.tokens.json");
        details.TokenPath.ShouldBeNull();
        details.Line.ShouldNotBeNull();
    }

    [Fact]
    public void AnAliasToATokenTheFileDoesNotHave_ShouldBeReportedOnThatToken()
    {
        List("Design", "Design.tokens.json", """
            {
              "colors": { "$type": "color", "primary": { "$value": "#2255ff" }, "accent": { "$value": "{colors.missing}" } }
            }
            """);

        ErrorResult error = TokenFileErrors().ShouldHaveSingleItem();

        error.Details.ShouldBeOfType<DesignTokenFileDetails>().TokenPath.ShouldBe("colors.accent");
        error.Message.ShouldBe("Design.tokens.json, colors.accent: accent points at colors.missing, which doesn't exist.");
        error.Message.ShouldStartWith("Design.tokens.json, colors.accent: ");
    }

    [Fact]
    public void AListedFileThatIsMissing_ShouldBeReported()
    {
        List("Design", "Design.tokens.json", null);

        TokenFileErrors().ShouldHaveSingleItem().Message.ShouldBe("Design.tokens.json was not found.");
    }

    [Fact]
    public void AGoodFile_AndAnUnlistedBrokenOne_ShouldReportNothing()
    {
        List("Design", "Design.tokens.json", """{ "colors": { "$type": "color", "primary": { "$value": "#2255ff" } } }""");
        File.WriteAllText(Path.Combine(_directory, "Other.tokens.json"), "{ broken");

        TokenFileErrors().ShouldBeEmpty();
    }
}
