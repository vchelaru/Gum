using System.Linq;
using System.Threading.Tasks;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Plugins;
using Gum.Plugins.FontsPlugin;
using Gum.Plugins.PropertiesWindowPlugin;
using Gum.Services.Fonts;
using Gum.ToolStates;
using Moq;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// What happens when something on the Fonts tab changes: the project is updated, the baked fonts are
/// made again when a range or the generator changed, and the project is saved and the canvas refreshed.
/// </summary>
public class FontsChangeLogicTests
{
    private readonly Mock<IFontManager> _fontManager = new();
    private readonly Mock<IProjectState> _projectState = new();
    private readonly Mock<IFileCommands> _fileCommands = new();
    private readonly Mock<IWireframeCommands> _wireframeCommands = new();
    private readonly Mock<IGuiCommands> _guiCommands = new();
    private readonly Mock<IPluginManager> _pluginManager = new();
    private readonly Mock<Gum.Services.Dialogs.IDialogService> _dialogService = new();
    private readonly FontsChangeLogic _logic;
    private readonly GumProjectSave _project = new GumProjectSave();

    public FontsChangeLogicTests()
    {
        _projectState.Setup(state => state.GumProjectSave).Returns(_project);
        _logic = new FontsChangeLogic(
            _fontManager.Object,
            _dialogService.Object,
            _projectState.Object,
            _fileCommands.Object,
            _wireframeCommands.Object,
            _guiCommands.Object,
            _pluginManager.Object);
    }

    [Fact]
    public async Task EntriesChanged_WithValidRanges_WritesThemToTheProject_RemakesTheFonts_AndSaves()
    {
        FontsViewModel viewModel = MakeViewModel();
        viewModel.AddEntry();
        viewModel.Entries[1].FontFamily = "Material Icons";
        viewModel.Entries[1].Ranges = "57344-63743";

        await _logic.HandlePropertyChanged(viewModel, nameof(FontsViewModel.Entries));

        _project.GetFontRanges("Material Icons").ShouldBe("57344-63743");
        _fontManager.Verify(fonts => fonts.RemakeAllFonts(_project), Times.Once);
        _wireframeCommands.Verify(wireframe => wireframe.Refresh(true, true), Times.Once);
        _fileCommands.Verify(files => files.TryAutoSaveProject(It.IsAny<bool>()), Times.Once);
        _pluginManager.Verify(plugins => plugins.ProjectPropertySet(nameof(FontsViewModel.Entries)), Times.Once);
    }

    [Fact]
    public async Task AChangedFontSetting_LogsItsOldAndNewValue()
    {
        using CapturedToolLog log = new CapturedToolLog();
        _project.FontGenerator = FontGeneratorType.BmFont;
        FontsViewModel viewModel = MakeViewModel();

        viewModel.FontGenerator = FontGeneratorType.KernSmith;
        await _logic.HandlePropertyChanged(viewModel, nameof(FontsViewModel.FontGenerator));

        log.Lines("project.setting").ShouldBe(new[] { "project.setting FontGenerator: \"BmFont\" -> \"KernSmith\" in (a project never saved)" });
    }

    [Fact]
    public async Task EntriesChanged_WithAnInvalidRange_DoesNotTouchTheFontCache()
    {
        FontsViewModel viewModel = MakeViewModel();
        // No spaces (so TryFixRange can't "fix" it) but start >= end, which GetIfIsValidRange rejects.
        viewModel.Entries[0].Ranges = "50-40";

        await _logic.HandlePropertyChanged(viewModel, nameof(FontsViewModel.Entries));

        _fontManager.Verify(fonts => fonts.RemakeAllFonts(It.IsAny<GumProjectSave?>()), Times.Never);
        viewModel.Entries[0].HasError.ShouldBeTrue();
    }

    [Fact]
    public async Task EntriesChanged_WithARangeThatOnlyHasSpaces_FixesItAndWaitsForTheChangeThatCausesAfterwards()
    {
        FontsViewModel viewModel = MakeViewModel();
        viewModel.Entries[0].Ranges = "32-126, 160-255";

        await _logic.HandlePropertyChanged(viewModel, nameof(FontsViewModel.Entries));

        viewModel.Entries[0].Ranges.ShouldBe("32-126,160-255");
        _fontManager.Verify(fonts => fonts.RemakeAllFonts(It.IsAny<GumProjectSave?>()), Times.Never);
    }

