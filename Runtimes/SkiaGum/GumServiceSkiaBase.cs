using Gum.Bundle;
using Gum.DataTypes;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Managers;
using Gum.Threading;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using Gum.GueDeriving;
using Gum.Localization;
using SkiaGum;
using SkiaGum.Renderables;
using SkiaSharp;
using System;
using System.Collections.Generic;
using ToolsUtilities;

// The shared base for every Skia-family GumService (WPF, MAUI, bring-your-own-canvas, and
// Silk.NET). Built only against SKCanvas and the IGumService capability-interface pattern
// (CreateCursor/CreateKeyboard default to null per ADR
// 0006-runtimes-declare-capabilities-through-igumservice.md), so any Skia host gets identical
// instantiation syntax, rendering, .gumx project loading, non-interactive Forms controls, window-fit,
// hot reload, and the sync context for free; a host that wants real mouse/touch/keyboard input
// derives and overrides the two Create* hooks (see Runtimes/SilkNetGum/GumService.Silk.cs for a
// worked example). Named GumServiceSkiaBase, not GumServiceBase -- that name stays free for a
// possible future cross-engine base spanning MonoGame/raylib/Skia/Sokol (#4451). Compiled directly
// into Gum.SkiaSharp (issue #4452); the concrete default Gum.GumService for hosts that don't need
// custom input lives in the separate SkiaGum.Standalone.csproj (referenced by WPF/MAUI/standalone),
// keeping this base free of a competing concrete type for Silk.NET's own GumService to collide with.
namespace Gum;

public abstract class GumServiceSkiaBase : IGumService
{
    private readonly LanguageChangeSubscription _languageChangeSubscription;

    protected GumServiceSkiaBase()
    {
        // Same wiring as the MonoGame/raylib GumService constructor: a language switch
        // re-translates live text that was assigned through the localized Text path.
        _languageChangeSubscription = new LanguageChangeSubscription(RefreshLocalization);
        CustomSetPropertyOnRenderable.LocalizationServiceChanged += _languageChangeSubscription.Track;
        _languageChangeSubscription.Track(null, CustomSetPropertyOnRenderable.LocalizationService);

        GraphicalUiElement.RefreshLocalizationOnElementAction = element =>
        {
            string? key = CustomSetPropertyOnRenderable.TryGetLocalizationKey(element);
            if (key != null)
            {
                element.SetProperty("Text", key);
            }
        };
    }

    /// <summary>
    /// The service used to translate text assigned through the localized <c>Text</c> path.
    /// Created by <c>Initialize</c> unless one was assigned to
    /// <see cref="CustomSetPropertyOnRenderable.LocalizationService"/> first.
    /// </summary>
    public ILocalizationService LocalizationService => CustomSetPropertyOnRenderable.LocalizationService;

    /// <summary>
    /// Re-translates all live text on <see cref="Root"/>, <see cref="PopupRoot"/> and
    /// <see cref="ModalRoot"/> using the current language on <see cref="LocalizationService"/>.
    /// Runs automatically when <see cref="ILocalizationService.CurrentLanguage"/> changes.
    /// </summary>
    /// <remarks>
    /// Text assigned via <c>SetTextNoTranslate</c> is skipped. Programmatic strings assigned via the
    /// localized <c>Text</c> property are re-translated, so dynamic values get the "(loc)" missing-key
    /// suffix on language change unless they are assigned via the no-translate API.
    /// </remarks>
    public void RefreshLocalization()
    {
        Root?.RefreshLocalization();
        PopupRoot?.RefreshLocalization();
        ModalRoot?.RefreshLocalization();
    }

    /// <summary>
    /// Re-applies all styles on <see cref="Root"/>, <see cref="PopupRoot"/> and
    /// <see cref="ModalRoot"/>. Call after
    /// <see cref="GumRuntime.ElementSaveExtensions.ApplyAllVariableReferences"/> to push variable
    /// reference changes to all live visuals. Forms runtime state (typed text, caret, scroll
    /// positions) is preserved.
    /// </summary>
    public void RefreshStyles()
    {
        Root?.RefreshStyles();
        PopupRoot?.RefreshStyles();
        ModalRoot?.RefreshStyles();
    }

    /// <summary>
    /// Re-applies all styles on <paramref name="target"/> and its children, preserving Forms
    /// runtime state. Call after
    /// <see cref="GumRuntime.ElementSaveExtensions.ApplyAllVariableReferences"/> to push variable
    /// reference changes to live visuals in a specific subtree.
    /// </summary>
    /// <param name="target">The root of the subtree to refresh.</param>
    public void RefreshStyles(GraphicalUiElement target)
    {
        target?.RefreshStyles();
    }

    /// <summary>
    /// Shows pixels written to a Sprite or NineSlice <c>Texture</c> bitmap since it was assigned, on everything under
    /// <see cref="Root"/>, <see cref="PopupRoot"/> and <see cref="ModalRoot"/>. See
    /// <see cref="GraphicalUiElementTextureExtensions.RefreshTextures(GraphicalUiElement)"/>.
    /// </summary>
    public void RefreshTextures()
    {
        Root?.RefreshTextures();
        PopupRoot?.RefreshTextures();
        ModalRoot?.RefreshTextures();
    }

