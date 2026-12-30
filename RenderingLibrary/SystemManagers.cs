using System;
using System.Collections.Generic;
using RenderingLibrary.Graphics;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Math.Geometry;
using Microsoft.Xna.Framework;
using RenderingLibrary.Content;
using ToolsUtilities;
using System.Text;
using System.Net;
using System.Xml.Linq;

#if WEB
using nkast.Wasm.XHR;
using static System.Runtime.InteropServices.JavaScript.JSType;
#endif



#if USE_GUMCOMMON
// Resolve runtime types via MonoGameGum.GueDeriving on both FRB and non-FRB builds so
// RegisterComponentRuntimeInstantiations constructs the obsolete-shim subclasses
// (e.g. MonoGameGum.GueDeriving.TextRuntime) rather than the new base types. Generated
// user component code still casts instances to the shim namespace
// (`... as global::MonoGameGum.GueDeriving.TextRuntime`) during the deprecation window;
// constructing the base would null those casts and NRE the user's generated partials.
// Drop the using once the MonoGameGum.GueDeriving shims are removed.
using MonoGameGum.GueDeriving;
using Gum.Managers;
using GumRuntime;

using Gum.Renderables;
using Gum.Wireframe;
using Gum.Localization;
#endif

namespace RenderingLibrary;

public partial class SystemManagers : ISystemManagers
{
    int mPrimaryThreadId;
#if !RAYLIB
    // Feeds Renderer.NotifyHostFrameAdvanced() below, which doesn't exist on raylib's own Renderer.
    // Mirrored as dead code in raylib's SystemManagers.cs so the two files stay line-for-line
    // comparable; porting this to raylib is tracked separately (#4598).
    private double _lastActivityTime = double.NaN;
#endif

    static bool IsMobile =>
        System.OperatingSystem.IsAndroid() ||
            System.OperatingSystem.IsIOS();

    /// <summary>
    /// The SystemManagers created by Gum initialization (e.g. GumService.Initialize). Not usable before that.
    /// </summary>
    public static SystemManagers Default
    {
        get;
        set;
    } = null!;


    /// <summary>
    /// The Renderer used by this SystemManagers. This is created automatically when
    /// calling Initialize, and this should only be set in unit tests.
    /// </summary>
    public Renderer Renderer
    {
        get;
        set;
    } = null!;

    IRenderer ISystemManagers.Renderer => Renderer;

    /// <summary>
    /// The context of the <c>GumService</c> these managers belong to, set when the service creates or
    /// adopts them. Null for managers created on their own (the Gum tool, unit tests).
    /// </summary>
    internal global::Gum.GumContext? Context { get; set; }

    // Explicit for the same reason as GumService: see IGumService.Context.
    global::Gum.GumContext? ISystemManagers.Context => Context;

    // Draw on demand (#9119): the fingerprint of what the last full Draw() showed, and the one the last
    // IsRedrawNeeded read computed. Once a game has read IsRedrawNeeded, a Draw() with no read before it (a game
    // that draws for its own reasons and skips the read) computes the fingerprint itself.
    private bool _isRedrawTracked;
    private ulong _drawnFingerprint;
    private bool _hasDrawnFingerprint;
    private ulong _readFingerprint;
    private bool _hasReadFingerprint;

    /// <summary>
    /// Whether what the next full <see cref="Draw()"/> would show differs from what the last one showed (#9119).
    /// Each read fingerprints the draw list the renderer would build (visible, not culled renderables and the values
    /// they draw with), so a change to anything hidden or culled never asks for a redraw. GumService.IsRedrawNeeded
    /// reads it.
    /// </summary>
    internal bool IsRedrawNeeded
    {
        get
        {
            _readFingerprint = Renderer.ComputeRedrawFingerprint();
            _hasReadFingerprint = true;
            _isRedrawTracked = true;
            return !_hasDrawnFingerprint || _drawnFingerprint != _readFingerprint;
        }
    }

    /// <summary>
    /// Makes <see cref="IsRedrawNeeded"/> true until the next full <see cref="Draw()"/>, for a change the fingerprint
    /// cannot see, such as new pixels written into a texture already on screen.
    /// </summary>
    internal void RequestRedraw() => _hasDrawnFingerprint = false;

#if !RAYLIB
    // The managers below are created in Initialize.
    public SpriteManager SpriteManager
    {
        get;
        private set;
    } = null!;

    public ShapeManager ShapeManager
    {
        get;
        // setter public for testing
        set;
    } = null!;

