using Gum.Avalonia.Plugins.Fonts;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Menus;
using Gum.Plugins;
using Gum.Plugins.FontsPlugin;
using Gum.ProjectServices.FontGeneration;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.Services.Fonts;
using Gum.SettingsWindow;
using Gum.ToolStates;
using Gum.Wireframe;
using Moq;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests;

/// <summary>The font settings are a page of the Settings window, not a tab behind Edit > Font Settings.</summary>
public class MainFontsPluginTests
{
    private readonly SettingsPageRegistry _registry;
    private readonly Mock<IProjectState> _projectState;
    private readonly MenuModel _menu;
    private readonly Mock<IFileCommands> _fileCommands;
    private readonly MainFontsPlugin _plugin;

    public MainFontsPluginTests()
    {
        _registry = new SettingsPageRegistry();
        _projectState = new Mock<IProjectState>();
        _menu = new MenuModel();

        _fileCommands = new Mock<IFileCommands>();
        Mock<IDispatcher> dispatcher = new Mock<IDispatcher>();
        dispatcher.Setup(x => x.Invoke(It.IsAny<Action>())).Callback<Action>(action => action());

        _plugin = new MainFontsPlugin(
            new FontManager(_fileCommands.Object, _projectState.Object, Mock.Of<IHeadlessFontGenerationService>()),
            Mock.Of<IWireframeCommands>(),
            dispatcher.Object,
            _projectState.Object,
            Mock.Of<IPluginManager>())
        {
            FileCommands = _fileCommands.Object,
            GuiCommands = Mock.Of<IGuiCommands>(),
            DialogService = Mock.Of<IDialogService>(),
            Menu = _menu,
            SettingsPageRegistry = _registry,
        };
        _plugin.StartUp();
    }

    [Fact]
    public void StartUp_RegistersAFontsPageInTheProjectSection()
    {
        SettingsPage page = _registry.Pages.ShouldHaveSingleItem();

        page.Id.ShouldBe(SettingsPageIds.Fonts);
        page.Title.ShouldBe("Fonts");
        page.Section.ShouldBe(SettingsSection.Project);
        page.Content.ShouldBeOfType<FontsViewModel>();
    }

    [Fact]
    public void ThePage_OffersItsSettingLabelsToTheSearch()
    {
        SettingsPage page = _registry.Pages.ShouldHaveSingleItem();

        page.Keywords.ShouldContain("Add Font Range");
        page.Keywords.ShouldContain("Font Generator");
        page.Keywords.ShouldContain("Use Font Character File");
    }

    [Fact]
    public void StartUp_AddsNoFontSettingsMenuItem()
    {
        _menu.GetItem("Edit").ShouldBeNull();
    }

    [Fact]
    public void ActivatingThePage_FillsTheViewModelFromTheLoadedProject()
    {
        _projectState.SetupGet(x => x.GumProjectSave).Returns(new GumProjectSave { FontSpacingHorizontal = 7 });
        _projectState.SetupGet(x => x.ProjectDirectory).Returns("C:/project/");
        SettingsPage page = _registry.Pages.Single();

        page.Activated!.Invoke();

        ((FontsViewModel)page.Content).FontSpacingHorizontal.ShouldBe(7);
    }

    [Theory]
    [InlineData("32-126")]
    // An edit on the page waits until every range is valid; a changed character file does not.
    [InlineData("50-40")]
    public void ChangedCharacterFile_RebuildsTheFontsOnce(string rangesOfAnotherFont)
    {
        string folder = Directory.CreateTempSubdirectory("GumFontsPlugin").FullName + Path.DirectorySeparatorChar;
        try
        {
            GumProjectSave project = new GumProjectSave { UseFontCharacterFile = true };
            project.FontRangeEntries.Add(new FontRangeEntry { FontFamily = "Roboto", Ranges = rangesOfAnotherFont });
            _projectState.SetupGet(x => x.GumProjectSave).Returns(project);
            _projectState.SetupGet(x => x.ProjectDirectory).Returns(folder);
            _fileCommands.SetupGet(x => x.ProjectDirectory).Returns(new FilePath(folder));
            _registry.Pages.Single().Activated!.Invoke();
            string characterFile = Path.Combine(folder, ".gumfcs");
            File.WriteAllText(characterFile, "AB");

            _plugin.CallReactToFileChanged(new FilePath(characterFile));

            project.FontRanges.ShouldBe("65-66");
            _fileCommands.Verify(x => x.ClearDirectoryContents(It.IsAny<FilePath>()), Times.Once);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void ActivatingThePage_WithNoProjectLoaded_ChangesNothing()
    {
        _projectState.SetupGet(x => x.GumProjectSave).Returns((GumProjectSave?)null);
        SettingsPage page = _registry.Pages.Single();

        Should.NotThrow(() => page.Activated!.Invoke());
    }
}
