using Gum.Avalonia.Shell;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Reflection;
using Gum.Startup;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests;

/// <summary>
/// Runs the startup steps <see cref="GumStartupSequence"/> runs before a project loads, on the
/// shared container, once per test run, in the head's order. A test that drives a real gesture
/// needs all of them - the singleton <see cref="PropertyGridManager"/> especially: until it has
/// built its grid, the first selection event that reaches the Variables tab plugin throws, and
/// <see cref="PluginManager"/> then disables that plugin for the rest of the run.
/// </summary>
internal static class ToolStartup
{
    private static bool _initialized;
    private static AvaloniaPluginTab? _variablesTab;
    private static Dictionary<AvaloniaPluginTab, bool>? _tabVisibilityAtStartup;
    private static List<AvaloniaPluginTab>? _selectedTabsAtStartup;

    /// <summary>The Variables tab the singleton grid manager owns, as in the running tool.</summary>
    internal static AvaloniaPluginTab VariablesTab
    {
        get
        {
            EnsureInitialized();
            return _variablesTab!;
        }
    }

    /// <summary>
    /// Runs the steps unless they have already run. Call from the UI thread, so an
    /// <c>[AvaloniaFact]</c> rather than a <c>[Fact]</c>: the grid manager creates its view.
    /// </summary>
    internal static void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }
        _initialized = true;

        IServiceProvider services = TestAppBuilder.Services;
        services.GetRequiredService<ITypeManager>().Initialize();
        AvaloniaTabManager tabManager = (AvaloniaTabManager)services.GetRequiredService<ITabManager>();

        // The grid's file editors ("..." and Add...) open the tool's file dialogs through this picker,
        // so a scenario answers them with the scripted dialogs.
        WpfDataUi.Controls.FilePickingLogic.FilePicker = services.GetRequiredService<WpfDataUi.Controls.IDataUiFilePicker>();

        // Builds the Project tab's tree. Until this has run, the first project load that reaches
        // the tree's plugin throws on the view it never got.
        services.GetRequiredService<ElementTreeViewManager>().Initialize();

        // Builds the Variables tab's view and grid. Until this has run, the first selection event
        // that reaches the tab's plugin throws on the grid it never got.
        services.GetRequiredService<PropertyGridManager>().InitializeEarly();
        _variablesTab = tabManager.CenterBottom.Last(tab => tab.Title == "Variables");

        PluginManager pluginManager = services.GetRequiredService<PluginManager>();
        if (!pluginManager.IsInitialized)
        {
            // The head's main window builds the standard menu before the plugins add their items to
            // it; built later (a test resolving the window), it would drop theirs.
            _ = services.GetRequiredService<MainWindow>();
            pluginManager.Initialize();
        }
        // The standard-state refresh goes through the plugins, so they load first.
        StandardElementsManager.Self.Initialize();
        services.GetRequiredService<IStandardElementsManagerGumTool>().Initialize();

        _tabVisibilityAtStartup = tabManager.AllTabs.ToDictionary(tab => tab, tab => tab.IsVisible);
        _selectedTabsAtStartup = tabManager.AllTabs.Where(tab => tab.IsSelected).ToList();
    }

    /// <summary>
    /// Puts each of the head's tabs back to its visibility right after startup. The tabs outlive
    /// every test, and selecting an element with an animation file shows the Animations tab, so a
    /// fixture starts and ends with the tabs as the tool starts them, whatever an earlier test left.
    /// Does nothing before <see cref="EnsureInitialized"/> has run.
    /// </summary>
    internal static void ResetTabVisibility()
    {
        if (_tabVisibilityAtStartup == null)
        {
            return;
        }
        foreach (KeyValuePair<AvaloniaPluginTab, bool> tab in _tabVisibilityAtStartup)
        {
            tab.Key.IsVisible = tab.Value;
        }
    }

    /// <summary>Brings the tab each region showed right after startup to the front again.</summary>
    internal static void ResetTabSelection()
    {
        foreach (AvaloniaPluginTab tab in _selectedTabsAtStartup ?? new List<AvaloniaPluginTab>())
        {
            tab.IsSelected = true;
        }
    }
}
