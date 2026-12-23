using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Plugins;
using Gum.Plugins.FontsPlugin;
using Gum.ProjectServices.FontGeneration;
using Gum.Services.Dialogs;
using Gum.Services.Fonts;
using Gum.ToolStates;
using Moq;
using Shouldly;
using ToolsUtilities;

namespace Gum.Presentation.Tests;

/// <summary>
/// Everything that clears or fills the FontCache folder runs one after another. The font generation is a fake
/// whose runs finish only when the test says so.
/// </summary>
public class FontCacheRebuildOrderTests
{
    // Only stops a hang; nothing here depends on how long anything takes.
    private static readonly TimeSpan HangLimit = TimeSpan.FromSeconds(30);

    private readonly List<string> _events = new List<string>();
    private readonly List<TaskCompletionSource<int>> _runs = new List<TaskCompletionSource<int>>();
    private readonly List<TaskCompletionSource> _started = new List<TaskCompletionSource>();
    private readonly Mock<IHeadlessFontGenerationService> _generation = new Mock<IHeadlessFontGenerationService>();
    private readonly Mock<IGuiCommands> _guiCommands = new Mock<IGuiCommands>();
    private readonly GumProjectSave _project = new GumProjectSave { FontGenerator = FontGeneratorType.BmFont };
    private readonly List<string> _clearedFolders = new List<string>();
    private GumProjectSave _openProject;
    private string _openDirectory = "/test/project/";
    private readonly FontsViewModel _viewModel = new FontsViewModel();
    private readonly FontManager _fontManager;
    private readonly FontsChangeLogic _logic;

