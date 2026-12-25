using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// <c>gumcli check</c> on <c>.ganx</c> files with an <c>xsi:nil</c> entry, the XML form of a JSON <c>null</c> (#9861).
/// </summary>
public class CheckXmlNilAnimationTests : CheckHandWrittenFileHarness
{
    private const string NilRoot = """<ElementAnimationsSave xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xsi:nil="true" />""";

    [Theory]
    [InlineData("""<AnimationSave xsi:nil="true" />""", "\"Animations\" has a null entry")]
    [InlineData("""<AnimationSave><Name>Walk</Name><States><AnimatedStateSave xsi:nil="true" /></States></AnimationSave>""", "\"States\" of animation \"Walk\"")]
    [InlineData("""<AnimationSave><Name>Walk</Name><Animations><AnimationReferenceSave xsi:nil="true" /></Animations></AnimationSave>""", "\"Animations\" of animation \"Walk\"")]
    [InlineData("""<AnimationSave><Name>Walk</Name><Events><NamedEventSave xsi:nil="true" /></Events></AnimationSave>""", "\"Events\" of animation \"Walk\"")]
    public void Check_NilEntry_ShouldReportGum0042(string animations, string expected) =>
        CheckAnimationFile(AnimationFile(animations)).Entries.Single(entry => entry.Code == "GUM0042").Message.ShouldContain(expected);

    [Fact]
    public void Check_NilRoot_ShouldReportGum0042() =>
        CheckAnimationFile(NilRoot).Entries.Single(entry => entry.Code == "GUM0042").Message.ShouldContain("holds null");

    [Theory]
    [InlineData("<States><AnimatedStateSave><Time>1</Time></AnimatedStateSave></States>", "names no state")]
    [InlineData("<Animations><AnimationReferenceSave><Time>1</Time></AnimationReferenceSave></Animations>", "names no animation")]
    [InlineData("<Events><NamedEventSave><Time>1</Time></NamedEventSave></Events>", "names no event")]
    public void Check_KeyframeWithoutAName_ShouldWarnGum0057(string keyframes, string expected)
    {
        CheckRun run = CheckAnimationFile(AnimationFile("<AnimationSave><Name>Walk</Name>" + keyframes + "</AnimationSave>"));

        CheckEntry warning = run.Entries.Single(entry => entry.Code == "GUM0057");
        warning.Message.ShouldContain("\"Walk\" keyframe at time 1 " + expected);
        warning.Severity.ShouldBe("Warning");
        run.ExitCode.ShouldBe(0);
    }

    private CheckRun CheckAnimationFile(string content)
    {
        string project = CreateProject("NilAnimations");
        AddComponent(project, "Holder", "Container", DefaultState());
        WriteFile(project, "Components", "HolderAnimations.ganx", content);
        return Check(project);
    }

    private static string AnimationFile(string animations) =>
        $"""<ElementAnimationsSave xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"><Animations>{animations}</Animations></ElementAnimationsSave>""";
}