    // Cursors and keyboards a host created through OwnInput.
    private readonly List<IDisposable> _ownedInput = new List<IDisposable>();

    /// <summary>
    /// Marks a cursor or keyboard the host created in <see cref="IGumService.CreateCursor"/> or
    /// <see cref="IGumService.CreateKeyboard"/> as this service's, so <see cref="Uninitialize"/> and a
    /// second <c>Initialize</c> dispose it and it stops listening to the host's devices. Returns
    /// <paramref name="input"/>. A custom one installed with <c>FormsUtilities.SetKeyboard</c> is not
    /// owned and is never disposed.
    /// </summary>
    /// <typeparam name="T">The cursor or keyboard type.</typeparam>
    /// <param name="input">The cursor or keyboard the host just created.</param>
    protected T OwnInput<T>(T input) where T : IDisposable
    {
        _ownedInput.Add(input);
        return input;
    }

    private void DisposeOwnedInput()
    {
        foreach (IDisposable input in _ownedInput)
        {
            input.Dispose();
        }

        _ownedInput.Clear();
    }

    /// <summary>
    /// The content loader that loads bitmaps, SVGs, animations and typefaces, or null if
    /// <see cref="LoaderManager.ContentLoader"/> was replaced with a loader of another type.
    /// Matches <c>GumService.ContentLoader</c> on the MonoGame/KNI and raylib runtimes.
    /// </summary>
    public ContentLoader? ContentLoader => LoaderManager.Self.ContentLoader as ContentLoader;

    /// <summary>
    /// Gets whether GumService has been initialized. Used by extension methods
    /// like <see cref="GraphicalUiElement.AddToRoot()"/>
    /// to guard against calls made before Initialize.
    /// </summary>
    public bool IsInitialized { get; private set; }

    /// <summary>
    /// Result of the most recent project load performed by <c>Initialize</c>, including
    /// non-fatal warnings such as localization file collisions. Null when no project was loaded.
    /// <see cref="GumLoadResult.MissingFiles"/> lists element files that were missing when
    /// <see cref="GraphicalUiElement.MissingFileBehavior"/> was ConsumeSilently (with ThrowException, Initialize throws instead).
    /// </summary>
    public GumLoadResult? LastLoadResult { get; private set; }

    /// <summary>
    /// The <see cref="ProjectResolution"/> produced when the current project was loaded, or
    /// <c>null</c> if no project file has been loaded. Carries the project's
    /// <see cref="IGumFileProvider"/> (loose directory or <c>.gumpkg</c> bundle), which
    /// <see cref="LoadAnimations"/> enumerates.
    /// </summary>
    public ProjectResolution? CurrentProjectResolution { get; private set; }

    /// <summary>
    /// The root container that fills the entire canvas. Elements added via
    /// <see cref="GraphicalUiElement.AddToRoot()"/>
    /// become children of this container. Null until <c>Initialize</c> is called.
    /// </summary>
    public InteractiveGue Root { get; private set; } = null!;

    /// <summary>
    /// Overlaid above <see cref="Root"/>; for non-modal popups. Created by
    /// <see cref="FormsUtilities.InitializeDefaults"/> during <c>Initialize</c>.
    /// </summary>
    public InteractiveGue PopupRoot => FrameworkElement.PopupRoot;

    /// <summary>
    /// Topmost layer; blocks input to everything below. Created by
    /// <see cref="FormsUtilities.InitializeDefaults"/> during <c>Initialize</c>.
    /// </summary>
    public InteractiveGue ModalRoot => FrameworkElement.ModalRoot;

    #region IGumService implementation

    // SkiaGum requires a canvas to initialize, so the host-agnostic no-arg Initialize
    // overloads defined by IGumService are not supported — callers must use one of the
    // Initialize(SKCanvas, ...) overloads below.
    void IGumService.Initialize() =>
        throw new NotSupportedException(
            "SkiaGum requires a canvas. Call GumService.Default.Initialize(SKCanvas, ...) instead.");

    void IGumService.Initialize(string gumProjectFile) =>
        throw new NotSupportedException(
            "SkiaGum requires a canvas. Call GumService.Default.Initialize(SKCanvas, ..., gumProjectFile) instead.");

    /// <summary>
    /// The renderer of the <see cref="SystemManagers"/> this service initialized.
    /// Matches <c>GumService.Renderer</c> on the MonoGame/KNI runtime.
    /// </summary>
    public Renderer Renderer => SystemManagers.Renderer;

    IRenderer IGumService.Renderer => Renderer;

    // Skia is a rendering technology, not a windowing/input system, so the render-only base creates no
    // cursor or keyboard and these are null there. A host that overrides CreateCursor/CreateKeyboard
    // (Silk, Stride, KNI, Unity) gets real input, and so does a custom one installed with
    // FormsUtilities.SetCursor/SetKeyboard: these return whichever is installed, like the MonoGame service.
    ICursor IGumService.Cursor => FormsUtilities.Cursor!;

