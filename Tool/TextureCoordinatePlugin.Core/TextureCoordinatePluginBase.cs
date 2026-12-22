using Gum.Commands;
using Gum.DataTypes;
using Gum.Dialogs;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.BaseClasses;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Services;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.Messaging;
using TextureCoordinateSelectionPlugin.Logic;
using TextureCoordinateSelectionPlugin.Models;
using TextureCoordinateSelectionPlugin.ViewModels;
using TextureCoordinateSelectionPlugin.Views;

namespace TextureCoordinateSelectionPlugin;

/// <summary>
/// The texture-coordinates tab, complete except for its view: a head derives an exported plugin
/// and returns its own <see cref="ITextureCoordinateView"/> from <see cref="CreateView"/>.
/// </summary>
public abstract class TextureCoordinatePluginBase : PluginBase, IRecipient<UiBaseFontSizeChangedMessage>
{
    #region Fields/Properties

    IPluginTab textureCoordinatePluginTab = default!;
    readonly ISelectedState _selectedState;
    readonly IWireframeCommands _wireframeCommands;
    TextureCoordinateDisplayController _displayController;
    MainControlViewModel _viewModel;
    ExposedTextureCoordinateLogic _exposedCoordinateLogic;

    /// <summary>The tab's display logic, exposed so tests can see what it draws.</summary>
    public TextureCoordinateDisplayController DisplayController => _displayController;

    public override string FriendlyName
    {
        get
        {
            return "Texture Coordinate Selection Plugin";
        }
    }

    public override Version Version
    {
        get => new Version(1, 0, 0);
    }

    #endregion

    /// <summary>Builds the head's view of the tab: toolbar, canvas control, and scroll bars.</summary>
    protected abstract ITextureCoordinateView CreateView();

    // Stateless (reads the loaded project), so the base creates it instead of widening every head's constructor.
    private readonly IProjectRestrictions _projectRestrictions = Locator.GetRequiredService<IProjectRestrictions>();

    protected TextureCoordinatePluginBase(
        ISelectedState selectedState,
        IWireframeCommands wireframeCommands,
        IUndoManager undoManager,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        ISetVariableLogic setVariableLogic,
        ITabManager tabManager,
        IHotkeyManager hotkeyManager,
        IProjectManager projectManager,
        IFileWatchManager fileWatchManager,
        IMessenger messenger,
        IThemingService themingService,
        IPluginManager? pluginManager = null,
        IWireframeObjectManager? wireframeObjectManager = null)
    {
        _selectedState = selectedState;
        _wireframeCommands = wireframeCommands;

        _displayController = new TextureCoordinateDisplayController(
            selectedState,
            undoManager,
            guiCommands,
            fileCommands,
            setVariableLogic,
            // Tracked so the tab is hidden while the plugin is off.
            TrackTabsFrom(tabManager),
            hotkeyManager,
            new CameraScrollBarBinder(new ScrollBarLogic()),
            messenger,
            themingService,
            pluginManager,
            wireframeObjectManager);

        _viewModel = new (
            projectManager,
            fileCommands,
            fileWatchManager,
            guiCommands,
            _displayController);

        messenger.RegisterAll(this);

        // ObjectFinder is the sanctioned static singleton; this Locator call resolves
        // ObjectFinder.Self and is intentionally not drained.
        _exposedCoordinateLogic = new ExposedTextureCoordinateLogic(
            Locator.GetRequiredService<IObjectFinder>());
    }

    public override bool ShutDown(PluginShutDownReason shutDownReason)
    {
        // Turning the plugin back on only re-enables it (StartUp runs once), so turning it off keeps
        // the tab; PluginBase hides it while the plugin is off.
        if (shutDownReason == PluginShutDownReason.UserDisabled)
        {
            return true;
        }

        if (textureCoordinatePluginTab is not null)
        {
            RemoveTab(textureCoordinatePluginTab);
        }

        _displayController?.Dispose();

        return true;
    }