    public TextManager TextManager
    {
        get;
        // setter public or testing
        set;
    } = null!;
#endif

    public string? Name
    {
        get;
        set;
    }

    public bool IsCurrentThreadPrimary
    {
        get
        {
            int threadId = System.Threading.Thread.CurrentThread.ManagedThreadId;
            return threadId == mPrimaryThreadId;
        }
    }

    /// <summary>
    /// The font scale value. This can be used to scale all fonts globally,
    /// generally in response to a font scaling value like the Android font scale setting.
    /// </summary>
#if USE_GUMCOMMON
    public static float GlobalFontScale
    {
        get => GraphicalUiElement.GlobalFontScale;
        set => GraphicalUiElement.GlobalFontScale = value;
    }
#else
    public static float GlobalFontScale { get; set; } = 1.0f;
#endif
    public bool EnableTouchEvents { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }

    public static Dictionary<string, byte[]> StreamByteDictionary { get; private set; } = new Dictionary<string, byte[]>();

    public static string AssemblyPrefix =>
#if KNI
        "KniGum";
#elif FNA
        "FnaGum";
#elif RAYLIB
        "RaylibGum.Content";
#else
        "MonoGameGum.Content";
#endif


    /// <summary>
    /// Creates the renderer and managers for <paramref name="graphicsDevice"/>. With
    /// <paramref name="fullInstantiation"/>, also wires the Gum runtime: content loading, property
    /// assignment, default fonts and the standard runtime types.
    /// </summary>
#if USE_GUMCOMMON
    /// <remarks>
    /// The first call in the process registers the standard runtime types (<c>TextRuntime</c>,
    /// <c>ContainerRuntime</c> and the rest) with <see cref="GumRuntime.ElementSaveExtensions"/>. A repeat
    /// call registers only the standard types missing from the registry and never overrides a host
    /// registration, so a <c>RegisterGueInstantiation("Text", ...)</c> for a custom <c>TextRuntime</c>
    /// subclass survives it. To return to the stock runtimes, call
    /// <see cref="GumRuntime.ElementSaveExtensions.Reset"/> and then Initialize.
    /// </remarks>
#endif
    public void Initialize(GraphicsDevice graphicsDevice, bool fullInstantiation = false)
    {
        // Install a default TitleContainer-based hook on platforms where files
        // ship inside the app package, but only if the caller hasn't already
        // provided their own hook (e.g. loading Gum assets from a zip). See #2522.
        var needsDefaultTitleContainerHook =
            (System.OperatingSystem.IsAndroid() ||
             System.OperatingSystem.IsIOS() ||
             System.OperatingSystem.IsBrowser())
            && FileManager.CustomGetStreamFromFile == null;

        if(needsDefaultTitleContainerHook)
        {
            FileManager.CustomGetStreamFromFile = (fileName) =>
            {
                if(FileManager.IsRelative(fileName) == false)
                {
                    fileName = FileManager.MakeRelative(fileName, FileManager.ExeLocation, preserveCase:true);
                }


#if WEB
                if(fileName.StartsWith("./"))
                {
                   fileName = fileName.Substring(2);
                }
#endif

                if(StreamByteDictionary.ContainsKey(fileName))
                {
                    var bytes = StreamByteDictionary[fileName];
                    return new System.IO.MemoryStream(bytes);
                }

#if WEB



                XMLHttpRequest request = new XMLHttpRequest();

                var suffix = string.Empty;
#if DEBUG
                suffix = "?token=" + DateTime.Now.Ticks;
#endif

                request.Open("GET", fileName + suffix, false);
                request.OverrideMimeType("text/plain; charset=x-user-defined");
                request.Send();

                if (request.Status == 200)
                {
                    string responseText = request.ResponseText;

                    var bytes =
                        System.Text.Encoding.UTF8.GetBytes(responseText);
                    return new MemoryStream(bytes);

                    //byte[] buffer = new byte[responseText.Length];
                    //for (int i = 0; i < responseText.Length; i++)
                    //    buffer[i] = (byte)(responseText[i] & 0xff);

                    //Stream ms = new MemoryStream(buffer);

                    //return ms;
                }
                else
                {
                    throw new IOException("HTTP request failed. Status:" + request.Status);
                }


#else

                if(IsMobile && fileName.StartsWith ("./"))
                {
                    fileName = fileName.Substring(2);
                }

                var stream = TitleContainer.OpenStream(fileName);
                return stream;
#endif
            };
        }

        mPrimaryThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId;

        // Recreated on every Initialize() call (e.g. graphics-device-loss recovery). raylib has no
        // such concept and instead creates its Renderer once in its constructor, never recreating it
        // here - not unified for now; revisit only if raylib ever needs to re-run Initialize() on an
        // existing instance (#4577).
        Renderer = new Renderer();
        Renderer.Initialize(graphicsDevice, this);

        SpriteManager = new SpriteManager();

        ShapeManager = new ShapeManager();

        TextManager = new TextManager();


        SpriteManager.Managers = this;
        ShapeManager.Managers = this;
        TextManager.Managers = this;

#if USE_GUMCOMMON
        //Initialized GraphicalUiElement.CanvasWidth and CanvasHeight
        //from the current GraphicsDevice viewport even when
        //SystemManagers is not fully instantiated,
        //ensuring component previews receive valid dimensions for render targets
        if(graphicsDevice != null)
        {
            GraphicalUiElement.CanvasWidth = graphicsDevice.Viewport.Width;
            GraphicalUiElement.CanvasHeight = graphicsDevice.Viewport.Height;
        }
#endif
        if(fullInstantiation)
        {
#if USE_GUMCOMMON
            LoaderManager.Self.ContentLoader = new ContentLoader();

            // The default font's pages are baked into the V3 sprite sheet (#8793), so text and V3 frames draw
            // from one texture. Loaded fresh here and cached, so Styling's get-or-load gets this instance.
            Texture2D? uiSpriteSheet = LoadEmbeddedTexture2d("UISpriteSheet.png");

            // Load the default font, and then the bold, italic, and italic_bold options for bbcode
            var loadedFont = LoadEmbeddedDefaultFont(uiSpriteSheet, isItalic: false, isBold: false);
            Text.DefaultBitmapFont = loadedFont;
            Renderer.InternalShapesTexture = loadedFont.Texture!; // the embedded font always has its page

            LoadEmbeddedDefaultFont(uiSpriteSheet, isItalic: false, isBold: true);
            LoadEmbeddedDefaultFont(uiSpriteSheet, isItalic: true, isBold: false);
            LoadEmbeddedDefaultFont(uiSpriteSheet, isItalic: true, isBold: true);

            //GraphicalUiElement.CanvasWidth = graphicsDevice.Viewport.Width;
            //GraphicalUiElement.CanvasHeight = graphicsDevice.Viewport.Height;
            GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
            ElementSaveExtensions.ReportPropertyAssignmentError = CustomSetPropertyOnRenderable.RaisePropertyAssignmentError;
            GraphicalUiElement.ApplyCachedTextureFromPixelData = PixelDataTextureApplier.ApplyCached;
            GraphicalUiElement.ApplyPooledTextureFromPixelData = PixelDataTextureApplier.ApplyPooled;
            CustomSetPropertyOnRenderable.LocalizationService ??= new LocalizationService();
            GraphicalUiElement.UpdateFontFromProperties = CustomSetPropertyOnRenderable.UpdateToFontValues;
            GraphicalUiElement.ThrowExceptionsForMissingFiles = CustomSetPropertyOnRenderable.ThrowExceptionsForMissingFiles;

            GraphicalUiElement.AddRenderableToManagers = CustomSetPropertyOnRenderable.AddRenderableToManagers;
            GraphicalUiElement.RemoveRenderableFromManagers = CustomSetPropertyOnRenderable.RemoveRenderableFromManagers;

#if !RAYLIB
            // Currently has no reader (SpriteRenderer.cs's check is commented out) - kept live here
            // for parity with the flag's original intent, but not ported to raylib, whose Renderer has
            // no equivalent member. Mirrored as dead code in raylib's SystemManagers.cs so the two
            // files stay line-for-line comparable (#4577).
            Renderer.ApplyCameraZoomOnWorldTranslation = true;
#endif

            Renderer.Camera.CameraCenterOnScreen = CameraCenterOnScreen.TopLeft;

            ElementSaveExtensions.CustomCreateGraphicalComponentFunc = RenderableCreator.HandleCreateGraphicalComponent;

            StandardElementsManager.Self.Initialize();

#if !RAYLIB
            // raylib's Text class has no equivalent member - mirrored as dead code in raylib's
            // SystemManagers.cs so the two files stay line-for-line comparable (#4577).
            Text.RenderBoundaryDefault = false;
#endif

#if !RAYLIB
            // raylib apps commonly use their own resources folder; defaulting this here would be an
            // unwarranted assumption for raylib, so this stays XNA/KNI/FNA-only. Mirrored as dead code
            // in raylib's SystemManagers.cs so the two files stay line-for-line comparable (#4577).
            ToolsUtilities.FileManager.RelativeDirectory = "Content/";
#endif

            RegisterComponentRuntimeInstantiations(overwrite: false);

            GraphicalUiElement.ApplyRuntimeMissingFileBehaviorDefault();

#endif
        }
    }

