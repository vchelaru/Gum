#if MONOGAME || KNI || FNA
#define XNALIKE
#endif
// XNA-like arm of the partial GumService (issue #3608) — compiled for MonoGame, KNI, and FNA.
// The shared ~90% lives in GumService.cs; this file holds only the XNALIKE-divergent members
// (the Game host, Initialize(Game ...) overloads, reflection type registration, the GameTime-typed
// Update family) plus the platform seam implementations. The whole file is wrapped in #if XNALIKE
// as a safety belt so a stray glob/link where XNALIKE is not defined stays inert.
#if XNALIKE
using Gum.DataTypes;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Input;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reflection;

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

    // Follows IGumService.Default whenever it is assigned a GumService. Clearing the default does not drop an
    // initialized instance; Uninitialize clears it.
    private static void OnDefaultChanged(IGumService? service)
    {
        if (service is GumService gumService)
        {
            _default = gumService;

            // SystemManagers.Default and ISystemManagers.Default follow the default service. They stay plain
            // statics, so a host that assigns them by hand still works until the default changes.
            if (gumService._systemManagers != null)
            {
                SystemManagers.Default = gumService._systemManagers;
                ISystemManagers.Default = gumService._systemManagers;
            }
        }
    }

    #endregion

    /// <summary>
    /// The GameTime of the most recent Update call, or null before the first Update.
    /// </summary>
    public GameTime? GameTime { get; private set; }

    /// <inheritdoc/>
    float? IGumService.GameTime =>
        GameTime != null ? (float?)GameTime.TotalGameTime.TotalSeconds : null;

    void IGumService.Initialize() =>
        throw new NotSupportedException(
            "This runtime requires a Game instance. Call " +
            "GumService.Default.Initialize(Game) on the concrete GumService instead.");

    void IGumService.Initialize(string gumProjectFile) =>
        throw new NotSupportedException(
            "This runtime requires a Game instance. Call " +
            "GumService.Default.Initialize(Game, gumProjectFile) on the concrete GumService instead.");

    /// <inheritdoc/>
    ICursor? IGumService.CreateCursor()
    {
        // MonoGame/KNI/FNA bake the Game (for its GameWindow) into the cursor for mobile touch-offset.
        return Cursor.CreateForCurrentPlatform(_game);
    }

    /// <inheritdoc/>
    IInputReceiverKeyboard? IGumService.CreateKeyboard()
    {
        return Keyboard.CreateForCurrentPlatform(_game);
    }

    /// <inheritdoc/>
    void IGumService.ApplyGamePadState(Gum.Input.GamePad gamepad, int index, double time) =>
        GamePadDriver.Apply(gamepad, index, time);

    /// <inheritdoc/>
    IRenderable IGumService.CreateSpriteRenderable() => Sprite.CreateForCurrentPlatform();

    public ContentLoader? ContentLoader => LoaderManager.Self.ContentLoader as ContentLoader;

    private Game? _game;
    public Game Game
    {
        get => _game ?? throw new InvalidOperationException(
            "GumService has not been initialized. Call GumService.Initialize() first.");
        private set => _game = value;
    }

    #region Initialize

    /// <summary>
    /// Initializes Gum, optionally loading a Gum project.
    /// </summary>
    /// <remarks>
    /// Initialize runs as this service, so everything it registers and builds belongs to it. This service
    /// becomes <see cref="IGumService.Default"/> only when no default exists; a second service's Initialize
    /// leaves the existing default alone. To switch between services, assign
    /// <c>GumService.Default</c> (or <c>IGumService.Default</c>) yourself.
    /// </remarks>
    /// <param name="game">The game instance.</param>
    /// <param name="gumProjectFile">An optional project to load. If not specified, no project is loaded and Gum can be used "code only".
    /// A missing screen, component or standard file throws, unless <see cref="GraphicalUiElement.MissingFileBehavior"/> is
    /// ConsumeSilently; then the project loads and <see cref="LastLoadResult"/> lists the missing files.</param>
    /// <returns>The loaded project, or null if no project is loaded</returns>
    public GumProjectSave? Initialize(Game game, string? gumProjectFile = null)
    {
        if (game.GraphicsDevice == null)
        {
            throw new InvalidOperationException(
                "game.GraphicsDevice cannot be null. " +
                "Be sure to call Initialize in the Game's Initialize method or later " +
                "so that the Game has a valid GrahicsDevice");
        }
        return InitializeInternal(
            game, game.GraphicsDevice,
            gumProjectFile,
            defaultVisualsVersion: Gum.Forms.DefaultVisualsVersion.Newest);
    }

    public void Initialize(Game game, Gum.Forms.DefaultVisualsVersion defaultVisualsVersion)
    {
        if (game.GraphicsDevice == null)
        {
            throw new InvalidOperationException(
                "game.GraphicsDevice cannot be null. " +
                "Be sure to call Initialize in the Game's Initialize method or later " +
                "so that the Game has a valid GrahicsDevice");
        }

        InitializeInternal(game, game.GraphicsDevice, defaultVisualsVersion: defaultVisualsVersion);
    }
    public void Initialize(Game game, SystemManagers systemManagers)
    {
        InitializeInternal(game, game.GraphicsDevice, systemManagers: systemManagers);
    }

    /// <summary>
    /// Initializes Gum without a <see cref="Microsoft.Xna.Framework.Game"/> instance.
    /// <para>
    /// This overload is intended for non-interactive scenarios such as CLI tools, screenshot
    /// generation, and headless rendering pipelines where a <c>Game</c> object is not available.
    /// </para>
    /// <para>
    /// Input handling is NOT supported in this mode. This includes keyboard input, cursor/mouse
    /// input, gamepad input, non-EN-US keyboard layouts, and ALT+numeric key codes for accented
    /// characters in <c>TextBox</c> controls.
    /// </para>
    /// <para>
    /// Interactive games should use <see cref="Initialize(Microsoft.Xna.Framework.Game, string?)"/>
    /// instead, which wires up full input support.
    /// </para>
    /// </summary>
    /// <param name="graphicsDevice">The <see cref="GraphicsDevice"/> to use for rendering.</param>
    /// <param name="gumProjectFile">
    /// Optional path to a <c>.gumx</c> project file to load. Pass <c>null</c> to skip project loading.
    /// </param>
    /// <returns>The loaded <see cref="GumProjectSave"/>, or <c>null</c> if no project file was specified.</returns>
    public GumProjectSave? Initialize(GraphicsDevice graphicsDevice, string? gumProjectFile = null)
    {
        return InitializeInternal(null, graphicsDevice, gumProjectFile);
    }

    // Verbatim copy of the XNALIKE live path from the pre-split InitializeInternal: the guard and
    // SystemManagers bootstrap are shared in shape but the renderer/forms init diverges, so each
    // platform owns its InitializeInternal and hands off to the shared FinishInitialize tail.
    GumProjectSave? InitializeInternal(
        Game? game, GraphicsDevice graphicsDevice,
        string? gumProjectFile = null,
        SystemManagers? systemManagers = null,
        DefaultVisualsVersion defaultVisualsVersion = DefaultVisualsVersion.Newest)
    {
        if (IsInitialized)
        {
            throw new InvalidOperationException("Initialize has already been called once. It cannot be called again");
        }
        IsInitialized = true;

        IGumService? previousDefault = IGumService.Default;
        try
        {
            // Initialize runs as this service, so its registrations and builds land in this service. When a
            // default already exists it is put back afterward; a second Initialize never changes it. With no
            // default, this service stays the default.
            GumProjectSave? loaded = InitializeCore(game, graphicsDevice, gumProjectFile, systemManagers, defaultVisualsVersion);
            if (previousDefault != null)
            {
                IGumService.Default = previousDefault;
            }
            return loaded;
        }
        catch
        {
            // Roll back so a failed Initialize (for example a missing .gumx) leaves no live context, no
            // Game.Disposed handler and IsInitialized false, and Initialize can be called again.
            if (_context != null)
            {
                try
                {
                    Uninitialize();
                }
                catch
                {
                    // Best effort; the original exception is the one that matters.
                }
            }
            DetachGameDisposedHandler();
            IsInitialized = false;
            _game = null;

            // The default goes back to whatever it was; this service never became usable.
            if (IGumService.Default == null || ReferenceEquals(IGumService.Default, this))
            {
                IGumService.Default = previousDefault;
            }
            throw;
        }
    }

    private EventHandler<EventArgs>? _gameDisposedHandler;

    private void DetachGameDisposedHandler()
    {
        if (_game != null && _gameDisposedHandler != null)
        {
            _game.Disposed -= _gameDisposedHandler;
        }
        _gameDisposedHandler = null;
    }

    private GumProjectSave? InitializeCore(
        Game? game, GraphicsDevice graphicsDevice,
        string? gumProjectFile,
        SystemManagers? systemManagers,
        DefaultVisualsVersion defaultVisualsVersion)
    {
        _game = game;

        // Optional packages register their runtime types into the process-wide base layer, where every
        // service sees them, not into the current service's layer.
        GumContext.RegisteringShared = true;
        try
        {
            RegisterRuntimeTypesThroughReflection();
            // Optional packages that set themselves up (Gum.Shapes, Gum.Expressions) start here.
            GumServiceEvents.RaiseInitializing(this);
        }
        finally
        {
            GumContext.RegisteringShared = false;
        }

        // This service becomes the default first, so the writes Initialize makes (registrations, content
        // loader, cache) land in its own context. The first service to initialize adopts the process-wide
        // statics; later ones get their own state.
        _context = new GumContext();
        _context.ServiceTypeName = GetType().Name;
        _context.Service = this;
        _context.Register();
        IGumService.Default = this;

        // A service whose Game was disposed without Uninitialize is dead; stop counting it as live so
        // it cannot keep owning the process statics.
        if (game != null)
        {
            GumContext liveContext = _context;
            _gameDisposedHandler = (_, _) => liveContext.Release();
            game.Disposed += _gameDisposedHandler;
        }

        this.SystemManagers = systemManagers ?? new SystemManagers();
        this.SystemManagers.Context = _context;
        // A service handed its own managers leaves an existing default alone, but with no default at
        // all it adopts them: Cursor, ScrollViewer and others read SystemManagers.Default.
        if (systemManagers == null || SystemManagers.Default == null)
        {
            SystemManagers.Default = this.SystemManagers;
            ISystemManagers.Default = this.SystemManagers;
        }

        this.SystemManagers.Initialize(graphicsDevice, fullInstantiation: true);

        if (game != null && ContentLoader != null && ContentLoader.XnaContentManager == null)
        {
            ContentLoader.XnaContentManager = game.Content;
        }

        FormsUtilities.InitializeDefaults(systemManagers: this.SystemManagers,
            defaultVisualsVersion: defaultVisualsVersion);

        // Optional packages (ShadowDusk) set themselves up on the device here, before the project loads, so the
        // project's elements already use them.
        GumServiceEvents.RaiseGraphicsDeviceReady(this);

        return FinishInitialize(gumProjectFile);
    }

    // Framework/BCL assemblies never define a Gum "RegisterRuntimeType(s)" hook. Skipping them by
    // name avoids wasted scanning and, under Native AOT, avoids GetTypes()/GetMethod() throwing
    // while walking their trimmed metadata (issue #4105).
    private static readonly string[] FrameworkAssemblyNamePrefixes =
    {
        "System", "Microsoft", "mscorlib", "netstandard", "WindowsBase",
        "PresentationCore", "PresentationFramework", "Accessibility",
    };

    // Originally added so codegen-emitted user types could self-register. Module initializers
    // replaced that path for newer Gum (https://github.com/vchelaru/Gum/issues/275), but we
    // still need a reflection-based hook for two reasons:
    //   1. Older projects emit a static "RegisterRuntimeType" (singular) in the entry assembly.
    //   2. Mono/WASM (Blazor) does not fire [ModuleInitializer] until a type in the module is
    //      touched. Extension packages like Gum.Shapes.KNI expose a public static
    //      "RegisterRuntimeTypes" (plural) we can call directly to force registration before
    //      .gumx load. RegisterRuntimeTypes is idempotent (guarded), so calling it on top of an
    //      already-fired ModuleInitializer is a no-op.
    // Best-effort by design: under trimming/Native AOT the [ModuleInitializer] hooks have already
    // run, so a type this scan can no longer see was registered by other means. Every call is
    // individually guarded (see InvokeRuntimeTypeHookIfPresent), so a trimmed-away hook degrades to
    // a no-op instead of a failure.
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Scanning for optional self-registration hooks; module initializers cover the trimmed case and every call is guarded.")]
    internal void RegisterRuntimeTypesThroughReflection()
    {
        // (1) Legacy entry-assembly hook (singular method name).
        Assembly? executingAssembly = Assembly.GetEntryAssembly();
        var types = executingAssembly?.GetTypes();
        if (types != null)
        {
            foreach (Type type in types)
            {
                InvokeRuntimeTypeHookIfPresent(type, "RegisterRuntimeType");
            }
        }

        // (2) Extension-package hook (plural method name) across all loaded assemblies. This is
        // what unblocks Apos shapes on Blazor/WASM.
        InvokeHookOnAllLoadedAssemblies("RegisterRuntimeTypes");
    }

    // Mirror of the "RegisterRuntimeTypes" scan above (issue #4416), but for teardown: an optional
    // package that GumService cannot reference directly — e.g. Gum.Shapes.MonoGame/KNI, which
    // reference MonoGameGum rather than the other way around — exposes a public static parameterless
    // "UninitializeRuntimeTypes" method to reset its own static state when Uninitialize runs. A
    // package with no such hook is simply skipped (see InvokeRuntimeTypeHookIfPresent's guard).
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Scanning for optional self-uninitialize hooks; every call is guarded so a trimmed-away hook degrades to a no-op.")]
    internal void UninitializeRuntimeTypesThroughReflection()
    {
        InvokeHookOnAllLoadedAssemblies("UninitializeRuntimeTypes");
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Scanning for optional self-registration/uninitialize hooks; every call is guarded so a trimmed-away hook degrades to a no-op.")]
    private void InvokeHookOnAllLoadedAssemblies(string methodName)
    {
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (!ShouldScanAssembly(assembly))
            {
                continue;
            }

            Type[] assemblyTypes;
            try { assemblyTypes = assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { assemblyTypes = ex.Types.Where(t => t != null).ToArray()!; }
            catch { continue; }

            foreach (var type in assemblyTypes)
            {
                if (type == null)
                {
                    continue;
                }
                InvokeRuntimeTypeHookIfPresent(type, methodName);
            }
        }
    }

    internal bool ShouldScanAssembly(Assembly assembly)
    {
        if (assembly.IsDynamic)
        {
            return false;
        }

        AssemblyName assemblyName;
        // NativeAOT with InvariantGlobalization throws reading the name of an assembly that has a culture
        // (a satellite resource assembly, such as Roslyn's). Such an assembly holds no types to scan.
        try { assemblyName = assembly.GetName(); }
        catch (System.Globalization.CultureNotFoundException) { return false; }

        return !IsFrameworkAssembly(assemblyName);
    }

    internal bool IsFrameworkAssembly(AssemblyName assemblyName)
    {
        string? name = assemblyName.Name;
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        foreach (string prefix in FrameworkAssemblyNamePrefixes)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    // GetMethod itself can throw - not just Invoke - for an ambiguous overload set
    // (AmbiguousMatchException) or, under Native AOT, while walking a type's trimmed metadata
    // (TypeLoadException, issue #4105). A misbehaving or ambiguous hook shouldn't break Gum init,
    // so the whole lookup+call is guarded together rather than just the Invoke.
    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "Looks for an optional self-registration hook; a trimmed-away hook degrades to a no-op because the lookup is guarded.")]
    private void InvokeRuntimeTypeHookIfPresent(Type type, string methodName)
    {
        try
        {
            MethodInfo? method = type.GetMethod(methodName, BindingFlags.Static | BindingFlags.Public);
            if (method != null && method.GetParameters().Length == 0)
            {
                method.Invoke(null, null);
            }
        }
        catch
        {
            // a misbehaving or ambiguous extension shouldn't break Gum init
        }
    }

    #endregion

    private (int width, int height) GetWindowSize()
    {
        // The viewport, not the back buffer: the renderer draws into the viewport, which a viewport adapter
        // (letterbox/pillarbox) or split screen makes smaller and offset. Both are physical pixels.
        Viewport viewport = Game.GraphicsDevice.Viewport;
        return (viewport.Width, viewport.Height);
    }

    // MonoGame/KNI ship the OS-provided *modal* text-entry dialog (the iOS soft-keyboard popup /
    // console prompt), wrapping XNA's KeyboardInput.Show. raylib, FNA, and Sokol are desktop-only
    // (or don't ship the API), so they deliberately leave NativeTextInput null and rely on inline
    // typing via each Keyboard's GetStringTyped instead — this is not an unfinished port (issue
    // #3432). The seam is elided where no platform implements it (FNA/Raylib), leaving the property
    // null exactly as before.