    IInputReceiverKeyboard? IGumService.Keyboard => FormsUtilities.Keyboard;

    /// <summary>
    /// Gets or sets the width of the canvas, which acts as the root-most coordinate space. This value
    /// represents the "internal coordinates" which can be adjusted by Camera zoom.
    /// </summary>
    public float CanvasWidth
    {
        get => GraphicalUiElement.CanvasWidth;
        set
        {
            GraphicalUiElement.CanvasWidth = value;
            SetRootsToCanvas();
        }
    }

    /// <summary>
    /// Gets or sets the height of the canvas, which acts as the root-most coordinate space. This value
    /// represents the "internal coordinates" which can be adjusted by Camera zoom.
    /// </summary>
    public float CanvasHeight
    {
        get => GraphicalUiElement.CanvasHeight;
        set
        {
            GraphicalUiElement.CanvasHeight = value;
            SetRootsToCanvas();
        }
    }

    // UpdateFrame also does this, but a canvas change made after it would otherwise be drawn with the
    // roots at the old size for a frame (#9445).
    private void SetRootsToCanvas() => FormsUtilities.SetRootsToCanvas(Root, FrameworkElement.PopupRoot, FrameworkElement.ModalRoot);

    /// <summary>
    /// Queue used to defer actions onto the main loop. Pending actions are processed at
    /// the start of each <see cref="Update"/>.
    /// </summary>
    public DeferredActionQueue DeferredQueue { get; private set; } = null!;

    private readonly Gum.Input.InputBlocker _inputBlocker = new();

    Gum.Input.InputBlocker? IGumService.InputBlocker => _inputBlocker;

    float? IGumService.GameTime => _hasReceivedUpdate ? (float?)_previousTotalSeconds : null;

    /// <inheritdoc/>
    // Skia has no native on-screen keyboard implementation. Settable (not just IGumService's DIM
    // default) so a subclass with a real one to offer (e.g. Silk's IKeyboard-backed clipboard) can
    // assign it during its own Initialize; implicitly satisfies IGumService.NativeTextInput too.
    public INativeTextInput? NativeTextInput { get; protected set; }

    /// <inheritdoc/>
    public IGumClipboard? Clipboard { get; protected set; }

    /// <summary>
    /// The <see cref="global::RenderingLibrary.SystemManagers"/> this service initialized.
    /// Convenience accessor for <see cref="global::RenderingLibrary.SystemManagers.Default"/>,
    /// valid after <c>Initialize</c>.
    /// </summary>
    public SystemManagers SystemManagers => SystemManagers.Default ?? throw new InvalidOperationException(
        "GumService has not been initialized. Call GumService.Default.Initialize(SKCanvas, ...) first.");

    /// <summary>
    /// The collection of connected gamepads available to the application.
    /// </summary>
    public Gum.Input.GamePad[] Gamepads => FormsUtilities.Gamepads;

    // The Use... members are extension methods (GumServiceSkiaExtensions), not instance members, so each
    // returns the host's own concrete GumService and the calls chain; an instance member declared here
    // could only return this base type. They reach these explicit implementations through IGumService.

    /// <summary>
    /// Registers this service's keyboard (created via <see cref="IGumService.CreateKeyboard"/> during
    /// <c>Initialize</c>) as one of <see cref="FrameworkElement.KeyboardsForUiControl"/>.
    /// </summary>
    IGumService IGumService.UseKeyboardDefaults()
    {
        var keyboard = FormsUtilities.Keyboard ?? throw new InvalidOperationException(
            "UseKeyboardDefaults was called with no keyboard. Initialize Gum before calling it.");
        if (!FrameworkElement.KeyboardsForUiControl.Contains(keyboard))
        {
            FrameworkElement.KeyboardsForUiControl.Add(keyboard);
        }
        return this;
    }

    /// <summary>
    /// Registers this service's <see cref="Gamepads"/> as <see cref="FrameworkElement.GamePadsForUiControl"/>.
    /// </summary>
    IGumService IGumService.UseGamepadDefaults()
    {
        foreach (var gamepad in Gamepads)
        {
            if (!FrameworkElement.GamePadsForUiControl.Contains(gamepad))
            {
                FrameworkElement.GamePadsForUiControl.Add(gamepad);
            }
        }
        return this;
    }

    IRenderable IGumService.CreateSpriteRenderable() => new Sprite();

    #endregion

    #region Window fit

    // Composed rather than owned inline so this shares WindowFitController/WindowFitMath with
    // GumService (the MonoGame/Raylib/Silk-partial family) instead of a second copy (issue #4452).
    private WindowFitController? _windowFit;
    internal WindowFitController WindowFit => _windowFit ??= new WindowFitController(
        GetWindowSize,
        (zoom, canvasWidth, canvasHeight) =>
        {
            SystemManagers.Renderer.Camera.Zoom = zoom;
            // The setters size Root, PopupRoot and ModalRoot to the new canvas.
            CanvasWidth = canvasWidth;
            CanvasHeight = canvasHeight;
            Root.UpdateLayout();
        });