    // The embedded default font (Font18Arial*) is rendered from Liberation Sans (#5434), so it is also cached under the
    // name a Text asking for "Liberation Sans" at 18 looks up: that text resolves with no font creator, and "Arial" still does.
    private BitmapFont LoadEmbeddedDefaultFont(Texture2D? uiSpriteSheet, bool isItalic, bool isBold)
    {
        string arialName = System.IO.Path.GetFileNameWithoutExtension(
            global::RenderingLibrary.Graphics.Fonts.BmfcSave.GetFontCacheFileNameFor(18, "Arial", 0, useFontSmoothing: true, isItalic: isItalic, isBold: isBold));
        BitmapFont font = LoadEmbeddedFont(arialName, uiSpriteSheet);
        font.EmbeddedSource = new global::RenderingLibrary.Graphics.Fonts.BmfcSave
        {
            FontName = "Liberation Sans",
            FontSize = 18,
            IsBold = isBold,
            IsItalic = isItalic,
        };

        string liberationSansFileName = System.IO.Path.GetFileName(
            global::RenderingLibrary.Graphics.Fonts.BmfcSave.GetFontCacheFileNameFor(18, "Liberation Sans", 0, useFontSmoothing: true, isItalic: isItalic, isBold: isBold));
        Content.LoaderManager.Self.AddDisposable($"EmbeddedResource.{AssemblyPrefix}.{liberationSansFileName}", font,
            Content.LoaderManager.ExistingContentBehavior.Replace);

        return font;
    }