#if MONOGAME || KNI
    partial void AssignNativeTextInput()
    {
        if (OperatingSystem.IsBrowser())
        {
            InlineTextInput textInput = BrowserTextField.CreateTextInput();
            NativeTextInput = textInput;
            BrowserInputEvents.Default.Attach(new BrowserTextTap(textInput));
        }
        else
        {
            NativeTextInput = new MonoGameNativeTextInput();
        }
    }
#endif

    partial void AssignClipboard()
    {
        Clipboard = new global::Gum.Clipboard.MonoGameGumClipboard();
    }

    static partial void ApplyTextureFilterPlatform(bool useLinearFiltering)
    {
        TextureFilter filter = useLinearFiltering ? TextureFilter.Linear : TextureFilter.Point;

        // A service that is not the first keeps its filter on its own renderer, so it never changes what the
        // first one draws with.
        if (GumContext.Own?.Service is GumService service)
        {
            service.SystemManagers.Renderer.TextureFilterOverride = filter;
        }
        else
        {
            Renderer.TextureFilter = filter;
        }
    }

    // Extracts textures the serializer captured but could not resolve to a file path -- embedded or
    // runtime-generated Texture2Ds (notably the Forms default visuals' shared UISpriteSheet) whose Name is
    // unset, so the snapshot has valid texture coordinates but no file to slice. Saves each unique texture
    // to a PNG next to the project and writes the relative path into its placeholder SourceFile variable so
    // the slices render in the tool. The actual Texture2D.SaveAsPng is XNALIKE-only; other backends pass
    // GumSnapshotExporter a null seam instead of this method, leaving those textures unresolved (the same
    // as before this existed).
    private static void ExtractUnresolvedTextures(IRuntimeSnapshotSerializer serializer, string snapshotDirectory)
    {
        if (serializer.UnresolvedTextureReferences.Count == 0)
        {
            return;
        }

        Directory.CreateDirectory(snapshotDirectory);

        GumSnapshotExporter.FillUnresolvedTextureSourceFiles(serializer.UnresolvedTextureReferences, (texture, relativePath) =>
        {
            if (texture is not Texture2D texture2D)
            {
                return false;
            }
            try
            {
                using FileStream stream = File.Create(Path.Combine(snapshotDirectory, relativePath));
                texture2D.SaveAsPng(stream, texture2D.Width, texture2D.Height);
                return true;
            }
            catch (Exception e)
            {
                System.Diagnostics.Debug.WriteLine($"Snapshot: failed to save embedded texture: {e.Message}");
                return false;
            }
        });
    }

    partial void UninitializePlatform()
    {
        // RenderableRegistry holds static per-capability factories. Clearing here
        // mirrors how Uninitialize treats the other extension points
        // (ElementSaveExtensions.ClearRegistrations, Text.Customizations.Clear,
        // FrameworkElement.DefaultFormsTemplates.Clear, etc.) so a subsequent
        // Initialize starts from a known empty state. Optional packages are
        // expected to expose a static RegisterRuntimeTypes method — Initialize's
        // reflection scan re-invokes it each cycle, so their registrations come
        // back. Packages that register only via [ModuleInitializer] won't, by
        // design — that's a known load-order contract gap tracked in issue #2761.
        // Process-wide state shared by every service is reset only when the last service leaves.
        bool isLastService = !GumContext.HasLiveContextOtherThan(_context);

        if (isLastService)
        {
            RenderableRegistry.Reset();
            BrowserInputEvents.Default.Detach();

            // Issue #4416 — reset optional packages' own static state (e.g. ShapeRenderer.Self for
            // Gum.Shapes.MonoGame/KNI) via the same reflection hook RegisterRuntimeTypesThroughReflection
            // uses in the opposite direction.
            UninitializeRuntimeTypesThroughReflection();

            Text.Customizations.Clear();
            Text.ContextCustomizations.Clear();

            // Fixed built-ins on the shared graphics device, not project data, so every service uses the
            // same ones until the last leaves.
            Text.DefaultBitmapFont = null;
            Text.DefaultFont = null;

            if (Sprite.InvalidTexture != null)
            {
                Sprite.InvalidTexture.Dispose();
                Sprite.InvalidTexture = null;
            }
        }

        if (_systemManagers != null)
        {
            _systemManagers.Renderer.Uninitialize();
        }

        // Declared non-null but null! until Initialize sets it; teardown restores that state.
        Gum.Forms.DefaultVisuals.V3.Styling.ActiveStyle = null!;

        DetachGameDisposedHandler();

        // The clock restarts with the next Initialize, so its first Update advances by zero.
        GameTime = null;

        // Folded from the end of the pre-split Uninitialize (was a trailing #if XNALIKE _game = null).
        // Nothing between this seam's call site and that point reads _game, so the move is inert.
        _game = null;
    }

    #region Update

    [Obsolete("Use the version that does not take a Game")]
    public void Update(Game game, GameTime gameTime, FrameworkElement root) => Update(gameTime, root.Visual);
    [Obsolete("Use the version that does not take a Game")]
    public void Update(Game game, GameTime gameTime) => Update(gameTime);
    [Obsolete("Use the version which does not take a Game")]
    public void Update(Game game, GameTime gameTime, GraphicalUiElement root) => Update(gameTime, root);
    [Obsolete("Use the version of this method which does not take a Game")]
    public void Update(Game game, GameTime gameTime, IEnumerable<GraphicalUiElement> roots) => Update(gameTime, roots);

    /// <summary>
    /// Performs every-frame updates including updating root sizes to fill the entire screen,
    /// cursor update, keyboard update, gamepad updates, and raising events on all controls.
    /// </summary>
    /// <param name="gameTime">The GameTime obtained from the Game class in the Update call.</param>
    public void Update(GameTime gameTime)
    {
        using ServiceCallScope scope = EnterServiceCall();

        // The fit runs before Root is sized so Root follows a canvas the fit just changed.
        PollWindowSizeAndApplyFit();

        Gum.Forms.FormsUtilities.SetDimensionsToCanvas(this.Root);

        SingleRootUpdate.Run(_singleRootScratch, this.Root, (service: this, gameTime),
            static (state, roots) => state.service.UpdateRoots(state.gameTime, roots));
    }

    /// <inheritdoc/>
    void IGumService.Update(double totalSeconds)
    {
        // The elapsed time is the gap since the previous Update, so animations advance as they do for a
        // real GameTime. The first call has no previous Update, so it advances by zero.
        FrameClock.ToTimeSpans(totalSeconds, GameTime?.TotalGameTime, out TimeSpan total, out TimeSpan elapsed);
        Update(new GameTime(total, elapsed));
    }

    public void Update(GameTime totalGameTime, GraphicalUiElement root) =>
        SingleRootUpdate.Run(_singleRootScratch, root, (service: this, totalGameTime),
            static (state, roots) => state.service.Update(state.totalGameTime, roots));

    public void Update(GameTime gameTime, IEnumerable<GraphicalUiElement> roots)
    {
        using ServiceCallScope scope = EnterServiceCall();

        // Every overload refits on a window size change, not only Update(GameTime) (#9400).
        PollWindowSizeAndApplyFit();

        UpdateRoots(gameTime, roots);
    }

    // The per-frame work for explicit roots, after the window fit has been polled.
    private void UpdateRoots(GameTime gameTime, IEnumerable<GraphicalUiElement> roots)
    {
        // Handlers and events fired below see this service as the default; the previous default comes back
        // when Update returns, so a handler that assigns the default has that undone.
        using ServiceCallScope scope = EnterServiceCall();

        var difference = gameTime.ElapsedGameTime.TotalSeconds;

        UpdatePreamble(roots);

        GameTime = gameTime;

        FormsUtilities.Update(_game, gameTime, roots);

        // SystemManagers.Activity (as of Sept 13, 2025) only
        // performs Sprite animation internally. This is not a
        // critical system, but unit tests cannot initialize a SystemManagers
        // because these require a graphics device. Therefore, we can tolerate
        // a null SystemManagers to simplify unit tests.
        _systemManagers?.Activity(gameTime.TotalGameTime.TotalSeconds);

        AnimateRoots(difference, roots);
    }

    #endregion

    // Hot reload's ReplaceCachedImage: loads the changed file through the content loader (so it gets the
    // load-time fix-up) and writes its pixels into the cached texture, which stays the same instance.
    internal static CachedImageReplacement ReplaceCachedTexture(string path)
    {
        if (!LoaderManager.Self.TryLoadBesideCache<Texture2D>(path, (entry, loaded) => ReferenceEquals(entry, loaded),
            out IDisposable? cachedEntry, out IDisposable? freshEntry))
        {
            return CachedImageReplacement.NotReplaced;
        }

        using (freshEntry)
        {
            Texture2D cached = (Texture2D)cachedEntry!;
            Texture2D fresh = (Texture2D)freshEntry!;
            if (cached.Width != fresh.Width || cached.Height != fresh.Height)
            {
                return CachedImageReplacement.SizeChanged;
            }
            if (cached.Format != SurfaceFormat.Color || fresh.Format != SurfaceFormat.Color || cached.LevelCount != 1)
            {
                return CachedImageReplacement.NotReplaced;
            }

            Color[] pixels = new Color[fresh.Width * fresh.Height];
            fresh.GetData(pixels);
            cached.SetData(pixels);
            return CachedImageReplacement.Replaced;
        }
    }
}
#endif
