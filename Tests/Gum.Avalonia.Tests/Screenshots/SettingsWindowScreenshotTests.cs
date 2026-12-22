using Avalonia;
using Avalonia.Controls;
using System;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CodeOutputPlugin;
using Gum.Avalonia.Settings;
using Gum.ProjectServices.CodeGeneration;
using System.Linq;
using System.Reflection;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.SettingsWindow;
using Gum.DataTypes;
using WpfDataUi.DataTypes;
using Gum.Dialogs;
using Gum.Managers;
using Gum.Plugins;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Moq;
using ToolsUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// Every page of the Settings window over a loaded project, at every zoom level, for a PR's images
/// (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter SettingsWindowScreenshotTests</c>). The window is new,
/// so there is no "before"; the pages it replaces are the Project Properties, Font Settings, Hotkeys and
/// Code tabs and the Theming and Manage Plugins dialogs.
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class SettingsWindowScreenshotTests
{
    private static readonly (string PageId, string Name)[] Pages =
    {
        (SettingsPageIds.General, "general"),
        (SettingsPageIds.Appearance, "appearance"),
        (SettingsPageIds.KeyboardShortcuts, "keyboard-shortcuts"),
        (SettingsPageIds.Plugins, "plugins"),
        (SettingsPageIds.ProjectRendering, "project-rendering"),
        (SettingsPageIds.Canvas, "project-canvas"),
        (SettingsPageIds.Fonts, "project-fonts"),
        (SettingsPageIds.Localization, "project-localization"),
        (SettingsPageIds.CodeGeneration, "project-code-generation"),
    };

    [Fact]
    public void EveryPage_Dark() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        SettingsDialogViewModel viewModel = SettingsWithMadeUpPluginFolder();
        using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, ThemeVariant.Dark);

        // A made-up folder, because the General page shows the settings folder and an image may name no real user.
        string? originalFolder = FileManager.UserApplicationDataFolderOverride;
        FileManager.UserApplicationDataFolderOverride = @"C:\Users\someone\AppData\Roaming\Gum";
        try
        {
            foreach ((string pageId, string name) in Pages)
            {
                viewModel.SelectPage(pageId);
                PrScreenshot.SaveWindowAtZoomLevels(window.Window, $"settings-{name}");
            }
        }
        finally
        {
            FileManager.UserApplicationDataFolderOverride = originalFolder;
        }
    });

    // The real plugins, found in a made-up folder, because the Plugins page shows where they were looked for.
    private static SettingsDialogViewModel SettingsWithMadeUpPluginFolder()
    {
        IServiceProvider services = TestAppBuilder.Services;
        IPluginManager realPlugins = services.GetRequiredService<IPluginManager>();
        Mock<IPluginManager> plugins = new Mock<IPluginManager>();
        plugins.Setup(x => x.GetAllPluginSummaries()).Returns(realPlugins.GetAllPluginSummaries());
        plugins.Setup(x => x.GetPluginScanReport())
            .Returns(realPlugins.GetPluginScanReport()! with { FolderPath = @"C:\Gum\Plugins", ExecutablePath = @"C:\Gum\Gum.exe" });
        return new SettingsDialogViewModel(
            services.GetRequiredService<ISettingsPageRegistry>(),
            services.GetRequiredService<IProjectState>(),
            services.GetRequiredService<GeneralSettingsViewModel>(),
            services.GetRequiredService<ThemingDialogViewModel>(),
            new PluginsDialogViewModel(Mock.Of<IDialogService>(), plugins.Object, Mock.Of<IClipboardService>()));
    }

    [Fact]
    public void FirstPage_Light() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        SettingsDialogViewModel viewModel = TestAppBuilder.Services.GetRequiredService<SettingsDialogViewModel>();
        using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, ThemeVariant.Light);

        viewModel.SelectPage(SettingsPageIds.Canvas);
        window.Save("settings-project-canvas-light");
    });

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void SearchMarksMatchingRows(string theme) => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        SettingsDialogViewModel viewModel = TestAppBuilder.Services.GetRequiredService<SettingsDialogViewModel>();
        using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);

        viewModel.SelectPage(SettingsPageIds.Canvas);
        viewModel.SearchText = "show";
        PrScreenshot.SaveContactSheet(window.Window, $"settings-search-marks-{theme.ToLowerInvariant()}");
    });

    [Fact]
    public void CodeGeneration_Light()=> PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        SettingsDialogViewModel viewModel = TestAppBuilder.Services.GetRequiredService<SettingsDialogViewModel>();
        using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, ThemeVariant.Light);

        viewModel.SelectPage(SettingsPageIds.CodeGeneration);
        window.Save("settings-project-code-generation-light");
    });

    [Fact]
    public void CodeGeneration_ScrolledToTheEnd_Dark() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        SettingsDialogViewModel viewModel = TestAppBuilder.Services.GetRequiredService<SettingsDialogViewModel>();
        using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, ThemeVariant.Dark);

        viewModel.SelectPage(SettingsPageIds.CodeGeneration);
        ScrollToEnd(window);
        PrScreenshot.SaveWindowAtZoomLevels(window.Window, "settings-project-code-generation-end");
    });

    [Fact]
    public void CodeGeneration_LegacyLibrary_ShowsTheCollapsedAndExpandedLegacySection() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        SettingsDialogViewModel viewModel = TestAppBuilder.Services.GetRequiredService<SettingsDialogViewModel>();
        using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, ThemeVariant.Dark);
        viewModel.SelectPage(SettingsPageIds.CodeGeneration);

        // The legacy rows exist only for a legacy library, which the project does not use by default.
        CodeGenerationSettingsPageView page = window.Find<CodeGenerationSettingsPageView>();
        EditSettings(page, settings => settings.OutputLibrary = OutputLibrary.Maui);

        ScrollToEnd(window);
        window.Save("settings-project-code-generation-legacy-collapsed");
        page.Grid.Categories.Last().IsExpanded = true;
        ScrollToEnd(window);
        window.Save("settings-project-code-generation-legacy-expanded");
    });

    [Fact]
    public void CodeGeneration_WithFolders_ShowsWhereFilesResolve() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        SettingsDialogViewModel viewModel = TestAppBuilder.Services.GetRequiredService<SettingsDialogViewModel>();
        using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, ThemeVariant.Dark);
        viewModel.SelectPage(SettingsPageIds.CodeGeneration);

        EditSettings(window.Find<CodeGenerationSettingsPageView>(), settings =>
        {
            settings.CodeProjectRoot = "../MyGame/";
            settings.GeneratedCodeFolder = "Gum/Generated";
            settings.CustomCodeFolder = "Gum/Custom";
            settings.RootNamespace = "MyGame.Gum";
        });
        ScrollToResolves(window);
        window.Save("settings-project-code-generation-resolves");
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CodeGeneration_MarkGeneratedFolderRow_ShowsEnabledAndDisabled(bool dark) => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        SettingsDialogViewModel viewModel = TestAppBuilder.Services.GetRequiredService<SettingsDialogViewModel>();
        using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, dark ? ThemeVariant.Dark : ThemeVariant.Light);
        viewModel.SelectPage(SettingsPageIds.CodeGeneration);
        string theme = dark ? "dark" : "light";

        EditSettings(window.Find<CodeGenerationSettingsPageView>(), settings =>
        {
            settings.CodeProjectRoot = "../MyGame/";
            settings.GeneratedCodeFolder = "Gum/Generated";
            settings.CustomCodeFolder = "Gum/Custom";
            settings.MarkGeneratedCodeFolder = true;
        });
        ScrollToResolves(window);
        PrScreenshot.SaveWindowAtZoomLevels(window.Window, "settings-mark-generated-folder-enabled-" + theme);

        EditSettings(window.Find<CodeGenerationSettingsPageView>(), settings => settings.CustomCodeFolder = string.Empty);
        ScrollToResolves(window);
        PrScreenshot.SaveWindowAtZoomLevels(window.Window, "settings-mark-generated-folder-disabled-" + theme);
    });

    [Fact]
    public void ProjectRendering_Light() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        SettingsDialogViewModel viewModel = TestAppBuilder.Services.GetRequiredService<SettingsDialogViewModel>();
        using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, ThemeVariant.Light);

        viewModel.SelectPage(SettingsPageIds.ProjectRendering);
        PrScreenshot.SaveWindowAtZoomLevels(window.Window, "settings-project-rendering-light");
    });

    [Fact]
    public void ProjectRendering_WithCustomBounds_Dark() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        GumProjectSave project = ObjectFinder.Self.GumProjectSave!;
        project.SinglePixelTextureFile = "Textures/Atlas.png";
        project.SinglePixelTextureLeft = 8;
        project.SinglePixelTextureTop = 16;
        project.SinglePixelTextureRight = 24;
        project.SinglePixelTextureBottom = 32;
        SettingsDialogViewModel viewModel = TestAppBuilder.Services.GetRequiredService<SettingsDialogViewModel>();
        using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, ThemeVariant.Dark);

        viewModel.SelectPage(SettingsPageIds.ProjectRendering);
        PrScreenshot.SaveWindowAtZoomLevels(window.Window, "settings-project-rendering-custom-bounds");

        // The toggle and its four fields, which sit below the first screenful: collapse the sections above
        // them (which also shows a collapsed section bar) and scroll to the end.
        ProjectPropertiesPageView page = window.Find<ProjectPropertiesPageView>();
        foreach (MemberCategory section in page.Grid.Categories.Take(2))
        {
            section.IsExpanded = false;
        }
        ScrollViewer scroller = page.GetVisualAncestors().OfType<ScrollViewer>().First();
        for (int pass = 0; pass < 3; pass++)
        {
            Dispatcher.UIThread.RunJobs();
            window.Window.UpdateLayout();
            scroller.ScrollToEnd();
        }
        PrScreenshot.SaveWindowAtZoomLevels(window.Window, "settings-project-rendering-custom-bounds-scrolled");
    });

    private static void EditSettings(CodeGenerationSettingsPageView page, Action<CodeOutputProjectSettings> edit)
    {
        CodeGenerationSettingsViewModel pageModel = (CodeGenerationSettingsViewModel)page.DataContext!;
        CodeOutputSettingsMembers members = (CodeOutputSettingsMembers)typeof(CodeGenerationSettingsViewModel)
            .GetField("_members", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(pageModel)!;
        edit(members.ProjectSettings!);
        pageModel.Reload();
    }

    private static void ScrollToResolves(ScreenshotWindow window)
    {
        CodeGenerationSettingsPageView page = window.Find<CodeGenerationSettingsPageView>();
        ScrollViewer scroller = page.GetVisualAncestors().OfType<ScrollViewer>().First();
        Dispatcher.UIThread.RunJobs();
        scroller.Offset = new Vector(0, 300);
        Dispatcher.UIThread.RunJobs();
    }

    private static void ScrollToEnd(ScreenshotWindow window)
    {
        CodeGenerationSettingsPageView page = window.Find<CodeGenerationSettingsPageView>();
        ScrollViewer scroller = page.GetVisualAncestors().OfType<ScrollViewer>().First();
        // Spacing is applied after the first layout pass, so the extent grows once more before the end is final.
        for (int pass = 0; pass < 3; pass++)
        {
            Dispatcher.UIThread.RunJobs();
            window.Window.UpdateLayout();
            scroller.ScrollToEnd();
        }
    }

    [Fact]
    public void Search_NarrowsThePageList() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        SettingsDialogViewModel viewModel = TestAppBuilder.Services.GetRequiredService<SettingsDialogViewModel>();
        using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, ThemeVariant.Dark);

        viewModel.SearchText = "co";
        window.Save("settings-search");
    });

    [Fact]
    public void WithoutAProject_ListsOnlyTheApplicationPages() => PrScreenshot.Run(() =>
    {
        SettingsDialogViewModel viewModel = TestAppBuilder.Services.GetRequiredService<SettingsDialogViewModel>();
        using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, ThemeVariant.Dark);

        window.Save("settings-no-project");
    });
}
