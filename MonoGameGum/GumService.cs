using Gum.Bundle;
using Gum.DataTypes;
using Gum.Managers;
using Gum.StateAnimation.SaveClasses;
using Gum.Wireframe;
using GumRuntime;
using Gum.Forms.Controls;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using ToolsUtilities;
using Gum.Forms;
using Gum.Threading;
using Gum.Localization;

using Gum.GueDeriving;
using Gum.Input;

// A few types this shared file references live in different namespaces per backend —
// CustomSetPropertyOnRenderable (Gum.Wireframe on XNALIKE, RaylibGum.Renderables on Raylib,
// SkiaGum on Silk). Only the using set switches per platform; the method bodies stay backend-agnostic. This mirrors the per-platform using
// aliasing used across the unified GueDeriving runtimes (issue #3608). The renderable Sprite type also
// diverges, but its only use (CreateSpriteRenderable) lives in the per-platform partials, so no Sprite
// using is needed here.
#if RAYLIB
using Gum.Renderables;
using RaylibGum.Renderables;
#elif SILK
using SkiaGum;
#endif

// The platform-agnostic home for GumService (issue #3119). The legacy
// MonoGameGum.GumService / RaylibGum.GumService names live on as permanent
// [Obsolete] subclass shims in GumServiceCompat.cs. Platform-divergent members live in the
// GumService.XnaLike.cs / GumService.Raylib.cs partials (issue #3608).
namespace Gum;

/// <summary>
/// The runtime-facing API for initializing, updating and drawing Gum.
/// </summary>
/// <remarks>
/// <c>GumService</c> and <see cref="IGumService"/> are both supported. <c>GumService</c> is strongly typed
/// (for example <see cref="Cursor"/> and <see cref="Keyboard"/> are the concrete types) and is the more
/// convenient choice for most games. <see cref="IGumService"/> is for code that should be truly
/// cross-platform, such as code that expects to migrate or to support several runtimes, and it exposes
/// interfaces. Neither replaces the other, and each is meant to be as fully featured as it can be.
/// </remarks>
public partial class GumService : IGumService
{
    IRenderer IGumService.Renderer => this.SystemManagers.Renderer;

    #region Default
    // The lazily-initialized singleton backing field. The Default property lives in the per-platform
    // partials, as do the GameTime property and the explicit IGumService.Initialize /
    // IGumService.GameTime members (issue #3608).
    static GumService? _default;

    static GumService()
    {
        // Keeps the typed Default in step with IGumService.Default, the one current-service pointer.
        IGumService.DefaultChanged += OnDefaultChanged;
    }
    #endregion

    // True when this service's input state lives in the process-wide statics: it is the first service, or no
    // service is live at all. A later service keeps its own in its context, and an uninitialized service
    // beside a live one has none.
    private bool UsesProcessStatics => _context?.AdoptsProcessStatics ?? !GumContext.HasLiveContextOtherThan(null);

    // The cursor and keyboard Forms reads for this service, whatever their type. Every cursor/keyboard
    // accessor below is a view of these two.
    private ICursor? InstalledCursor => UsesProcessStatics ? FrameworkElement._mainCursor : _context?.MainCursor;

    private IInputReceiverKeyboard? InstalledKeyboard => UsesProcessStatics ? FrameworkElement._mainKeyboard : _context?.MainKeyboard;

    /// <summary>
    /// Gets the default cursor, which represents either mouse or touch screen depending on hardware capabilities.
    /// </summary>
    /// <remarks>
    /// This is the strongly typed accessor, so it returns the concrete <see cref="Cursor"/> type and stays
    /// that way. It is null while a custom <see cref="ICursor"/> is installed with
    /// <see cref="FormsUtilities.SetCursor"/>. Code that must work with any cursor reads
    /// <see cref="IGumService.Cursor"/> or <see cref="FormsUtilities.Cursor"/>, which return whichever
    /// cursor is installed.
    /// </remarks>
    // 'as' (not a hard cast) returns null for a non-Cursor instead of throwing: tests and automation
    // install their own ICursor through FormsUtilities.SetCursor. The '!' only suppresses the
    // nullable-return warning (runtime no-op).
    public Cursor Cursor => (InstalledCursor as Cursor)!;

    /// <summary>
    /// Gets the default keyboard.
    /// </summary>
    /// <remarks>
    /// This is the strongly typed accessor, so it returns the concrete <see cref="Keyboard"/> type and stays
    /// that way. It is null while a custom <see cref="IInputReceiverKeyboard"/> is installed with
    /// <see cref="FormsUtilities.SetKeyboard"/>. Code that must work with any keyboard reads
    /// <see cref="IGumService.Keyboard"/> or <see cref="FormsUtilities.Keyboard"/>, which return whichever
    /// keyboard is installed.
    /// </remarks>
    public Keyboard Keyboard => (InstalledKeyboard as Keyboard)!;

    /// <inheritdoc/>
    ICursor IGumService.Cursor => InstalledCursor!;

    /// <inheritdoc/>
    IInputReceiverKeyboard? IGumService.Keyboard => InstalledKeyboard;

    /// <summary>
    /// Gets the service used to provide localized strings and resources for the application.
    /// </summary>
    public ILocalizationService LocalizationService => CustomSetPropertyOnRenderable.LocalizationService!;

    /// <summary>
    /// Gets the collection of connected gamepads available to the application.
    /// </summary>
    public Gum.Input.GamePad[] Gamepads =>
        (UsesProcessStatics ? Gum.Forms.FormsUtilities._gamepads : _context?.Gamepads) ?? Array.Empty<Gum.Input.GamePad>();

    public Renderer Renderer => this.SystemManagers.Renderer;

    // The RelativeDirectory in effect before Initialize pointed it at a loaded project, restored by
    // Uninitialize. Null when no project has been loaded since the last Uninitialize.
    private string? _relativeDirectoryBeforeProjectLoad;

    private SystemManagers? _systemManagers;
    public SystemManagers SystemManagers
    {
        get => _systemManagers ?? throw new InvalidOperationException(
            "GumService has not been initialized. Call GumService.Initialize() first.");
        private set => _systemManagers = value;
    }

    public DeferredActionQueue DeferredQueue { get; private set; }

    private GumContext? _context;

    // The state this service owns while it is initialized, or null before Initialize and after Uninitialize.
    internal GumContext? Context => _context;

