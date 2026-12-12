using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// A derived component names its generated base as <c>global::</c> plus the base's own namespace, in whichever
/// half declares the base, so neither file needs a <c>using</c> for it (#9175).
/// </summary>
public class CodegenCustomCodeInheritanceTests : GeneratedGameFolderTestBase
{
    // InheritanceLocation: 0 = InCustomCode, 1 = InGeneratedCode.
    [Theory]
    [InlineData(0, "", "", "global::MyGame.Components.Cards.Card")]
    [InlineData(0, "Widgets", "", "global::Widgets.Card")]
    [InlineData(1, "Widgets", "", "global::Widgets.Card")]
    [InlineData(0, "", "none", "global::Card")]
    public void Codegen_DerivedComponentInAnotherFolder_DeclaresQualifiedBaseAndCompiles(
        int inheritanceLocation, string baseNamespace, string rootNamespace, string expectedBase)
    {
        string gumx = CreateGame(template: "forms", instantiationType: 0);
        SetCodeSetting(gumx, "InheritanceLocation", inheritanceLocation.ToString());
        if (rootNamespace == "none")
        {
            SetCodeSetting(gumx, "RootNamespace", "");
        }
        EditProject(gumx, project =>
        {
            AddComponent(project, "Cards/Card", "Container", ("Title", "Text"));
            AddComponent(project, "Other/BigCard", "Cards/Card");
        });
        if (baseNamespace != "")
        {
            SetElementNamespace(gumx, "Components/Cards/Card", baseNamespace);
        }

        CliTestHelper result = Codegen(gumx);

        result.ExitCode.ShouldBe(0, result.StandardError);
        Compile().ShouldBeEmpty();
        string declaringFile = inheritanceLocation == 0 ? "BigCard.cs" : "BigCard.Generated.cs";
        File.ReadAllText(Path.Combine(TempDirectory, "Components", "Other", declaringFile)).ShouldContain($"partial class BigCard : {expectedBase}");
    }
}