    // The size the host last reported (Initialize or HandleResize). The fit policies read this as the
    // window, never the canvas: the canvas is what a fit writes, so reading it back would divide an
    // already-divided size again every frame (issue #6944).
    private (int width, int height)? _hostWindowSize;

    /// <summary>
    /// Returns the current window size used as the fit-policy reference. This render-only base has
    /// no OS window of its own, so it reports the size the host last gave to <c>Initialize</c> or
    /// <see cref="HandleResize"/>. A subclass that owns a real window can override this.
    /// </summary>
    protected virtual (int width, int height) GetWindowSize() =>
        _hostWindowSize ?? ((int)GraphicalUiElement.CanvasWidth, (int)GraphicalUiElement.CanvasHeight);

    #endregion

    #region Hot reload

    private IGumHotReloadManager? _hotReloadManager;

    /// <summary>
    /// The body of <see cref="GumServiceSkiaExtensions.EnableHotReload{T}(T, string)"/>, which is the public,
    /// chainable entry point.
    /// </summary>
    internal void StartHotReload(string absoluteGumxSourcePath)
    {
        _hotReloadManager = new GumHotReloadManager(
            applyProjectTextureFilter: ApplyProjectTextureFilter,
            loadAnimationsFromProvider: GumAnimationLoader.LoadAnimationsFromProvider,
            disposeCachedAsset: path => LoaderManager.Self.Dispose(path))
        {
            LocalizationServiceProvider = () => CustomSetPropertyOnRenderable.LocalizationService,
            ReplaceCachedImage = global::RenderingLibrary.Content.ContentLoader.ReplaceCachedBitmap,
            ReparseTextMarkup = CustomSetPropertyOnRenderable.ReparseTextMarkup,
            RegisterProjectRuntimeTypes = FormsUtilities.ReregisterFromFileFormRuntimeDefaults
        };
        _hotReloadManager.ReloadCompleted += () => HotReloadCompleted?.Invoke();
        _hotReloadManager.ReloadFinished += result => HotReloadFinished?.Invoke(result);
        _hotReloadManager.Start(absoluteGumxSourcePath);
    }

    /// <summary>
    /// Applies the project's <see cref="GumProjectSave.TextureFilter"/> to
    /// <see cref="Renderer.TextureFilter"/> so sprites render with the filtering the editor previewed
    /// (issue #5231). Runs during project load; assigning <see cref="Renderer.TextureFilter"/> after
    /// <c>Initialize</c> overrides it.
    /// </summary>
    private static void ApplyProjectTextureFilter(GumProjectSave gumProject)
    {
        Renderer.TextureFilter = ProjectTextureFilter.UsesLinearFiltering(gumProject)
            ? SKFilterMode.Linear
            : SKFilterMode.Nearest;
    }

    /// <summary>
    /// Raised after a hot-reload pass completes (Root.Children rebuilt from updated
    /// ElementSaves). Subscribe to react to project changes — e.g. rebuild
    /// entity-attached Gum visuals that aren't part of Root.Children and therefore weren't
    /// touched by the in-place patch.
    /// </summary>
    public event Action? HotReloadCompleted;

    /// <summary>
    /// Raised after every hot-reload attempt, successful or not, with the issues that reload had and
    /// whether the running tree matches what a restart would show. See <see cref="HotReloadResult"/>.
    /// </summary>
    public event Action<HotReloadResult>? HotReloadFinished;

    #endregion

    #region Snapshot export and animation loading

    // No engine-level texture-save capability is wired up on this render-only base (a Skia consumer
    // could save an SKBitmap to PNG, but that's not implemented here) -- embedded/generated textures
    // stay unresolved in an exported snapshot, same as Raylib's GumService (issue #4460).
    private GumSnapshotExporter? _snapshotExporter;
    private GumSnapshotExporter SnapshotExporter => _snapshotExporter ??= new GumSnapshotExporter();

    /// <summary>
    /// Exports the live UI tree under <see cref="Root"/> to a Gum project at <paramref name="filePath"/>,
    /// so it can be opened and inspected in the Gum tool. This is the headline path for code-only games,
    /// which have no design-time .gumx to open. Each runtime element is written as a standard-element
    /// instance and the screen is named after the file.
    /// </summary>
    /// <param name="filePath">
    /// Destination project (.gumx) path. Its directory receives the Screens/ and Standards/ subfolders.
    /// </param>
    /// <param name="shake">
    /// When true (default), values equal to the standard-element default are pruned so the artifact is
    /// light and reads as "unedited" in the tool. When false, every value is written — heavier, but the
    /// always-correct baseline-free form.
    /// </param>
    public void ExportSnapshot(string filePath, bool shake = true) =>
        SnapshotExporter.ExportSnapshot(Root, filePath, shake);

    /// <summary>
    /// Returns the live UI under <see cref="Root"/>, <see cref="PopupRoot"/> and <see cref="ModalRoot"/>
    /// as an accessibility tree in Playwright's ARIA snapshot YAML: WAI-ARIA roles, names and states
    /// for Forms controls, and text for Text visuals. Built from the live tree on each call.
    /// </summary>
    public string GetAriaSnapshot() =>
        Gum.Forms.AriaSnapshot.ToYaml(Root, PopupRoot, ModalRoot);