    // Explicit: an internal interface member is only implemented across the InternalsVisibleTo boundary by an
    // explicit implementation. An implicit internal property compiles but the interface keeps its default (null).
    GumContext? IGumService.Context => _context;

    private readonly Gum.Input.InputBlocker _inputBlocker = new();

    Gum.Input.InputBlocker? IGumService.InputBlocker => _inputBlocker;

    /// <inheritdoc/>
    public INativeTextInput? NativeTextInput { get; internal set; }

    /// <inheritdoc/>
    public IGumClipboard? Clipboard { get; private set; }

    // CreateSpriteRenderable / CreateCursor / CreateKeyboard / ApplyGamePadState are platform-specific
    // factories and live in the per-platform partials (issue #3608): the renderable Sprite type differs
    // per backend and only XNALIKE/Raylib expose the Sprite.CreateForCurrentPlatform factory (Skia news
    // one up directly), XNALIKE bakes the Game into the cursor/keyboard, and GamePadDriver is a
    // per-family type.

#if !IOS && !ANDROID
    // internal so a test can stop the watcher it started without uninitializing the shared service.
    internal IGumHotReloadManager? _hotReloadManager;
#endif

    /// <summary>
    /// Gets or sets the width of the canvas, which acts as the root-most coordiante space. This value
    /// represents the "internal coordinates" which can be adjusted by Camera zoom.
    /// Setting it resizes <see cref="Root"/>, <see cref="PopupRoot"/> and <see cref="ModalRoot"/> right away.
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
    /// Gets or sets the height of the canvas, which acts as the root-most coordiante space. This value
    /// represents the "internal coordinates" which can be adjusted by Camera zoom.
    /// Setting it resizes <see cref="Root"/>, <see cref="PopupRoot"/> and <see cref="ModalRoot"/> right away.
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

    // Update also does this, but a canvas change made after Update would otherwise be drawn with the
    // roots at the old size for a frame (#9445).
    private void SetRootsToCanvas() =>
        Gum.Forms.FormsUtilities.SetRootsToCanvas(_root, PopupRoot, ModalRoot);

    // Composed rather than owned inline so GumServiceSkiaBase (issue #4452) shares the same policy
    // state/math instead of a second copy. GetWindowSize is the platform partial's own method group.
    private WindowFitController? _windowFit;
    private WindowFitController WindowFit => _windowFit ??= new WindowFitController(
        GetWindowSize,
        (zoom, canvasWidth, canvasHeight) =>
        {
            SystemManagers.Renderer.Camera.Zoom = zoom;
            // The setters size Root, PopupRoot and ModalRoot to the new canvas.
            CanvasWidth = canvasWidth;
            CanvasHeight = canvasHeight;
        });

    /// <summary>
    /// Enables a zoom-based fit policy: the camera scales so the Gum canvas tracks the
    /// current window size, using the window dimensions at the first call as the 1:1
    /// reference. The fit is applied immediately and then re-applied automatically inside
    /// <c>Update</c> whenever the window size changes. Call once at
    /// startup — no resize-handler boilerplate required.
    /// </summary>
    /// <param name="mode">
    /// Whether window height or window width drives the zoom factor. The dominant axis
    /// fully fills the window; the other axis gets extra space or is cropped depending on
    /// the window's aspect ratio relative to the reference. Defaults to height-dominant.
    /// </param>
    /// <param name="defaultZoom">
    /// A multiplier applied on top of the computed zoom — i.e., the zoom factor at the
    /// reference resolution. Pass <c>2f</c> to make everything render at 2× the authored
    /// size at the reference resolution, scaling proportionally as the window resizes.
    /// </param>
    /// <remarks>
    /// Calling this replaces any previously enabled fit policy (including one set by
    /// <see cref="EnableExpandToWindow(float)"/>). The reference resolution is captured on
    /// the first call to <c>EnableZoomToWindow</c> and persists for the lifetime of this
    /// instance.
    /// </remarks>
    /// <returns>This service, so calls chain.</returns>
    public GumService EnableZoomToWindow(WindowZoomMode mode = WindowZoomMode.HeightDominant, float defaultZoom = 1f)
    {
        WindowFit.EnableZoomToWindow(mode, defaultZoom);
        return this;
    }

    /// <summary>
    /// Enables an expand-based fit policy: the Gum canvas is resized to match the current
    /// window so authored UI gets more (or less) space rather than scaling. The fit is
    /// applied immediately and then re-applied automatically inside
    /// <c>Update</c> whenever the window size changes. Call once at
    /// startup — no resize-handler boilerplate required.
    /// </summary>
    /// <param name="defaultZoom">
    /// A camera zoom multiplier. With <c>1f</c> the canvas matches the window pixel-for-pixel.
    /// With <c>2f</c> the camera zooms in 2× and the canvas covers half as many internal
    /// coordinate units — useful for authoring at a smaller virtual resolution while still
    /// filling the window.
    /// </param>
    /// <remarks>
    /// Calling this replaces any previously enabled fit policy (including one set by
    /// <see cref="EnableZoomToWindow(WindowZoomMode, float)"/>).
    /// </remarks>
    /// <returns>This service, so calls chain.</returns>
    public GumService EnableExpandToWindow(float defaultZoom = 1f)
    {
        WindowFit.EnableExpandToWindow(defaultZoom);
        return this;
    }

    private void PollWindowSizeAndApplyFit() => WindowFit.PollAndApplyFit();

    internal void ApplyFitForSize(int windowWidth, int windowHeight) =>
        WindowFit.ApplyFitForSize(windowWidth, windowHeight);

    // GetWindowSize() is platform-specific (XNA viewport vs raylib render size) and lives in the
    // per-platform partials (issue #3608).

    // The ContentLoader convenience property casts LoaderManager.Self.ContentLoader to the concrete
    // ContentLoader type, which exists on XNALIKE/Raylib but not on Skia (Silk), so it lives in the
    // per-platform partials (issue #3608).

