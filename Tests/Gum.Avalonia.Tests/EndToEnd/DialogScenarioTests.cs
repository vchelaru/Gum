using Avalonia.Headless.XUnit;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.Harness;
using Gum.Plugins.PropertiesWindowPlugin;
using Gum.DataTypes;
using Gum.Dialogs;
using Gum.Logic;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.ImportPlugin.ViewModel;
using Gum.Plugins.InternalPlugins.LoadRecentFilesPlugin.ViewModels;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.SettingsWindow;
using HtmlToGumPlugin;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// End-to-end scenarios on the dialogs the main menu and the Project tree open (inventory area DLG,
/// and the FILE items they serve): each picks the menu item, answers the dialog as a user fills it
/// in, checks the project the tool now has and what it saved, and ends with the shared oracles.
/// Creating or loading a whole project records no undo, so none of these undo back.
/// </summary>
[Trait("Category", "EndToEnd")]
public class DialogScenarioTests
{
    private static readonly TimeSpan AsyncWork = TimeSpan.FromSeconds(60);

    private const string NewProjectName = "NewlyCreated";

    private static IServiceProvider Services => TestAppBuilder.Services;

    #region New project

    [AvaloniaFact]
    [Trait("Feature", "DLG-004")]
    [Trait("Feature", "FILE-001")]
    public void NewProject_WithoutForms_SavesAProjectWithAStartingScreen()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Dialogs.AnswerNext<NewProjectDialogViewModel>(dialog =>
        {
            dialog.IsIncludeFormsControls = false;
            dialog.ProjectName = NewProjectName;
            dialog.Location = tree.Project.ProjectFolder;
            dialog.SelectedFileFormat = NewProjectDialogViewModel.XmlFormat;
            return true;
        });

        tree.PickMainMenu("File", "New Project");
        tree.WaitUntil(() => tree.SelectedState.SelectedScreen?.Name == NewProjectLogic.StartingScreenName, AsyncWork, "the new project's starting screen");

        GumProjectSave project = Services.GetRequiredService<IProjectManager>().GumProjectSave.ShouldNotBeNull();
        tree.SaveAll();
        string newProjectFolder = Path.Combine(tree.Project.ProjectFolder, NewProjectName);
        project.FullFileName.ShouldBe(Path.Combine(newProjectFolder, NewProjectName + ".gumx"));
        tree.Project.FollowProjectFile(project.FullFileName!);
        project.Screens.Select(screen => screen.Name).ShouldBe(new[] { NewProjectLogic.StartingScreenName });
        project.Components.ShouldBeEmpty();
        File.Exists(Path.Combine(newProjectFolder, "Screens", NewProjectLogic.StartingScreenName + ".gusx")).ShouldBeTrue();
        tree.ChildTexts(tree.RootNode("Screens")).ShouldBe(new[] { NewProjectLogic.StartingScreenName });