    /// <summary>
    /// Loads animations for a project older than version 11 by enumerating the project's
    /// <c>*Animations.ganx</c> and <c>*Animations.ganj</c> files through
    /// <see cref="CurrentProjectResolution"/>'s file provider: the loaded project's directory, or its
    /// <c>.gumpkg</c> bundle. A project at version 11 or newer lists its animation files, and
    /// <see cref="Initialize(SKCanvas, int, int, string)"/> loads them, so this call does nothing for it.
    /// Calling it twice replaces the animations the first call loaded.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown if a Gum project hasn't been loaded first (via the <c>gumProjectFile</c> overload of
    /// <see cref="Initialize(SKCanvas, int, int, string)"/>).
    /// </exception>
    [Obsolete(GumAnimationLoader.LoadAnimationsObsoleteMessage)]
    public void LoadAnimations() =>
        GumAnimationLoader.LoadAnimations(CurrentProjectResolution?.FileProvider, CurrentProjectResolution?.UsedBundle ?? false);

    #endregion

    #region Sync context

    private Gum.Async.SingleThreadSynchronizationContext? _syncContext;

    /// <summary>
    /// The active single-threaded synchronization context, or <c>null</c> if
    /// <c>UseSingleThreadedAsync</c> has not been called.
    /// </summary>
    public Gum.Async.SingleThreadSynchronizationContext? SynchronizationContext => _syncContext;

    /// <summary>
    /// Installs a <see cref="Gum.Async.SingleThreadSynchronizationContext"/> on the calling
    /// thread so that <c>await</c> continuations (including
    /// <c>await dialogBox.ShowAsync(...)</c>) resume on the host's primary thread. Call once,
    /// after <c>Initialize</c>. Subsequent calls are no-ops. Called through
    /// <c>GumServiceSkiaExtensions.UseSingleThreadedAsync</c>.
    /// </summary>
    /// <remarks>
    /// Off by default. Skip this call if you've already installed your own
    /// <see cref="System.Threading.SynchronizationContext"/> — installing two would
    /// route continuations through the wrong queue.
    /// </remarks>
    IGumService IGumService.UseSingleThreadedAsync()
    {
        if (_syncContext == null)
        {
            _syncContext = new Gum.Async.SingleThreadSynchronizationContext();
        }
        return this;
    }

    #endregion

    /// <summary>
    /// Initializes Gum for a Skia canvas, optionally loading a Gum project. The canvas
    /// size is read from <see cref="SKCanvas.DeviceClipBounds"/> to size the root container.
    /// If that does not produce the size you expect (for example if the canvas's clip has not
    /// yet been configured), use the overload that takes explicit width and height instead.
    /// </summary>
    /// <param name="canvas">The SkiaSharp canvas Gum should render to.</param>
    /// <param name="gumProjectFile">An optional .gumx project file to load.</param>
    protected internal void Initialize(SKCanvas canvas, string? gumProjectFile = null)
    {
        var bounds = canvas.DeviceClipBounds;
        Initialize(canvas, bounds.Width, bounds.Height, gumProjectFile);
    }

    /// <summary>
    /// Initializes Gum for a Skia canvas with an explicit canvas size, optionally loading
    /// a Gum project.
    /// </summary>
    /// <param name="canvas">The SkiaSharp canvas Gum should render to.</param>
    /// <param name="width">The width to use for the root container and canvas coordinate space.</param>
    /// <param name="height">The height to use for the root container and canvas coordinate space.</param>
    /// <param name="gumProjectFile">An optional .gumx project file to load.</param>
    protected internal void Initialize(SKCanvas canvas, int width, int height, string? gumProjectFile = null) =>
        InitializeCore(canvas, width, height, gumProjectFile);

