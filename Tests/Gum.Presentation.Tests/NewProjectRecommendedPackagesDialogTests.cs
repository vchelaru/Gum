using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Gum.Dialogs;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using GumFormsPlugin.Services;
using GumFormsPlugin.ViewModels;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// The "Include recommended packages" checkbox of the New Project dialog (#7265): when it shows, what the command line
/// chains, what the request asks for, and how a failed add behaves (the restore failure panel).
/// </summary>
public class NewProjectRecommendedPackagesDialogTests
{
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "GumNewProjectPackageDialogTests");
    private static readonly string GameFolder = Path.Combine(Folder, "MyGame");
    private static readonly string Csproj = Path.Combine(GameFolder, "MyGame.csproj");

    private readonly Mock<INewProjectService> _service = new();
    private readonly Mock<IExistingCodeProjectDetector> _detector = new();
    private readonly Mock<IFormsFileService> _formsFileService = new();
    private readonly Mock<IProjectState> _projectState = new();
    private readonly List<string> _calls = new List<string>();
    // What creation was handed. The dialog also validates on a pool thread to refresh its checks, so the last recorded request is not
    // always the creation's; the resolved project given to CreateFilesAsync is.
    private readonly List<ResolvedNewProject> _created = new List<ResolvedNewProject>();
    private bool LastCreationAddsPackages => _created.Last().RecommendedPackages.Count > 0;
    private bool LastCreationLinksAddOns => _created.Last().LinkedAddOns.Count > 0;
    private readonly Queue<AddPackagesResult> _addResults = new Queue<AddPackagesResult>();
    private readonly Queue<RestoreResult> _restoreResults = new Queue<RestoreResult>();
    private IReadOnlyList<string> _resolvedPackages = new[] { "Gum.Shapes.MonoGame", "Gum.Expressions" };

    public NewProjectRecommendedPackagesDialogTests()
    {
        _formsFileService.Setup(x => x.DefaultThemeName).Returns("Standard");
        _formsFileService.Setup(x => x.GetAvailableThemes()).Returns(new List<string> { "Standard" });
        _formsFileService.Setup(x => x.GetThemeDirectory(It.IsAny<string>())).Returns("C:/nonexistent-theme/");
        _service.Setup(x => x.IsSourceLinkedAvailable).Returns(true);
        _service.Setup(x => x.Validate(It.IsAny<NewProjectRequest>())).Returns((NewProjectRequest request) =>
        {
            return new NewProjectValidation
            {
                Resolved = new ResolvedNewProject
                {
                    Name = "MyGame", CsprojPath = Csproj,
                    RecommendedPackages = request.IncludeRecommendedPackages && !request.SourceLinked ? _resolvedPackages : new string[0],
                    LinkedAddOns = request.IncludeRecommendedPackages && request.SourceLinked ? _resolvedPackages : new string[0]
                }
            };
        });
        _service.Setup(x => x.CreateFilesAsync(It.IsAny<ResolvedNewProject>(), It.IsAny<CancellationToken>()))
            .Returns((ResolvedNewProject resolved, CancellationToken _) =>
            {
                _calls.Add("files");
                lock (_created) { _created.Add(resolved); }
                return Task.FromResult(new NewProjectFilesResult
                {
                    Success = true,
                    GumProjectPath = Path.Combine(GameFolder, "Content", "GumProject", "GumProject.gumj"),
                    CsprojPath = Csproj
                });
            });
        _service.Setup(x => x.AddPackagesAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<Action<string>?>(), It.IsAny<CancellationToken>()))
            .Returns((string _, IReadOnlyList<string> packages, Action<string>? _, CancellationToken _) =>
            {
                _calls.Add("add " + string.Join(",", packages));
                return Task.FromResult(_addResults.Count > 0 ? _addResults.Dequeue() : AddOk());
            });
        _service.Setup(x => x.RestoreAsync(It.IsAny<string>(), It.IsAny<Action<string>?>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                _calls.Add("restore");
                return Task.FromResult(_restoreResults.Count > 0 ? _restoreResults.Dequeue() : new RestoreResult { Status = RestoreStatus.Succeeded, ExitCode = 0 });
            });
    }

    private static AddPackagesResult AddOk() => new AddPackagesResult { Status = RestoreStatus.Succeeded };

    private static AddPackagesResult AddFailed(string package) =>
        new AddPackagesResult { Status = RestoreStatus.Failed, FailedPackage = package, OutputTail = "error: could not write the project" };

    private NewProjectDialogViewModel Create(Action<NewProjectDialogViewModel>? configure = null)
    {
        NewProjectDialogViewModel viewModel = new NewProjectDialogViewModel(
            new ThemeSelectionViewModel(_formsFileService.Object, _projectState.Object),
            _service.Object, _detector.Object, new Mock<IDialogService>().Object, new Mock<INewProjectLocationSettings>().Object, runChecksInline: true)
        {
            ProjectName = "MyGame",
            Location = Folder,
            IsIncludeDemoScreenGum = false,
            GenerateCodeChoice = false,
        };
        configure?.Invoke(viewModel);
        // The checks refresh runs on the thread pool and writes view-model properties when it finishes; wait for it so
        // that write cannot race the test's reads (the property store is not thread-safe, so a read can come back empty).
        System.Threading.Tasks.Task latest;
        do
        {
            latest = viewModel.ChecksRefresh;
            latest.GetAwaiter().GetResult();
        }
        while (!ReferenceEquals(latest, viewModel.ChecksRefresh));
        return viewModel;
    }

    private static string Add(string package) => $"dotnet add \"{Csproj}\" package {package} --no-restore";

    #region Visibility and default

    [Fact]
    public void IncludeRecommendedPackages_DefaultsToChecked()
    {
        Create().IncludeRecommendedPackages.ShouldBeTrue();
    }

    [Fact]
    public void IsRecommendedPackagesVisible_OnlyWithACodeProject()
    {
        NewProjectDialogViewModel viewModel = Create();
        viewModel.IsRecommendedPackagesVisible.ShouldBeFalse();

        viewModel.IncludeCodeProject = true;
        viewModel.IsRecommendedPackagesVisible.ShouldBeTrue();

        viewModel.IncludeCodeProject = false;
        viewModel.IsRecommendedPackagesVisible.ShouldBeFalse();
    }

    [Fact]
    public void IsRecommendedPackagesVisible_RaisesWhenTheCodeProjectIsToggled()
    {
        NewProjectDialogViewModel viewModel = Create();
        System.Collections.Concurrent.ConcurrentQueue<string?> raised = new System.Collections.Concurrent.ConcurrentQueue<string?>();
        viewModel.PropertyChanged += (_, e) => raised.Enqueue(e.PropertyName);

        viewModel.IncludeCodeProject = true;

        raised.ShouldContain(nameof(NewProjectDialogViewModel.IsRecommendedPackagesVisible));
        raised.ShouldContain(nameof(NewProjectDialogViewModel.RecommendedPackagesChecked));
    }

    [Theory]
    [InlineData("monogame", true)]
    [InlineData("kni", true)]
    [InlineData("raylib", true)]
    [InlineData("stride", true)]
    [InlineData("silknet", true)]
    [InlineData("kniskia", false)]
    public void AddsRecommendedPackages_FollowsThePlatformsPackageTable(string platform, bool adds)
    {
        NewProjectDialogViewModel viewModel = Create(vm =>
        {
            vm.IncludeCodeProject = true;
            vm.PlatformName = platform;
        });

        viewModel.AddsRecommendedPackages.ShouldBe(adds);
        viewModel.IsRecommendedPackagesEnabled.ShouldBe(adds);
    }

    [Fact]
    public void AddsRecommendedPackages_StaysOn_WhenLinkingGumSource_AndTheNoteSaysWhatGetsLinked()
    {
        NewProjectDialogViewModel viewModel = Create(vm =>
        {
            vm.IncludeCodeProject = true;
            vm.SourceLinked = true;
        });

        viewModel.IsRecommendedPackagesEnabled.ShouldBeTrue();
        viewModel.RecommendedPackagesChecked.ShouldBeTrue();
        viewModel.RecommendedPackagesNote.ShouldBe(NewProjectDialogText.RecommendedPackagesNote);
        viewModel.CommandLine.ShouldNotContain(" package ");
    }

    [Fact]
    public void CommandLine_WhenLinkingGumSource_AddsAProjectReferencePerAddOn_FromTheCheckout()
    {
        string checkout = Path.Combine(Path.GetTempPath(), "GumCheckout");
        _service.Setup(x => x.FindGumSourceDirectory()).Returns(checkout);
        NewProjectDialogViewModel viewModel = Create(vm =>
        {
            vm.IncludeCodeProject = true;
            vm.SourceLinked = true;
        });

        viewModel.CommandLine.ShouldContain("--source-linked --no-restore");
        foreach (string package in RecommendedPackages.ForSourceLinked(HostPlatform.MonoGame))
        {
            string project = NewProjectDisplayPath.Normalize(Path.Combine(checkout, RecommendedPackages.GetSourceProject(package)));
            viewModel.CommandLine.ShouldContain($"dotnet add \"{Csproj}\" reference \"{project}\"");
        }
        viewModel.CommandLine.ShouldContain($"dotnet restore \"{Csproj}\"");
    }

    [Fact]
    public void RecommendedPackagesChecked_Setter_TogglesTheOption()
    {
        NewProjectDialogViewModel viewModel = Create(vm => vm.IncludeCodeProject = true);

        viewModel.RecommendedPackagesChecked = false;

        viewModel.IncludeRecommendedPackages.ShouldBeFalse();
    }

    [Theory]
    [InlineData("monogame")]
    [InlineData("raylib")]
    [InlineData("stride")]
    public void RecommendedPackagesNote_IsTheGeneralNote_NotAListOfPackages(string platform)
    {
        NewProjectDialogViewModel viewModel = Create(vm =>
        {
            vm.IncludeCodeProject = true;
            vm.PlatformName = platform;
        });

        viewModel.RecommendedPackagesNote.ShouldBe(NewProjectDialogText.RecommendedPackagesNote);
    }

    #endregion

    #region Command line

    [Fact]
    public void CommandLine_WithTheDefaults_ChainsTheAddsAndTheRestore()
    {
        NewProjectDialogViewModel viewModel = Create(vm =>
        {
            vm.IncludeCodeProject = true;
            vm.PlatformName = "monogame";
        });

        viewModel.CommandLine.ShouldBe(
            $"gumcli new \"{GameFolder}\" --platform monogame --no-restore"
            + $" && {Add("Gum.Shapes.MonoGame")} && {Add("KernSmith.MonoGameGum")} && {Add("Gum.MonoGame.ShadowDusk")} && {Add("Gum.Expressions")} && {Add("Gum.DesignTokens")}"
            + $" && dotnet restore \"{Csproj}\"");
    }

    [Fact]
    public void CommandLine_WithoutRestore_EndsAfterTheAdds()
    {
        NewProjectDialogViewModel viewModel = Create(vm =>
        {
            vm.IncludeCodeProject = true;
            vm.PlatformName = "stride";
            vm.RunRestore = false;
        });

        viewModel.CommandLine.ShouldBe($"gumcli new \"{GameFolder}\" --platform stride --no-restore && {Add("Gum.SkiaSharp.ShadowDusk")} && {Add("Gum.Expressions")} && {Add("Gum.DesignTokens")}");
    }

    [Fact]
    public void CommandLine_Unchecked_IsThePlainCommand()
    {
        NewProjectDialogViewModel viewModel = Create(vm =>
        {
            vm.IncludeCodeProject = true;
            vm.PlatformName = "raylib";
            vm.IncludeRecommendedPackages = false;
        });

        viewModel.CommandLine.ShouldBe($"gumcli new \"{GameFolder}\" --platform raylib");
    }

    [Fact]
    public void CommandLine_WithoutACodeProject_IgnoresThePackages()
    {
        NewProjectDialogViewModel viewModel = Create();

        viewModel.CommandLine.ShouldNotContain("dotnet");
    }

    [Fact]
    public void CommandLine_ChainsOnOneLine_WithoutANewline()
    {
        NewProjectDialogViewModel viewModel = Create(vm => vm.IncludeCodeProject = true);

        viewModel.CommandLine.ShouldNotContain("\n");
    }

    [Fact]
    public void CommandLine_TogglingTheCheckbox_UpdatesTheLine()
    {
        NewProjectDialogViewModel viewModel = Create(vm => vm.IncludeCodeProject = true);
        viewModel.CommandLine.ShouldContain("dotnet add");

        viewModel.IncludeRecommendedPackages = false;

        viewModel.CommandLine.ShouldNotContain("dotnet add");
    }

    #endregion

    #region Request and run
    [Fact]
    public async Task Run_WithSourceLinked_LinksTheAddOns_AndAddsNoPackage()
    {
        NewProjectDialogViewModel viewModel = Create(vm =>
        {
            vm.IncludeCodeProject = true;
            vm.SourceLinked = true;
        });

        await viewModel.RunCreationAsync();

        LastCreationLinksAddOns.ShouldBeTrue();
        LastCreationAddsPackages.ShouldBeFalse();
        _calls.ShouldNotContain(call => call.StartsWith("add "));
    }

    [Fact]
    public async Task Run_WithSourceLinkedAndTheBoxUnticked_LinksNothing()
    {
        NewProjectDialogViewModel viewModel = Create(vm =>
        {
            vm.IncludeCodeProject = true;
            vm.SourceLinked = true;
            vm.IncludeRecommendedPackages = false;
        });

        await viewModel.RunCreationAsync();

        LastCreationLinksAddOns.ShouldBeFalse();
    }

    [Fact]
    public async Task Run_ForKniSkia_RequestsNoPackages_AndCommandLineHasNoAdd()
    {
        NewProjectDialogViewModel viewModel = Create(vm =>
        {
            vm.IncludeCodeProject = true;
            vm.PlatformName = "kniskia";
        });

        viewModel.CommandLine.ShouldNotContain("dotnet add");
        await viewModel.RunCreationAsync();

        LastCreationAddsPackages.ShouldBeFalse();
    }

    [Fact]
    public void SourceLinkedThenBackToNuGet_KeepsTheBoxChecked_WithThePackageChainBack()
    {
        NewProjectDialogViewModel viewModel = Create(vm => vm.IncludeCodeProject = true);

        viewModel.SourceLinked = true;
        viewModel.RecommendedPackagesChecked.ShouldBeTrue();
        viewModel.SourceLinked = false;

        viewModel.RecommendedPackagesChecked.ShouldBeTrue();
        viewModel.CommandLine.ShouldContain("package KernSmith.MonoGameGum");
        viewModel.RecommendedPackagesNote.ShouldBe(NewProjectDialogText.RecommendedPackagesNote);
    }


    [Fact]
    public async Task SwitchingToKniSkiaAndBack_UnchecksThenReChecksTheBox_AndThePackagesReturn()
    {
        NewProjectDialogViewModel viewModel = Create(vm =>
        {
            vm.IncludeCodeProject = true;
            vm.PlatformName = "monogame";
        });
        viewModel.RecommendedPackagesChecked.ShouldBeTrue();

        viewModel.PlatformName = "kniskia";

        viewModel.RecommendedPackagesChecked.ShouldBeFalse();
        viewModel.IsRecommendedPackagesEnabled.ShouldBeFalse();
        viewModel.CommandLine.ShouldNotContain("dotnet add");
        await viewModel.RunCreationAsync();
        LastCreationAddsPackages.ShouldBeFalse();

        viewModel.PlatformName = "monogame";

        viewModel.RecommendedPackagesChecked.ShouldBeTrue();
        viewModel.IsRecommendedPackagesEnabled.ShouldBeTrue();
        viewModel.CommandLine.ShouldContain(Add("KernSmith.MonoGameGum"));
        _created.Clear();
        await viewModel.RunCreationAsync();
        LastCreationAddsPackages.ShouldBeTrue();
    }

    [Fact]
    public async Task Run_AsksTheServiceForThePackages_AddsThemAfterTheFiles_AndRestoresLast()
    {
        NewProjectDialogViewModel viewModel = Create(vm => vm.IncludeCodeProject = true);

        await viewModel.RunCreationAsync();

        LastCreationAddsPackages.ShouldBeTrue();
        _calls.ShouldBe(new[] { "files", "add Gum.Shapes.MonoGame,Gum.Expressions", "restore" });
        viewModel.IsCodeProjectCreated.ShouldBeTrue();
    }

    [Fact]
    public async Task Run_Unchecked_AsksForNoPackages_AndAddsNone()
    {
        _resolvedPackages = Array.Empty<string>();
        NewProjectDialogViewModel viewModel = Create(vm =>
        {
            vm.IncludeCodeProject = true;
            vm.IncludeRecommendedPackages = false;
        });

        await viewModel.RunCreationAsync();

        LastCreationAddsPackages.ShouldBeFalse();
        _calls.ShouldBe(new[] { "files", "restore" });
    }

    [Fact]
    public async Task Run_WhenAnAddFails_ShowsTheFailurePanel_NamesThePackage_AndSkipsTheRestore()
    {
        _addResults.Enqueue(AddFailed("Gum.Shapes.MonoGame"));
        NewProjectDialogViewModel viewModel = Create(vm => vm.IncludeCodeProject = true);

        await viewModel.RunCreationAsync();

        viewModel.IsRestoreFailed.ShouldBeTrue();
        viewModel.RestoreFailureHeading.ShouldBe(NewProjectDialogText.PackagesFailedHeading);
        viewModel.RestoreFailureText.ShouldContain("Gum.Shapes.MonoGame");
        viewModel.RestoreFailureText.ShouldContain("could not write the project");
        viewModel.IsCodeProjectCreated.ShouldBeFalse();
        _calls.ShouldBe(new[] { "files", "add Gum.Shapes.MonoGame,Gum.Expressions" });
    }

    [Fact]
    public async Task Retry_AfterAFailedAdd_AddsAgainThenRestoresAndFinishes()
    {
        _addResults.Enqueue(AddFailed("Gum.Shapes.MonoGame"));
        NewProjectDialogViewModel viewModel = Create(vm => vm.IncludeCodeProject = true);
        await viewModel.RunCreationAsync();

        viewModel.RetryRestoreCommand.Execute(null);
        for (int i = 0; i < 200 && !viewModel.IsCodeProjectCreated; i++)
        {
            await Task.Delay(10);
        }

        viewModel.IsRestoreFailed.ShouldBeFalse();
        viewModel.IsCodeProjectCreated.ShouldBeTrue();
        _calls.ShouldBe(new[]
        {
            "files", "add Gum.Shapes.MonoGame,Gum.Expressions", "add Gum.Shapes.MonoGame,Gum.Expressions", "restore"
        });
    }

    [Fact]
    public async Task Continue_AfterAFailedAdd_KeepsTheFilesAndFinishes()
    {
        _addResults.Enqueue(AddFailed("Gum.Expressions"));
        NewProjectDialogViewModel viewModel = Create(vm => vm.IncludeCodeProject = true);
        await viewModel.RunCreationAsync();

        viewModel.ContinueWithoutRestoreCommand.Execute(null);

        viewModel.IsCodeProjectCreated.ShouldBeTrue();
        viewModel.CreatedGumProjectPath.ShouldNotBeNull();
    }

    [Fact]
    public async Task Back_AfterAFailedAdd_ReturnsToTheEditableDialog()
    {
        _addResults.Enqueue(AddFailed("Gum.Expressions"));
        NewProjectDialogViewModel viewModel = Create(vm => vm.IncludeCodeProject = true);
        await viewModel.RunCreationAsync();

        viewModel.BackCommand.Execute(null);

        viewModel.IsRestoreFailed.ShouldBeFalse();
        viewModel.IsEditable.ShouldBeTrue();
    }

    [Fact]
    public async Task Run_WhenAnAddIsCanceled_ShowsTheFailurePanel()
    {
        _addResults.Enqueue(new AddPackagesResult { Status = RestoreStatus.Canceled, FailedPackage = "Gum.Expressions" });
        NewProjectDialogViewModel viewModel = Create(vm => vm.IncludeCodeProject = true);

        await viewModel.RunCreationAsync();

        viewModel.IsRestoreFailed.ShouldBeTrue();
        viewModel.RestoreFailureText.ShouldContain("canceled");
    }

    [Fact]
    public async Task Run_WithoutRestore_StillAddsThePackages_ThenFinishes()
    {
        NewProjectDialogViewModel viewModel = Create(vm =>
        {
            vm.IncludeCodeProject = true;
            vm.RunRestore = false;
        });

        await viewModel.RunCreationAsync();

        _calls.ShouldBe(new[] { "files", "add Gum.Shapes.MonoGame,Gum.Expressions" });
        viewModel.IsCodeProjectCreated.ShouldBeTrue();
    }

    #endregion
}