    /// <summary>
    /// Loads an embedded .fnt whose single page is <paramref name="page"/>. Files are embedded and stored
    /// with names like:
    ///     {AssemblyPrefix}.{filename}.{extension}
    ///     KniGum.Font18Arial.fnt
    ///     FnaGum.Font18Arial.fnt
    ///     MonoGameGum.Content.Font18Arial.fnt
    /// </summary>
    /// <param name="fontName">The filename without the extension</param>
    /// <param name="page">The texture the .fnt's glyph coordinates refer to. The font does not own it.</param>
    private BitmapFont LoadEmbeddedFont(string fontName, Texture2D? page)
    {
        var assembly = typeof(SystemManagers).Assembly;

        var resourceName = $"{AssemblyPrefix}.{fontName}.fnt";

        var bitmapPattern = ToolsUtilities.FileManager.GetStringFromEmbeddedResource(assembly, resourceName);
        // Several fonts and the V3 visuals share the page, so disposing a font must never free it.
        var bitmapFont = new BitmapFont(new[] { page }, bitmapPattern, ownsTextures: false);

        // qualify for Android:
        Content.LoaderManager.Self.AddDisposable($"EmbeddedResource.{resourceName}", bitmapFont, 
            // This allows unit tests, and can avoid confusiong errors
            Content.LoaderManager.ExistingContentBehavior.Replace);

        return bitmapFont;
    }

    /// <summary>
    /// Loads a texture into the Disposable cache from the Embedded Resource within the application.
    /// </summary>
    /// <param name="embeddedTexture2dName"></param>
    /// <returns></returns>
    public Texture2D? LoadEmbeddedTexture2d(string embeddedTexture2dName)
    {
        // tolerate nulls for unit tests:
        if (Renderer.GraphicsDevice == null) return null;

        var assembly = typeof(SystemManagers).Assembly;
        using var stream = ToolsUtilities.FileManager.GetStreamFromEmbeddedResource(assembly, $"{AssemblyPrefix}.{embeddedTexture2dName}");

        Texture2D texture = Texture2D.FromStream(Renderer.GraphicsDevice, stream);

        // The embedded PNGs are straight alpha and do not pass through ContentLoader, so a premultiplied
        // pipeline has to convert them here (#7585). Straight alpha is left untouched, edge bleed included.
        if (Renderer.UsePremultipliedAlpha && texture.Format == SurfaceFormat.Color)
        {
            var pixels = new Microsoft.Xna.Framework.Color[texture.Width * texture.Height];
            texture.GetData(pixels);
            TexturePremultiply.Premultiply(pixels);
            texture.SetData(pixels);
        }

        var resourceName = $"{AssemblyPrefix}.{embeddedTexture2dName}";
        Content.LoaderManager.Self.AddDisposable($"EmbeddedResource.{resourceName}", texture,
            // Mirrors LoadEmbeddedFont above: allows unit tests, and can avoid confusing errors
            Content.LoaderManager.ExistingContentBehavior.Replace);

        return texture;
    }