    /// <summary>
    /// The shared Initialize body. A host that knows its size before it has a canvas (for example one
    /// that reads the size from its game window) passes a null <paramref name="canvas"/>; the canvas
    /// then arrives with the first <see cref="Draw(SKCanvas)"/>. Nothing before the first draw reads
    /// the canvas, so a screen can be built and updated until then.
    /// </summary>
    /// <param name="canvas">The canvas to draw into, or null to supply it on the first draw.</param>
    /// <param name="width">The width to use for the root container and canvas coordinate space.</param>
    /// <param name="height">The height to use for the root container and canvas coordinate space.</param>
    /// <param name="gumProjectFile">An optional .gumx project file to load.</param>
    /// <param name="visualsVersion">The default Forms visuals to register. See <see cref="ResolveVisualsVersion"/>.</param>
    /// <exception cref="NotSupportedException"><paramref name="visualsVersion"/> is not supported on Skia.</exception>
    /// <param name="attachHostDevices">
    /// Runs after the version check passes and previous input is disposed, and before
    /// <see cref="FormsUtilities.InitializeDefaults"/> calls back into <see cref="IGumService.CreateCursor"/>
    /// and <see cref="IGumService.CreateKeyboard"/>. A host stores its device state and assigns
    /// <see cref="Clipboard"/> here, so it cannot get that order wrong.
    /// </param>
    protected void InitializeCore(
        SKCanvas? canvas, int width, int height, string? gumProjectFile,
        DefaultVisualsVersion visualsVersion = DefaultVisualsVersion.Newest,
        Action? attachHostDevices = null)
    {
        // Before any state changes, so an unsupported version leaves the service uninitialized.
        DefaultVisualsVersion resolvedVisualsVersion = ResolveVisualsVersion(visualsVersion);

        // Input from a previous Initialize that was not followed by Uninitialize.
        DisposeOwnedInput();

        attachHostDevices?.Invoke();

        // Optional packages that set themselves up (Gum.Expressions, ShadowDusk) start here.
        GumServiceEvents.RaiseInitializing(this);

        // SkiaGum relies on ModuleInitializer instead of explicitly registering
        // runtimes.
        SystemManagers.Default = new SystemManagers();
        if (canvas != null)
        {
            SystemManagers.Default.Canvas = canvas;
        }
        SystemManagers.Default.Initialize();
        SystemManagers.Default.Renderer.ClearsCanvas = false;

        // Size the canvas coordinate space before Root and the InitializeDefaults-created
        // PopupRoot/ModalRoot are created, so their RelativeToParent/fullscreen layout has
        // something to resolve against.
        GraphicalUiElement.CanvasWidth = width;
        GraphicalUiElement.CanvasHeight = height;
        _hostWindowSize = (width, height);
        SetCameraClientSize(width, height);

        Root = new ContainerRuntime
        {
            Width = 0,
            WidthUnits = DimensionUnitType.RelativeToParent,
            Height = 0,
            HeightUnits = DimensionUnitType.RelativeToParent,
            Name = "Main Root",
            HasEvents = false,
        };
        Root.PausesBindingsOfRemovedChildren = true;

        DeferredQueue = new DeferredActionQueue();

        // Wire this service as the runtime-agnostic default so GumCommon code resolves the
        // Skia runtime the same way it does MonoGame/raylib — most importantly so that
        // FrameworkElement.AddToRoot (which adds element.Visual to IGumService.Default.Root)
        // works on Skia. Must happen before InitializeDefaults, which calls back into
        // CreateCursor/CreateKeyboard through IGumService.Default.
        IGumService.Default = this;

        // Registers the code-only V3 default visuals (Button, Label, ...) and creates
        // PopupRoot/ModalRoot, same as every other backend's Initialize. Without this, a
        // code-only Forms control got no Visual unless a .gumx project happened to define one
        // for it (issue #4452).
        FormsUtilities.InitializeDefaults(SystemManagers.Default, resolvedVisualsVersion);

        // Lets RefreshStyles keep typed text, caret, and scroll positions (issue #5229). Installed
        // per Initialize rather than in the constructor so a re-initialize after teardown gets them.
        FormsRefreshStylesHooks.Install();

        Root.AddToManagers(SystemManagers.Default);
        Root.UpdateLayout();

        // InitializeDefaults already added PopupRoot and ModalRoot to the main layer, so Root
        // landed above them. Move it to the bottom, as the MonoGame/raylib GumService does, so
        // popups and modals draw over the screen.
        var mainLayer = SystemManagers.Default.Renderer.MainLayer;
        if (Root.RenderableComponent is IRenderableIpso rootRenderable)
        {
            mainLayer.Remove(rootRenderable);
            mainLayer.Insert(0, rootRenderable);
        }

        LastLoadResult = null;
        ReleaseProjectResolution();
        if (!string.IsNullOrEmpty(gumProjectFile))
        {
            // Resolve loose-vs-bundle off the file extension, the same as the MonoGame/raylib
            // GumService: ".gumx"/".gumj" = loose, ".gumpkg" = bundle. In bundle mode this installs
            // a CustomGetStreamFromFile hook so content loads also read from the bundle.
            ProjectResolution projectResolution = GumBundleLoader.Resolve(gumProjectFile);
            CurrentProjectResolution = projectResolution;
            _installedBundleHook = projectResolution.UsedBundle ? FileManager.CustomGetStreamFromFile : null;
            var gumProject = GumProjectSave.Load(projectResolution.ResolvedGumxPath, out GumLoadResult loadResult);
            LastLoadResult = loadResult;
            loadResult.ThrowIfFailed(gumProject);
            var localizationService = CustomSetPropertyOnRenderable.LocalizationService;
            if (localizationService != null)
            {
                ProjectLocalizationLoader.Load(gumProject, localizationService,
                    projectResolution.UsedBundle ? projectResolution.FileProvider : null,
                    loadResult.Warnings);
            }
            ObjectFinder.Self.GumProjectSave = gumProject;
            // Optional packages hook in once the project is known, before its rows apply: Gum.DesignTokens installs its
            // resolver here, and a project that lists token files without it fails now, naming the package (#9372).
            GumServiceEvents.RaiseProjectLoading(this, gumProject, projectResolution.ResolvedGumxPath);
            gumProject.Initialize();
            gumProject.ApplyAllVariableReferencesBeforeFirstBuild();
            GumAnimationLoader.LoadProjectReferencedAnimations(gumProject, projectResolution.FileProvider, loadResult.Warnings);
            ApplyProjectTextureFilter(gumProject);
            // Overrides the code-only defaults registered above with the project's own
            // Forms-behavior visuals, where the project defines one.
            FormsUtilities.RegisterFromFileFormRuntimeDefaults();

            var absolutePath = FileManager.IsRelative(gumProjectFile)
                ? FileManager.MakeAbsolute(gumProjectFile)
                : gumProjectFile;
            var gumDirectory = FileManager.GetDirectory(absolutePath);

            _relativeDirectoryBeforeProjectLoad ??= FileManager.RelativeDirectory;
            FileManager.RelativeDirectory = gumDirectory;
        }

        IsInitialized = true;
    }

