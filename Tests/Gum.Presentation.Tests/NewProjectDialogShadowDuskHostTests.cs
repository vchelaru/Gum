using System;
using System.Collections.Generic;
using System.IO;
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
/// The New Project dialog with the recommended packages, against the real <see cref="NewProjectService"/> (only adding packages,
/// restoring and codegen are faked): every ShadowDusk package (#9367, #9366), Gum.Shapes, KernSmith and Gum.Expressions
/// (#9366) set themselves up, so the host calls none of them.
/// </summary>
public class NewProjectDialogShadowDuskHostTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "GumDialogShadowDusk_" + Guid.NewGuid().ToString("N"));

    public NewProjectDialogShadowDuskHostTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Theory]
    [InlineData("monogame", "Game1.cs", "Gum.MonoGame.ShadowDusk")]
    [InlineData("kni", "Game1.cs", "Gum.KNI.ShadowDusk")]
    [InlineData("raylib", "Program.cs", "Gum.raylib.ShadowDusk")]
    [InlineData("silknet", "Program.cs", "Gum.SkiaSharp.ShadowDusk")]
    public async Task Run_WithRecommendedPackages_AddsShadowDusk_AndCallsNoAddOnSetup(
        string platform, string hostFile, string shadowDuskPackage)
    {
        string checkout = GumSourceLocator.Find(AppContext.BaseDirectory) ?? throw new InvalidOperationException("Run from a Gum checkout.");
        string themes = Path.Combine(checkout, "Tools", "Gum.ProjectServices", "Templates", "FormsThemes");
        OkAdd add = new();
        Mock<IFormsFileService> formsFileService = new();
        formsFileService.Setup(x => x.DefaultThemeName).Returns("Standard");
        formsFileService.Setup(x => x.GetAvailableThemes()).Returns(new List<string> { "Standard" });
        NewProjectService service = new NewProjectService(
            new FormsThemeLocator(new[] { themes }), new OkRestore(), add, new[] { checkout }, new OkCodegen());
        NewProjectDialogViewModel viewModel = new NewProjectDialogViewModel(
            new ThemeSelectionViewModel(formsFileService.Object, new Mock<IProjectState>().Object),
            service, new Mock<IExistingCodeProjectDetector>().Object, new Mock<IDialogService>().Object,
            new Mock<INewProjectLocationSettings>().Object, runChecksInline: true)
        {
            ProjectName = "Game",
            Location = _folder,
            IncludeCodeProject = true,
            PlatformName = platform,
            IncludeRecommendedPackages = true,
            GenerateCodeChoice = false,
            RunRestore = false,
        };

        await viewModel.RunCreationAsync();

        viewModel.ErrorMessage.ShouldBe(string.Empty);
        string host = File.ReadAllText(Path.Combine(_folder, "Game", hostFile));
        // Every ShadowDusk package sets itself up (#9367, #9366), so adding it writes no call into the host.
        add.Added.ShouldContain(shadowDuskPackage);
        host.ShouldNotContain("UseShadowDusk");
        host.ShouldNotContain("UseShapes");
        host.ShouldNotContain("UseKernSmith");
        host.ShouldNotContain("UseExpressions");
    }

    private class OkRestore : IRestoreRunner
    {
        public Task<RestoreResult> RestoreAsync(string csprojPath, Action<string>? onOutputLine, CancellationToken cancellationToken) =>
            Task.FromResult(new RestoreResult { Status = RestoreStatus.Succeeded, ExitCode = 0 });
    }

    private class OkAdd : IPackageAddRunner
    {
        public List<string> Added { get; } = new List<string>();

        public Task<RestoreResult> AddAsync(string csprojPath, string packageId, Action<string>? onOutputLine, CancellationToken cancellationToken)
        {
            Added.Add(packageId);
            return Task.FromResult(new RestoreResult { Status = RestoreStatus.Succeeded, ExitCode = 0 });
        }
    }

    private class OkCodegen : Gum.ProjectServices.CodeGeneration.IHeadlessCodegenRunner
    {
        public int Run(string projectPath, IReadOnlyList<string>? elementNames, bool prune, TextWriter output, TextWriter error) => 0;
    }
}
