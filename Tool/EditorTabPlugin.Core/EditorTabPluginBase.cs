using Gum.ProjectServices.Editing;
using CommunityToolkit.Mvvm.Messaging;
using EditorTabPlugin_XNA.Services;
using EditorTabPlugin_XNA.ViewModels;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Dialogs;
using Gum.Input;
using Gum.Localization;
using Gum.Logic;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins.BaseClasses;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Gum.Plugins.InternalPlugins.EditorTab.Views;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Plugins.ScrollBarPlugin;
using Gum.ProjectServices;
using Gum.PropertyGridHelpers;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.Services.Fonts;
using Gum.Settings;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Undo;
using Gum.ViewModels;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Extensions.Options;
using Microsoft.Xna.Framework.Graphics;
using Newtonsoft.Json.Linq;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Drawing;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ToolsUtilities;

namespace Gum.Plugins.InternalPlugins.EditorTab;

/// <summary>
/// The editor tab, complete except for what a UI framework must supply: the canvas control
/// (<see cref="CreateCanvas"/>), the tab's layout with its toolbar and scroll bars
/// (<see cref="BuildEditorTab"/>), the right-click menu (<see cref="ShowContextMenu"/>), and the
/// optional shader resolver. Each head derives an exported plugin from this and implements those.
/// The head also owns its drag and drop reader and feeds the neutral
/// <see cref="WireframeDropPayload"/> to <see cref="DecideWireframeDropAccepted"/> and
/// <see cref="HandleWireframeDrop"/>.
/// </summary>
#pragma warning disable CA1001 // Types that own disposable fields should be disposable - This is never disposed so suppressing this
public abstract class EditorTabPluginBase : PluginBase, IPriorityPlugin, IRecipient<UiBaseFontSizeChangedMessage>, IRecipient<ThemeChangedMessage>, IRecipient<SiblingOrderingChangedMessage>,
    IRecipient<ZoomCanvasToFitSelectionMessage>, IRecipient<ApplicationTeardownMessage>