    /// <summary>
    /// Marks GumService as initialized without requiring a canvas.
    /// Intended for use in unit tests only.
    /// </summary>
    internal void InitializeForTesting()
    {
        IsInitialized = true;
        FormsRefreshStylesHooks.Install();

        // Extensions in GumCommon (e.g. FrameworkElementExt.AddToRoot) resolve the runtime via
        // IGumService.Default, so tests that bypass Initialize still need this set.
        IGumService.Default = this;
    }

    // The CustomGetStreamFromFile hook the current bundle load installed, or null for a loose project.
    private Func<string, System.IO.Stream>? _installedBundleHook;

    // Drops the previous project's resolution. A bundle load replaced FileManager.CustomGetStreamFromFile,
    // so put back the hook it composed over rather than stacking the next bundle on top of it. Skipped
    // when the host has since installed its own hook, which is theirs to keep.
    private void ReleaseProjectResolution()
    {
        if (_installedBundleHook != null && FileManager.CustomGetStreamFromFile == _installedBundleHook)
        {
            FileManager.CustomGetStreamFromFile = CurrentProjectResolution?.PreviousHook;
        }
        _installedBundleHook = null;
        CurrentProjectResolution = null;
    }

    /// <summary>
    /// Checks that a Skia host can register the given default visuals and returns the version to
    /// register. Only V3 exists today; a new visuals version is one added case here. Hosts call this
    /// before touching any state so an unsupported version leaves the service uninitialized.
    /// </summary>
    /// <exception cref="NotSupportedException">The version is not supported on Skia.</exception>
    protected static DefaultVisualsVersion ResolveVisualsVersion(DefaultVisualsVersion version)
    {
        switch (version)
        {
            case DefaultVisualsVersion.V3:
                return DefaultVisualsVersion.V3;
            default:
                throw new NotSupportedException(
                    $"DefaultVisualsVersion {version} is not supported by the Skia GumService.");
        }
    }

    // The RelativeDirectory in effect before Initialize pointed it at a loaded project, restored by
    // Uninitialize. Null when no project has been loaded since the last Uninitialize.
    private string? _relativeDirectoryBeforeProjectLoad;

    /// <summary>
    /// Tears down what <c>Initialize</c> set up — the roots, Forms state, the loaded project, cached
    /// content, and hot reload — so this instance can be initialized again cleanly.
    /// </summary>
    /// <remarks>
    /// Unlike the MonoGame/raylib <c>GumService.Uninitialize</c>, this keeps the runtime-type
    /// registrations and the property/renderable delegates, removing only the ones the loaded
    /// project added. Skia wires the rest once per process (SystemManagers' global setup and
    /// generated code's module initializers), so a later <c>Initialize</c> would not restore them.
    /// </remarks>
    public virtual void Uninitialize()
    {
        // Optional packages (ShadowDusk) tear down here, while the service is still live. A Skia service is always the last:
        // Initialize replaces SystemManagers.Default and this method nulls it, so a second live service never survives this.
        if (IsInitialized)
        {
            GumServiceEvents.RaiseUninitializing(this, isLastService: true);
        }

        _hotReloadManager?.Stop();
        _hotReloadManager = null;

        DeferredQueue?.Clear();

        InteractiveGue.CurrentInputReceiver = null;

        if (Root != null)
        {
            Root.Children.Clear();
            Root.RemoveFromManagers();
            Root = null!;
        }

        // Forms roots, Forms input registrations and templates, the project, and the content cache.
        // Shared with the MonoGame/raylib GumService.
        GumServiceTeardown.ReleaseFormsAndContent();

        FormsUtilities.Uninitialize();
        FormsUtilities.UnregisterFromFileFormRuntimeDefaults();

        DisposeOwnedInput();

        // Restores the stream hook a .gumpkg load replaced (issue #5285).
        ReleaseProjectResolution();
        LastLoadResult = null;

        GraphicalUiElement.CanvasWidth = 0;
        GraphicalUiElement.CanvasHeight = 0;

        _windowFit?.Reset();
        _hostWindowSize = null;

        SystemManagers.Default?.ReleaseRenderTargets();

        SystemManagers.Default = null!;
        IGumService.Default = null;

        if (_relativeDirectoryBeforeProjectLoad != null)
        {
            FileManager.RelativeDirectory = _relativeDirectoryBeforeProjectLoad;
            _relativeDirectoryBeforeProjectLoad = null;
        }

        _hasReceivedUpdate = false;
        _previousTotalSeconds = 0;

        IsInitialized = false;
    }