    [Fact]
    public async Task EntriesChanged_ARowWithNoFont_IsNotSavedAndDoesNotRemakeTheFonts()
    {
        FontsViewModel viewModel = MakeViewModel();
        viewModel.AddEntry();

        await _logic.HandlePropertyChanged(viewModel, nameof(FontsViewModel.Entries));

        _project.FontRangeEntries.Count.ShouldBe(1);
        _fontManager.Verify(fonts => fonts.RemakeAllFonts(It.IsAny<GumProjectSave?>()), Times.Never);
        _fileCommands.Verify(files => files.TryAutoSaveProject(It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public async Task UseFontCharacterFileTurnedOff_ResetsTheDefaultRow_AndReportsThePathCleared()
    {
        FontsViewModel viewModel = MakeViewModel();
        viewModel.UseFontCharacterFile = false;
        viewModel.Entries[0].Ranges = "65-90";

        FontsChangeResult result = await _logic.HandlePropertyChanged(viewModel, nameof(FontsViewModel.UseFontCharacterFile));

        result.FontCharacterFileChanged.ShouldBeTrue();
        result.FontCharacterFileAbsolute.ShouldBeNull();
        viewModel.Entries[0].Ranges.ShouldBe(BmfcSave.DefaultRanges);
    }

    [Fact]
    public async Task FontGeneratorChanged_ClearsTheFontCache_RemakesTheFonts_AndRefreshesTheVariables()
    {
        FontsViewModel viewModel = MakeViewModel();
        viewModel.FontGenerator = FontGeneratorType.KernSmith;

        await _logic.HandlePropertyChanged(viewModel, nameof(FontsViewModel.FontGenerator));

        _project.FontGenerator.ShouldBe(FontGeneratorType.KernSmith);
        _fontManager.Verify(fonts => fonts.RemakeAllFonts(_project), Times.Once);
        _guiCommands.Verify(gui => gui.RefreshVariables(true), Times.Once);
    }

    [Theory]
    // The canvas makes each font it shows again when it reloads, so a range edit reloads it even then.
    [InlineData(nameof(FontsViewModel.Entries), false, true)]
    [InlineData(nameof(FontsViewModel.Entries), true, false)]
    [InlineData(nameof(FontsViewModel.FontGenerator), false, false)]
    [InlineData(nameof(FontsViewModel.FontGenerator), true, false)]
    public async Task FontsNotRemade_ReloadsTheCanvasOnlyForARangeEditWhoseCacheCouldNotBeCleared(
        string propertyName, bool wasSkipped, bool expectedReload)
    {
        System.IO.IOException? clearError = wasSkipped ? null : new System.IO.IOException("a file is in use");
        _fontManager.Setup(fonts => fonts.RemakeAllFonts(_project)).ReturnsAsync(new FontRemakeResult(wasSkipped, clearError));
        FontsViewModel viewModel = MakeViewModel();
        viewModel.Entries[0].Ranges = "32-90";
        viewModel.FontGenerator = FontGeneratorType.KernSmith;

        await _logic.HandlePropertyChanged(viewModel, propertyName);

        _wireframeCommands.Verify(wireframe => wireframe.Refresh(true, expectedReload), Times.Once);
        bool refreshesVariables = propertyName == nameof(FontsViewModel.FontGenerator) && wasSkipped;
        _guiCommands.Verify(gui => gui.RefreshVariables(true), refreshesVariables ? Times.Once() : Times.Never());
    }

    [Fact]
    public async Task SpacingChanged_WritesItToTheProject_AndSavesWithoutRemakingTheFonts()
    {
        FontsViewModel viewModel = MakeViewModel();
        viewModel.FontSpacingVertical = 5;

        await _logic.HandlePropertyChanged(viewModel, nameof(FontsViewModel.FontSpacingVertical));

        _project.FontSpacingVertical.ShouldBe(5);
        _fileCommands.Verify(files => files.TryAutoSaveProject(It.IsAny<bool>()), Times.Once);
        _fontManager.Verify(fonts => fonts.RemakeAllFonts(It.IsAny<GumProjectSave?>()), Times.Never);
    }

    [Theory]
    [InlineData(nameof(FontsViewModel.AvailableFonts))]
    [InlineData(nameof(FontsViewModel.IsFontRangesReadOnly))]
    public async Task ViewOnlyProperties_ChangeNothing(string propertyName)
    {
        FontsViewModel viewModel = MakeViewModel();

        await _logic.HandlePropertyChanged(viewModel, propertyName);

        _fileCommands.Verify(files => files.TryAutoSaveProject(It.IsAny<bool>()), Times.Never);
        _pluginManager.Verify(plugins => plugins.ProjectPropertySet(It.IsAny<string>()), Times.Never);
    }

    [Theory]
    [InlineData(Gum.Services.Dialogs.MessageDialogResult.Affirmative, 1)]
    [InlineData(Gum.Services.Dialogs.MessageDialogResult.Negative, 0)]
    public async Task PackFontsIntoSharedAtlasChanged_AsksWhetherToClearTheCache_ThenRegeneratesEveryFont(
        Gum.Services.Dialogs.MessageDialogResult answer, int expectedDeletes)
    {
        _dialogService.Setup(dialogs => dialogs.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<Gum.Services.Dialogs.MessageDialogStyle?>()))
            .Returns(answer);
        FontsViewModel viewModel = MakeViewModel();
        viewModel.PackFontsIntoSharedAtlas = true;

        await _logic.HandlePropertyChanged(viewModel, nameof(FontsViewModel.PackFontsIntoSharedAtlas));

        _project.PackFontsIntoSharedAtlas.ShouldBeTrue();
        _dialogService.Verify(dialogs => dialogs.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<Gum.Services.Dialogs.MessageDialogStyle?>()), Times.Once);
        _fontManager.Verify(fonts => fonts.RemakeAllFonts(_project), Times.Exactly(expectedDeletes));
        _fontManager.Verify(fonts => fonts.CreateAllMissingFontFiles(_project, true), Times.Exactly(1 - expectedDeletes));
        _wireframeCommands.Verify(wireframe => wireframe.Refresh(true, true), Times.Once);
        _fileCommands.Verify(files => files.TryAutoSaveProject(It.IsAny<bool>()), Times.Once);
    }

    [Fact]
    public async Task FontGeneratorChanged_ReloadsTheRows_SoTheSharedAtlasRowFollowsTheGenerator()
    {
        FontsViewModel viewModel = MakeViewModel();
        int reloads = 0;
        viewModel.Reloaded += () => reloads++;
        viewModel.FontGenerator = FontGeneratorType.KernSmith;

        await _logic.HandlePropertyChanged(viewModel, nameof(FontsViewModel.FontGenerator));

        reloads.ShouldBe(1);
    }

    [Fact]
    public async Task FontGeneratorChanged_ReloadsTheRows_BeforeTheFontsAreMade()
    {
        TaskCompletionSource<FontRemakeResult> making = new TaskCompletionSource<FontRemakeResult>();
        _fontManager.Setup(fonts => fonts.RemakeAllFonts(_project)).Returns(making.Task);
        _project.FontGenerator = FontGeneratorType.BmFont;
        FontsViewModel viewModel = MakeViewModel();
        int reloads = 0;
        viewModel.Reloaded += () => reloads++;
        viewModel.FontGenerator = FontGeneratorType.KernSmith;

        Task change = _logic.HandlePropertyChanged(viewModel, nameof(FontsViewModel.FontGenerator));

        change.IsCompleted.ShouldBeFalse();
        reloads.ShouldBe(1);
        making.SetResult(default);
        await change;
    }

    [Fact]
    public async Task UseFontOversamplingChanged_LogsAndSavesIt_WithoutRemakingTheFonts()
    {
        using CapturedToolLog log = new CapturedToolLog();
        FontsViewModel viewModel = MakeViewModel();
        viewModel.UseFontOversampling = true;

        await _logic.HandlePropertyChanged(viewModel, nameof(FontsViewModel.UseFontOversampling));

        _project.UseFontOversampling.ShouldBeTrue();
        log.Lines("project.setting").ShouldBe(new[] { "project.setting UseFontOversampling: False -> True in (a project never saved)" });
        _fileCommands.Verify(files => files.TryAutoSaveProject(It.IsAny<bool>()), Times.Once);
        _wireframeCommands.Verify(wireframe => wireframe.Refresh(true, false), Times.Once);
        _fontManager.Verify(fonts => fonts.RemakeAllFonts(It.IsAny<GumProjectSave?>()), Times.Never);
        _fontManager.Verify(fonts => fonts.CreateAllMissingFontFiles(It.IsAny<GumProjectSave>(), It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public async Task ThePages_NeverWriteBackEachOthersOldValues()
    {
        FontsViewModel fonts = MakeViewModel();
        ProjectPropertiesViewModel properties = new ProjectPropertiesViewModel();
        properties.SetFrom(_project);

        fonts.UseFontOversampling = true;
        await _logic.HandlePropertyChanged(fonts, nameof(FontsViewModel.UseFontOversampling));
        properties.RestrictToUnitValues = !_project.RestrictToUnitValues;
        properties.SnapLayoutToWholePixels = true;
        properties.ApplyToModelObjects();
        bool restrict = _project.RestrictToUnitValues;
        fonts.FontSpacingVertical = 5;
        await _logic.HandlePropertyChanged(fonts, nameof(FontsViewModel.FontSpacingVertical));

        (_project.UseFontOversampling, _project.SnapLayoutToWholePixels, _project.FontSpacingVertical).ShouldBe((true, true, 5));
        _project.RestrictToUnitValues.ShouldBe(restrict);
    }

    private FontsViewModel MakeViewModel()
    {
        FontsViewModel viewModel = new FontsViewModel();
        viewModel.SetFrom(_project);
        return viewModel;
    }
}