#pragma warning restore CA1001 // Types that own disposable fields should be disposable
{
    #region Fields/Properties

    #region PropertiesSupportingIncrementalChange

    internal static readonly HashSet<string> PropertiesSupportingIncrementalChange = new HashSet<string>
        {
            "Animate",
            "Alpha",
            "AutoGridHorizontalCells",
            "AutoGridVerticalCells",
            "Blue",
            "CurrentChainName",
            "ChildrenLayout",
            "DropshadowAlpha",
            "DropshadowBlue",
            "DropshadowBlur",
            "DropshadowGreen",
            "DropshadowOffsetX",
            "DropshadowOffsetY",
            "DropshadowRed",
            "FlipHorizontal",
            "Font",
            "FontSize",
            "HasDropshadow",
            "Green",
            "Height",
            "HeightUnits",
            "HorizontalAlignment",
            nameof(GraphicalUiElement.IgnoredByParentLayout),
            nameof(GraphicalUiElement.IgnoredByParentSize),
            "IsBold",
            "IsItalic",
            "IsRenderTarget",
            "MaxLettersToShow",
            nameof(GraphicalUiElement.MaxHeight),
            nameof(Text.MaxNumberOfLines),
            nameof(GraphicalUiElement.MaxWidth),
            nameof(GraphicalUiElement.MinHeight),
            nameof(GraphicalUiElement.MinWidth),
            "OutlineThickness",
            "Red",
            "Rotation",
            "SourceFile",
            "StackSpacing",
            "Text",
            "TextureAddress",
            "TextOverflowVerticalMode",
            "UseCustomFont",
            "UseFontSmoothing",
            "VerticalAlignment",
            "Visible",
            "Width",
            "WidthUnits",
            "X",
            "XOrigin",
            "XUnits",
            "Y",
            "YOrigin",
            "YUnits",
        };
    #endregion


    readonly ScrollbarService _scrollbarService;
    private readonly IElementCameraMemory _elementCameraMemory;
    private readonly IOutputManager _outputManager;
    private readonly LocalizationService _localizationService;
    private readonly ScreenshotService _screenshotService;
    private readonly SelectionManager _selectionManager;

    /// <summary>The canvas's selection manager (hover highlight, handles), for tests.</summary>
    internal SelectionManager CanvasSelectionManager => _selectionManager;

    private readonly IElementCommands _elementCommands;
    private readonly IAddInstanceLogic _addInstanceLogic;
    // The app-wide service, resolved here instead of widening every head's constructor.
    private readonly IProjectRestrictions _projectRestrictions = Locator.GetRequiredService<IProjectRestrictions>();
    private readonly INameVerifier _nameVerifier;
    private readonly SinglePixelTextureService _singlePixelTextureService;
    private readonly IFileDropTargetFilter _fileDropTargetFilter;
    private BackgroundManager _backgroundManager;
    private bool _isXnaInitialized;
    private bool _isCatchUpPending;
    private readonly ISelectedState _selectedState;
    private readonly WireframeCommands _wireframeCommands;
    private readonly IHotkeyManager _hotkeyManager;
    private readonly ISetVariableLogic _setVariableLogic;
    private readonly IUiSettingsService _uiSettingsService;
    private readonly IProjectManager _projectManager;
    private EditorViewModel _editorViewModel;

    /// <summary>The toolbar's view model, for tests; null until <c>StartUp</c> has run.</summary>
    internal EditorViewModel Editor => _editorViewModel;
    private IGridSnapWarningService _gridSnapWarningService;
    private readonly FileLocations _fileLocations;
    private readonly IThemingService _themingService;
    private readonly IUndoManager _undoManager;
    private IDragDropManager _dragDropManager;
    private WireframeCanvasCore _canvas = null!;

    private LayerService _layerService;
    private Func<string, object?>? _renderTargetShaderResolver;
    private EditingManager _editingManager;
    private readonly IVariableInCategoryPropagationLogic _variableInCategoryPropagationLogic;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly ICircularReferenceManager _circularReferenceManager;
    private readonly IFavoriteComponentManager _favoriteComponentManager;
    private readonly IToolFontService _toolFontService;
    private readonly IToolLayerService _toolLayerService;
    // Null until the canvas has a graphics device.
    private CanvasZoomFontCache? _zoomFonts;
    private readonly ICanvasDisplayScale _canvasDisplayScale;
    private readonly IPluginManager _pluginManager;
    private IWireframeEditorFactory _wireframeEditorFactory;
    private readonly PreviewLauncher _previewLauncher;
    private readonly EditorRenderableFactory _editorRenderableFactory;

    // Suppresses the redundant second wireframe rebuild when selecting an element forces its
    // default state (state event rebuilds) and then fires the element event for the same element.
    private readonly WireframeRefreshCoordinator _wireframeRefreshCoordinator = new();

    /// <summary>What the Preview toolbar button launches.</summary>
    internal PreviewLauncher PreviewLauncher => _previewLauncher;

    // This is used to punch through the selected and go back up to the top. More info here:
    // https://github.com/vchelaru/Gum/issues/1810
    public bool IsComponentNoInstanceSelected => _selectedState.SelectedInstance == null && _selectedState.SelectedComponent != null;

    #endregion

    public override string FriendlyName => "Editor Tab Plugin";

    public override bool ShutDown(PluginShutDownReason shutDownReason) => false;
    public override bool CanUserDisable => false;

    #region Head hooks

    /// <summary>Creates the head's canvas control and returns the neutral core it hosts.</summary>
    protected abstract WireframeCanvasCore CreateCanvas(IDialogService dialogService, IOutputManager outputManager, IPluginManager pluginManager);

    /// <summary>
    /// Lays out the editor tab (toolbar over <paramref name="editorViewModel"/>, grid-snap warning,
    /// canvas, scroll bars), hands the scroll bars to <paramref name="scrollbarService"/>, and adds
    /// the tab through the tab manager.
    /// </summary>
    protected abstract void BuildEditorTab(EditorViewModel editorViewModel, ScrollbarService scrollbarService);

    /// <summary>
    /// The resolver that compiles a render-target Container's SourceShaderFile into an Effect for
    /// the preview, or null when the head has none (shaded containers then render unshaded).
    /// </summary>
    protected abstract Func<string, object?>? CreateRenderTargetShaderResolver();

    /// <summary>
    /// Where a head's shader resolver records the files each shader <c>#include</c>s, so editing one reloads the
    /// shader (#7034). Read when the resolver is created, which is after the host has composed.
    /// </summary>
    protected static IShaderIncludeMap ShaderIncludes => Locator.GetRequiredService<IShaderIncludeMap>();

    /// <summary>Whether the head's canvas context menu is showing.</summary>
    protected abstract bool IsContextMenuOpen { get; }

    /// <summary>Shows <paramref name="items"/> as the canvas context menu at the pointer.</summary>
    protected abstract void ShowContextMenu(IReadOnlyList<ContextMenuItemViewModel> items);

    /// <summary>The app-wide base font size changed; heads with sized toolbar buttons update them.</summary>
    protected virtual void OnUiBaseFontSizeChanged(double size)
    {
    }

    /// <summary>The head calls this when its canvas control changes size.</summary>
    protected void OnCanvasResized() => _pluginManager.HandleWireframeResized();

    /// <summary>The head calls this on a right click over the canvas.</summary>
    protected void ShowCanvasContextMenu()
    {
        _editingManager.OnRightClick();
        if (_editingManager.ContextMenuItems.Count > 0)
        {
            ShowContextMenu(_editingManager.ContextMenuItems);
        }
    }

    #endregion

    /// <summary>
    /// Foregrounds the running preview's window when Preview is clicked again; null leaves it to
    /// the preview raising its own window. Read while the base constructor runs, so an override
    /// must not depend on its own fields.
    /// </summary>
    protected virtual IPreviewWindowActivator? PreviewWindowActivator => null;

    protected EditorTabPluginBase(
        ISelectedState selectedState,
        IProjectManager projectManager,
        IGuiCommands guiCommands,
        IOutputManager outputManager,
        LocalizationService localizationService,
        IReorderLogic reorderLogic,
        IAddInstanceLogic addInstanceLogic,
        IVariableInCategoryPropagationLogic variableInCategoryPropagationLogic,
        IWireframeObjectManager wireframeObjectManager,
        FileLocations fileLocations,
        IUndoManager undoManager,
        IDialogService dialogService,
        IHotkeyManager hotkeyManager,
        IElementCommands elementCommands,
        IFileCommands fileCommands,
        ISetVariableLogic setVariableLogic,
        IUiSettingsService uiSettingsService,
        WireframeCommands wireframeCommands,
        IMessenger messenger,
        IThemingService themingService,
        IDragDropManager dragDropManager,
        ICircularReferenceManager circularReferenceManager,
        IFavoriteComponentManager favoriteComponentManager,
        IPluginManager pluginManager,
        IFileWatchIgnoreList fileWatchIgnoreList,
        IProjectState projectState,
        INameVerifier nameVerifier,
        IVariableHighlightState variableHighlightState,
        IDispatcher dispatcher)
    {
        _nameVerifier = nameVerifier;
        _addInstanceLogic = addInstanceLogic;
        _selectedState = selectedState;
        _undoManager = undoManager;
        _projectManager = projectManager;
        _guiCommands = guiCommands;
        _outputManager = outputManager;
        _localizationService = localizationService;
        _variableInCategoryPropagationLogic = variableInCategoryPropagationLogic;
        _wireframeObjectManager = wireframeObjectManager;
        _fileLocations = fileLocations;
        _dialogService = dialogService;
        _hotkeyManager = hotkeyManager;
        _elementCommands = elementCommands;
        _fileCommands = fileCommands;
        _setVariableLogic = setVariableLogic;
        _uiSettingsService = uiSettingsService;
        _wireframeCommands = wireframeCommands;
        _themingService = themingService;
        _dragDropManager = dragDropManager;
        _circularReferenceManager = circularReferenceManager;
        _favoriteComponentManager = favoriteComponentManager;
        _pluginManager = pluginManager;
        _editorRenderableFactory = new EditorRenderableFactory(projectState);

        _scrollbarService = new ScrollbarService(_selectedState, _wireframeObjectManager, _projectManager);
        _elementCameraMemory = new ElementCameraMemory();
        _editingManager = new EditingManager(
            _wireframeObjectManager,
            reorderLogic,
            addInstanceLogic,
            _setVariableLogic,
            _selectedState,
            _circularReferenceManager,
            _favoriteComponentManager,
            _hotkeyManager,
            _projectRestrictions
            );

        _layerService = new Services.LayerService();

        // Plugin-scoped services (not registered in Builder.cs): the editor tab owns the single
        // instance of each and threads it down to the XNA objects it constructs. See issue #3294.
        _toolFontService = new ToolFontService();
        _toolLayerService = new ToolLayerService();
        _canvasDisplayScale = new CanvasDisplayScale();

        _wireframeEditorFactory = new WireframeEditorFactory(
            _hotkeyManager,
            _selectedState,
            _elementCommands,
            _guiCommands,
            _fileCommands,
            _setVariableLogic,
            undoManager,
            _variableInCategoryPropagationLogic,
            _wireframeObjectManager,
            _uiSettingsService,
            _toolFontService,
            _pluginManager,
            _projectManager,
            _canvasDisplayScale,
            _projectRestrictions,
            variableHighlightState);

        _selectionManager = new SelectionManager(
            _selectedState,
            undoManager,
            _editingManager,
            _dialogService,
            _hotkeyManager,
            _wireframeObjectManager,
            _guiCommands,
            _wireframeEditorFactory,
            new NineSliceCoordinateRefresher(),
            new PreciseHitTester(),
            messenger);

        _backgroundManager = new BackgroundManager(_wireframeCommands, messenger, _themingService);
        _screenshotService = new ScreenshotService(_selectionManager, _wireframeCommands, _guiCommands, _dialogService, _backgroundManager, _editorRenderableFactory);
        _singlePixelTextureService = new SinglePixelTextureService();
        _fileDropTargetFilter = new FileDropTargetFilter();
        _gridSnapWarningService = new GridSnapWarningService(_selectionManager);

        IPreviewGumxProjectionService previewGumxProjectionService =
            new PreviewGumxProjectionService(new ConvertProjectToJsonService(fileWatchIgnoreList), new PathCaseSensitivity());
        _previewLauncher = new PreviewLauncher(
            _selectedState,
            _projectManager,
            _outputManager,
            previewGumxProjectionService,
            new PreviewProcessStarter(AppContext.BaseDirectory, PreviewWindowActivator),
            dispatcher,
            isSortByBatchKey: () => ReferenceEquals(Renderer.SiblingOrdering, BatchKeyGroupedOrderer.Instance));

        _editorViewModel = new EditorViewModel(
            _pluginManager,
            _fileCommands,
            _wireframeObjectManager,
            _gridSnapWarningService,
            _projectManager,
            _previewLauncher);

        messenger.RegisterAll(this);
    }

    public override void StartUp()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
        GraphicalUiElement.UpdateFontFromProperties = CustomSetPropertyOnRenderable.UpdateToFontValues;
        GraphicalUiElement.ThrowExceptionsForMissingFiles = CustomSetPropertyOnRenderable.ThrowExceptionsForMissingFiles;
        GraphicalUiElement.AddRenderableToManagers = CustomSetPropertyOnRenderable.AddRenderableToManagers;
        GraphicalUiElement.RemoveRenderableFromManagers = CustomSetPropertyOnRenderable.RemoveRenderableFromManagers;
        GraphicalUiElement.TryGetLocalizationKey = CustomSetPropertyOnRenderable.TryGetLocalizationKey;
        // Without this, CustomSetPropertyOnRenderable.LocalizationService defaults (via
        // RenderingLibrary.SystemManagers' "??= new LocalizationService()") to a separate,
        // permanently-empty instance - distinct from this plugin's DI-injected _localizationService,
        // the one FileCommands.LoadLocalizationFile actually populates. Unwired, every
        // SetProperty("Text", ...) translate (the tool's and the runtime-shared path alike) reads an
        // empty database and passes the string ID through untouched, no matter what's loaded or what
        // CurrentLanguage is set to.
        CustomSetPropertyOnRenderable.LocalizationService = _localizationService;
        // Backs the "Show Localization" project setting: WireframeObjectManager calls this before
        // rebuilding the wireframe so every SetProperty("Text", ...) - not just the tool's own
        // ApplyLocalization sweep - either translates or passes the raw string ID through unchanged.
        GraphicalUiElement.SetLocalizationEnabled = enabled =>
            CustomSetPropertyOnRenderable.LocalizationService = enabled ? _localizationService : null;
        IFontManager fontManager = Locator.GetRequiredService<IFontManager>();
        CustomSetPropertyOnRenderable.FontService = fontManager;
        fontManager.FailedFontsForgotten += CustomSetPropertyOnRenderable.ClearKnownUnresolvableFonts;
        // Gum core ships no shader loader, so the tool registers a resolver that compiles a
        // render-target Container's SourceShaderFile (.fx) into an Effect at runtime (ShadowDusk),
        // letting the WYSIWYG preview render shaded containers. Mirrors FontService above.
        // Wrapped so a successful compile is reported to the Output window — the resolver only
        // surfaces failures (via PropertyAssignmentError), so without this a working shader is
        // silent and users can't tell it actually compiled.
        _renderTargetShaderResolver = CreateRenderTargetShaderResolver();
        CustomSetPropertyOnRenderable.RenderTargetEffectResolver = ResolveAndReportRenderTargetShader;
        // The Variables tab lists the parameters a container's compiled shader declares.
        global::RenderingLibrary.Graphics.ShaderParameterReader.Reader = effect =>
            effect is Microsoft.Xna.Framework.Graphics.Effect xnaEffect
                ? global::RenderingLibrary.Graphics.EffectShaderParameters.Read(xnaEffect)
                : new List<global::RenderingLibrary.Graphics.ShaderParameterInfo>();
        CustomSetPropertyOnRenderable.PropertyAssignmentError += HandlePropertyAssignmentError;

        // The Preview button and the preview process need no canvas, so they listen from the start.
        // The canvas's events are wired once the render surface is ready: until then nothing there
        // can draw, and the startup project loads before the surface exists.
        AssignPreviewEvents();
        this.XnaInitialized += HandleXnaInitialized;

        AddMenuEntry(new[] { "File", "Export", "Export as Image" }, _screenshotService.ExportAsImage, ContextMenuIconKeys.ExportImage);
        BeforeRender += _screenshotService.HandleBeforeRender;
        AfterRender += _screenshotService.HandleAfterRender;

        HandleWireframeInitialized();

    }

    private void HandlePropertyAssignmentError(string obj)
    {
        _guiCommands.PrintOutput(obj);
    }

    /// <summary>
    /// Where a head's shader resolver reports a shader that stopped compiling while the preview keeps
    /// the last version that worked (the Output tab).
    /// </summary>
    protected void ReportShaderError(string message) => ShaderReporter.ReportError(message);

    private RenderTargetShaderReporter? _shaderReporter;

    private RenderTargetShaderReporter ShaderReporter =>
        _shaderReporter ??= new RenderTargetShaderReporter(message => _guiCommands.PrintOutput(message));

    // Compiles the .fx via the tool-side resolver and, on success, reports it to the Output window.
    // The resolver only ever logs failures (it throws, which AssignSourceShaderFileOnContainer turns
    // into a PropertyAssignmentError), so a working shader would otherwise compile silently. A
    // successful return is logged here; failures keep propagating to the existing error path. Note
    // the underlying effect is cached by path in LoaderManager, so this fires once per actual
    // compile (a cache hit skips the resolver), which is exactly the "it compiled" signal we want.
    private object? ResolveAndReportRenderTargetShader(string absolutePath) =>
        ShaderReporter.ResolveAndReport(_renderTargetShaderResolver, absolutePath);

    private void AssignPreviewEvents()
    {
        this.ElementSelected += element =>
        {
            _editorViewModel.UpdateHasSelectedElement(element);
            _previewLauncher.PushSelection(element);
        };
        // Selecting an instance with no element selected changes the selected element without
        // raising ElementSelected, so the Preview button hears about it here (#6990). A cleared
        // instance is followed by ElementSelected when an element remains selected.
        this.InstanceSelected += (element, instance) =>
        {
            if (instance != null)
            {
                _editorViewModel.UpdateHasSelectedElement(element);
            }
        };
        // Picking a state in the tool re-shows the previewed element in that state (issue #4856).
        this.ReactToStateSaveSelected += _ => _previewLauncher.PushSelection(_selectedState.SelectedElement);
        this.ElementDelete += element =>
        {
            UnpinPreviewIf(element);
            _elementCameraMemory.Forget(element);
        };
        // The preview loads its element by name and a rename (also a folder rename, a move into a
        // folder, or an undo of those) selects nothing new, so re-send the new name. A pinned
        // preview stays pinned to the renamed element (#7184).
        this.ElementRename += (element, _) => _previewLauncher.ReactToElementRenamed(element);

        // Keeps a live .gumx preview session's temp JSON copy in sync with the real, edited project
        // (issue #4748) - the Native AOT preview build can't parse .gumx itself, so its hot-reload
        // watcher only ever sees the temp copy, not the user's actual edits, unless something
        // re-converts on every save. No-ops when no such preview is currently running.
        this.AfterElementSave += _ => _previewLauncher.RefreshIfRunning();
        this.AfterProjectSave += _ => _previewLauncher.RefreshIfRunning();

        this.ProjectLoad += save =>
        {
            _elementCameraMemory.Clear();
            _previewLauncher.ReactToProjectLoaded(save);
        };
    }

    private void AssignEvents()
    {
        this.CreateGraphicalUiElement += HandleCreateGraphicalUiElement;

        this.ReactToStateSaveSelected += HandleStateSelected;

        this.InstanceSelected += HandleInstanceSelected;
        this.InstanceReordered += HandleInstanceReordered;
        this.InstanceDelete += HandleInstanceDelete;

        this.ElementSelected += HandleElementSelected;
        this.ElementSelected += _scrollbarService.HandleElementSelected;
        // After the scroll bars resize to the element, so the restored camera's bars land in range.
        this.ElementSelected += RestoreElementCamera;
        this.ElementDelete += HandleElementDeleted;

        this.BehaviorSelected += HandleBehaviorSelected;

        this.VariableSet += HandleVariableSet;
        this.VariableSetLate += HandleVariableSetLate;

        this.CategoryDelete += HandleCategoryDelete;
        this.TryHandleDelete += HandleDelete;

        this.StateDelete += HandleStateDelete;

        this.CameraChanged += _scrollbarService.HandleCameraChanged;

        this.WireframeResized += _scrollbarService.HandleWireframeResized;
        this.WireframeRefreshed += HandleWireframeRefreshed;
        this.WireframePropertyChanged += HandleWireframePropertyChanged;

        this.GetWorldCursorPosition += HandleGetWorldCursorPosition;

        this.IpsoSelected += HandleIpsoSelected;
        this.SetHighlightedIpso += HandleSetHighlightedElement;
        _selectionManager.HighlightedIpsoChanged += HandleHighlightedIpsoChanged;

        this.ProjectLoad += HandleProjectLoad;
        this.ReactToFileChanged += file => _zoomFonts?.ForgetFontFile(file);
        this.ProjectPropertySet += HandleProjectPropertySet;

        this.CreateRenderableForType += HandleCreateRenderableForType;
        this.GetSelectedIpsos += HandleGetSelectedIpsos;

        this.AfterUndo += HandleAfterUndo;

    }

    private void HandleBehaviorSelected(BehaviorSave? save)
    {
        _wireframeObjectManager.RefreshAll(false);
    }

    private Vector2? HandleGetWorldCursorPosition(IGumCursorState cursor)
    {
        Renderer.Self.Camera.ScreenToWorld(cursor.X, cursor.Y,
                                   out float worldX, out float worldY);

        return new Vector2(worldX, worldY);
    }

    List<IPositionedSizedObject> ipsosToReturn = new List<IPositionedSizedObject>();
    private IEnumerable<IPositionedSizedObject>? HandleGetSelectedIpsos()
    {
        ipsosToReturn.Clear();

        if (_selectedState.SelectedInstance != null)
        {
            foreach (var instance in _selectedState.SelectedInstances)
            {
                var representation = _wireframeObjectManager.GetRepresentation(instance);
                if (representation != null)
                {
                    ipsosToReturn.Add(representation);
                }
            }
        }
        else if (_selectedState.SelectedElement != null)
        {
            var representation = _wireframeObjectManager.GetRepresentation(_selectedState.SelectedElement);
            if (representation != null)
            {
                ipsosToReturn.Add(representation);
            }
        }

        return ipsosToReturn;

    }

    private IRenderableIpso? HandleCreateRenderableForType(string type)
    {
        return _editorRenderableFactory.CreateRenderableForType(type, SystemManagers.Default);
    }

    private GraphicalUiElement? HandleCreateGraphicalUiElement(ElementSave elementSave)
    {
        var toReturn = elementSave.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
        toReturn.AddToManagers(SystemManagers.Default, _layerService.MainEditorLayer);
        UpdateTextOutlines(toReturn);
        _editorRenderableFactory.ShowOnlyOutlinesOwnedBy(toReturn);
        return toReturn;
    }


    private void UpdateTextOutlines(GraphicalUiElement rootGue)
    {
        if (rootGue.Component is Text text)
        {
            text.RenderBoundary = _projectManager.ShowTextOutlines;
        }
        if (rootGue.Children != null)
        {
            foreach (var child in rootGue.Children)
            {
                if (child is GraphicalUiElement gue)
                {
                    UpdateTextOutlines(gue);
                }
            }
        }
        else
        {
            foreach (var child in rootGue.ContainedElements)
            {
                UpdateTextOutlines(child);
            }
        }
    }

    private bool HandleDelete()
    {
        return _selectionManager.TryHandleDelete();
    }

    private void HandleWireframeRefreshed()
    {
        _editorViewModel.RefreshCanvasSize();

        _canvas.UpdateCanvasBoundsToProject();

        _selectionManager.Refresh();
    }

    private void HandleAfterUndo()
    {
        _selectionManager.Refresh();

        // reset everything. This is slow, but is easy
        _wireframeObjectManager.RefreshAll(true);
    }

    private void HandleIpsoSelected(IPositionedSizedObject? ipso)
    {
        _selectionManager.SelectedGue = ipso as GraphicalUiElement;
    }

    private void HandleVariableSet(ElementSave? save1, InstanceSave? save2, string arg3, object? arg4, bool isFullCommit)
    {
        _selectionManager.Refresh();
    }

    private void HandleSetHighlightedElement(GraphicalUiElement? whatToHighlight)
    {
        _selectionManager.HighlightedIpso = whatToHighlight;
    }

    private void HandleHighlightedIpsoChanged(IPositionedSizedObject? ipso)
    {
        _pluginManager.HighlightTreeNode(ipso);
    }

    private void HandleStateDelete(StateSave save)
    {
        _selectionManager.Refresh();

    }

    private void HandleCategoryDelete(StateSaveCategory category)
    {
        _selectionManager.Refresh();
    }

    private void HandleInstanceDelete(ElementSave? save1, InstanceSave save2)
    {
        _selectionManager.Refresh();
    }

    private void HandleInstanceReordered(InstanceSave save)
    {
        _selectionManager.Refresh();

        _wireframeObjectManager.RefreshAll(true);
    }

    private void HandleWireframePropertyChanged(string name)
    {
        if(name == nameof(WireframeCommands.AreHighlightsVisible))
        {
            _selectionManager.AreHighlightsVisible = 
                _wireframeCommands.AreHighlightsVisible;
        }
        else if(name == nameof(WireframeCommands.AreRulersVisible))
        {
            _canvas.RulersVisible =
                _wireframeCommands.AreRulersVisible;
        }
        else if(name == nameof(WireframeCommands.AreCanvasBoundsVisible))
        {
            _canvas.CanvasBoundsVisible =
                _wireframeCommands.AreCanvasBoundsVisible;
        }
        else if (name == nameof(WireframeCommands.IsGridOverlayVisible))
        {
            _canvas.IsGridOverlayVisible =
                _wireframeCommands.IsGridOverlayVisible;
        }
        else if (name == nameof(WireframeCommands.GridSize))
        {
            _canvas.GridSize =
                _wireframeCommands.GridSize;
        }
    }

    private void HandleProjectLoad(GumProjectSave save)
    {
        _isCatchUpPending = false;
        _editorViewModel.HandleProjectLoad(save);

        _canvas.UpdateCanvasBoundsToProject();
        _zoomFonts?.Clear();

        _selectionManager.RestrictToUnitValues =
            save.RestrictToUnitValues;

        _wireframeCommands.IsBackgroundGridVisible =
            save.ShowCheckerBackground;

        _selectionManager.SnapToGrid = save.SnapToGrid;
        _selectionManager.GridSize = save.GridSize;
        // No separate "show grid" setting - the overlay is only visible while snap is on.
        _wireframeCommands.IsGridOverlayVisible = save.SnapToGrid;
        _wireframeCommands.GridSize = save.GridSize;
        _editorViewModel.RefreshGridSnapWarning();

        _wireframeObjectManager.RefreshAll(true);

        AdjustTextureFilter();
    }

    private void HandleProjectPropertySet(string propertyName)
    {
        if(propertyName == nameof(GumProjectSave.TextureFilter))
        {
            AdjustTextureFilter();
        }

        GumProjectSave? project = _projectManager.GumProjectSave;
        if (project == null)
        {
            return;
        }

        if (propertyName == nameof(GumProjectSave.RestrictToUnitValues))
        {
            _selectionManager.RestrictToUnitValues =
                project.RestrictToUnitValues;
        }
        else if (propertyName == nameof(GumProjectSave.ShowCheckerBackground))
        {
            _wireframeCommands.IsBackgroundGridVisible =
                project.ShowCheckerBackground;
        }
        else if (propertyName == nameof(GumProjectSave.SnapToGrid))
        {
            // No separate "show grid" setting - the overlay is only visible while snap is on.
            _selectionManager.SnapToGrid =
                project.SnapToGrid;
            _wireframeCommands.IsGridOverlayVisible =
                project.SnapToGrid;
            _editorViewModel.RefreshGridSnapWarning();
        }
        else if (propertyName == nameof(GumProjectSave.GridSize))
        {
            _selectionManager.GridSize =
                project.GridSize;
            _wireframeCommands.GridSize =
                project.GridSize;
        }
        else if (propertyName == nameof(GumProjectSave.SinglePixelTextureFile) ||
            propertyName == nameof(GumProjectSave.SinglePixelTextureTop) ||
            propertyName == nameof(GumProjectSave.SinglePixelTextureLeft) ||
            propertyName == nameof(GumProjectSave.SinglePixelTextureRight) ||
            propertyName == nameof(GumProjectSave.SinglePixelTextureBottom))
        {
            _singlePixelTextureService.RefreshSinglePixelTexture(project);

            _wireframeObjectManager.RefreshAll(forceLayout: true, forceReloadTextures: true);
        }
    }

    private void AdjustTextureFilter()
    {
        var project = ObjectFinder.Self.GumProjectSave;
        Layer? mainEditorLayer = _layerService.MainEditorLayer;

        if (project != null && mainEditorLayer != null)
        {
            switch(project.TextureFilter)
            {
                case nameof(TextureFilter.Linear):
                    mainEditorLayer.IsLinearFilteringEnabled = true;
                    break;
                case nameof(TextureFilter.Point):
                default:
                    mainEditorLayer.IsLinearFilteringEnabled = false;

                    break;
            }
        }
    }

    private void HandleElementDeleted(ElementSave save)
    {
        _wireframeObjectManager.RefreshAll(true);
    }

    private void UnpinPreviewIf(ElementSave element)
    {
        if (_previewLauncher.PinnedElement == element)
        {
            _previewLauncher.Unpin();
        }
    }

    // Returns to where the user left the element's camera, if they moved it there (#5854).
    private void RestoreElementCamera(ElementSave? element)
    {
        if (!_isXnaInitialized)
        {
            return;
        }

        // The view the user is leaving is the one a wheel zoom in progress ends on.
        _canvas.FinishZoomAnimation();
        Camera camera = _canvas.SystemManagers.Renderer.Camera;
        CameraView current = new CameraView(camera.X, camera.Y, _editorViewModel.PercentZoomLevel.Value);
        if (_elementCameraMemory.Show(element, current) is not { } remembered)
        {
            return;
        }

        MoveCamera(camera, remembered.ZoomPercent, remembered.X, remembered.Y);
    }

    private void MoveCamera(Camera camera, int zoomPercent, float x, float y)
    {
        _editorViewModel.PercentZoom = zoomPercent;
        camera.X = x;
        camera.Y = y;
        _pluginManager.CameraChanged();
    }

    void IRecipient<UiBaseFontSizeChangedMessage>.Receive(UiBaseFontSizeChangedMessage message)
    {
        OnUiBaseFontSizeChanged(message.Size);
    }

    private void HandleVariableSetLate(ElementSave? element, InstanceSave? instance, string unqualifiedName, object? oldValue,
        bool isFullCommit)
    {
        /////////////////////////////Early Out//////////////////////////
        if(element == null)
        {
            // This could be a variable on a behavior or instance in a behavior. If so, we don't show anything in the editor
            return;
        }
        ////////////////////////////End Early Out///////////////////////

        var qualifiedName = unqualifiedName;
        if (instance != null)
        {
            qualifiedName = instance.Name + "." + qualifiedName;
        }

        StateSave? state = _selectedState.SelectedStateSave ?? element.DefaultState;

        // This method could be called...
        // 1. Directly on an element or instance when the user edits a value
        // 2. Indirectly, as a result of a variable reference
        // If it's (2), then that means the element that is being
        // edited may not be the current element, and in that case
        // we shouldn't use _selectedState.SelectedStateSave.
        if(_selectedState.SelectedElements.Contains(element) == false)
        {
            state = element.DefaultState;
        }

        if (state == null)
        {
            // Unreachable for a loaded element, which always has a default state.
            return;
        }

        var value = state.GetValue(qualifiedName);

        var areSame = value == null && oldValue == null;
        if (!areSame && value != null)
        {
            areSame = value.Equals(oldValue);
        }

        var unqualifiedMember = qualifiedName;
        if(qualifiedName.Contains("."))
        {
            unqualifiedMember = qualifiedName.Substring(qualifiedName.LastIndexOf('.') + 1);
        }

        // Inefficient but let's do this for now - we can make it more efficient later
        // November 19, 2019
        // While this is inefficient
        // at runtime, it is *really*
        // inefficient for debugging. If
        // a set value fails, we have to trace
        // the entire variable assignment and that
        // can take forever. Therefore, we're going to
        // migrate towards setting the individual values
        // here. This can expand over time to just exclude
        // the RefreshAll call completely....but I don't know
        // if that will cause problems now, so instead I'm going
        // to do it one by one:
        var handledByDirectSet = false;

        // True when the edited file was already cached, so the rebuild reloads the whole cache from disk.
        var fileWasCached = false;

        var supportsIncrementalChange = PropertiesSupportingIncrementalChange.Contains(unqualifiedMember);

        // A Forms-promoted alias (e.g. Spacing, Orientation) is not itself a visual property, but a
        // behavior ToolOnlyVariableReference drives one or more underlying visual variables from it
        // (Spacing -> StackSpacing, Orientation -> ChildrenLayout). Those underlying variables were
        // just materialized into the state by BehaviorToolOnlyReferencesApplier and are themselves
        // incrementally updatable, so resolve them and take the fast in-place path instead of a full
        // RefreshAll on every scrub tick (issue #3191).
        var aliasDrivenMembers = BehaviorToolOnlyReferencesApplier
            .GetUnderlyingMembersDrivenBy(element, instance, unqualifiedMember)
            .Where(PropertiesSupportingIncrementalChange.Contains)
            .ToList();

        var canIncrementallyUpdate = supportsIncrementalChange || aliasDrivenMembers.Count > 0;

        // If the values are the same they may have been set to be the same by a plugin that
        // didn't allow the assignment, so don't go through the work of saving and refreshing.
        // Update January 19, 2025 - actually for incrmeental changes just use it, it will be fast
        if (!areSame || canIncrementallyUpdate)
        {
            // A file already in the cache is reloaded from disk, so the rebuild below drops the whole cache.
            // Disposing only this file's entry would leave other cached content (an animation chain list's
            // frames, other elements' sprites) holding the disposed texture, which crashes the canvas when
            // they are drawn.
            VariableSave? editedVariable = element != null ? ObjectFinder.Self.GetRootVariable(qualifiedName, element) : null;
            fileWasCached = EditedFileReload.IsCachedFileEdit(editedVariable, value,
                key => global::RenderingLibrary.Content.LoaderManager.Self.GetDisposable(key) != null);
            if (editedVariable?.IsFile == true)
            {
                Gum.Wireframe.TextureDiagnostics.Note($"SourceFile edit: value='{value}' cachedBefore={fileWasCached}");
            }

            // if a deep reference is set, then this is more complicated than a single variable assignment, so we should
            // force everything. This makes debugging a little more difficult, but it keeps the wireframe accurate without having to track individual assignments.
            if (canIncrementallyUpdate &&
            // June 19, 2024 - if the value is null (from default assignment), we
            // can't set this single value - it requires a recursive variable finder.
            // for simplicity (for now?) we will just refresh all:
                value != null &&

                (instance != null || _selectedState.SelectedComponent != null || _selectedState.SelectedStandardElement != null))
            {
                // this assumes that the object having its variable set is the selected instance. If we're setting
                // an exposed variable, this is not the case - the object having its variable set is actually the instance.
                //GraphicalUiElement gue = _wireframeObjectManager.GetSelectedRepresentation();
                GraphicalUiElement? gue = null;
                if (instance != null)
                {
                    gue = _wireframeObjectManager.GetRepresentation(instance);
                }
                else
                {
                    gue = _wireframeObjectManager.GetSelectedRepresentation();
                }

                // A file that was already loaded is reloaded from disk, so the whole screen is rebuilt for sure.
                var disposedFile = fileWasCached;

                if (gue != null)
                {
                    // The directly-changed member maps to a visual property only when it is itself
                    // incrementally supported; a Forms alias (e.g. Spacing) has no matching GUE property,
                    // so pushing it would be a no-op - skip it and push the underlying member(s) instead.
                    var didPush = false;
                    var pushFailed = false;
                    try
                    {
                        if (supportsIncrementalChange)
                        {
                            gue.SetProperty(unqualifiedMember, value);
                            didPush = true;
                        }

                        // Push each underlying visual variable the alias drives, using the value the
                        // behavior applier already materialized into the state. If none resolved (e.g. the
                        // edit was on a non-default state, where the applier doesn't materialize), didPush
                        // stays false so we fall back to RefreshAll rather than silently skipping the update.
                        foreach (var aliasMember in aliasDrivenMembers)
                        {
                            var aliasQualifiedName = instance != null ? instance.Name + "." + aliasMember : aliasMember;
                            var aliasValue = state.GetValue(aliasQualifiedName);
                            if (aliasValue != null)
                            {
                                gue.SetProperty(aliasMember, aliasValue);
                                didPush = true;
                            }
                        }
                    }
                    catch (Exception exception)
                    {
                        // A value the runtime object rejects (#9336). The rebuild below meets it again and
                        // reports it, and this plugin stays enabled.
                        Gum.Diagnostics.ToolLog.WriteException($"Pushing {qualifiedName} onto the canvas failed; rebuilding", exception);
                        pushFailed = true;
                    }

                    if (!pushFailed)
                    {
                        // A state layered on the edited one (a forced category state, #9222) may set the same variable.
                        if (didPush)
                        {
                            _wireframeObjectManager.ReapplySelectedStateLayers();
                        }
                        _wireframeObjectManager.RootGue?.ApplyVariableReferences(state);
                        _wireframeObjectManager.ResetRestrictedVariables();

                        handledByDirectSet = didPush && !disposedFile;

                        if (unqualifiedMember == "SourceFile")
                        {
                            gue.TryGetTexture(out object? shownTexture);
                            Gum.Wireframe.TextureDiagnostics.Note(
                                $"SourceFile set on {qualifiedName} value='{value}' relativeDirectory='{ToolsUtilities.FileManager.RelativeDirectory}' " +
                                $"disposedCachedFile={disposedFile} handledByDirectSet={handledByDirectSet} " +
                                $"gueType={gue.GetType().Name} textureAfterSet={Gum.Wireframe.TextureDiagnostics.Describe(shownTexture)}");
                        }
                    }
                }
            }

            if (!handledByDirectSet)
            {
                _wireframeObjectManager.RefreshAll(true, forceReloadTextures: fileWasCached);

                if (unqualifiedMember == "SourceFile")
                {
                    GraphicalUiElement? rebuilt = instance != null ? _wireframeObjectManager.GetRepresentation(instance) : null;
                    object? rebuiltTexture = null;
                    rebuilt?.TryGetTexture(out rebuiltTexture);
                    Gum.Wireframe.TextureDiagnostics.Note(
                        $"SourceFile {qualifiedName} value='{value}' went through RefreshAll; textureAfterRefresh={Gum.Wireframe.TextureDiagnostics.Describe(rebuiltTexture)}");
                }
            }


            _selectionManager.Refresh();
        }

        // Late, not in HandleVariableSet: the selected gue only carries the new units once the
        // wireframe has been updated above, and the note reads its units.
        _editorViewModel.RefreshGridSnapWarning();
    }

    // When a new element is selected, its default state is selected too, so both
    // HandleStateSelected and HandleElementSelected fire in one cascade. The redundant second
    // rebuild is now suppressed via _wireframeRefreshCoordinator (issue #3212).
    private void HandleElementSelected(ElementSave? save)
    {
        // Selecting an element forces its default state first, so HandleStateSelected has already
        // rebuilt the wireframe for this element earlier in the same synchronous cascade. Skip the
        // redundant rebuild here, but still refresh the selection visuals.
        if (_wireframeRefreshCoordinator.ShouldRebuildOnElementSelected(save))
        {
            _wireframeObjectManager.RefreshAll(forceLayout: true);
        }

        _selectionManager.Refresh();
    }

    private void HandleInstanceSelected(ElementSave? element, InstanceSave? instance)
    {
        _wireframeObjectManager.RefreshAll(forceLayout: false);
        _editingManager.RefreshContextMenu();
        _selectionManager.WireframeEditor?.UpdateAspectRatioForGrabbedIpso();
        _selectionManager.Refresh();
        _editorViewModel.RefreshGridSnapWarning();
    }

    private void HandleXnaInitialized()
    {
        _canvas.Initialize(
            _hotkeyManager,
            _selectionManager,
            _dragDropManager,
            _editorViewModel,
            _projectManager,
            _toolFontService,
            _toolLayerService,
            _canvasDisplayScale);
        var systemManagers = _canvas.SystemManagers;


        // _layerService must be created after _wireframeControl so that the SystemManagers.Default are assigned
        _layerService.Initialize();
        _selectionManager.Initialize(
            _layerService.OverlayLayer,
            Renderer.Self.Camera,
            InputLibrary.Cursor.Self,
            new Gum.Wireframe.Editors.Visuals.SelectionRectangleVisual(_layerService.OverlayLayer, _canvasDisplayScale),
            new GraphicalOutline(_layerService.OverlayLayer, _canvasDisplayScale),
            new HighlightManager(_layerService.OverlayLayer, _canvasDisplayScale),
            _canvasDisplayScale);

        _canvas.ShareLayerReferences(_layerService);

        _zoomFonts = new CanvasZoomFontCache(
            new KernSmithCanvasFontMaker(Renderer.Self.GraphicsDevice
                ?? throw new InvalidOperationException("The canvas must have a graphics device before its fonts are set up.")),
            TimeProvider.System, _outputManager.AddError,
            describeTextsOf: font => UnsourcedTextFonts.Describe(_wireframeObjectManager.AllIpsos, font));
        CustomSetPropertyOnRenderable.ResolvedFontSources = _zoomFonts.Sources;
        Renderer.Self.SpriteRenderer.GlyphFontSource = _zoomFonts;

        // This must be initialized *after* ShareLayerReferences since that
        // creates the rulers
        if (_canvas.TopRuler == null || _canvas.LeftRuler == null)
        {
            throw new InvalidOperationException("ShareLayerReferences must create the rulers before the editor view initializes.");
        }
        _editorViewModel.InitializeXnaView(systemManagers,
            _canvas.TopRuler,
            _canvas.LeftRuler);

        _editingManager.Initialize(() => IsContextMenuOpen);

        _backgroundManager.Initialize(_canvas.SystemManagers);

        _scrollbarService.HandleXnaInitialized();


        _canvas.CameraChanged += () =>
        {
            _pluginManager.CameraChanged();
        };

        // Apply FrameRate, but keep it within sane limits
        float frameRate = Math.Max(Math.Min(_projectManager.FrameRate, 60), 10);
        _canvas.DesiredFramesPerSecond = frameRate;

        IEffectiveThemeSettings themeSettings = _themingService.EffectiveSettings;
        ApplyThemeSettings(themeSettings);

        // XnaUpdate (wired up in HandleWireframeInitialized, which runs earlier during startup)
        // can fire before this event handler runs, since WPF's CompositionTarget.Rendering isn't
        // gated on it. Only once every managers' Initialize() call above has actually completed is
        // it safe for their Activity() to run.
        _isXnaInitialized = true;

        AssignEvents();
        RequestCatchUpWithProjectAndSelection();
    }

    /// <summary>
    /// Shows the loaded project and selection on the canvas once the current dispatcher work is
    /// done. Called when the render surface becomes ready; internal so tests can repeat it.
    /// </summary>
    internal void RequestCatchUpWithProjectAndSelection()
    {
        // After every plugin has heard about the surface, as a project load always was: the
        // Texture Coordinates canvas, which initializes after this one, takes over the content
        // loader that the wireframe's textures load through.
        _isCatchUpPending = true;
        if (SynchronizationContext.Current is { } uiContext)
        {
            uiContext.Post(_ => CatchUpWithProjectAndSelection(), null);
        }
        else
        {
            CatchUpWithProjectAndSelection();
        }
    }

    // The startup project loads, and may select an element, before the render surface exists,
    // while this plugin is not yet listening; the canvas shows both now. A project load heard in
    // the meantime has already shown its project, and its selection arrives through events.
    private void CatchUpWithProjectAndSelection()
    {
        if (!_isCatchUpPending)
        {
            return;
        }

        if (_projectManager.GumProjectSave is { } project)
        {
            // Rebuilds the wireframe for whatever is selected.
            HandleProjectLoad(project);
        }

        ElementSave? element = _selectedState.SelectedElement;
        _scrollbarService.HandleElementSelected(element);
        _editingManager.RefreshContextMenu();
        _selectionManager.Refresh();
    }

    /// <summary>
    /// Whether a drag carrying <paramref name="payload"/> may drop on the canvas. With
    /// <paramref name="reportBlockedReason"/> a rejection is explained in the Output tab; a head
    /// passes false for the per-move re-evaluation so the reason prints once per drag.
    /// </summary>
    protected internal bool DecideWireframeDropAccepted(WireframeDropPayload payload, bool reportBlockedReason)
    {
        DragAcceptDecision decision = _dragDropManager.DecideWireframeDragEffect(
            payload.HasFileDrop, payload.HasNodes);

        // A Standards-palette chip is accepted like a dragged Standard node: the drop creates an
        // instance of that type on the open Screen/Component at the cursor position.
        if (decision.Accept || payload.HasStandardChip)
        {
            return true;
        }

        if (reportBlockedReason && decision.BlockedReason != null)
        {
            _guiCommands.PrintOutput($"File drag rejected: {decision.BlockedReason}.");
        }
        return false;
    }

    protected internal void HandleWireframeDrop(WireframeDropPayload payload)
    {
        switch (payload.ResolveAction())
        {
            case WireframeDropAction.StandardChip standardChip:
                // Create + position an instance of the chip's type, reusing the same path as a
                // dragged Standard node.
                if (ObjectFinder.Self.GetStandardElement(standardChip.StandardElementTypeName) is { } standardElement)
                {
                    _dragDropManager.OnNodeObjectDroppedInWireframe(standardElement, FindInstanceUnderCursorForDrop());
                }
                break;

            case WireframeDropAction.Nodes nodes:
                InstanceSave? instanceUnderCursor = FindInstanceUnderCursorForDrop();
                foreach (object draggedObject in nodes.Tags)
                {
                    _dragDropManager.OnNodeObjectDroppedInWireframe(draggedObject, instanceUnderCursor);
                }
                break;

            case WireframeDropAction.FileDrop fileDrop:
                // Wrapped in try/catch because exceptions thrown inside an OLE drop handler are
                // swallowed by the drag loop — a failed drop then looks like drag+drop silently
                // "stopped working". Surfacing it in the output window makes the failure
                // diagnosable (#3128).
                try
                {
                    HandleWireframeFileDrop(fileDrop.Files);
                }
                catch (Exception ex)
                {
                    _outputManager.AddError($"Drag+drop failed while handling the dropped file(s): {ex}");
                }
                break;
        }
    }

    private void HandleWireframeFileDrop(string[] files)
    {
        if (!CanDrop())
        {
            return;
        }

        // One user drop action (whether it sets a variable on an existing instance/component or
        // creates one or more new instances) should record as a single undo entry, even though it
        // may set several related variables (e.g. SourceFile + Animate + CurrentChainName - #4824).
        using var undoLock = _undoManager.RequestLock();

        float worldX, worldY;
        Renderer.Self.Camera.ScreenToWorld(InputLibrary.Cursor.Self.X, InputLibrary.Cursor.Self.Y, out worldX, out worldY);

        var handled = false;
        bool shouldUpdate = false;

        // If only one file was dropped, see if we're over an instance that can take a file
        if (files.Length == 1)
        {
            if (!_dragDropManager.IsValidExtensionForFileDrop(files[0]))
            {
                _guiCommands.PrintOutput($"File drop ignored: \"{System.IO.Path.GetFileName(files[0])}\" is not a supported texture or font file.");
                handled = true;
            }
        }

        if (!handled)
        {
            TryHandleFileDropOnInstance(worldX, worldY, files, ref handled, ref shouldUpdate);
        }

        if (!handled)
        {
            TryHandleFileDropOnComponent(worldX, worldY, files, ref handled, ref shouldUpdate);
        }


        if (!handled)
        {
            string[] validFiles = files
                .Where(f => _dragDropManager.IsValidExtensionForFileDrop(f))
                .ToArray();

            if (validFiles.Length == 0)
            {
                _guiCommands.PrintOutput("File drop ignored: none of the dropped files are supported texture or font files.");
            }

            List<string> outsideProjectFiles = validFiles
                .Where(f => !FileManager.IsRelativeTo(f, _fileLocations.ProjectFolder))
                .ToList();

            bool cancelDrop = false;

            if (outsideProjectFiles.Count >= 2)
            {
                cancelDrop = !HandleBatchFilesOutsideProject(outsideProjectFiles, ref validFiles);
            }

            if (!cancelDrop)
            {
                foreach (string file in validFiles)
                {
                    string fileName = FileManager.ToStoredFilePath(file, _fileLocations.ProjectFolder);
                    AddNewInstanceForDrop(fileName, worldX, worldY);
                    shouldUpdate = true;
                }

                _setVariableLogic.SetBatchFileCopyDecision(shouldCopy: null);
            }
        }
        if (shouldUpdate)
        {
            _fileCommands.TryAutoSaveCurrentElement();
            _guiCommands.RefreshVariables();

            _wireframeObjectManager.RefreshAll(true);
        }
    }

    /// <summary>
    /// Shows a single consolidated dialog for all files that are outside the project folder,
    /// then either pre-copies them into the project folder (updating <paramref name="validFiles"/>)
    /// or sets the batch copy decision so SetVariableLogic suppresses per-file dialogs.
    /// </summary>
    /// <returns>false if the user cancelled and the drop should be aborted; true otherwise.</returns>
    private bool HandleBatchFilesOutsideProject(List<string> outsideProjectFiles, ref string[] validFiles)
    {
        string fileList = string.Join("\n", outsideProjectFiles.Select(System.IO.Path.GetFileName));
        string message = $"The following {outsideProjectFiles.Count} files are outside the project folder:\n\n{fileList}\n\nWhat would you like to do?";

        DialogChoices<string> choices = new()
        {
            ["reference-current"] = "Reference all files in their current locations",
            ["copy-relative"] = "Copy all files to the Gum project folder and reference the copies"
        };

        string? result = _dialogService.ShowChoices(message, choices, canCancel: true);

        if (result == null)
        {
            return false;
        }

        if (result == "copy-relative")
        {
            List<string> updatedFiles = validFiles.ToList();
            foreach (string file in outsideProjectFiles)
            {
                string destPath = System.IO.Path.Combine(_fileLocations.ProjectFolder, System.IO.Path.GetFileName(file));
                try
                {
                    System.IO.File.Copy(file, destPath, overwrite: true);
                    int idx = updatedFiles.IndexOf(file);
                    if (idx >= 0)
                    {
                        updatedFiles[idx] = destPath;
                    }
                }
                catch (Exception ex)
                {
                    _dialogService.ShowMessage($"Error copying \"{System.IO.Path.GetFileName(file)}\":\n{ex.Message}");
                }
            }
            validFiles = updatedFiles.ToArray();
        }
        else
        {
            // "reference-current": tell SetVariableLogic not to prompt per file
            _setVariableLogic.SetBatchFileCopyDecision(shouldCopy: false);
        }

        return true;
    }

    // One predicate for every font-vs-texture decision a drop makes, so no format is handled by only some of them.
    private static bool IsFontFile(string fileName) => global::RenderingLibrary.Graphics.Fonts.BmfcSave.IsFontFilePath(fileName);

    private string? GetBaseTypeForExtension(string fileName)
    {
        string extension = FileManager.GetExtension(fileName);

        if (extension == "svg")
        {
            if (ObjectFinder.Self.GetStandardElement("Svg") != null)
            {
                return "Svg";
            }
            return null;
        }

        if (IsFontFile(fileName))
        {
            return "Text";
        }

        return "Sprite";
    }

    private void AddNewInstanceForDrop(string fileName, float worldX, float worldY)
    {
        string? baseType = GetBaseTypeForExtension(fileName);
        if (baseType == null)
        {
            _dialogService.ShowMessage("The Svg standard element is not available in this project. Cannot create an Svg instance.");
            return;
        }

        // CanDrop has already rejected a drop with no selected element.
        ElementSave? element = _selectedState.SelectedElement;
        if (element == null)
        {
            return;
        }

        ElementSave? typeToAdd = ObjectFinder.Self.GetElementSave(baseType);
        if (typeToAdd != null && _addInstanceLogic.GetRestrictionMessage(typeToAdd, asChild: false) is { } restrictionMessage)
        {
            _dialogService.ShowMessage(restrictionMessage);
            return;
        }

        string nameToAdd =_nameVerifier.MakeValidInstanceName(
            FileManager.RemovePath(FileManager.RemoveExtension(fileName)), baseType + "Instance", element);

        InstanceSave? instance =
            _elementCommands.AddInstance(element, nameToAdd, baseType);
        // A plugin can reject the new instance.
        if (instance == null)
        {
            return;
        }

        _dragDropManager.SetInstanceToPosition(worldX, worldY, instance);

        // A new instance's values go in the default state even when a category state is selected.
        StateSave defaultState = element.GetDefaultStateOrThrow();

        if (baseType == "Text")
        {
            var variableName = instance.Name + ".Font";
            var oldValue = defaultState.GetValueOrDefault<string>(variableName);
            defaultState.SetValue(variableName, fileName, instance);
            _setVariableLogic.ReactToPropertyValueChanged("Font", oldValue, element, instance, defaultState, refresh: false);
        }
        else
        {
            var variableName = instance.Name + ".SourceFile";
            var oldValue = defaultState.GetValueOrDefault<string>(variableName);
            defaultState.SetValue(variableName, fileName, instance);
            _setVariableLogic.ReactToPropertyValueChanged("SourceFile", oldValue, element, instance, defaultState, refresh: false);

            ApplyAnimateDefaultsIfAnimationChainFile(instance, fileName, defaultState,
                (memberName, memberOldValue) => _setVariableLogic.ReactToPropertyValueChanged(
                    memberName, memberOldValue, element, instance, defaultState, refresh: false));
        }
    }

    private void TryHandleFileDropOnComponent(float worldX, float worldY, string[] files, ref bool handled, ref bool shouldUpdate)
    {
        // CanDrop has already rejected a drop with no selected element or state.
        if (_selectedState.SelectedElement == null || _selectedState.SelectedStateSave == null)
        {
            return;
        }

        List<ElementWithState> elementStack = new List<ElementWithState>();
        elementStack.Add(new ElementWithState(_selectedState.SelectedElement) { StateSave = _selectedState.SelectedStateSave });

        // see if it's over the component:
        IPositionedSizedObject? ipsoOver = _selectionManager.GetRepresentationAt(worldX, worldY, IsComponentNoInstanceSelected, elementStack);

        bool isFontFile = IsFontFile(files[0]);

        if (ipsoOver?.Tag is ComponentSave component)
        {
            bool isTextureTarget = component.BaseType == "Sprite" || component.BaseType == "NineSlice" || component.BaseType == "Svg";
            bool isFontTarget = component.BaseType == "Text";

            if ((isFontFile && isFontTarget) || (!isFontFile && isTextureTarget))
            {
                string fileName = FileManager.ToStoredFilePath(files[0], _fileLocations.ProjectFolder);

                string? baseType = GetBaseTypeForExtension(fileName);
                string addNewLabel = "Add new " + (baseType ?? "Sprite");

                string message = $"What do you want to do with the file \"{fileName}\"";

                if (isFontFile)
                {
                    DialogChoices<string> choices = new()
                    {
                        ["set-font"] = $"Set font on \"{component.Name}\"",
                        ["_"] = addNewLabel
                    };

                    string? result = _dialogService.ShowChoices(message, choices, canCancel: true);

                    if (result == "set-font")
                    {
                        var oldValue = _selectedState.SelectedStateSave
                            .GetValueOrDefault<string>("Font");

                        _selectedState.SelectedStateSave.SetValue("Font", fileName, "string");
                        _selectedState.SelectedInstance = null;
                        _setVariableLogic.PropertyValueChanged(
                            "Font",
                            oldValue,
                            _selectedState.SelectedInstance,
                            _selectedState.SelectedStateSave);

                        shouldUpdate = true;
                        handled = true;
                    }
                    else if (result == null)
                    {
                        handled = true;
                    }
                }
                else
                {
                    DialogChoices<string> choices = new()
                    {
                        ["set-source"] = $"Set source file on \"{component.Name}\"",
                        ["_"] = addNewLabel
                    };

                    string? result = _dialogService.ShowChoices(message, choices, canCancel: true);

                    if (result == "set-source")
                    {
                        var oldValue = _selectedState.SelectedStateSave
                            .GetValueOrDefault<string>("SourceFile");

                        _selectedState.SelectedStateSave.SetValue("SourceFile", fileName, "string");
                        _selectedState.SelectedInstance = null;
                        _setVariableLogic.PropertyValueChanged(
                            "SourceFile",
                            oldValue,
                            _selectedState.SelectedInstance,
                            _selectedState.SelectedStateSave);

                        ApplyAnimateDefaultsIfAnimationChainFile(null, fileName, _selectedState.SelectedStateSave,
                            (memberName, memberOldValue) => _setVariableLogic.PropertyValueChanged(
                                memberName, memberOldValue, _selectedState.SelectedInstance, _selectedState.SelectedStateSave));

                        shouldUpdate = true;
                        handled = true;
                    }
                    else if (result == null)
                    {
                        handled = true;
                    }
                }
            }
        }
    }

    private bool CanDrop()
    {
        string? blockedReason = _dragDropManager.GetFileDropBlockedReason();
        if (blockedReason != null)
        {
            _guiCommands.PrintOutput($"File drop ignored: {blockedReason}.");
            return false;
        }
        return true;
    }

    private void TryHandleFileDropOnInstance(float worldX, float worldY, string[] files, ref bool handled, ref bool shouldUpdate)
    {
        // CanDrop has already rejected a drop with no selected element or state.
        if (_selectedState.SelectedElement == null || _selectedState.SelectedStateSave == null)
        {
            return;
        }

        bool isFontFile = IsFontFile(files[0]);

        InstanceSave? instance = isFontFile
            ? FindDropTargetInstance(worldX, worldY, _fileDropTargetFilter.CanReceiveFont)
            : FindDropTargetInstance(worldX, worldY, _fileDropTargetFilter.CanReceiveSourceFile);

        if (instance != null)
        {
            string fileName = FileManager.ToStoredFilePath(files[0], _fileLocations.ProjectFolder);

            string? baseType = GetBaseTypeForExtension(fileName);
            string addNewLabel = "Add new " + (baseType ?? "Sprite");

            string message = $"What do you want to do with the file \"{fileName}\"";

            if (isFontFile)
            {
                DialogChoices<string> choices = new()
                {
                    ["set-font"] = $"Set font on \"{instance.Name}\"",
                    ["_"] = addNewLabel
                };

                string? result = _dialogService.ShowChoices(message, choices, canCancel: true);

                if (result == "set-font")
                {
                    var oldValue = _selectedState.SelectedStateSave
                        .GetValueOrDefault<string>(instance.Name + ".Font");

                    _selectedState.SelectedStateSave.SetValue(instance.Name + ".Font", fileName, instance);
                    _selectedState.SelectedInstance = instance;

                    _setVariableLogic.PropertyValueChanged(
                        "Font",
                        oldValue, instance,
                        _selectedState.SelectedStateSave);

                    shouldUpdate = true;
                    handled = true;
                }
                else if (result == null)
                {
                    handled = true;
                }
            }
            else
            {
                DialogChoices<string> choices = new()
                {
                    ["set-source"] = $"Set source file on \"{instance.Name}\"",
                    ["_"] = addNewLabel
                };

                string? result = _dialogService.ShowChoices(message, choices, canCancel: true);

                if (result == "set-source")
                {
                    var oldValue = _selectedState.SelectedStateSave
                        .GetValueOrDefault<string>(instance.Name + ".SourceFile");

                    _selectedState.SelectedStateSave.SetValue(instance.Name + ".SourceFile", fileName, instance);
                    _selectedState.SelectedInstance = instance;

                    _setVariableLogic.PropertyValueChanged(
                        "SourceFile",
                        oldValue, instance,
                        _selectedState.SelectedStateSave);

                    ApplyAnimateDefaultsIfAnimationChainFile(instance, fileName, _selectedState.SelectedStateSave,
                        (memberName, memberOldValue) => _setVariableLogic.PropertyValueChanged(
                            memberName, memberOldValue, instance, _selectedState.SelectedStateSave));

                    shouldUpdate = true;
                    handled = true;
                }
                else if (result == null)
                {
                    handled = true;
                }
                // continue for Add new Sprite
            }
        }
    }

    /// <summary>
    /// After a dropped .achx/.achj file has been assigned to a SourceFile variable, also enables
    /// <c>Animate</c> and selects the first chain, so the sprite doesn't sit on a static first
    /// frame until the user manually sets both (issue #4824).
    /// </summary>
    private void ApplyAnimateDefaultsIfAnimationChainFile(InstanceSave? instance, string fileName, StateSave? stateSave,
        Action<string, object?> notifyPropertyChanged)
    {
        string absoluteFilePath = _fileLocations.ProjectFolder + fileName;
        string? chainName = AnimationChainDropDefaults.GetFirstChainNameOrNull(absoluteFilePath);

        if (chainName == null)
        {
            return;
        }

        if (stateSave == null)
        {
            return;
        }
        string Qualify(string memberName) => instance != null ? instance.Name + "." + memberName : memberName;

        var oldAnimate = stateSave.GetValueOrDefault<bool>(Qualify("Animate"));
        if (instance != null)
        {
            stateSave.SetValue(Qualify("Animate"), true, instance);
        }
        else
        {
            stateSave.SetValue("Animate", true, "bool");
        }
        notifyPropertyChanged("Animate", oldAnimate);

        var oldChainName = stateSave.GetValueOrDefault<string>(Qualify("CurrentChainName"));
        if (instance != null)
        {
            stateSave.SetValue(Qualify("CurrentChainName"), chainName, instance);
        }
        else
        {
            stateSave.SetValue("CurrentChainName", chainName, "string");
        }
        notifyPropertyChanged("CurrentChainName", oldChainName);
    }


    private InstanceSave? FindDropTargetInstance(float worldX, float worldY, Func<InstanceSave, bool> canReceiveFile)
    {
        if (_selectedState.SelectedElement == null || _selectedState.SelectedStateSave == null)
        {
            return null;
        }

        List<ElementWithState> elementStack = new List<ElementWithState>();
        elementStack.Add(new ElementWithState(_selectedState.SelectedElement) { StateSave = _selectedState.SelectedStateSave });

        IPositionedSizedObject? ipsoOver = _selectionManager.GetRepresentationAt(worldX, worldY, IsComponentNoInstanceSelected, elementStack);

        if (ipsoOver?.Tag is InstanceSave instance && canReceiveFile(instance))
        {
            return instance;
        }

        return null;
    }

    /// <summary>
    /// Hit-tests the current drop cursor position against the open element and returns whatever
    /// instance it landed on, or null when it missed every instance (or nothing is open). Used by
    /// <see cref="HandleWireframeDrop"/> so <see cref="IDragDropManager.OnNodeObjectDroppedInWireframe"/>
    /// can tell whether the drop landed on the current selection (#4834).
    /// </summary>
    private InstanceSave? FindInstanceUnderCursorForDrop()
    {
        if (_selectedState.SelectedElement == null)
        {
            return null;
        }

        var position = _pluginManager.GetWorldCursorPosition();
        if (position == null)
        {
            return null;
        }

        List<ElementWithState> elementStack = new List<ElementWithState>();
        ElementWithState shown = new ElementWithState(_selectedState.SelectedElement);
        if (_selectedState.ShownStateSave is { } shownState)
        {
            shown.StateSave = shownState;
        }
        elementStack.Add(shown);

        IPositionedSizedObject? ipsoOver = _selectionManager.GetRepresentationAt(position.Value.X, position.Value.Y, IsComponentNoInstanceSelected, elementStack);

        return ipsoOver?.Tag as InstanceSave;
    }



    void HandleWireframeInitialized()
    {
        _canvas = CreateCanvas(_dialogService, _outputManager, _pluginManager);
        _canvas.DesiredFramesPerSecond = 30F;

        _canvas.FrameUpdate += () =>
        {
            // Can fire before HandleXnaInitialized has run (see the comment there) - skip until
            // it has, or these managers' Activity() calls hit state their Initialize() hasn't
            // set up yet.
            if (!_isXnaInitialized)
            {
                return;
            }
            _backgroundManager.Activity();
            _wireframeObjectManager.Activity();
            _toolLayerService.Activity();
            UpdateZoomFonts();
        };

        BuildEditorTab(_editorViewModel, _scrollbarService);
    }

    private void UpdateZoomFonts()
    {
        if (_zoomFonts != null)
        {
            _zoomFonts.Follow(_projectManager.GumProjectSave);
            _zoomFonts.Update(Renderer.Self.Camera.Zoom);
        }
    }

    /// <summary>Whether zoomed text is about to get sharper or be logged, so the canvas has to keep drawing.</summary>
    protected internal bool IsMakingZoomFonts => _zoomFonts is { IsBusy: true } or { HasPendingLog: true };

    private void HandleStateSelected(StateSave? save)
    {
        _wireframeObjectManager.RefreshAll(forceLayout: true);
        // Record that this rebuild happened for the current element so the ElementSelected event
        // that follows in the same cascade (when an element is selected) can skip its redundant
        // rebuild. See WireframeRefreshCoordinator.
        _wireframeRefreshCoordinator.OnStateRebuild(_selectedState.SelectedElement);
    }

    private void ApplyThemeSettings(IEffectiveThemeSettings settings)
    {
        _canvas.BackgroundColor = ToXna(settings.CheckerA);
        _canvas.SetGuideColors(settings.GuideLine, settings.GuideText);
        static Microsoft.Xna.Framework.Color ToXna(Color color) => new Microsoft.Xna.Framework.Color(color.R, color.G, color.B, color.A);
    }

    // The preview reads the orderer from every selection-file write, so re-sending the current
    // selection is all it takes to make it follow a Performance-tab toggle (issue #4860).
    void IRecipient<SiblingOrderingChangedMessage>.Receive(SiblingOrderingChangedMessage message) =>
        _previewLauncher.PushSelection(_previewLauncher.PinnedElement ?? _selectedState.SelectedElement);

    // The preview is its own process, so it would outlive the tool without this.
    void IRecipient<ApplicationTeardownMessage>.Receive(ApplicationTeardownMessage message) =>
        message.OnTearDown(_previewLauncher.Close);

    void IRecipient<ThemeChangedMessage>.Receive(ThemeChangedMessage message)
    {
        ApplyThemeSettings(message.settings);
    }

    void IRecipient<ZoomCanvasToFitSelectionMessage>.Receive(ZoomCanvasToFitSelectionMessage message) =>
        message.Reply(ZoomToFitSelection(message));

    // Frames the selection: the element for an unattended screenshot (#5142), the selected
    // instances for the focus hotkey (#5981). The camera's view size comes from the last drawn
    // frame, so a caller draws one first.
    private CanvasZoomToFitReport? ZoomToFitSelection(ZoomCanvasToFitSelectionMessage request)
    {
        if (!_isXnaInitialized || _selectedState.SelectedElement is not { } element ||
            !TryGetSelectionBounds(element, request.FrameSelectedInstances, out CanvasWorldBounds bounds))
        {
            return null;
        }

        Camera camera = _canvas.SystemManagers.Renderer.Camera;
        ZoomToFitResult fit = CanvasZoomToFit.Calculate(bounds, camera.ClientWidth, camera.ClientHeight,
            _editorViewModel.ZoomLevels.Select(level => level.Value).ToArray(), request.MaxZoomPercent);
        MoveCamera(camera, fit.ZoomPercent, fit.CameraX, fit.CameraY);
        return new CanvasZoomToFitReport(element.Name, bounds, fit.ZoomPercent, camera.X, camera.Y, camera.ClientWidth, camera.ClientHeight);
    }

    private bool TryGetSelectionBounds(ElementSave element, bool preferSelectedInstances, out CanvasWorldBounds bounds)
    {
        if (preferSelectedInstances && _selectedState.SelectedInstances.Any())
        {
            List<GraphicalUiElement> representations = _selectedState.SelectedInstances
                .Select(instance => _wireframeObjectManager.GetRepresentation(instance))
                .OfType<GraphicalUiElement>()
                .ToList();
            return CanvasZoomToFit.TryGetVisibleBounds(representations, out bounds);
        }

        if (_wireframeObjectManager.GetRepresentation(element) is { } representation)
        {
            return CanvasZoomToFit.TryGetVisibleBounds(representation, element is ScreenSave, out bounds);
        }

        bounds = default;
        return false;
    }
}