    InteractiveGue _root = null!;
    bool _rootOwnedByGumService;
    /// <summary>
    /// The root container that owns top-level elements added via <c>AddToRoot</c>. Can be
    /// reassigned to a custom container (for example, one an embedding host already draws
    /// through its own render pass) so that <c>AddToRoot</c> and the host's own root become
    /// the same object. Reassigning moves the focus-cleanup subscription (see
    /// <see cref="Gum.Forms.FormsUtilities.HandleRootCollectionChanged"/>) from the old root
    /// onto the new one. Unlike <see cref="Gum.Forms.Controls.FrameworkElement.PopupRoot"/> and
    /// <see cref="Gum.Forms.Controls.FrameworkElement.ModalRoot"/>, <see cref="Uninitialize"/>
    /// does not clear or detach a reassigned Root — it only tears down the default Root that
    /// GumService itself created, since a host-supplied Root is the host's own object.
    /// </summary>
    public InteractiveGue Root
    {
        get => _root;
        set
        {
            if (_root == value)
            {
                return;
            }

            if (_root != null)
            {
                value.SnapLayoutToWholePixelsFromProject = _root.SnapLayoutToWholePixelsFromProject;
                _root.Children.CollectionChanged -= HandleRootChildrenCollectionChanged;
                _root.PausesBindingsOfRemovedChildren = false;
            }

            _root = value;
            _rootOwnedByGumService = false;
            _root.Children.CollectionChanged += HandleRootChildrenCollectionChanged;
            _root.PausesBindingsOfRemovedChildren = true;
        }
    }

    void HandleRootChildrenCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        Gum.Forms.FormsUtilities.HandleRootCollectionChanged(Root, e);

    /// <inheritdoc/>
    public InteractiveGue PopupRoot => (UsesProcessStatics ? FrameworkElement._popupRoot : _context?.PopupRoot)!;

    /// <inheritdoc/>
    public InteractiveGue ModalRoot => (UsesProcessStatics ? FrameworkElement._modalRoot : _context?.ModalRoot)!;

    /// <summary>
    /// Exports the live UI tree under <see cref="Root"/> to a Gum project at <paramref name="filePath"/>,
    /// so it can be opened and inspected in the Gum tool. This is the headline path for code-only games,
    /// which have no design-time .gumx to open. Each runtime element is written as a standard-element
    /// instance and the screen is named after the file.
    /// </summary>
    /// <param name="filePath">
    /// Destination project path, .gumx or .gumj. NativeAOT games need .gumj. Its directory receives the Screens/ and Standards/ subfolders.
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

    // Composed rather than owned inline so this shares the export logic with GumServiceSkiaBase
    // instead of a second copy (issue #4460). ExtractUnresolvedTextures needs Texture2D.SaveAsPng,
    // which only exists on XNALIKE; the seam is elided (passed null) elsewhere -- same as before
    // this existed.
    private GumSnapshotExporter? _snapshotExporter;
    private GumSnapshotExporter SnapshotExporter => _snapshotExporter ??= new GumSnapshotExporter(
#if XNALIKE
        ExtractUnresolvedTextures
#else
        null
#endif
        );

    /// <summary>
    /// Re-applies all styles on Root, PopupRoot, and ModalRoot. Call after
    /// <see cref="GumRuntime.ElementSaveExtensions.ApplyAllVariableReferences"/>
    /// to push variable reference changes to all live visuals.
    /// </summary>
    public void RefreshStyles()
    {
        GraphicalUiElement.RefreshStylesOf(Root, PopupRoot, ModalRoot);
    }

    /// <summary>
    /// Stops all layout until <see cref="ResumeLayout"/> is called. Changes made in between record the
    /// elements whose layout was skipped instead of laying them out, so a batch of changes is laid out once.
    /// This is the recommended way to batch layout changes. If a <see cref="ResumeLayout"/> is missed, layout
    /// stays off until <see cref="GraphicalUiElement.IsAllLayoutSuspended"/> is set to false.
    /// </summary>
    public void SuspendLayout() => GraphicalUiElement.SuspendAllLayout();

    /// <summary>
    /// Ends a <see cref="SuspendLayout"/> and lays out the elements whose layout was skipped while it was
    /// suspended, wherever they are, parents first. Elements that did not change are not laid out.
    /// If layout was already suspended before that call, it stays suspended and nothing is laid out yet.
    /// </summary>
    public void ResumeLayout() => GraphicalUiElement.ResumeAllLayout();

    /// <summary>
    /// Re-translates all live text on Root, PopupRoot, and ModalRoot using the
    /// current language on <see cref="LocalizationService"/>. Call this after
    /// changing <see cref="ILocalizationService.CurrentLanguage"/> if you have
    /// disabled the automatic refresh by replacing the service. Otherwise this
    /// is invoked automatically on language change.
    /// </summary>
    /// <remarks>
    /// Text assigned via <c>SetTextNoTranslate</c> (such as user input in a
    /// <c>TextBox</c>) is skipped. Programmatic strings assigned via the
    /// localized <c>Text</c> property are re-translated, so dynamic values
    /// (e.g. <c>"Score: " + score</c>) will receive the "(loc)" missing-key
    /// suffix on language change unless they are assigned via the no-translate API.
    /// </remarks>
    public void RefreshLocalization()
    {
        Root?.RefreshLocalization();
        PopupRoot?.RefreshLocalization();
        ModalRoot?.RefreshLocalization();
    }

    private readonly LanguageChangeSubscription _languageChangeSubscription;

    // The subscription lives on process-wide statics (the LocalizationServiceChanged event and the
    // localization service itself), so it must be dropped when this service is uninitialized or every
    // service ever created stays alive, and re-translates the shared popup roots on each language change.
    // Idempotent: constructor, Initialize and InitializeForTesting each call it.
    private void SubscribeToLanguageChanges()
    {
        CustomSetPropertyOnRenderable.LocalizationServiceChanged -= _languageChangeSubscription.Track;
        CustomSetPropertyOnRenderable.LocalizationServiceChanged += _languageChangeSubscription.Track;
        // Pick up any LocalizationService that was assigned before this call.
        _languageChangeSubscription.Track(null, CustomSetPropertyOnRenderable.LocalizationService);
    }

    private void UnsubscribeFromLanguageChanges()
    {
        CustomSetPropertyOnRenderable.LocalizationServiceChanged -= _languageChangeSubscription.Track;
        _languageChangeSubscription.Track(null, null);
    }