    public FontCacheRebuildOrderTests()
    {
        _openProject = _project;
        for (int i = 0; i < 3; i++)
        {
            _runs.Add(new TaskCompletionSource<int>());
            _started.Add(new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        }

        int run = 0;
        _generation.Setup(service => service.CreateAllMissingFontFiles(_project, It.IsAny<string>(), It.IsAny<bool>()))
            .Returns(() =>
            {
                int index = run++;
                _events.Add($"make {_project.FontGenerator} {_project.FontRanges}");
                _started[index].SetResult();
                return _runs[index].Task;
            });
        Mock<IFileCommands> fileCommands = new Mock<IFileCommands>();
        fileCommands.Setup(files => files.ProjectDirectory).Returns(() => new FilePath(_openDirectory));
        fileCommands.Setup(files => files.ClearDirectoryContents(It.IsAny<FilePath>())).Callback<FilePath>(folder =>
        {
            _events.Add("clear");
            _clearedFolders.Add(folder.FullPath);
        });
        Mock<IProjectState> projectStateMock = new Mock<IProjectState>();
        projectStateMock.Setup(state => state.GumProjectSave).Returns(() => _openProject);
        IProjectState projectState = projectStateMock.Object;
        _fontManager = new FontManager(fileCommands.Object, projectState, _generation.Object);
        _logic = new FontsChangeLogic(_fontManager, Mock.Of<IDialogService>(), projectState, fileCommands.Object,
            Mock.Of<IWireframeCommands>(), _guiCommands.Object, Mock.Of<IPluginManager>());
        _viewModel.SetFrom(_project);
    }

    [Fact]
    public async Task RangeEdits_DuringARebuild_WaitForIt_AndOnlyTheLastOneRebuilds()
    {
        Task first = EditRanges("32-64");
        Task second = EditRanges("32-90");
        Task third = EditRanges("32-126");

        _events.ShouldBe(new[] { "clear", "make BmFont 32-64" });
        (second.IsCompleted, third.IsCompleted).ShouldBe((false, false));

        _runs[0].SetResult(1);
        await first.WaitAsync(HangLimit);
        await second.WaitAsync(HangLimit);
        await _started[1].Task.WaitAsync(HangLimit);
        _runs[1].SetResult(1);
        await third.WaitAsync(HangLimit);

        _events.ShouldBe(new[] { "clear", "make BmFont 32-64", "clear", "make BmFont 32-126" });
    }

    [Fact]
    public async Task GeneratorSwitchedBack_DuringARebuildThatFails_StillRebuildsWithTheLastChoice()
    {
        string ranges = _project.FontRanges;
        Task first = PickGenerator(FontGeneratorType.KernSmith);
        Task second = PickGenerator(FontGeneratorType.BmFont);

        _events.ShouldBe(new[] { "clear", $"make KernSmith {ranges}" });

        _runs[0].SetException(new InvalidOperationException("the generator failed"));
        await Should.ThrowAsync<InvalidOperationException>(first);
        await _started[1].Task.WaitAsync(HangLimit);
        _runs[1].SetResult(1);
        await second.WaitAsync(HangLimit);

        _events.ShouldBe(new[] { "clear", $"make KernSmith {ranges}", "clear", $"make BmFont {ranges}" });
    }

    [Fact]
    public async Task GeneratorChange_ReplacedByARangeEdit_StillRefreshesTheVariables()
    {
        Task first = EditRanges("32-64");
        Task generator = PickGenerator(FontGeneratorType.KernSmith);
        Task last = EditRanges("32-90");

        _runs[0].SetResult(1);
        await generator.WaitAsync(HangLimit);
        _runs[1].SetResult(1);
        await Task.WhenAll(first, last).WaitAsync(HangLimit);

        _events.ShouldBe(new[] { "clear", "make BmFont 32-64", "clear", "make KernSmith 32-90" });
        _guiCommands.Verify(gui => gui.RefreshVariables(true), Times.Once);
    }

    [Fact]
    public async Task WaitingRebuild_AfterAnotherProjectIsOpened_ClearsItsOwnCacheAndMakesNothing()
    {
        // Loading a project cannot tell that its fonts came from another generator, so they are cleared.
        Task running = PickGenerator(FontGeneratorType.KernSmith);
        Task waiting = PickGenerator(FontGeneratorType.BmFont);
        _openProject = new GumProjectSave();
        _openDirectory = "/test/other/";

        // Set up front, so a rebuild that should not start fails the test instead of hanging it.
        _runs[1].SetResult(1);
        _runs[0].SetResult(1);
        await Task.WhenAll(running, waiting).WaitAsync(HangLimit);

        _events.ShouldBe(new[] { "clear", $"make KernSmith {_project.FontRanges}", "clear" });
        string ownCache = new FilePath("/test/project/FontCache/").FullPath;
        _clearedFolders.ShouldBe(new[] { ownCache, ownCache });
    }

    [Fact]
    public async Task OtherFontWork_DuringARebuild_WaitsForIt()
    {
        string ranges = _project.FontRanges;
        TaskCompletionSource referencingStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        StateSave state = new StateSave();
        _generation.Setup(service => service.GenerateMissingFontsForReferencingElements(_project, state, It.IsAny<string>()))
            .Callback(() =>
            {
                _events.Add("referencing");
                referencingStarted.SetResult();
            });
        Task rebuild = PickGenerator(FontGeneratorType.KernSmith);

        Task<int> recreate = _fontManager.CreateAllMissingFontFiles(_project, forceRecreate: true);
        _fontManager.GenerateMissingFontsForReferencingElements(_project, state);
        Task clear = _fontManager.DeleteFontCacheFolderAfterRebuilds();

        _events.ShouldBe(new[] { "clear", $"make KernSmith {ranges}" });

        _runs[0].SetResult(1);
        await rebuild.WaitAsync(HangLimit);
        await _started[1].Task.WaitAsync(HangLimit);
        _runs[1].SetResult(5);
        (await recreate.WaitAsync(HangLimit)).ShouldBe(5);
        await referencingStarted.Task.WaitAsync(HangLimit);
        await clear.WaitAsync(HangLimit);

        _events.ShouldBe(new[] { "clear", $"make KernSmith {ranges}", $"make KernSmith {ranges}", "referencing", "clear" });
    }

    private Task EditRanges(string ranges)
    {
        _viewModel.DefaultEntry.Ranges = ranges;
        return _logic.HandlePropertyChanged(_viewModel, nameof(FontsViewModel.Entries));
    }

    private Task PickGenerator(FontGeneratorType generator)
    {
        _viewModel.FontGenerator = generator;
        return _logic.HandlePropertyChanged(_viewModel, nameof(FontsViewModel.FontGenerator));
    }
}