    /// <summary>
    /// Returns the embedded texture cached under <paramref name="embeddedTexture2dName"/>, loading
    /// and caching it via <see cref="LoadEmbeddedTexture2d"/> on the first call. Prefer this over
    /// <see cref="LoadEmbeddedTexture2d"/> anywhere the same texture may be requested more than
    /// once, so the callers share one texture instead of each getting a fresh copy.
    /// </summary>
    /// <returns>
    /// The texture, or null when there is no graphics device (headless unit tests). Declared
    /// non-nullable so the shared Forms sources can call this with no per-backend branch: raylib's
    /// Texture2D is a struct and every other backend's is a class, so a nullable return needs
    /// <c>.Value</c> on one and <c>!</c> on the others. Null-check the result before using it if you
    /// may run without a graphics device.
    /// </returns>
    public Texture2D GetOrLoadEmbeddedTexture2d(string embeddedTexture2dName)
    {
        var cacheName = $"EmbeddedResource.{AssemblyPrefix}.{embeddedTexture2dName}";

        if (Content.LoaderManager.Self.GetDisposable(cacheName) is Texture2D cached)
        {
            return cached;
        }

        return LoadEmbeddedTexture2d(embeddedTexture2dName)!;
    }

    /// <summary>
    /// Performs every-frame activity for all contained systems in the SystemManager.
    /// </summary>
    /// <param name="currentTime">The amount of time that has passed since the game started.</param>
    /// <exception cref="InvalidOperationException">Exception thrown if the SystemManagers hasn't yet been initialized.</exception>
    public void Activity(double currentTime)
    {
        // A new frame: a read from a frame whose draw was skipped no longer describes the scene.
        _hasReadFingerprint = false;
#if !RAYLIB
        if (currentTime != _lastActivityTime)
        {
            _lastActivityTime = currentTime;
            Renderer.NotifyHostFrameAdvanced();
        }
#endif
#if !FRB
        Gum.GueDeriving.TextRuntime.ReleaseOversampledFontsOfUnshownTexts();
#endif

#if !RAYLIB
#if FULL_DIAGNOSTICS
        if (SpriteManager == null)
        {
            throw new InvalidOperationException("The SpriteManager is null - did you remember to initialize the SystemManagers?");
        }
#endif

        SpriteManager.Activity(currentTime);
#endif
    }

    /// <inheritdoc cref="Renderer.BeginFrame"/>
    public void BeginFrame()
    {
        Renderer.BeginFrame();
    }

    /// <inheritdoc cref="Renderer.EndFrame"/>
    public void EndFrame()
    {
        Renderer.EndFrame();
    }

    /// <inheritdoc cref="Renderer.PreRenderLayers"/>
    public void PreRenderLayers(IReadOnlyList<Layer> layers)
    {
        Renderer.PreRenderLayers(layers);
    }

    public void Draw()
    {
        // A change made between the read and this draw shows now but is not in the fingerprint, so the next read
        // reports one extra redraw, never a missed one.
        if (_isRedrawTracked && !_hasReadFingerprint)
        {
            _readFingerprint = Renderer.ComputeRedrawFingerprint();
            _hasReadFingerprint = true;
        }
        _drawnFingerprint = _readFingerprint;
        _hasDrawnFingerprint = _hasReadFingerprint;
        _hasReadFingerprint = false;
        Renderer.Draw(this);
    }

    public void Draw(Layer layer)
    {
        Renderer.Draw(this, layer);
    }

    public void Draw(List<Layer> layers)
    {
        Renderer.Draw(this, layers);
    }



#if USE_GUMCOMMON