    /// <summary>
    /// Re-applies all styles on the specified element and its children. Call after
    /// <see cref="GumRuntime.ElementSaveExtensions.ApplyAllVariableReferences"/>
    /// to push variable reference changes to live visuals in a specific subtree.
    /// </summary>
    /// <param name="target">The root of the subtree to refresh.</param>
    public void RefreshStyles(GraphicalUiElement target)
    {
        target?.RefreshStyles();
    }

#if !IOS && !ANDROID
    /// <summary>
    /// Starts watching the Gum project source files at the given path.
    /// When any .gumx, .gucx, .gusx, or .gutx file changes, the project
    /// is reloaded and active elements in Root have their state reapplied.
    /// </summary>
    /// <param name="absoluteGumxSourcePath">
    /// Absolute path to the source .gumx file (not the bin/Content copy).
    /// </param>
    /// <returns>This service, so calls chain.</returns>
    public GumService EnableHotReload(string absoluteGumxSourcePath)
    {
        _hotReloadManager = new GumHotReloadManager(
            project => GumProjectSettings.Apply(this, project, ApplyBackendProjectSettings),
            GumAnimationLoader.LoadAnimationsFromProvider, path => LoaderManager.Self.Dispose(path))
        {
            LocalizationServiceProvider = () => CustomSetPropertyOnRenderable.LocalizationService,
            ReplaceCachedImage = ReplaceCachedImageForHotReload,
            ReparseTextMarkup = ReparseTextMarkupForHotReload,
            RegisterProjectRuntimeTypes = Gum.Forms.FormsUtilities.ReregisterFromFileFormRuntimeDefaults
        };
        _hotReloadManager.ReloadCompleted += () => HotReloadCompleted?.Invoke();
        _hotReloadManager.ReloadFinished += result => HotReloadFinished?.Invoke(result);
        _hotReloadManager.Start(absoluteGumxSourcePath);
        return this;
    }

    // Hot reload changes these in place, where the redraw fingerprint cannot see them: an image's new pixels go into
    // the texture already on screen, and a token file edit can restyle a Text without changing its text.
    internal CachedImageReplacement ReplaceCachedImageForHotReload(string path)
    {
        CachedImageReplacement replacement = ReplaceCachedTexture(path);
#if !RAYLIB
        // raylib's IsRedrawNeeded is always true.
        if (replacement == CachedImageReplacement.Replaced)
        {
            _systemManagers?.RequestRedraw();
        }
#endif
        return replacement;
    }

    internal void ReparseTextMarkupForHotReload(IText text, GraphicalUiElement element)
    {
        CustomSetPropertyOnRenderable.ReparseTextMarkup(text, element);
#if !RAYLIB
        _systemManagers?.RequestRedraw();
#endif
    }

    /// <summary>
    /// Raised after a hot-reload pass completes (Root.Children rebuilt from updated
    /// ElementSaves). Subscribe from your game to react to project changes — e.g. rebuild
    /// entity-attached Gum visuals that aren't part of Root.Children and therefore weren't
    /// touched by the in-place patch.
    /// </summary>
    public event Action? HotReloadCompleted;

    /// <summary>
    /// Raised after every hot-reload attempt, successful or not, with the issues that reload had and
    /// whether the running tree matches what a restart would show. See <see cref="HotReloadResult"/>.
    /// </summary>
    public event Action<HotReloadResult>? HotReloadFinished;
#endif

    /// <summary>
    /// Registers the default keyboard in <see cref="Gum.Forms.Controls.FrameworkElement.KeyboardsForUiControl"/>
    /// so Forms controls respond to it.
    /// </summary>
    /// <returns>This service, so calls chain: <c>GumUI.UseKeyboardDefaults().UseGamepadDefaults()</c>.</returns>
    /// <exception cref="System.InvalidOperationException">Gum has not been initialized, so there is no keyboard.</exception>
    public GumService UseKeyboardDefaults()
    {
        var keyboard = FormsUtilities.Keyboard ?? throw new System.InvalidOperationException(
            "UseKeyboardDefaults was called with no keyboard. Initialize Gum before calling it.");
        if (!Gum.Forms.Controls.FrameworkElement.KeyboardsForUiControl.Contains(keyboard))
        {
            Gum.Forms.Controls.FrameworkElement.KeyboardsForUiControl.Add(keyboard);
        }
        return this;
    }

    /// <summary>
    /// Registers <see cref="Gamepads"/> as <see cref="Gum.Forms.Controls.FrameworkElement.GamePadsForUiControl"/>
    /// so Forms controls respond to gamepad input.
    /// </summary>
    /// <returns>This service, so calls chain.</returns>
    public GumService UseGamepadDefaults()
    {
        foreach (var gamepad in Gamepads)
        {
            if (!Gum.Forms.Controls.FrameworkElement.GamePadsForUiControl.Contains(gamepad))
            {
                Gum.Forms.Controls.FrameworkElement.GamePadsForUiControl.Add(gamepad);
            }
        }
        return this;
    }

    // The interface members return IGumService; these forward to the concrete ones so a call through
    // IGumService does exactly what a call on the service does.
    IGumService IGumService.UseKeyboardDefaults() => UseKeyboardDefaults();

    IGumService IGumService.UseGamepadDefaults() => UseGamepadDefaults();

    IGumService IGumService.UseSingleThreadedAsync() => UseSingleThreadedAsync();

    // Off by default; opt in via UseSingleThreadedAsync. Formerly #if !FRB-guarded, but GumService
    // is not compiled into FRB (it is absent from GumCoreShared.projitems), so the guard was
    // always-true dead code and was removed for clarity (issue #3608).
    private Gum.Async.SingleThreadSynchronizationContext? _syncContext;

    /// <summary>
    /// The active single-threaded synchronization context, or <c>null</c> if
    /// <see cref="UseSingleThreadedAsync"/> has not been called.
    /// </summary>
    public Gum.Async.SingleThreadSynchronizationContext? SynchronizationContext => _syncContext;

    /// <summary>
    /// Installs a <see cref="Gum.Async.SingleThreadSynchronizationContext"/> on the calling
    /// thread so that <c>await</c> continuations (including
    /// <c>await dialogBox.ShowAsync(...)</c>) resume on the game's primary thread. Call once,
    /// after <c>Initialize</c>. Subsequent calls are no-ops.
    /// </summary>
    /// <remarks>
    /// Off by default. Skip this call if you've already installed your own
    /// <see cref="System.Threading.SynchronizationContext"/> — installing two would
    /// route continuations through the wrong queue.
    /// </remarks>
    /// <returns>This service, so calls chain.</returns>
    public GumService UseSingleThreadedAsync()
    {
        if (_syncContext == null)
        {
            _syncContext = new Gum.Async.SingleThreadSynchronizationContext();
        }
        return this;
    }