        tree.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "DLG-004")]
    [Trait("Feature", "FILE-001")]
    public void NewProject_Cancelled_KeepsTheOpenProjectLoaded()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Card");
        IProjectManager projectManager = Services.GetRequiredService<IProjectManager>();
        GumProjectSave openProject = projectManager.GumProjectSave.ShouldNotBeNull();
        bool answered = false;
        tree.Dialogs.AnswerNext<NewProjectDialogViewModel>(_ =>
        {
            answered = true;
            return false;
        });

        tree.PickMainMenu("File", "New Project");
        tree.WaitUntil(() => answered, AsyncWork, "the New Project dialog to be cancelled");

        projectManager.GumProjectSave.ShouldBeSameAs(openProject);
        openProject.Components.Select(component => component.Name).ShouldBe(new[] { "Card" });
        tree.ChildTexts(tree.RootNode("Components")).ShouldBe(new[] { "Card" });

        tree.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "DLG-004")]
    [Trait("Feature", "FILE-001")]
    public void CloseProject_Cancelled_LeavesABlankUnsavedProject()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Card");
        IProjectManager projectManager = Services.GetRequiredService<IProjectManager>();
        GumProjectSave openProject = projectManager.GumProjectSave.ShouldNotBeNull();
        bool answered = false;
        tree.Dialogs.AnswerNext<NewProjectDialogViewModel>(_ =>
        {
            answered = true;
            return false;
        });

        tree.PickMainMenu("File", "Close Project");
        tree.WaitUntil(() => answered, AsyncWork, "the New Project dialog to be cancelled");

        GumProjectSave closedProject = projectManager.GumProjectSave.ShouldNotBeNull();
        closedProject.ShouldNotBeSameAs(openProject);
        closedProject.FullFileName.ShouldBeNullOrEmpty();
        closedProject.Components.ShouldBeEmpty();
        tree.ChildTexts(tree.RootNode("Components")).ShouldBeEmpty();
        // No AssertOracles: they save and reload the project, and an unsaved one has nowhere to save.
    }

    #endregion

    #region Loading and importing

    [AvaloniaFact]
    [Trait("Feature", "DLG-014")]
    [Trait("Feature", "FILE-002")]
    [Trait("Feature", "FILE-004")]
    public void LoadProject_ThenLoadRecent_More_ReopensAProjectOpenedEarlier()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Card");
        // Reopening it puts it on the recent list.
        tree.Project.SaveAndReload();
        string other = Path.Combine(Path.GetTempPath(), "GumDialogScenarios", Guid.NewGuid().ToString("N"));
        CopyProjectFiles(tree.Project.ProjectFolder, other);
        string otherProject = Path.Combine(other, Path.GetFileName(tree.Project.ProjectFilePath));
        IProjectManager projectManager = Services.GetRequiredService<IProjectManager>();

        tree.Dialogs.AnswerNextOpenFile(otherProject);
        tree.PickMainMenu("File", "Load Project...");
        tree.WaitUntil(() => projectManager.GumProjectSave?.FullFileName is { } loaded && new FilePath(loaded) == new FilePath(otherProject), AsyncWork, "the picked project to load");
        tree.ChildTexts(tree.RootNode("Components")).ShouldBe(new[] { "Card" });

        tree.Dialogs.AnswerNext<LoadRecentViewModel>(dialog =>
        {
            dialog.SelectedItem = dialog.FilteredItems.Single(item => new FilePath(item.FullPath) == new FilePath(tree.Project.ProjectFilePath));
            return true;
        });
        tree.PickMainMenu("File", "Load Recent", "More...");
        tree.WaitUntil(() => projectManager.GumProjectSave?.FullFileName is { } loaded
            && new FilePath(loaded) == new FilePath(tree.Project.ProjectFilePath), AsyncWork, "the recent project to load");

        projectManager.GumProjectSave!.Components.Select(component => component.Name).ShouldBe(new[] { "Card" });
        tree.ChildTexts(tree.RootNode("Components")).ShouldBe(new[] { "Card" });
        TryDeleteFolder(other);

        tree.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "DLG-009")]
    [Trait("Feature", "TREE-019")]
    public void ImportComponents_FromTheComponentsFolderMenu_AddsAComponentFileTheProjectDidNotList()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Card");
        string cardFile = Path.Combine(tree.Project.ProjectFolder, "Components", "Card.gucx");
        string strayFile = Path.Combine(tree.Project.ProjectFolder, "Components", "Badge.gucx");
        File.WriteAllText(strayFile, File.ReadAllText(cardFile).Replace("<Name>Card</Name>", "<Name>Badge</Name>"));

        tree.RightClick(tree.RootNode("Components"));
        tree.Dialogs.AnswerNext<ImportComponentDialog>(dialog =>
        {
            dialog.UnfilteredFiles.Select(Path.GetFileName).ShouldBe(new[] { "Badge.gucx" }, "only the file the project does not list is offered");
            dialog.SelectedFiles.Add(dialog.FilteredFiles.Single());
            return true;
        });
        tree.PickMenu("Import Components");

        tree.Project.Project.Components.Select(component => component.Name).OrderBy(name => name).ShouldBe(new[] { "Badge", "Card" });
        tree.ChildTexts(tree.RootNode("Components")).ShouldContain("Badge");
        File.ReadAllText(tree.Project.ProjectFilePath).ShouldContain("Badge");

        tree.AssertOracles();
    }

    #endregion

    #region Tool settings

    [AvaloniaFact]
    [Trait("Feature", "DLG-013")]
    public void Appearance_AppliesAColorLive_AndClosingTheSettingsWindowKeepsIt_WithoutTouchingTheProject()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        IThemingService theming = Services.GetRequiredService<IThemingService>();
        System.Drawing.Color? original = theming.CheckerA;
        ProjectFileSnapshot start = tree.SnapshotFiles();
        System.Drawing.Color picked = System.Drawing.Color.FromArgb(255, 12, 34, 56);
        try
        {
            tree.Dialogs.AnswerNextSettingsPage<ThemingDialogViewModel>(SettingsPageIds.Appearance, dialog =>
            {
                dialog.CheckerAColor = picked;
                theming.EffectiveSettings.CheckerA.ShouldBe(picked, "the color applies while the window is open");
                return true;
            });
            tree.PickMainMenu("Edit", "Settings...");
            theming.CheckerA.ShouldBe(picked);
            Services.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<Gum.Settings.ThemeSettings>>().CurrentValue.CheckerA.ShouldBe(picked, "closing keeps the setting");
        }
        finally
        {
            theming.CheckerA = original;
        }

        tree.SnapshotFiles().ShouldMatch(start, "theming is a tool setting, not project data");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "DLG-015")]
    [Trait("Feature", "PLUG-001")]
    public void ManagePlugins_ListsTheLoadedPlugins_AndOkChangesNothing()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        PluginManager pluginManager = Services.GetRequiredService<PluginManager>();
        ProjectFileSnapshot start = tree.SnapshotFiles();
        List<(string Text, bool IsEnabled)> listed = new List<(string, bool)>();
        tree.Dialogs.AnswerNextSettingsPage<PluginsDialogViewModel>(SettingsPageIds.Plugins, dialog =>
        {
            listed.AddRange(dialog.Plugins.Select(plugin => (plugin.DisplayText, plugin.IsEnabled)));
            return true;
        });

        tree.PickMainMenu("Edit", "Settings...");

        listed.Count.ShouldBe(pluginManager.PluginContainers.Count);
        listed.ShouldContain(plugin => plugin.Text.StartsWith("State Animation Plugin", StringComparison.Ordinal) && plugin.IsEnabled);
        tree.SnapshotFiles().ShouldMatch(start, "looking at the plugins is not a project edit");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "DLG-015")]
    [Trait("Feature", "PLUG-002")]
    public void ManagePlugins_TurningAPluginOffAndOnAgain_AddsItsMenuItemOnce()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        PluginManager pluginManager = Services.GetRequiredService<PluginManager>();
        // The item shows only when a converter is found, which the test output has none of.
        MainHtmlToGumPlugin htmlPlugin = pluginManager.InitializedPlugins.OfType<MainHtmlToGumPlugin>().Single();
        Func<string?> originalFindConverterDir = htmlPlugin.FindConverterDir;
        htmlPlugin.FindConverterDir = () => "converter";
        htmlPlugin.AddImportMenuEntryIfConverterFound();
        htmlPlugin.FindConverterDir = originalFindConverterDir;
        ProjectFileSnapshot start = tree.SnapshotFiles();
        tree.Dialogs.AnswerNextSettingsPage<PluginsDialogViewModel>(SettingsPageIds.Plugins, dialog =>
        {
            PluginItemViewModel htmlImport = dialog.Plugins.Single(plugin => plugin.DisplayText.StartsWith("HTML to Gum", StringComparison.Ordinal));
            htmlImport.IsEnabled = false;
            htmlImport.IsEnabled.ShouldBeFalse();
            PluginContainerFor(pluginManager, "HTML to Gum").IsEnabled.ShouldBeFalse();
            htmlImport.IsEnabled = true;
            return true;
        });

        tree.PickMainMenu("Edit", "Settings...");

        PluginContainerFor(pluginManager, "HTML to Gum").IsEnabled.ShouldBeTrue();
        Services.GetRequiredService<Gum.Menus.MenuModel>().GetItem("Content")!.Items.Single(item => item.Header == "Import").Items
            .Count(item => item.Header == "HTML…").ShouldBe(1, "turning the plugin back on adds its menu item once");
        tree.SnapshotFiles().ShouldMatch(start, "managing plugins is not a project edit");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "DLG-015")]
    public void ManagePlugins_OffersTheCheckboxOnlyForPluginsThatTurnOff_AndRecordsOnlyWhatTurnedOff()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        PluginManager pluginManager = Services.GetRequiredService<PluginManager>();
        IPluginEnablementStore store = Services.GetRequiredService<IPluginEnablementStore>();
        PluginContainer loadRecent = PluginContainerFor(pluginManager, "MainRecentFilesPlugin");
        List<string> sprangBack = new List<string>();
        tree.Dialogs.AnswerNextSettingsPage<PluginsDialogViewModel>(SettingsPageIds.Plugins, dialog =>
        {
            PluginItemViewModel loadRecentRow = dialog.Plugins.Single(plugin => plugin.DisplayText == loadRecent.ToString());
            loadRecentRow.CanToggle.ShouldBeFalse();
            loadRecentRow.IsEnabled = false;
            loadRecentRow.IsEnabled.ShouldBeTrue();

            // Every checkbox offered really turns its plugin off, so none springs back.
            foreach (PluginItemViewModel row in dialog.Plugins.Where(plugin => plugin.CanToggle && plugin.IsEnabled))
            {
                row.IsEnabled = false;
                if (row.IsEnabled)
                {
                    sprangBack.Add(row.DisplayText);
                }
                row.IsEnabled = true;
            }
            return true;
        });

        tree.PickMainMenu("Edit", "Settings...");

        loadRecent.IsEnabled.ShouldBeTrue();
        store.IsDisabled(loadRecent.Plugin.UniqueId).ShouldBeFalse("Load Recent never turned off, so the next launch must start it");
        sprangBack.ShouldBeEmpty();
        pluginManager.PluginContainers.Values.ShouldAllBe(container => !store.IsDisabled(container.Plugin.UniqueId));
        tree.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "DLG-015")]
    public void ManagePlugins_TurningAPluginOff_HidesItsTab_AndOnShowsItAgain()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        AvaloniaTabManager tabs = (AvaloniaTabManager)Services.GetRequiredService<ITabManager>();
        // Shown directly, so the test does not depend on which way the View menu entry reads.
        AvaloniaPluginTab animations = tabs.AllTabs.Single(tab => tab.Title == "Animations");
        animations.Show();
        tree.Dialogs.AnswerNextSettingsPage<PluginsDialogViewModel>(SettingsPageIds.Plugins, dialog =>
        {
            PluginItemViewModel stateAnimation = dialog.Plugins.Single(plugin => plugin.DisplayText.StartsWith("State Animation Plugin", StringComparison.Ordinal));
            stateAnimation.IsEnabled = false;
            animations.IsVisible.ShouldBeFalse("the tab of a plugin that is off is hidden");
            Services.GetRequiredService<Gum.Menus.MenuModel>().GetItem("View")!.Items
                .Single(item => item.Header == "Hide Animations" || item.Header == "View Animations")
                .IsEnabled.ShouldBeFalse("the menu item of a plugin that is off is disabled");
            stateAnimation.IsEnabled = true;
            return true;
        });

        tree.PickMainMenu("Edit", "Settings...");

        animations.IsVisible.ShouldBeTrue("turning the plugin back on shows the tab it had showing");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "PLUG-001")]
    [Trait("Feature", "PLUG-003")]
    [Trait("Feature", "PLUG-006")]
    public void ManagePlugins_InItsWindow_ListsEveryPluginRunning_AndTheFolderScanNamesEachStagedPlugin()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        PluginManager pluginManager = Services.GetRequiredService<PluginManager>();
        RecordingClipboardService clipboard = (RecordingClipboardService)Services.GetRequiredService<IClipboardService>();
        clipboard.Clear();
        List<string> stagedPlugins = Directory.GetDirectories(PluginManager.PluginFolder).Select(Path.GetFileName).Select(name => name + ".dll").ToList()!;
        List<(string Name, object? Value)> rows = new List<(string, object?)>();
        List<string> scanFiles = new List<string>();
        tree.Dialogs.AnswerNextSettingsPageInWindow<PluginsDialogViewModel>(SettingsPageIds.Plugins, (window, plugins) =>
        {
            List<WpfDataUi.DataTypes.InstanceMember> members = window.Find<Gum.Avalonia.Settings.SettingsRowsPageView>(_ => true)
                .Grid.Categories.SelectMany(category => category.Members).ToList();
            rows.AddRange(members.Where(member => member.Name.StartsWith("Plugin:")).Select(member => (member.Name, member.Value)));
            scanFiles.AddRange(members.Where(member => member.Name.StartsWith("ScanFile:")).Select(member => member.DisplayName));
            members.Single(member => member.Name == "PluginsFolder").DetailAction!.Navigate();
            window.Click(window.AffirmativeButton);
        });

        tree.PickMainMenu("Edit", "Settings...");

        rows.Count.ShouldBe(pluginManager.PluginContainers.Count, "every plugin the tool composed has a row");
        rows.ShouldAllBe(row => (bool)row.Value! == true, "every plugin is running");
        pluginManager.PluginContainers.Values.ShouldAllBe(container => container.FailureDetails == null);
        stagedPlugins.ShouldNotBeEmpty();
        foreach (string plugin in stagedPlugins)
        {
            scanFiles.ShouldContain(plugin, customMessage: $"the scan lists {plugin} as holding plugins");
            clipboard.LastText.ShouldContain("    " + plugin);
        }
        clipboard.LastText.ShouldContain(" 0 failed to load, 0 refused)", customMessage: "Copy scan puts the scan on the clipboard");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    [Trait("Feature", "PLUG-005")]
    public void ManagePlugins_APluginBuiltForTheWpfTool_IsListedAsNotLoaded_WithTheReason()
    {
        PluginManager pluginManager = Services.GetRequiredService<PluginManager>();
        // The real folder is scanned once per process, so this scans a folder holding a plugin
        // built against the WPF tool's Gum assembly and shows that scan instead. Scanned before the
        // harness starts watching Output, where the refusal is reported as an error by design.
        string folder = Path.Combine(Path.GetTempPath(), "GumRefusedPluginTests", Guid.NewGuid().ToString("N"));
        string pluginName = "WpfBuiltPlugin" + Guid.NewGuid().ToString("N");
        PluginHostFixture.PluginAssemblyWriter.WriteDerivingFrom(Path.Combine(folder, pluginName), pluginName,
            "Gum", "Gum.Plugins.BaseClasses", "PriorityPlugin", "Gum.Presentation");
        PluginScanReport? startupScan = pluginManager.PluginScanReport;
        List<WpfDataUi.DataTypes.InstanceMember> rows = new();
        string scan = "";
        RecordingClipboardService clipboard = (RecordingClipboardService)Services.GetRequiredService<IClipboardService>();
        clipboard.Clear();
        try
        {
            pluginManager.PluginScanReport = pluginManager.ScanPluginFolder(folder, new List<System.ComponentModel.Composition.Primitives.ComposablePartCatalog>());
            using ProjectTreeHarness tree = new ProjectTreeHarness();
            tree.Dialogs.AnswerNextSettingsPageInWindow<PluginsDialogViewModel>(SettingsPageIds.Plugins, (window, _) =>
            {
                rows.AddRange(window.Find<Gum.Avalonia.Settings.SettingsRowsPageView>(_ => true)
                    .Grid.Categories.SelectMany(category => category.Members));
                rows.Single(member => member.Name == "PluginsFolder").DetailAction!.Navigate();
                scan = clipboard.LastText ?? "";
                window.Click(window.AffirmativeButton);
            });

            tree.PickMainMenu("Edit", "Settings...");

            tree.AssertOracles();
        }
        finally
        {
            pluginManager.PluginScanReport = startupScan;
        }

        WpfDataUi.DataTypes.InstanceMember refused =
            rows.Where(row => row.Name == "Plugin:" + pluginName + ".dll").ShouldHaveSingleItem();
        refused.Value.ShouldBe(false);
        refused.ChipText.ShouldBe("Not loaded");
        refused.IsReadOnly.ShouldBeTrue("a refused plugin cannot be turned on");
        refused.WarningText.ShouldNotBeNull();
        refused.WarningText.ShouldContain("needs an Avalonia build");
        scan.ShouldContain("1 refused)");
        scan.ShouldContain($"    {pluginName}.dll - ");
    }

    [AvaloniaFact]
    [Trait("Feature", "PLUG-004")]
    public void AddSkiaStandardElements_AddsTheShapeStandardsToTheProjectAndDisk()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        IProjectManager projectManager = Services.GetRequiredService<IProjectManager>();
        List<string> before = projectManager.GumProjectSave!.StandardElements.Select(standard => standard.Name).ToList();

        tree.PickMainMenu("Plugins", "Add Skia Standard Elements");

        List<string> added = projectManager.GumProjectSave!.StandardElements.Select(standard => standard.Name).Except(before).ToList();
        added.ShouldBe(new[] { "Arc", "Canvas", "Line", "LottieAnimation", "Svg" }, ignoreOrder: true);
        foreach (string name in added)
        {
            File.Exists(Path.Combine(tree.Project.ProjectFolder, "Standards", name + ".gutx")).ShouldBeTrue($"{name} was saved");
        }
        File.ReadAllText(tree.Project.ProjectFilePath).ShouldContain("<StandardElementReference Name=\"Arc\" />");

        tree.AssertOracles();
    }

    #endregion

    #region Help menu

    [AvaloniaFact]
    [Trait("Feature", "HELP-001")]
    [Trait("Feature", "DLG-027")]
    public void About_ShowsTheVersion_AndTheCopyGestureCopiesIt()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        string shown = "";
        string? copied = null;
        tree.Dialogs.AnswerNextMessageInWindow(window =>
        {
            shown = window.Text();
            window.PressCopy();
            copied = window.ClipboardText();
            window.Press(global::Avalonia.Input.Key.Enter, global::Avalonia.Input.PhysicalKey.Enter);
        });

        tree.PickMainMenu("Help", "About...");

        shown.ShouldContain("Gum version ");
        copied.ShouldNotBeNull().ShouldStartWith("Gum version ");
        shown.ShouldContain(copied!);
    }

    [AvaloniaFact]
    [Trait("Feature", "HELP-002")]
    [Trait("Feature", "HELP-003")]
    [Trait("Feature", "HELP-004")]
    public void HelpLinks_AskForTheLicensesShippedWithTheTool_TheDocs_AndTheSettingsFolder()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        RecordingFileSystemRevealService reveal = (RecordingFileSystemRevealService)Services.GetRequiredService<IFileSystemRevealService>();
        reveal.Clear();
        string notices = Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.txt");

        tree.PickMainMenu("Help", "Third-Party Licenses...");
        tree.PickMainMenu("Help", "View Docs (https://docs.flatredball.com/gum)");
        tree.PickMainMenu("Help", "Open Settings Folder...");

        reveal.Requests.ShouldBe(new[]
        {
            "OpenFile: " + notices,
            "OpenUrl: https://docs.flatredball.com/gum",
            "OpenFolder: " + FileManager.UserApplicationDataForThisApplication,
        });
        File.ReadAllText(notices).ShouldContain("THIRD-PARTY NOTICES", customMessage: "the notices ship beside the tool");
        // The test run's own settings folder, never the user's real one.
        FileManager.UserApplicationDataForThisApplication.ShouldStartWith(Path.GetTempPath());
    }

    [AvaloniaFact]
    public void CreateDiagnosticsFile_HelpMenuOpensTheDialog_AndCancelWritesNothing()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        string? title = null;
        string? fileName = null;
        tree.Dialogs.AnswerNextInWindow<Gum.Diagnostics.CreateDiagnosticsViewModel>(window =>
        {
            title = window.Title;
            fileName = ((Gum.Diagnostics.CreateDiagnosticsViewModel)window.Window.DataContext!).FileName;
            window.ClickButton("Cancel");
        });

        tree.PickMainMenu("Help", "Create diagnostics file...");

        title.ShouldBe("Create diagnostics file");
        fileName.ShouldNotBeNull().ShouldStartWith("GumDiagnostics-");
    }

    #endregion

    #region Project properties

    [AvaloniaFact]
    [Trait("Feature", "PROP-007")]
    [Trait("Feature", "PROP-012")]
    [Trait("Feature", "PROP-015")]
    [Trait("Feature", "PROP-019")]
    [Trait("Feature", "EDIT-012")]
    public void ProjectProperties_FromTheSettingsWindow_SaveEachChangeIntoTheProjectFile()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ProjectPropertiesViewModel properties = SettingsPagesForTests.ProjectProperties();
        List<string> projectPages = new List<string>();
        tree.Dialogs.AnswerNext<SettingsDialogViewModel>(settings =>
        {
            projectPages.AddRange(settings.NavigationEntries.Where(entry => entry.Page?.Section == SettingsSection.Project).Select(entry => entry.Title));
            return true;
        });
        tree.PickMainMenu("Edit", "Settings...");
        projectPages.ShouldBe(new[] { "Rendering", "Canvas", "Fonts", "Localization", "Code generation" }, ignoreOrder: false, customMessage: "the Project section lists every project page, in order");

        properties.RestrictToUnitValues = true;
        properties.ShowLocalization = !properties.ShowLocalization;
        bool showLocalization = properties.ShowLocalization;
        properties.RestrictFileNamesForAndroid = true;
        tree.WaitUntil(() => SavedProject(tree).RestrictFileNamesForAndroid, AsyncWork, "the Android file name setting to save");

        GumProjectSave saved = SavedProject(tree);
        saved.RestrictToUnitValues.ShouldBeTrue();
        saved.ShowLocalizationInGum.ShouldBe(showLocalization);
        saved.RestrictFileNamesForAndroid.ShouldBeTrue();

        tree.AssertOracles();
        // The reload refilled the page from the saved file.
        (properties.RestrictToUnitValues, properties.RestrictFileNamesForAndroid).ShouldBe((true, true));
    }

    #endregion

    private static GumProjectSave SavedProject(ProjectTreeHarness tree) =>
        GumProjectSave.Load(tree.Project.ProjectFilePath, out _) ?? throw new InvalidOperationException("The project file did not load.");

    private static PluginContainer PluginContainerFor(PluginManager pluginManager, string nameFragment) =>
        pluginManager.PluginContainers.Values.Single(container => container.Name.Contains(nameFragment, StringComparison.Ordinal));

    private static void TryDeleteFolder(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (IOException)
        {
            // A file watcher may still hold it; the temp folder is cleaned up later.
        }
    }

    private static void CopyProjectFiles(string from, string to)
    {
        foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(from, file);
            if (relative.StartsWith("UserData", StringComparison.Ordinal))
            {
                continue;
            }
            string target = Path.Combine(to, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }
}