    /// <summary>
    /// Updates the canvas coordinate space and re-runs layout on the root container.
    /// Call this from your platform's window-resized callback so Gum-layouted elements
    /// reposition to match the new window size.
    /// </summary>
    /// <param name="width">The new canvas width.</param>
    /// <param name="height">The new canvas height.</param>
    protected internal void HandleResize(int width, int height)
    {
        _hostWindowSize = (width, height);
        SetCameraClientSize(width, height);

        if (_windowFit != null && _windowFit.IsActive)
        {
            // A fit policy owns the canvas size: it derives it from the new window size.
            _windowFit.ReapplyFit();
            return;
        }

        // The setters size Root, PopupRoot and ModalRoot to the new canvas.
        CanvasWidth = width;
        CanvasHeight = height;
        Root?.UpdateLayout();
    }

    // Game code that zooms sizes the canvas from the camera (CanvasWidth = Camera.ClientWidth / zoom), as
    // it does on MonoGame, where the renderer reads the viewport. Skia has no viewport to read, so the
    // host's reported canvas size is the client size.
    private static void SetCameraClientSize(int width, int height)
    {
        Camera camera = SystemManagers.Default.Renderer.Camera;
        camera.ClientWidth = width;
        camera.ClientHeight = height;
    }

    /// <summary>
    /// Draws Gum into the canvas it was initialized with.
    /// </summary>
    public virtual void Draw()
    {
        SystemManagers.Default.Draw();
    }

    /// <summary>
    /// Draws Gum into <paramref name="canvas"/> and keeps drawing into it on later <see cref="Draw()"/>
    /// calls. For a host whose canvas is only readable inside a render pass, such as a
    /// SkiaGameRendering target: pass the pass's canvas each frame. It draws directly and never goes
    /// through <see cref="Draw()"/>, so a host that overrides <see cref="Draw()"/> to manage its own
    /// canvas can call this from there.
    /// </summary>
    /// <param name="canvas">The canvas to draw into this frame.</param>
    protected internal void Draw(SKCanvas canvas)
    {
        SystemManagers.Default.Canvas = canvas;
        SystemManagers.Default.Draw();
    }

    private double _previousTotalSeconds;
    private bool _hasReceivedUpdate;

    /// <summary>
    /// Per-frame tick. Call once per frame, before <see cref="Draw()"/>, with the total
    /// number of seconds elapsed since the application started. Drives AnimateSelf on
    /// the root, the popup and modal roots, and (via recursion) every descendant; without it, AnimationChain
    /// playback won't advance. Hosts that need this to find their screens must attach
    /// them via <see cref="GraphicalUiElement.AddToRoot()"/> so they
    /// become children of <see cref="Root"/>.
    /// </summary>
    /// <param name="totalSeconds">Total elapsed time in seconds since startup.</param>
    public virtual void Update(double totalSeconds)
    {
        _updateRoots.Clear();
        if (Root != null)
        {
            _updateRoots.Add(Root);
        }
        UpdateFrame(totalSeconds, _updateRoots);
    }

    private readonly List<GraphicalUiElement> _updateRoots = new();
    private readonly List<GraphicalUiElement> _animateSnapshot = new();

    /// <summary>
    /// The per-frame work behind <see cref="Update(double)"/> for an explicit set of roots: window fit,
    /// the sync context, deferred actions, hot reload, and animation of each root. It does not pump
    /// Forms input; <see cref="GumServiceSkiaInteractiveBase"/> adds that.
    /// </summary>
    /// <param name="totalSeconds">Total elapsed time in seconds since startup.</param>
    /// <param name="roots">The roots hot reload patches and animation advances.</param>
    protected void UpdateFrame(double totalSeconds, IEnumerable<GraphicalUiElement> roots)
    {
        // A new host frame: the first GumBatch.Begin after this runs the once-per-frame
        // render-target work again (a full-scene Draw always does).
        if (SystemManagers.Default != null)
        {
            SystemManagers.Default.Renderer.NotifyHostFrameAdvanced();
        }

        _windowFit?.PollAndApplyFit();

        // Like the MonoGame and raylib Update: a game that zooms changes the canvas size after Initialize,
        // and the root has to follow it or its children lay out against the old size.
        if (Root != null)
        {
            FormsUtilities.SetDimensionsToCanvas(Root);
        }

        _syncContext?.Update();
        DeferredQueue?.ProcessPending();
        if (_hotReloadManager != null)
        {
            _hotReloadManager.Update(roots);
        }

        double delta = _hasReceivedUpdate ? totalSeconds - _previousTotalSeconds : 0;
        _previousTotalSeconds = totalSeconds;
        _hasReceivedUpdate = true;

        FormsUtilities.AnimateRoots(roots, delta, _animateSnapshot);
    }
}