    // What a framework entry point (Update, Draw) sets for the length of the call and then puts back:
    // this service as the default and, when it called UseSingleThreadedAsync, its own synchronization
    // context. A continuation that starts inside a handler then captures this service's context, so it
    // drains inside this service's Update under this service's default, even though the constructor of
    // the last service's context installed itself on the thread. Internal to the framework; users never
    // write a using.
    private readonly struct ServiceCallScope : IDisposable
    {
        private readonly GumContext.DefaultScope _defaultScope;
        private readonly System.Threading.SynchronizationContext? _previousSync;
        private readonly bool _swappedSync;

        internal ServiceCallScope(GumContext.DefaultScope defaultScope, Gum.Async.SingleThreadSynchronizationContext? serviceSync)
        {
            _defaultScope = defaultScope;
            _previousSync = System.Threading.SynchronizationContext.Current;
            _swappedSync = serviceSync != null;
            if (serviceSync != null)
            {
                System.Threading.SynchronizationContext.SetSynchronizationContext(serviceSync);
            }
        }

        public void Dispose()
        {
            if (_swappedSync)
            {
                System.Threading.SynchronizationContext.SetSynchronizationContext(_previousSync);
            }
            _defaultScope.Dispose();
        }
    }

    private ServiceCallScope EnterServiceCall() => new ServiceCallScope(GumContext.EnterDefault(_context), _syncContext);


    /// <summary>
    /// Gets whether GumService has been initialized.
    /// </summary>
    public bool IsInitialized { get; private set; }

    /// <summary>
    /// Result of the most recent project load performed by <c>Initialize</c>
    /// (or platform-equivalent overloads). Null if no project file has been loaded.
    /// Inspect <see cref="GumLoadResult.Warnings"/> for non-fatal issues such as
    /// localization string-ID collisions across multi-file RESX projects or
    /// misconfigured mixed CSV/RESX localization lists, and <see cref="GumLoadResult.MissingFiles"/> for
    /// element files that were missing when <see cref="GraphicalUiElement.MissingFileBehavior"/> was
    /// ConsumeSilently (with ThrowException, Initialize throws instead).
    /// </summary>
    public GumLoadResult? LastLoadResult { get; private set; }

    /// <summary>
    /// The <see cref="ProjectResolution"/> produced when the current project was loaded, or
    /// <c>null</c> if no project file has been loaded. Carries the project's
    /// <see cref="IGumFileProvider"/> — the canonical seam runtime code uses to read project
    /// content (e.g. <see cref="LoadAnimations"/> enumerates animation files through it). Cleared
    /// by <see cref="Uninitialize"/>.
    /// </summary>
    public ProjectResolution? CurrentProjectResolution { get; private set; }

    // The CustomGetStreamFromFile hook the current bundle load installed, or null for a loose project.
    private Func<string, System.IO.Stream>? _installedBundleHook;

    // The XNA Game host (_game / Game) is XNALIKE-only and lives in GumService.XnaLike.cs (issue #3608).

    #region Initialize

    /// <summary>
    /// Instantiates a new GumService. This is usually not called directly, since
    /// the Default is the most common way to access GumService.
    /// </summary>
    public GumService()
    {
        _rootSnapshot = new List<GraphicalUiElement>();
        Root = new ContainerRuntime();
        _rootOwnedByGumService = true;
        Root.Width = 0;
        Root.WidthUnits = DimensionUnitType.RelativeToParent;
        Root.Height = 0;
        Root.HeightUnits = DimensionUnitType.RelativeToParent;
        Root.Name = "Main Root";
        Root.HasEvents = false;

        _languageChangeSubscription = new LanguageChangeSubscription(RefreshLocalization);
        SubscribeToLanguageChanges();

        GraphicalUiElement.RefreshLocalizationOnElementAction = element =>
        {
            string? key = CustomSetPropertyOnRenderable.TryGetLocalizationKey(element);
            if (key != null)
            {
                element.SetProperty("Text", key);
            }
        };

        DeferredQueue = new DeferredActionQueue();
        // NativeTextInput (the OS modal text-entry dialog, wrapping XNA's KeyboardInput.Show) is
        // MonoGame/KNI only; raylib/FNA/Sokol are desktop-only or don't ship the API, so they leave
        // it null and type inline via each Keyboard's GetStringTyped (issue #3432). The seam is
        // implemented in GumService.XnaLike.cs and elided elsewhere (issue #3608).
        AssignNativeTextInput();
        // Clipboard is the MonoGameGumClipboard on XNALIKE/Raylib; the Skia host (Silk) has no
        // clipboard implementation and leaves it null. The concrete type isn't even linked into
        // SilkNetGum, so the assignment lives in the AssignClipboard seam (implemented on XNALIKE/Raylib,
        // elided on Silk) rather than a shared #if (issue #3608).
        AssignClipboard();
    }

    /// <summary>
    /// Marks GumService as initialized without requiring a graphics device.
    /// Intended for use in unit tests only.
    /// </summary>
    public void InitializeForTesting()
    {
        SubscribeToLanguageChanges();
        if (!IsInitialized)
        {
            IsInitialized = true;
        }
        FormsRefreshStylesHooks.Install();

        // Wire the platform-agnostic default too. Extensions in GumCommon (e.g.
        // FrameworkElementExt.AddToRoot) resolve the runtime via IGumService.Default,
        // so tests that bypass the full Initialize(Game, ...) path still need this set.
        IGumService.Default = this;
    }

    // The public Initialize(...) overloads are platform-specific (Game-based on XNALIKE, canvas/no-arg
    // on Raylib). Each stores its platform init args, runs the platform SystemManagers/renderer/forms
    // bootstrap in its own InitializeInternal, and hands off to the shared FinishInitialize tail. They
    // live in the per-platform partials (issue #3608).

