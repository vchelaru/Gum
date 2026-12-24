using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// <c>gumcli check</c> on JSON files whose text is valid but holds <c>null</c> where an object belongs (#9861).
/// </summary>
public class CheckJsonNullFileTests : CheckHandWrittenJsonFileHarness
{
    [Theory]
    [InlineData("Screens", "gusj", "ScreenReferences")]
    [InlineData("Components", "gucj", "ComponentReferences")]
    [InlineData("Standards", "gutj", "StandardElementReferences")]
    [InlineData("Behaviors", "behj", "BehaviorReferences")]
    public void Check_JsonFileHoldingNull_ShouldSayItHoldsNoObject(string folder, string extension, string referenceList)
    {
        string project = CreateJsonProject("NullFile");
        AddJsonElementFile(project, folder, extension, referenceList, "Holder", "null");

        CheckRun run = Check(project);

        run.ExitCode.ShouldBe(1);
        run.Entries.Where(entry => entry.Element == "Holder").ShouldHaveSingleItem().Message.ShouldContain("holds null");
    }

    [Theory]
    [InlineData("null", "holds null")]
    [InlineData("{\"Animations\":null}", "\"Animations\" is null")]
    [InlineData("{\"Animations\":[null]}", "\"Animations\" has a null entry")]
    [InlineData("{\"Animations\":[{\"Name\":\"Walk\",\"States\":[null]}]}", "\"States\" of animation \"Walk\" has a null entry")]
    public void Check_JsonAnimationFileWithNull_ShouldReportGum0042(string content, string expected)
    {
        string project = CreateJsonProject("NullAnimations");
        AddJsonComponent(project, "Holder", "Container", JDefault());
        WriteFile(project, "Components", "HolderAnimations.ganj", content);

        CheckRun run = Check(project);

        run.ExitCode.ShouldBe(1);
        run.Entries.Single(entry => entry.Code == "GUM0042").Message.ShouldContain(expected);
    }

    [Fact]
    public void Check_JsonBehaviorWithNullRequiredVariables_ShouldNameTheProperty()
    {
        string project = CreateJsonProject("NullRequiredVariables");
        AddJsonElementFile(project, "Behaviors", "behj", "BehaviorReferences", "Holder", "{\"Name\":\"Holder\",\"RequiredVariables\":null}");

        Check(project).Entries.Where(entry => entry.Element == "Holder").ShouldHaveSingleItem().Message.ShouldContain("\"RequiredVariables\" is null");
    }

    [Fact]
    public void Check_JsonProjectHoldingNull_ShouldExit2AndSayItHoldsNoObject()
    {
        string project = CreateJsonProject("NullProject");
        File.WriteAllText(project, "null");

        CheckRun run = Check(project);

        run.ExitCode.ShouldBe(2);
        run.StandardError.ShouldContain("holds null");
    }
}
