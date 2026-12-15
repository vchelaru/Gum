using Gum.Menus;
using Gum.ViewModels;
using Gum.DataTypes;
using Gum.Logic.FileWatch;
using Gum.Plugins.BaseClasses;
using System;
using System.ComponentModel;
using System.ComponentModel.Composition;
using Gum.Services;
using ToolsUtilities;

namespace Gum.Plugins.FileWatchPlugin;

/// <summary>
/// Plugin entry point for the File Watch debug panel, shared by both heads. All of the WPF-free business logic
/// (project/variable-change reactions, the debug panel's display-refresh data) lives in
/// <see cref="FileWatchPluginController"/> (issue #3931) - this class owns only the
/// tab/menu-item wiring and the timer subscription; each head supplies the view for
/// <see cref="FileWatchViewModel"/>.
/// </summary>
[Export(typeof(PluginBase))]
public class MainFileWatchPlugin : CorePriorityPlugin
{
    #region Fields/Properties

    private readonly PeriodicUiTimer refreshDisplayTimer;
    private readonly FileWatchPluginController _controller;

    FileWatchViewModel viewModel = null!;

    IPluginTab pluginTab = null!;
    MenuItemModel showFileWatchMenuItem = null!;

    #endregion

    [ImportingConstructor]
    public MainFileWatchPlugin(IFileWatchManager fileWatchManager, FileWatchLogic fileWatchLogic, PeriodicUiTimer periodicUiTimer)
    {
        _controller = new FileWatchPluginController(fileWatchManager, fileWatchLogic);
        refreshDisplayTimer = periodicUiTimer;
    }

    public override void StartUp()
    {
        viewModel = new FileWatchViewModel();

        viewModel.PropertyChanged += HandleViewModelPropertyChanged;

        // Each head resolves the view model to its own view (TabViewRegistry).
        pluginTab = _tabManager.AddControl(viewModel, "File Watch", TabLocation.RightBottom);
        pluginTab.Hide();

        pluginTab.TabHidden += HandleTabHidden;
        pluginTab.TabShown += HandleTabShown;
        pluginTab.CanClose = true;

        showFileWatchMenuItem = AddMenuEntry(new[] { "View", "Show File Watch" }, HandleShowFileWatch, ContextMenuIconKeys.Show);

        // The timer only feeds the tab's own display, so it runs while the tab is shown (see
        // HandleTabShown) and not otherwise: it is a thread-pool timer that hops to the UI thread
        // every tick, and in the headless test host a pool thread touching the UI dispatcher races
        // the per-test dispatcher reset, after which nothing in that test renders or hit-tests.
        refreshDisplayTimer.Tick += HandleRefreshDisplayTimerElapsed;

        AssignEvents();
    }

    private void HandleViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        _controller.HandleViewModelPropertyChanged(viewModel, e);

    private void AssignEvents()
    {
        this.ProjectLoad += HandleProjectLoad;
        this.ProjectLocationSet += HandleProjectLocationSet;
        this.VariableSet += HandleVariableSet;

        // Anything that can change which files the elements reference. A canvas refresh follows nearly every
        // edit that matters, which keeps an edit no event names from leaving the kept set stale. The frequent
        // edits change only variable values, so they keep the set and re-walk only for a file a variable names;
        // the files the project lists (elements, behaviors, localization) have reactions of their own anyway.
        this.ElementAdd += _ => _controller.HandleReferencesMayHaveChanged();
        this.ElementDelete += _ => _controller.HandleReferencesMayHaveChanged();
        this.ElementImported += _ => _controller.HandleReferencesMayHaveChanged();
        this.ElementDuplicate += (_, _) => _controller.HandleReferencesMayHaveChanged();
        this.StateAdd += _ => _controller.HandleReferencesMayHaveChanged();
        this.CategoryAdd += _ => _controller.HandleReferencesMayHaveChanged();
        this.VariableAdd += (_, _) => _controller.HandleReferencesMayHaveChanged();
        this.AfterUndo += () => _controller.HandleReferencesMayHaveChanged();
        this.InstanceAdd += (_, _) => _controller.HandleVariableValuesMayHaveChanged();
        this.InstanceDelete += (_, _) => _controller.HandleVariableValuesMayHaveChanged();
        this.InstancesDelete += (_, _) => _controller.HandleVariableValuesMayHaveChanged();
        this.StateDelete += _ => _controller.HandleVariableValuesMayHaveChanged();
        this.VariableDelete += (_, _) => _controller.HandleVariableValuesMayHaveChanged();
        this.VariableSetThroughReference += (_, _, _, _, _) => _controller.HandleVariableValuesMayHaveChanged();
        this.WireframeRefreshed += () => _controller.HandleVariableValuesMayHaveChanged();
    }

    private void HandleVariableSet(ElementSave? element, InstanceSave? instance, string variableName, object? oldValue,
        bool isFullCommit) =>
        _controller.HandleVariableSet(element, instance, variableName, oldValue, isFullCommit);

    private void HandleProjectLocationSet(FilePath path) =>
        _controller.HandleProjectLocationSet(path);

    private void HandleProjectLoad(GumProjectSave save) =>
        _controller.HandleProjectLoad(save);

    private void HandleTabShown()
    {
        showFileWatchMenuItem.Header = "Hide File Watch";
        const int millisecondsTimerFrequency = 200;
        refreshDisplayTimer.Start(TimeSpan.FromMilliseconds(millisecondsTimerFrequency));
    }

    private void HandleTabHidden()
    {
        showFileWatchMenuItem.Header = "Show File Watch";
        refreshDisplayTimer.Stop();
    }

    private void HandleShowFileWatch()
    {
        pluginTab.IsVisible = !pluginTab.IsVisible;
        if(pluginTab.IsVisible)
        {
            pluginTab.IsSelected = true;
        }
    }

    private void HandleRefreshDisplayTimerElapsed() =>
        _controller.RefreshDisplay(viewModel);
}
