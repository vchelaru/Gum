using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.Harness;
using Gum.Dialogs;
using Gum.ProjectServices;
using Moq;
using Shouldly;

namespace Gum.Avalonia.Tests.NewProjectUi;

/// <summary>
/// The platform drop-down of the New Project dialog, driven with the arrow keys in the head's own window: what each of
/// the platforms shows, forces and enables, and that a create writes that platform's files.
/// </summary>
[Trait("Category", "NewProjectUi")]
public class NewProjectUiPlatformTests
{
    public static IEnumerable<object[]> Platforms() =>
        new[] { "monogame", "kni", "kniweb", "kniskia", "raylib", "stride", "silknet" }.Select(name => new object[] { name });

    private static string? ExpectedNote(string platform) => platform switch
    {
        "stride" => NewProjectUiText.StridePlatformNote,
        "kniskia" => NewProjectUiText.KniSkiaPlatformNote,
        "silknet" => NewProjectUiText.SilkNetPlatformNote,
        _ => null,
    };

    private static void StartCodeProject(NewProjectUiFixture fixture, string platform)
    {
        fixture.Dialog.TypeName("Game");
        fixture.Dialog.SetChecked(NewProjectUiText.CreateCodeProject, true);
        fixture.Dialog.ChoosePlatform(platform);
        fixture.Settle();
    }

