// Raylib arm of the partial GumService (issue #3608). The shared ~90% lives in MonoGameGum's
// GumService.cs (file-linked into RaylibGum.csproj); this file holds only the RAYLIB-divergent
// members (Initialize signature, renderer/forms bootstrap, GameTime-typed Update family,
// texture-filter/teardown seams) plus Draw(Camera2D). It lives in the RaylibGum project so
// raylib-only code sits with the raylib runtime rather than under MonoGameGum. The #if RAYLIB
// wrap is belt-and-suspenders: only RaylibGum compiles this file, and RAYLIB is always defined there.
#if RAYLIB
using Gum.DataTypes;
using Gum.Forms;
using Gum.GueDeriving;
using Gum.Input;
using Gum.Renderables;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using Raylib_cs;
using RaylibGum.Renderables;
using System;
using System.Collections.Generic;
using GameTime = double;

namespace Gum;

public partial class GumService
{
    #region Default

    /// <summary>
    /// Gets or sets the current GumService, the typed view of <see cref="IGumService.Default"/>.
    /// </summary>
    /// <remarks>Lazily creates a GumService when no current service exists. Assigning any GumService also
    /// assigns <see cref="IGumService.Default"/>.</remarks>
    public static GumService Default
    {
        get => _default ??= (IGumService.Default as GumService) ?? new GumService();
        set => IGumService.Default = value;
    }

    // Follows IGumService.Default whenever it is assigned a GumService (see the XNA-like partial).
    private static void OnDefaultChanged(IGumService? service)
    {
        if (service is GumService gumService)
        {
            _default = gumService;
        }
    }

    #endregion

    /// <summary>
    /// The GameTime of the most recent Update call.
    /// </summary>
    public GameTime GameTime { get; private set; }

    /// <inheritdoc/>
    float? IGumService.GameTime =>
        // On Raylib, GameTime is aliased to double and starts at 0; treat the pre-Update
        // state as null by also returning null when nothing has run Update yet.
        _previousTotal.HasValue ? (float?)GameTime : null;

    // The clock of the most recent Update, or null before the first one since Initialize. It is the baseline
    // for the next frame's elapsed time, so the first Update after every Initialize advances by zero.
    private TimeSpan? _previousTotal;

    void IGumService.Initialize() => Initialize(DefaultVisualsVersion.Newest);

    void IGumService.Initialize(string gumProjectFile) => Initialize(gumProjectFile);

    /// <inheritdoc/>
    ICursor? IGumService.CreateCursor() => Cursor.CreateForCurrentPlatform();

    /// <inheritdoc/>
    IInputReceiverKeyboard? IGumService.CreateKeyboard() => Keyboard.CreateForCurrentPlatform();

    /// <inheritdoc/>
    void IGumService.ApplyGamePadState(Gum.Input.GamePad gamepad, int index, double time) =>
        GamePadDriver.Apply(gamepad, index, time);

    /// <inheritdoc/>
    IRenderable IGumService.CreateSpriteRenderable() => Sprite.CreateForCurrentPlatform();

    public ContentLoader? ContentLoader => LoaderManager.Self.ContentLoader as ContentLoader;

    /// <summary>
    /// Initializes Gum, optionally loading a Gum project.
    /// </summary>
    /// <param name="gumProjectFile">An optional project to load. If not specified, no project is loaded and Gum can be used "code only".
    /// A missing screen, component or standard file throws, unless <see cref="GraphicalUiElement.MissingFileBehavior"/> is
    /// ConsumeSilently; then the project loads and <see cref="LastLoadResult"/> lists the missing files.</param>
    /// <returns>The loaded project, or null if no project is loaded</returns>
    public GumProjectSave Initialize(string gumProjectFile)
    {
        return InitializeInternal(
            gumProjectFile,
            defaultVisualsVersion: DefaultVisualsVersion.Newest)!;
    }

    public void Initialize(DefaultVisualsVersion defaultVisualsVersion = DefaultVisualsVersion.Newest)
    {
        InitializeInternal(
            gumProjectFile: null,
            systemManagers: SystemManagers.Default,
            defaultVisualsVersion: defaultVisualsVersion);
    }