    public override void StartUp()
    {
        // The view's canvas initializes against the head's graphics device as soon as it is built,
        // so it waits for the head to say the render surface is ready (the same point the editor
        // tab wires up its canvas) rather than being created here at plugin start-up.
        XnaInitialized += HandleXnaInitialized;
    }

    private void HandleXnaInitialized()
    {
        textureCoordinatePluginTab = _displayController.CreateControl(CreateView(), _viewModel, _viewModel.AvailableZoomLevels);
        textureCoordinatePluginTab.Hide();
        textureCoordinatePluginTab.GotFocus += HandleTabShown;

        AssignEvents();
        CatchUpWithLoadedProject();
    }

    /// <summary>
    /// Shows the loaded project and selection in the tab. The startup project loads, and may
    /// select something, before the render surface exists and before this plugin is listening.
    /// Internal so tests can repeat it.
    /// </summary>
    internal void CatchUpWithLoadedProject()
    {
        if (ObjectFinder.Self.GumProjectSave is { } project)
        {
            HandleProjectLoaded(project);
            HandleWireframeRefreshed();
        }
    }

    private void HandleTabShown()
    {
        _displayController.CenterCameraOnSelection();
    }

    void IRecipient<UiBaseFontSizeChangedMessage>.Receive(UiBaseFontSizeChangedMessage message)
    {
        _displayController.UpdateButtonSizes(message.Size);
    }

    private void AssignEvents()
    {
        this.TreeNodeSelected += HandleTreeNodeSelected;

        this.VariableSetLate += HandleVariableSet;
        // This is needed for when undos happen
        this.WireframeRefreshed += HandleWireframeRefreshed;
        this.WireframePropertyChanged += HandleWireframePropertyChanged;

        this.ProjectLoad += HandleProjectLoaded;
        // A source file edited elsewhere may have new regions.
        this.ReactToFileChanged += _ => _displayController.ClearRegionCache();
    }

    private void HandleProjectLoaded(GumProjectSave save)
    {
        _viewModel.LoadSettings();
        _displayController.ClearRegionCache();
        _displayController.SetCheckerboardVisible(save.ShowCheckerBackground);
    }

    private void HandleWireframePropertyChanged(string name)
    {
        if (name == nameof(IWireframeCommands.IsBackgroundGridVisible))
        {
            _displayController.SetCheckerboardVisible(_wireframeCommands.IsBackgroundGridVisible);
        }
    }

    private void HandleWireframeRefreshed()
    {
        var element = _selectedState.SelectedElement;
        if (_selectedState.SelectedInstance != null)
        {
            element = ObjectFinder.Self.GetElementSave(_selectedState.SelectedInstance);
        }

        var hasTextureCoordinates = element != null && _exposedCoordinateLogic.IsDirectSpriteOrNineSlice(element);

        if (!hasTextureCoordinates && _selectedState.SelectedInstance != null && element != null)
        {
            var sets = _exposedCoordinateLogic.GetExposedSets(element);
            _viewModel.UpdateExposedSources(sets, preserveSelection: true);
            hasTextureCoordinates = sets.Count > 0;
        }
        else
        {
            _viewModel.UpdateExposedSources(new List<ExposedTextureCoordinateSet>(), preserveSelection: false);
        }

        // A project that hides every texture variable has nothing for the tab to edit.
        if (hasTextureCoordinates && element != null &&
            _projectRestrictions.IsEveryVariableHidden(element, "TextureLeft", "TextureTop", "TextureWidth", "TextureHeight", "TextureAddress"))
        {
            hasTextureCoordinates = false;
        }

        if (hasTextureCoordinates)
        {
            textureCoordinatePluginTab.Show();
            _displayController.Refresh();
        }
        else
        {
            textureCoordinatePluginTab.Hide();
        }
    }

    private void HandleTreeNodeSelected(ITreeNode? treeNode)
    {
        _displayController.Refresh();
        _displayController.CenterCameraOnSelection();
    }

    private void HandleVariableSet(ElementSave? element, InstanceSave? instance, string variableName, object? oldValue,
        bool isFullCommit)
    {
        _displayController.Refresh();
        _displayController.RefreshSelector(Logic.RefreshType.Force);
    }
}