    /// <summary>
    /// Loads animations for a project older than version 11 by enumerating the project's
    /// <c>*Animations.ganx</c> and <c>*Animations.ganj</c> files through the loaded project's
    /// <see cref="IGumFileProvider"/>. A project at version 11 or newer lists its animation files, and
    /// <c>Initialize(...gumProjectFile...)</c> loads them, so this call does nothing for it.
    /// </summary>
    /// <remarks>
    /// Calling it twice replaces the animations the first call loaded. In loose mode on a streaming
    /// platform (Blazor WASM) the project directory cannot be enumerated, so no animations load there;
    /// package the project as a <c>.gumpkg</c> or upgrade it to version 11.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// Thrown if a Gum project hasn't been loaded first, or if no project file provider is available
    /// (e.g. the project was injected directly rather than loaded via <c>Initialize(...gumProjectFile...)</c>).
    /// </exception>
    [Obsolete(GumAnimationLoader.LoadAnimationsObsoleteMessage)]
    public void LoadAnimations() =>
        GumAnimationLoader.LoadAnimations(CurrentProjectResolution?.FileProvider, CurrentProjectResolution?.UsedBundle ?? false);

    // Shared tail of every platform's InitializeInternal: adds Root to managers, reinserts it at the
    // bottom of the main layer, and (when a project path is given) loads the project, its
    // localization, extended standard states, texture filter, and standard-element defaults. The
    // per-platform guard + SystemManagers/renderer/forms bootstrap lives in the per-platform
    // InitializeInternal in GumService.XnaLike.cs / GumService.Raylib.cs (issue #3608).
    private GumProjectSave? FinishInitialize(string? gumProjectFile)
    {
        // Installed here rather than in the constructor: the last service's Uninitialize clears these hooks, so
        // a constructor install would not survive an Initialize, Uninitialize, Initialize cycle.
        FormsRefreshStylesHooks.Install();
        SubscribeToLanguageChanges();

        Root.AddToManagers(SystemManagers);
        Root.UpdateLayout();

        var mainLayer = SystemManagers.Renderer.MainLayer;
        if (Root.RenderableComponent is IRenderableIpso rootRenderable)
        {
            mainLayer.Remove(rootRenderable);
            mainLayer.Insert(0, rootRenderable);
        }

        GumProjectSave? gumProject = null;

        if (!string.IsNullOrEmpty(gumProjectFile))
        {
            // Resolve loose-vs-bundle off the file extension: ".gumx"/".gumj" = loose, ".gumpkg" =
            // bundle. In bundle mode, installs a CustomGetStreamFromFile hook so runtime asset loads
            // (textures/fonts) also resolve from the bundle.
            ProjectResolution projectResolution = GumBundleLoader.Resolve(gumProjectFile);
            CurrentProjectResolution = projectResolution;
            _installedBundleHook = projectResolution.UsedBundle ? FileManager.CustomGetStreamFromFile : null;
            gumProject = GumProjectSave.Load(projectResolution.ResolvedGumxPath, out GumLoadResult loadResult);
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

            // A loaded project may declare Skia-only standards (Canvas/Svg/LottieAnimation) or the
            // shape standards (Arc/ColoredCircle/RoundedRectangle/Line). This runtime has no Skia
            // plugin to resolve those, so register their default states here; otherwise
            // gumProject.Initialize() throws "Could not get the default state for type ..." for a
            // declared-but-unrendered standard. #3507 removed the shape runtime's Container fallback
            // that used to mask this. Headless Gum.ProjectServices / gumcli register the same states
            // for the same reason (no Skia plugin). Idempotent, and composes with the shape runtime's
            // own resolver, so it is safe to call unconditionally on every load.
            StandardElementsManager.Self.RegisterExtendedDefaultStates();

            GumProjectSettings.InitializeProject(this, gumProject, projectResolution, loadResult, ApplyBackendProjectSettings);
            Gum.Forms.FormsUtilities.RegisterFromFileFormRuntimeDefaults();

            var absoluteFile = gumProjectFile;
            if (FileManager.IsRelative(absoluteFile))
            {
                absoluteFile = FileManager.MakeAbsolute(gumProjectFile);
            }

            var gumDirectory = FileManager.GetDirectory(absoluteFile);

            _relativeDirectoryBeforeProjectLoad ??= FileManager.RelativeDirectory;
            FileManager.RelativeDirectory = gumDirectory;

            ApplyStandardElementDefaults(gumProject);
        }

        return gumProject;
    }

    // Called when a platform InitializeInternal throws partway (a missing project file, for example).
    // IsInitialized is already true and the statics already point at this service, so undo them: the
    // caller can then fix the problem and call Initialize again instead of hitting "already called".
    // An exception from the teardown itself is dropped; the one that failed Initialize is the useful one.
    private void RollBackFailedInitialize()
    {
        try
        {
            Uninitialize();
        }
        catch (Exception)
        {
            IsInitialized = false;
        }
    }

    /// <summary>
    /// Applies the project's <see cref="GumProjectSave.TextureFilter"/> setting (configured in the
    /// editor's Project Properties) to the runtime so sprites render with the same filtering the
    /// editor previewed (issue #3199). Called automatically during project load.
    /// </summary>
    /// <remarks>
    /// Precedence: this runs during <c>Initialize</c>, so a per-layer
    /// <c>Layer.IsLinearFilteringEnabled</c> (when non-null) still wins, and
    /// code that assigns the backend's filter (MonoGame's <c>Renderer.TextureFilter</c>) after <c>Initialize</c> returns
    /// overrides the project value. <c>"Linear"</c> is the string the editor stores for linear
    /// filtering; any other value (including null) maps to point filtering.
    /// </remarks>
    internal static void ApplyProjectTextureFilter(GumProjectSave gumProject)
    {
        ApplyTextureFilterPlatform(ProjectTextureFilter.UsesLinearFiltering(gumProject));
    }

    // The project settings whose target differs per backend.
    private static void ApplyBackendProjectSettings(GumProjectSave gumProject)
    {
        ApplyProjectTextureFilter(gumProject);
        TextRuntime.UseFontOversamplingFromProject = gumProject.AppliesFontOversampling;
    }

    private void ApplyStandardElementDefaults(GumProjectSave gumProject)
    {
        var current = gumProject.StandardElements.Find(item => item.Name == "ColoredRectangle");
#pragma warning disable CS0618 // obsolete types and members still load from older projects
        ColoredRectangleRuntime.DefaultWidth = GetFloat("Width");
        ColoredRectangleRuntime.DefaultHeight = GetFloat("Height");
#pragma warning restore CS0618

        float GetFloat(string variableName) => current?.DefaultState!.GetValueOrDefault<float>(variableName) ?? 0;
    }