    // Verbatim copy of the RAYLIB live path from the pre-split InitializeInternal: the guard and
    // SystemManagers bootstrap are shared in shape but the renderer/forms init diverges, so each
    // platform owns its InitializeInternal and hands off to the shared FinishInitialize tail.
    GumProjectSave? InitializeInternal(
        string? gumProjectFile = null,
        SystemManagers? systemManagers = null,
        DefaultVisualsVersion defaultVisualsVersion = DefaultVisualsVersion.Newest)
    {
        if (IsInitialized)
        {
            throw new InvalidOperationException("Initialize has already been called once. It cannot be called again");
        }
        IsInitialized = true;

        try
        {
            // Optional packages that set themselves up (Gum.Expressions) start here.
            GumServiceEvents.RaiseInitializing(this);
            this.SystemManagers = systemManagers ?? new SystemManagers();
            // A service handed its own managers leaves an existing default alone, but with no default at
            // all it adopts them: Cursor, ScrollViewer and others read SystemManagers.Default.
            if (systemManagers == null || SystemManagers.Default == null)
            {
                SystemManagers.Default = this.SystemManagers;
                ISystemManagers.Default = this.SystemManagers;
            }

            IGumService.Default = this;

            // SystemManagers.Initialize must come first because it assigns the
            // GraphicalUiElement.AddRenderableToManagers delegate. InitializeDefaults
            // creates PopupRoot/ModalRoot and calls AddToManagers on them — that call
            // silently no-ops if the delegate is still null, so the roots would never
            // be added to MainLayer.Renderables and would not draw.
            this.SystemManagers.Initialize();

            // Like XNA's SystemManagers.Initialize, size the canvas from the window, unless the game already did.
            if (GraphicalUiElement.CanvasWidth <= 0 && GraphicalUiElement.CanvasHeight <= 0 && Raylib.IsWindowReady())
            {
                (GraphicalUiElement.CanvasWidth, GraphicalUiElement.CanvasHeight) = GetWindowSize();
            }

            FormsUtilities.InitializeDefaults(systemManagers: this.SystemManagers,
                defaultVisualsVersion: defaultVisualsVersion);

            // Optional packages (KernSmith) set themselves up here, before the project loads, so its text uses them.
            GumServiceEvents.RaiseGraphicsDeviceReady(this);

            return FinishInitialize(gumProjectFile);
        }
        catch
        {
            RollBackFailedInitialize();
            throw;
        }
    }

    private (int width, int height) GetWindowSize()
    {
        // GetRenderWidth/Height (physical framebuffer pixels) rather than GetScreenWidth/Height
        // (logical/DPI-unaware size) to match XNALIKE's physical-pixel convention (#3572).
        return (Raylib.GetRenderWidth(), Raylib.GetRenderHeight());
    }

    static partial void ApplyTextureFilterPlatform(bool useLinearFiltering)
    {
        // raylib has no global sampler state; the filter is a per-texture property applied at load
        // time, so ContentLoader reads this when creating sprite textures (see ContentLoader.cs).
        ContentLoader.DefaultTextureFilter = useLinearFiltering
            ? Raylib_cs.TextureFilter.Bilinear
            : Raylib_cs.TextureFilter.Point;
    }

    partial void UninitializePlatform()
    {
        // Raylib's Text has no Customizations/ContextCustomizations/DefaultBitmapFont
        // equivalents to the XNALIKE Text - only DefaultFont. default(Font) has
        // BaseSize == 0, the constructor's documented uninitialized-Font sentinel (#3557).
        Text.DefaultFont = default;

        // The clock restarts with the next Initialize, so its first Update advances by zero.
        _previousTotal = null;
        GameTime = 0;
    }

    partial void AssignClipboard()
    {
        Clipboard = new global::Gum.Clipboard.MonoGameGumClipboard();
    }

    #region Update

    /// <summary>
    /// Performs every-frame updates including updating root sizes to fill the entire screen,
    /// cursor update, keyboard update, gamepad updates, and raising events on all controls.
    /// </summary>
    /// <param name="gameTime">The total number of seconds passed since the game has started.</param>
    public void Update(GameTime gameTime)
    {
        // The fit runs before Root is sized so Root follows a canvas the fit just changed.
        PollWindowSizeAndApplyFit();

        Gum.Forms.FormsUtilities.SetDimensionsToCanvas(this.Root);

        SingleRootUpdate.Run(_singleRootScratch, this.Root, (service: this, gameTime),
            static (state, roots) => state.service.UpdateRoots(state.gameTime, roots));
    }

