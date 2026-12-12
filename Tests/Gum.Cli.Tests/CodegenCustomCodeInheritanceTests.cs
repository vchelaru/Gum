using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// With <c>InheritanceLocation</c> set to InCustomCode the custom file declares the base class, so it must
/// be able to name a base that lives in another namespace.
/// </summary>
public class CodegenCustomCodeInheritanceTests : GeneratedGameFolderTestBase
{
    [Fact]
    public void Codegen_InheritanceInCustomCode_BaseComponentInAnotherNamespace_Compiles()
    {
        string gumx = CreateGame(template: "forms", instantiationType: 0);
        SetCodeSetting(gumx, "InheritanceLocation", "0");
        EditProject(gumx, project =>
        {
            AddComponent(project, "Cards/Card", "Container", ("Title", "Text"));
            AddComponent(project, "Other/BigCard", "Cards/Card");
        });

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        File.ReadAllText(Path.Combine(TempDirectory, "Components", "Other", "BigCard.cs")).ShouldContain(": Card");
        Compile().ShouldBeEmpty();
    }
}