    // RegisterRuntimeTypesThroughReflection (the codegen/module-initializer fallback registration)
    // is XNALIKE-only and lives in GumService.XnaLike.cs (issue #3608).
    #endregion

    #region Uninitialize

    /// <summary>
    /// Tears down this GumService instance, releasing GPU resources, clearing registrations,
    /// and resetting all static state so that Initialize can be called again (e.g., between
    /// test runs or after a scene transition that requires full teardown).
    /// </summary>
    public void Uninitialize()
    {
        // A service that was never initialized, or was already uninitialized, owns none of the
        // process-wide state below. Running the teardown anyway would reset that state for a
        // different service that is live (#6066).
        if (!IsInitialized)
        {
            return;
        }

        GumContext? context = _context;
        IGumService? previousDefault = IGumService.Default;
        if (context == null && GumContext.HasLiveContextOtherThan(null))
        {
            // This service owns no context (never initialized, or already uninitialized) while another
            // service is live. Everything it would reset is that other service's, so only its own
            // instance state is touched.
            UninitializeInstanceOnly();
            return;
        }

        try
        {
            UninitializeCore();
        }
        finally
        {
            // Released even when teardown throws, so a failed Uninitialize cannot leave a dead service live.
            // A service that was the default stops being it; another default stays as it was.
            if (context != null)
            {
                IGumService.Default = previousDefault != null && !ReferenceEquals(previousDefault, this) && previousDefault.IsInitialized
                    ? previousDefault
                    : null;
            }
            context?.Release();
            _context = null;
        }
    }

    private void UninitializeInstanceOnly()
    {
#if !IOS && !ANDROID
        _hotReloadManager?.Stop();
        _hotReloadManager = null;
#endif
        DeferredQueue.Clear();
        _windowFit?.Reset();
        IsInitialized = false;
        _systemManagers = null;
    }

    private void UninitializeCore()
    {
        // Runs in this service's scope so per-service state (content cache, registrations) is the
        // one released. Shared state is torn down only when no other service is still live.
        if (_context != null)
        {
            // The per-service statics below resolve this service through the default.
            IGumService.Default = this;
        }
        bool isLastService = !GumContext.HasLiveContextOtherThan(_context);

        // Optional packages (ShadowDusk, Gum.Shapes, KernSmith) tear down here, while the service is still live.
        GumServiceEvents.RaiseUninitializing(this, isLastService);

#if !IOS && !ANDROID
        _hotReloadManager?.Stop();
        _hotReloadManager = null;
#endif

        DeferredQueue.Clear();

        // This service's input state (its context, or the process statics it adopted).
        InteractiveGue.CurrentInputReceiver = null;
        InteractiveGue.LastVisualPushed = null;
        InteractiveGue.ClearNextPushActions();
        InteractiveGue.ClearNextClickActions();

        // Only tear down Root if GumService itself created it. A reassigned Root
        // (see the Root property doc) is the host's own object — clearing its
        // children or detaching its Managers would silently corrupt state the host
        // still owns and expects to keep using.
        if (_rootOwnedByGumService)
        {
            Root.Children.Clear();
            Root.RemoveFromManagers();
        }
        Root.SnapLayoutToWholePixelsFromProject = false;

        // Forms roots, Forms input registrations and templates, the project, and the content cache.
        // Shared with GumServiceSkiaBase.
        // Forms state and the project are per service, so each service releases its own. The content cache is
        // one cache for all services, disposed when the last one leaves.
        GumServiceTeardown.ReleaseFormsAndProject(isLastService);
        if (isLastService)
        {
            TextRuntime.UseFontOversamplingFromProject = false;
            LoaderManager.Self.DisposeAndClear();
        }

        // A bundle load replaced FileManager.CustomGetStreamFromFile; put back the hook it composed
        // over. Skipped when something else (a later service or the host) has since installed its own.
        if (_installedBundleHook != null && FileManager.CustomGetStreamFromFile == _installedBundleHook)
        {
            FileManager.CustomGetStreamFromFile = CurrentProjectResolution?.PreviousHook;
        }
        _installedBundleHook = null;
        CurrentProjectResolution = null;

        FormsUtilities.Uninitialize();

        ElementSaveExtensions.ClearRegistrations();

        // Platform-specific teardown: XNALIKE clears RenderableRegistry/Text/Sprite state, uninits
        // the Renderer, and nulls the Game; raylib resets Text.DefaultFont. Implemented in the
        // per-platform partials (issue #3608).
        UninitializePlatform();

        if (isLastService)
        {
            // Here and not in KernSmith's teardown, because it is needed with any font creator, and after the roots are
            // cleared, because a layout can add a text again.
            TextRuntime.ForgetTextsMissingCharacters();

            GraphicalUiElement.SetPropertyOnRenderable = null!;
            GraphicalUiElement.UpdateFontFromProperties = null;
            GraphicalUiElement.SaveFormsRuntimePropertiesAction = null;
            GraphicalUiElement.UpdateFormsStateAction = null;
            GraphicalUiElement.KeepFormsPartsAction = null;
            GraphicalUiElement.PutBackFormsPartsAction = null;
            GraphicalUiElement.GetFormsPartOutsideFunc = null;
            GraphicalUiElement.PlaceFormsPartsAction = null;
            GraphicalUiElement.AddRenderableToManagers = null;
            GraphicalUiElement.RemoveRenderableFromManagers = null;

            GraphicalUiElement.CanvasWidth = 0;
            GraphicalUiElement.CanvasHeight = 0;
        }

        _windowFit?.Reset();

        // Clear each static default only if it belongs to this service, so tearing down one
        // service does not strip the defaults from another service that is still live (#6066).
        // The current default service (IGumService.Default) also owns SystemManagers.Default even when
        // it has no managers of its own, e.g. InitializeForTesting with managers assigned by hand. A
        // service that was handed its own managers does not: the host set any default it left in place.
        bool isCurrentService = _systemManagers == null && ReferenceEquals(IGumService.Default, this);
        if (isCurrentService || ReferenceEquals(SystemManagers.Default, _systemManagers))
        {
            SystemManagers.Default = null!;
        }
        if (isCurrentService || ReferenceEquals(ISystemManagers.Default, _systemManagers))
        {
            ISystemManagers.Default = null!;
        }
        // A service with a context is released by Uninitialize, which also decides what the default becomes.
        // Clearing it here would send the remaining teardown to the process-level state.
        if (_context == null && ReferenceEquals(IGumService.Default, this))
        {
            IGumService.Default = null;
        }

        // Restore the RelativeDirectory a loaded project replaced; leave it alone otherwise. Raylib never
        // points it at "Content/", so forcing that here changed how every later font resolved (#6491).
        if (_relativeDirectoryBeforeProjectLoad != null)
        {
            FileManager.RelativeDirectory = _relativeDirectoryBeforeProjectLoad;
            _relativeDirectoryBeforeProjectLoad = null;
        }

        IsInitialized = false;

        _systemManagers = null;

        // The thread's synchronization context is cleared only when it is this service's own, so one
        // service never removes another service's (or the host's) context. Dropping the field lets
        // UseSingleThreadedAsync install a fresh context after the next Initialize.
        if (_syncContext != null)
        {
            if (ReferenceEquals(System.Threading.SynchronizationContext.Current, _syncContext))
            {
                System.Threading.SynchronizationContext.SetSynchronizationContext(null);
            }
            _syncContext.Clear();
            _syncContext = null;
        }

        UnsubscribeFromLanguageChanges();

        // Only the default instance clears itself; another service's Uninitialize must not orphan it.
        if (ReferenceEquals(_default, this))
        {
            _default = null;
        }
    }