    public void Update(GameTime totalGameTime, GraphicalUiElement root) =>
        SingleRootUpdate.Run(_singleRootScratch, root, (service: this, totalGameTime),
            static (state, roots) => state.service.Update(state.totalGameTime, roots));

    public void Update(GameTime gameTime, IEnumerable<GraphicalUiElement> roots)
    {
        // Every overload refits on a window size change, not only Update(GameTime) (#9400).
        PollWindowSizeAndApplyFit();

        UpdateRoots(gameTime, roots);
    }

    // The per-frame work for explicit roots, after the window fit has been polled.
    private void UpdateRoots(GameTime gameTime, IEnumerable<GraphicalUiElement> roots)
    {
        // The elapsed time is the gap since the previous Update, and the first Update after Initialize has
        // no previous one, so it advances by zero. A clock that is not a finite number is a zero-length frame.
        FrameClock.ToTimeSpans(gameTime, _previousTotal, out TimeSpan total, out TimeSpan elapsed);
        double totalSeconds = total.TotalSeconds;

        UpdatePreamble(roots);

        GameTime = totalSeconds;
        _previousTotal = total;

        FormsUtilities.Update(totalSeconds, roots);

        AnimateRoots(elapsed.TotalSeconds, roots);
    }

    #endregion

    /// <summary>
    /// Draws Gum's UI under the supplied raylib <see cref="Camera2D"/>. Copies the
    /// camera's <c>Target</c> and <c>Zoom</c> onto Gum's internal camera before drawing,
    /// so the UI renders with the same transform other content drawn under that
    /// <c>Camera2D</c> uses. This overwrites any previously-configured
    /// <c>SystemManagers.Default.Renderer.Camera.X/Y/Zoom</c> for the frame.
    ///
    /// Note: <c>Camera2D.Offset</c> and <c>Camera2D.Rotation</c> are intentionally NOT
    /// copied. Gum's render path derives offset from <see cref="CameraCenterOnScreen"/>
    /// on the camera; set that separately if you need non-center placement. Rotation is
    /// not modeled by Gum's camera and is ignored.
    ///
    /// A MonoGame/XNA <c>Draw(Matrix)</c> equivalent is not yet exposed — that path
    /// needs cross-platform validation work (see issue #2846 discussion). The underlying
    /// <c>Camera.SetFromMatrix</c> primitive exists and is unit-tested for when we add it.
    /// </summary>
    public void Draw(Camera2D camera)
    {
        Camera renderCamera = SystemManagers.Default.Renderer.Camera;
        renderCamera.X = camera.Target.X;
        renderCamera.Y = camera.Target.Y;
        renderCamera.Zoom = camera.Zoom;
        Draw();
    }

    // Hot reload's ReplaceCachedImage: loads the changed file through the content loader (so it gets the
    // load-time handling) and writes its pixels into the cached texture, which keeps its GPU id.
    internal static unsafe CachedImageReplacement ReplaceCachedTexture(string path)
    {
        if (!LoaderManager.Self.TryLoadBesideCache<Texture2D>(path,
            (entry, loaded) => entry is ManagedTexture managed && managed.Texture.Id == loaded.Id,
            out IDisposable? cachedEntry, out IDisposable? freshEntry))
        {
            return CachedImageReplacement.NotReplaced;
        }

        using (freshEntry)
        {
            Texture2D cached = ((ManagedTexture)cachedEntry!).Texture;
            Texture2D fresh = ((ManagedTexture)freshEntry!).Texture;
            if (cached.Width != fresh.Width || cached.Height != fresh.Height)
            {
                return CachedImageReplacement.SizeChanged;
            }
            if (cached.Format != fresh.Format || cached.Mipmaps != 1)
            {
                return CachedImageReplacement.NotReplaced;
            }

            Image image = Raylib.LoadImageFromTexture(fresh);
            try
            {
                Raylib.UpdateTexture(cached, image.Data);
            }
            finally
            {
                Raylib.UnloadImage(image);
            }
            return CachedImageReplacement.Replaced;
        }
    }
}
#endif