    // Overwrites the standard registrations when another backend (or nobody) registered them last in this
    // process, else fills only the missing ones so a host's replacements survive a repeat Initialize.
    private void RegisterComponentRuntimeInstantiations(bool overwrite)
    {
        overwrite = ElementSaveExtensions.ClaimStandardRuntimes(typeof(SystemManagers)) || overwrite;

        // Construct the MonoGameGum.GueDeriving shim subclasses (not the new Gum.GueDeriving
        // base types). See the comment on the `using` directive at the top of the file —
        // user code generated against the deprecated namespace casts to the shim type,
        // and that cast only succeeds when the instance is the shim itself.
#pragma warning disable CS0618 // Type or member is obsolete
        ElementSaveExtensions.RegisterGueInstantiation(
            "Arc",
            () => new ArcRuntime(), overwrite);

        ElementSaveExtensions.RegisterGueInstantiation(
            "Circle",
            () => new CircleRuntime(), overwrite);

        ElementSaveExtensions.RegisterGueInstantiation(
            "ColoredRectangle",
            () => new ColoredRectangleRuntime(), overwrite);

        ElementSaveExtensions.RegisterGueInstantiation(
            "Container",
            () => new ContainerRuntime(), overwrite);

        ElementSaveExtensions.RegisterGueInstantiation(
            "NineSlice",
            () => new NineSliceRuntime(), overwrite);

        ElementSaveExtensions.RegisterGueInstantiation(
            "Polygon",
            () => new PolygonRuntime(systemManagers: this), overwrite);

        ElementSaveExtensions.RegisterGueInstantiation(
            "Rectangle",
            () => new RectangleRuntime(systemManagers: this), overwrite);

        ElementSaveExtensions.RegisterGueInstantiation(
            "Sprite",
            () => new SpriteRuntime(), overwrite);

        ElementSaveExtensions.RegisterGueInstantiation(
            "Text",
            () => new TextRuntime(systemManagers: this), overwrite);
#pragma warning restore CS0618
    }
#endif

    public override string? ToString()
    {
        return Name;
    }

    public void InvalidateSurface()
    {
        throw new NotImplementedException();
    }
}

// GraphicalUiElement is only in scope under USE_GUMCOMMON (see the using above); FRB, which doesn't
// define it, provides its own runtime and never uses this applier. Guard to keep the FRB build green.
#if USE_GUMCOMMON
/// <summary>
/// XNA-family backend for <see cref="GraphicalUiElement.ApplyCachedTextureFromPixelData"/> and
/// <see cref="GraphicalUiElement.ApplyPooledTextureFromPixelData"/>. Cached textures live in the
/// <see cref="LoaderManager"/> (shared across instances, disposed on content unload). Pooled textures
/// are reused across control instances, reclaiming entries whose owner has detached from the visual
/// tree, so repeated create/destroy cycles never grow the pool.
/// </summary>
internal static class PixelDataTextureApplier
{
    private static readonly PixelDataTexturePool<Texture2D> Pool = new PixelDataTexturePool<Texture2D>();

    public static void ApplyCached(GraphicalUiElement target, string cacheKey, byte[] rgba, int width, int height)
    {
        PixelDataValidation.EnsureRgbaLength(rgba, width, height);

        if (target?.RenderableComponent is not Sprite sprite)
        {
            return;
        }

        LoaderManager loader = LoaderManager.Self;
        Texture2D? texture = loader.TryGetCachedDisposable<Texture2D>(cacheKey);
        if (texture == null)
        {
            GraphicsDevice? graphicsDevice = SystemManagers.Default?.Renderer?.GraphicsDevice;
            if (graphicsDevice == null)
            {
                return;
            }
            texture = new Texture2D(graphicsDevice, width, height, false, SurfaceFormat.Color);
            texture.SetData(rgba);
            loader.AddDisposable(cacheKey, texture);
        }

        sprite.Texture = texture;
    }

    public static void ApplyPooled(GraphicalUiElement target, GraphicalUiElement owner, byte[] rgba, int width, int height)
    {
        PixelDataValidation.EnsureRgbaLength(rgba, width, height);

        if (target?.RenderableComponent is not Sprite sprite)
        {
            return;
        }

        GraphicsDevice? graphicsDevice = SystemManagers.Default?.Renderer?.GraphicsDevice;
        if (graphicsDevice == null)
        {
            return;
        }

        Texture2D texture = Pool.GetOrCreate(
            owner,
            existing => existing.Width == width && existing.Height == height,
            () => new Texture2D(graphicsDevice, width, height, false, SurfaceFormat.Color));

        texture.SetData(rgba);
        sprite.Texture = texture;
    }
}
#endif