    #endregion

    #region Update

    // The reused list the platform Update(GameTime, GraphicalUiElement) overloads forward through
    // (SingleRootUpdate).
    readonly List<GraphicalUiElement> _singleRootScratch = new List<GraphicalUiElement>();

    // Reused copy of non-list roots taken by AnimateRoots, so handlers can change the caller's
    // collection mid-frame without allocating a new snapshot each frame (#5836).
    readonly List<GraphicalUiElement> _rootSnapshot;

    // Platform-agnostic front of every frame's Update, run before the platform pumps Forms input:
    // end an abandoned layout suspension, drain the sync context, process deferred actions, and tick hot
    // reload. The public Update(GameTime ...) family is platform-typed (XNA GameTime object vs double
    // seconds) and lives in the per-platform partials, which call this and AnimateRoots around their own
    // FormsUtilities.Update (issue #3608).
    private void UpdatePreamble(IEnumerable<GraphicalUiElement> roots)
    {
#if RAYLIB
        // Elsewhere SystemManagers.Activity does this; raylib's is not called.
        TextRuntime.ReleaseOversampledFontsOfUnshownTexts();
#endif
        GraphicalUiElement.EndAbandonedLayoutSuspension();
        _syncContext?.Update();
        DeferredQueue.ProcessPending();
#if !IOS && !ANDROID
        _hotReloadManager?.Update(roots);
#endif
    }

    // Platform-agnostic tail of every frame's Update: advance animation on each root, then on the popup
    // and modal roots.
    private void AnimateRoots(double difference, IEnumerable<GraphicalUiElement> roots) =>
        Gum.Forms.FormsUtilities.AnimateRoots(roots, difference, _rootSnapshot);

    #endregion

    /// <inheritdoc/>
#if RAYLIB
    // Raylib's renderer has no fingerprint yet, so every frame draws.
    public bool IsRedrawNeeded => true;
#else
    public bool IsRedrawNeeded => (_systemManagers ?? SystemManagers.Default)?.IsRedrawNeeded ?? true;
#endif

    public void Draw()
    {
        // This service's own managers, not whichever service initialized last. A service that was never
        // initialized (hosts that assign SystemManagers.Default by hand) draws the default.
        using ServiceCallScope scope = EnterServiceCall();
        SystemManagers managers = _systemManagers ?? SystemManagers.Default
            ?? throw new InvalidOperationException(
                "GumService has not been initialized. Call GumService.Initialize() first.");
        managers.Draw();
    }

    // Draw(Camera2D) is raylib-only and lives in GumService.Raylib.cs (issue #3608).

    // ---- Platform seams (implemented in GumService.XnaLike.cs / GumService.Raylib.cs / GumService.Silk.cs) ----

    // Assigns NativeTextInput on MonoGame/KNI (elided on FNA/Raylib/Silk), called from the constructor.
    partial void AssignNativeTextInput();

    // Assigns Clipboard to the MonoGameGumClipboard on XNALIKE/Raylib (elided on Silk), from the ctor.
    partial void AssignClipboard();

    // Per-platform teardown inside Uninitialize().
    partial void UninitializePlatform();

    // Applies the resolved point/linear filtering choice to the platform's renderer, from
    // ApplyProjectTextureFilter.
    static partial void ApplyTextureFilterPlatform(bool useLinearFiltering);
}

// AddToRoot/RemoveFromRoot and AddChild/RemoveChild are all instance methods on
// GraphicalUiElement (the latter pair added in GumCommon/Forms/GraphicalUiElement.Forms.cs),
// so gue.AddToRoot()/gue.AddChild(formsChild) work under just `using Gum;` — no
// Gum.Forms.Controls or legacy MonoGameGum/RaylibGum import needed, hence no collision with
// user components named Label/StackPanel/etc. Instance methods also win overload resolution
// over Gum.Forms.Controls.FrameworkElementExt.AddChild, so importing both namespaces is never
// ambiguous (CS0121). The AddChild extension in GumServiceCompat.cs remains only so older
// generated code (syntax versions 0-2) that imports the legacy namespace keeps compiling.
// See issues #3119 and #3226.

/// <summary>
/// Convenience extensions for creating runtime visuals from loaded project elements.
/// </summary>
public static class ElementSaveExtensionMethods
{
    /// <summary>
    /// Instantiates a GraphicalUiElement from the supplied ElementSave using the given
    /// SystemManagers, or <see cref="SystemManagers.Default"/> when omitted.
    /// </summary>
    public static GraphicalUiElement ToGraphicalUiElement(this ElementSave elementSave, SystemManagers? systemManagers = null)
    {
        systemManagers = systemManagers ?? SystemManagers.Default;
        return elementSave.ToGraphicalUiElement(systemManagers, addToManagers: false);
    }
}