    [AvaloniaFact]
    public void PlatformDropDown_ListsEveryPlatformInOrder_AndStartsOnMonoGame()
    {
        using NewProjectUiFixture fixture = new NewProjectUiFixture();
        fixture.Dialog.SetChecked(NewProjectUiText.CreateCodeProject, true);

        fixture.Dialog.PlatformBox.ItemCount.ShouldBe(8);
        fixture.ViewModel.Platforms.Select(option => option.Name).ShouldBe(new[] { "monogame", "kni", "kniweb", "kniskia", "raylib", "stride", "silknet", "brutal" });
        fixture.Dialog.PlatformBox.SelectedValue.ShouldBe("monogame");
        fixture.Dialog.PlatformBox.IsEffectivelyVisible.ShouldBeTrue();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Platforms))]
    public void SelectingAPlatform_UpdatesTheCommandLine_TheNote_AndTheLocalSourceBox(string platform)
    {
        using NewProjectUiFixture fixture = new NewProjectUiFixture();
        fixture.Service.IsSourceLinkedAvailable.ShouldBeTrue("these tests run inside a Gum checkout");
        StartCodeProject(fixture, platform);

        fixture.Dialog.OpenCommandLine().ShouldContain($"--platform {platform}");
        fixture.ViewModel.PlatformName.ShouldBe(platform);

        string? note = ExpectedNote(platform);
        if (note == null)
        {
            fixture.IsShownStartingWith("Runs on").ShouldBeFalse();
            fixture.ViewModel.PlatformNote.ShouldBeEmpty();
        }
        else
        {
            fixture.IsShown(note).ShouldBeTrue($"the {platform} note shows");
        }

        ToggleButton localSource = fixture.Dialog.ToggleLabeled(NewProjectUiText.UseLocalSource);
        localSource.IsChecked.ShouldBe(false);
        localSource.IsEffectivelyEnabled.ShouldBeTrue();
        fixture.Dialog.CommandLine.ShouldNotContain("--source-linked");
        // KNI with Skia has no stable package, so its project uses the preview one.
        fixture.Dialog.CommandLine.Contains("--preview").ShouldBe(platform == "kniskia");
        fixture.Dialog.OkButton.IsEffectivelyEnabled.ShouldBeTrue();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Platforms))]
    public void CreatingEachPlatform_WritesItsFiles_RunsTheRestoreOnTheCsproj_AndMatchesTheFoldersTheDialogShowed(string platform)
    {
        using NewProjectUiFixture fixture = new NewProjectUiFixture();
        List<string> restored = fixture.StandInRestore(NewProjectUiFixture.RestoreOk());
        StartCodeProject(fixture, platform);
        List<string> folders = new List<string>();
        List<string> mainFiles = new List<string>();
        fixture.FolderRows();
        NewProjectUiFixture.CollectLayout(fixture.ViewModel.FolderTree.Single(), folders, mainFiles);

        fixture.Dialog.ClickOk();

        string gameFolder = fixture.GameFolder("Game");
        string csproj = Path.Combine(gameFolder, "Game.csproj");
        restored.ShouldHaveSingleItem().ShouldBe(csproj);
        fixture.ViewModel.IsCodeProjectCreated.ShouldBeTrue();
        File.Exists(csproj).ShouldBeTrue();
        File.Exists(Path.Combine(gameFolder, "Program.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(gameFolder, "Game1.cs")).ShouldBe(platform is "monogame" or "kni" or "kniweb" or "kniskia");
        string gumProjectFile = (platform == "kniweb" ? "wwwroot/" : "") + "Content/GumProject/GumProject.gumj";
        Path.GetFullPath(fixture.ViewModel.CreatedGumProjectPath!).ShouldBe(Path.GetFullPath(Path.Combine(gameFolder, gumProjectFile)));
        File.Exists(fixture.ViewModel.CreatedGumProjectPath!).ShouldBeTrue();

        // The Folders tree promised exactly these.
        folders.ShouldNotBeEmpty();
        foreach (string folder in folders)
        {
            Directory.Exists(Path.Combine(gameFolder, folder)).ShouldBeTrue($"{folder} was shown for {platform}");
        }
        mainFiles.ShouldBe(new[] { gumProjectFile });
        string reference = File.ReadAllText(csproj);
        reference.ShouldContain("PackageReference", Case.Sensitive, "every platform uses the NuGet package");
        reference.Contains("Version=\"*-*\"").ShouldBe(platform == "kniskia", "only KNI with Skia has no stable package");
    }

    [AvaloniaFact]
    public void KniSkiaWithNoGumCheckout_StillAllowsOk_WithPreview()
    {
        Mock<INewProjectService> service = new Mock<INewProjectService>();
        service.Setup(x => x.IsSourceLinkedAvailable).Returns(false);
        service.Setup(x => x.Validate(It.IsAny<NewProjectRequest>())).Returns(new NewProjectValidation { Resolved = new ResolvedNewProject { Name = "Game" } });
        using NewProjectUiFixture fixture = new NewProjectUiFixture(service.Object);
        fixture.Dialog.SetChecked(NewProjectUiText.CreateCodeProject, true);

        fixture.Dialog.ToggleLabeled(NewProjectUiText.UseLocalSource).IsEffectivelyEnabled.ShouldBeFalse("no checkout, nothing to link");
        fixture.Dialog.ChoosePlatform("kniskia");
        fixture.Settle();

        fixture.Dialog.ToggleLabeled(NewProjectUiText.UseLocalSource).IsChecked.ShouldBe(false);
        fixture.Dialog.ToggleLabeled(NewProjectUiText.Preview).IsChecked.ShouldBe(true);
        fixture.IsShown(NewProjectUiText.NeedsLocalSource).ShouldBeFalse();
        fixture.IsShown(NewProjectUiText.KniSkiaPlatformNote).ShouldBeTrue();
        fixture.Dialog.OkButton.IsEffectivelyEnabled.ShouldBeTrue();

        fixture.Dialog.ChoosePlatform("kni");
        fixture.Settle();

        fixture.Dialog.OkButton.IsEffectivelyEnabled.ShouldBeTrue();
        fixture.Dialog.ToggleLabeled(NewProjectUiText.Stable).IsChecked.ShouldBe(true, "the preview fallback does not stay behind");
    }

    [AvaloniaFact]
    public void TickingLocalSource_SurvivesAVisitToKniSkia()
    {
        using NewProjectUiFixture fixture = new NewProjectUiFixture();
        fixture.Dialog.SetChecked(NewProjectUiText.CreateCodeProject, true);
        fixture.Dialog.SetChecked(NewProjectUiText.UseLocalSource, true);
        fixture.Dialog.OpenCommandLine().ShouldContain("--source-linked");

        fixture.Dialog.ChoosePlatform("kniskia");
        fixture.Dialog.ChoosePlatform("raylib");

        fixture.Dialog.ToggleLabeled(NewProjectUiText.UseLocalSource).IsChecked.ShouldBe(true, "the user's own tick is still there");
        fixture.Dialog.CommandLine.ShouldContain("--platform raylib");
        fixture.Dialog.CommandLine.ShouldContain("--source-linked");
    }

    [AvaloniaFact]
    public void PlatformNote_FollowsThePlatform_AndGoesWhenTheCodeProjectIsUnticked()
    {
        using NewProjectUiFixture fixture = new NewProjectUiFixture();
        StartCodeProject(fixture, "stride");
        fixture.IsShown(NewProjectUiText.StridePlatformNote).ShouldBeTrue();

        fixture.Dialog.ChoosePlatform("silknet");
        fixture.Settle();
        fixture.IsShown(NewProjectUiText.StridePlatformNote).ShouldBeFalse();
        fixture.IsShown(NewProjectUiText.SilkNetPlatformNote).ShouldBeTrue();

        fixture.Dialog.SetChecked(NewProjectUiText.CreateCodeProject, false);
        fixture.Settle();
        fixture.IsShown(NewProjectUiText.SilkNetPlatformNote).ShouldBeFalse("the platform choices are hidden with the code project");
        fixture.Dialog.PlatformBox.IsEffectivelyVisible.ShouldBeFalse();

        fixture.Dialog.SetChecked(NewProjectUiText.CreateCodeProject, true);
        fixture.Dialog.PlatformBox.SelectedValue.ShouldBe("silknet", "the platform is remembered");
        fixture.Settle();
        fixture.IsShown(NewProjectUiText.SilkNetPlatformNote).ShouldBeTrue();
    }
}
