﻿#if MONOGAME || XNA || KNI || FNA
#define XNALIKE
#endif
using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;
using System.Collections.ObjectModel;
using Microsoft.Xna.Framework.Content;
using BlendState = Gum.BlendState;
using Color = System.Drawing.Color;
using Rectangle = System.Drawing.Rectangle;
using Gum;
using System.Reflection.Emit;
using Microsoft.Xna.Framework;
using System.Linq;
using RenderingLibrary.Math.Geometry;
using Gum.Wireframe;
using System.Diagnostics;

namespace RenderingLibrary.Graphics;

#region RenderStateVariables Class

public class RenderStateVariables
{
    public BlendState? BlendState;
    // Modulate, what renderables report by default, so the first draw of the first frame does not
    // restart the batch to change an unset value to the one it already draws with.
    public ColorOperation ColorOperation = ColorOperation.Modulate;
    public bool Filtering;
    public bool Wrap;

    public Rectangle? ClipRectangle;
}

#endregion

public partial class Renderer : IRenderer
{
    /// <summary>
    /// Whether renderable objects should call Render
    /// on contained children. This is true by default,
    /// results in a hierarchical rendering order.
    /// </summary>
    public static bool RenderUsingHierarchy = true;

    /// <summary>
    /// Orderer used by the main render pass to flatten a layer's renderables into the
    /// <see cref="DrawCommand"/> sequence consumed by the submit phase. Defaults to
    /// <see cref="HierarchicalOrderer.Instance"/>, which preserves the legacy depth-first walk.
    /// Swap in alternative implementations (e.g. batch-grouped) to change main-pass ordering
    /// without touching the renderer.
    /// </summary>
    public static IRenderableOrderer SiblingOrdering { get; set; } = HierarchicalOrderer.Instance;

    /// <summary>
    /// How far, in pixels, any element's drawn subtree (drop shadows, blur, strokes, glyph overhang,
    /// children placed outside it) may reach past its own box. The off-screen cull keeps anything within
    /// this margin of the clip, and a scissor clip container whose visible direct children all sit at least
    /// this far inside its edges skips its scissor that frame. 0 (the default) means every element draws
    /// strictly inside its box; a game with drop shadows or strokes that spill past a box raises it to the
    /// largest spill.
    /// </summary>
    public int OffscreenCullMarginInPixels { get; set; }

    /// <summary>
    /// When true (the default), the render walk skips any renderable that falls entirely outside
    /// the active clip rectangle, along with its subtree — avoiding draw and render-state work for
    /// scrolled-off content in ListBoxes, ScrollViewers, etc. (#2998).
    /// <para>
    /// Set to false to render all clipped content if a renderable's visuals intentionally bleed far
    /// past its own bounds; this is a diagnostic escape hatch, not a routine toggle, so report cases
    /// that need it. Forwards to the backend-agnostic
    /// <see cref="CameraScissorExtensions.CullOffscreenWhenClipped"/>.
    /// </para>
    /// </summary>
    public static bool CullOffscreenWhenClipped
    {
        get => CameraScissorExtensions.CullOffscreenWhenClipped;
        set => CameraScissorExtensions.CullOffscreenWhenClipped = value;
    }

    #region Fields


    List<Layer> _layers = new List<Layer>();
    ReadOnlyCollection<Layer> _layersReadOnly;

#if XNALIKE
    SpriteRenderer spriteRenderer = new SpriteRenderer();
#endif


    RenderStateVariables mRenderStateVariables = new RenderStateVariables();

    // Null until Initialize. Headless unit tests never initialize the Renderer.
    GraphicsDevice? mGraphicsDevice;

    // Set in Initialize; the renderer cannot draw before that.

    private RenderTargetService renderTargetService = null!;
    private readonly ScratchRenderTargetPool _scratchRenderTargets = new();
    // How many render-target containers PreRender is inside of; a manual container inside one is baked by its
    // own PreRender walk (post-order) because the ancestor bake draws it.
    private int _preRenderRenderTargetDepth;
    private bool _renderTargetSweepCompletedForHostFrame;
    private bool _allLayersPreRenderedForHostFrame;
    private bool _referencedRenderTargetsCollectedForHostFrame;
    private bool _perfStatsResetForHostFrame;
    private readonly HashSet<IRenderableIpso> _referencedRenderTargetOwners = new();
    private readonly List<IRenderableIpso> _preRenderRootsBuffer = new();

    // GumBatchDrawMode.Deferred scratch state for the current Begin/End cycle (immediate-mode
    // path only - RenderLayer has its own _scratchCommands). Separate buffers rather than reusing
    // _scratchCommands/_bakeCommands so this can never stomp either of those in-flight lists,
    // mirroring why the render-target bake owns _bakeCommands instead of sharing _scratchCommands.
    private GumBatchDrawMode _immediateModeDrawMode = GumBatchDrawMode.Immediate;
    private readonly List<IRenderableIpso> _deferredImmediateModeRoots = new();
    private readonly List<DrawCommand> _deferredImmediateModeCommands = new();
    // One entry per open immediate-mode Begin (Renderer.Begin/Draw/End, the path GumBatch wraps), so
    // End can take the same before/after GraphicsDevice.Metrics.DrawCount delta that Draw(SystemManagers)
    // takes for the layered path. See RenderStateChangeStatistics.DrawCallCount remarks.
    private readonly Stack<long> _immediateModeDrawCountStarts = new Stack<long>();
    Camera mCamera;

    // Set immediately before every renderable.Render(managers) call (both the legacy recursive
    // Draw and the layered SubmitDrawRenderable) so Sprite.Render can look up the layer it's being
    // drawn on for its own mid-render BeginSpriteBatch calls (#4792 Gap 2's additive overlay pass),
    // without changing the IRenderableIpso.Render(ISystemManagers) interface to carry a Layer.
    private Layer? _currentRenderLayer;
    internal Layer CurrentRenderLayer => _currentRenderLayer ?? _layers[0];

    /// <summary>
    /// The world rows the active scissor can show, widened by
    /// <see cref="OffscreenCullMarginInPixels"/> on each side, for a renderable that
    /// draws only the parts of itself inside the clip (Text lines, #8503). False when nothing should be
    /// skipped: no clip, culling turned off with <see cref="CameraScissorExtensions.CullOffscreenWhenClipped"/>,
    /// a <see cref="SpriteRenderer.ForcedMatrix"/> (the scissor ignores it), a turned render-target bake, or a
    /// camera mapping that does not keep world rows as screen rows.
    /// </summary>
    internal bool TryGetActiveClipWorldSpanY(out float worldTop, out float worldBottom)
    {
        worldTop = 0;
        worldBottom = 0;
        System.Drawing.Rectangle? scissor = spriteRenderer.CurrentScissorRectangle;
        if (!CameraScissorExtensions.CullOffscreenWhenClipped
            || scissor == null
            || spriteRenderer.ForcedMatrix != null
            || (_bakedContainer != null && _bakedContainer.IsRenderTargetTurned()))
        {
            return false;
        }

        // The same mapping GetScissorRectangleFor builds the scissor with.
        WorldToScreenTransform worldToScreen = Camera.GetWorldToScreenTransform(CurrentRenderLayer);
        worldToScreen.Transform(0, 0, out _, out float screenYAtZero);
        worldToScreen.Transform(1, 0, out _, out float screenYAlongX);
        worldToScreen.Transform(0, 1, out _, out float screenYAtOne);
        float screenPerWorld = screenYAtOne - screenYAtZero;
        if (screenYAlongX != screenYAtZero || screenPerWorld <= 0)
        {
            return false;
        }
#if FRB
        // GetScissorRectangleForWorldBounds adds the client offset under FRB.
        screenYAtZero += Camera.ClientTop;
#endif

        int margin = OffscreenCullMarginInPixels;
        worldTop = (scissor.Value.Top - margin - screenYAtZero) / screenPerWorld;
        worldBottom = (scissor.Value.Bottom + margin - screenYAtZero) / screenPerWorld;
        return true;
    }

    /// <summary>
    /// The world rows the current SpriteBatch can draw to: the viewport, cut to the active scissor. False
    /// when its transform does not keep world rows as screen rows, so the caller must draw everything.
    /// </summary>
    internal bool TryGetVisibleWorldSpanY(out float worldTop, out float worldBottom)
    {
        worldTop = 0;
        worldBottom = 0;
        Viewport viewport = InitializedGraphicsDevice.Viewport;
        if (spriteRenderer.CurrentTransformMatrix is not Microsoft.Xna.Framework.Matrix transform
            || transform.M12 != 0 || transform.M22 <= 0 || Camera.ClientHeight != viewport.Height)
        {
            return false;
        }

        float screenYAtZero = transform.M42;
        // Only then does the projection, not the transform, center the camera (see SpriteRenderer.BeginSpriteBatch).
        if (UsingEffect && Camera.CameraCenterOnScreen == CameraCenterOnScreen.Center
            && CurrentRenderLayer.LayerCameraSettings?.IsInScreenSpace != true)
        {
            screenYAtZero += Camera.ClientHeight / 2f;
        }

        float screenTop = 0;
        float screenBottom = viewport.Height;
        if (spriteRenderer.CurrentScissorRectangle is System.Drawing.Rectangle scissor)
        {
            screenTop = System.Math.Max(screenTop, scissor.Top - viewport.Y);
            screenBottom = System.Math.Min(screenBottom, scissor.Bottom - viewport.Y);
        }

        worldTop = (screenTop - screenYAtZero) / transform.M22;
        worldBottom = (screenBottom - screenYAtZero) / transform.M22;
        return true;
    }

    Texture2D mSinglePixelTexture = null!;
    Texture2D mDottedLineTexture = null!;

    public static object LockObject = new object();


    #endregion

    #region Properties

    internal float CurrentZoom
    {
        get
        {
            return spriteRenderer.CurrentZoom;
        }
        //private set;
    }

    public Layer MainLayer
    {
        get { return _layers[0]; }
    }

    internal List<Layer> LayersWritable
    {
        get
        {
            return _layers;
        }
    }

    public ReadOnlyCollection<Layer> Layers => _layersReadOnly;


    /// <summary>
    /// The texture used to render solid objects. If SinglePixelSourceRectangle is null, the entire texture is used. Otherwise
    /// the portion of SinglePixelTexture is applied.
    /// </summary>
    public Texture2D SinglePixelTexture
    {
        get
        {
#if FULL_DIAGNOSTICS && !TEST
            // This should always be available
            if (mSinglePixelTexture == null)
            {
                throw new InvalidOperationException("The single pixel texture is not set yet.  You must call Renderer.Initialize before accessing this property." +
                    "If running unit tests, be sure to run in UnitTest configuration");
            }
#endif
            return mSinglePixelTexture;
        }
        set
        {
            // Setter added to support rendering from sprite sheet.
            mSinglePixelTexture = value;
        }
    }

    /// <summary>
    /// Returns the SinglePixelTexture if it exists, or null if not. This tolerates nulls, unlike the property.
    /// </summary>
    /// <returns>The SinglePixelTexture if it is not null</returns>
    public Texture2D? TryGetSinglePixelTexture() => mSinglePixelTexture;

    /// <summary>
    /// The rectangle to use when rendering single-pixel texture objects, such as ColoredRectangles.
    /// By default this is null, indicating the entire texture is used.
    /// </summary>
    public Rectangle? SinglePixelSourceRectangle = null;

    public Texture2D DottedLineTexture
    {
        get
        {
#if FULL_DIAGNOSTICS && !TEST
            // This should always be available
            if (mDottedLineTexture == null)
            {
                throw new InvalidOperationException("The dotted line texture is not set yet.  You must call Renderer.Initialize before accessing this property." +
                    "If running unit tests, be sure to run in UnitTest configuration");
            }
#endif
            return mDottedLineTexture;
        }
    }

    internal Texture2D InternalShapesTexture { get; set; } = null!;

    public GraphicsDevice? GraphicsDevice
    {
        get
        {
            return mGraphicsDevice;
        }
    }

    // Drawing requires Initialize, which sets the device.
    internal GraphicsDevice InitializedGraphicsDevice => mGraphicsDevice ??
        throw new InvalidOperationException("Renderer.Initialize must be called before drawing");

    public static Renderer Self
    {
        get
        {
            // Why is this using a singleton instead of system managers default? This seems bad...

            //if (mSelf == null)
            //{
            //    mSelf = new Renderer();
            //}
            //return mSelf;
            if(SystemManagers.Default == null)
            {
                throw new InvalidOperationException(
                    "The SystemManagers.Default is null. You must either specify the default SystemManagers, or use a custom SystemsManager if your app has multiple SystemManagers.");
            }
            return SystemManagers.Default.Renderer;

        }
    }

    public Camera Camera
    {
        get
        {
            return mCamera;
        }
    }

    public SpriteRenderer SpriteRenderer
    {
        get
        {
            return spriteRenderer;
        }
    }

    /// <summary>
    /// Per-frame counters for render-state changes that <see cref="SpriteRenderer.LastFrameDrawStates"/>
    /// does not capture — currently the Apos.Shapes <c>ShapeBatch</c> begins, which live on a
    /// separate GPU command stream. Reset at the start of each <see cref="Draw(SystemManagers)"/>.
    /// </summary>
    public RenderStateChangeStatistics RenderStateChangeStatistics { get; private set; }

    /// <summary>
    /// Builds a <see cref="DrawStateSummary"/> for the just-completed frame, bucketing
    /// <see cref="SpriteRenderer.LastFrameDrawStates"/> by begin cause (clip / state / texture) and folding in
    /// the frame's Apos.Shapes begin count. Call after <see cref="Draw(SystemManagers)"/> to diagnose what is
    /// driving the SpriteBatch.Begin count — for example, whether a high count is clipping rather than something
    /// <see cref="BatchKeyGroupedOrderer"/> could reduce.
    /// </summary>
    public DrawStateSummary GetDrawStateSummary()
    {
        return DrawStateSummary.FromDrawStates(
            spriteRenderer.LastFrameDrawStates,
            RenderStateChangeStatistics.ShapeBatchBeginCount);
    }

    /// <summary>
    /// Controls which XNA BlendState is used for the Rendering Library's Blend.Normal value.
    /// </summary>
    /// <remarks>
    /// This should be either NonPremultiplied (if textures do not use premultiplied alpha), or
    /// AlphaBlend if using premultiplied alpha textures.
    /// </remarks>
    public static BlendState NormalBlendState
    {
        get;
        set;
    } = BlendState.NonPremultiplied;

    // Used only while baking a render target's children over a transparent clear
    // (RenderToRenderTarget). Color still premultiplies via (SourceAlpha, InverseSourceAlpha),
    // same as NonPremultiplied — but Alpha uses (One, InverseSourceAlpha) instead of
    // NonPremultiplied's (SourceAlpha, InverseSourceAlpha). The latter squares alpha when the
    // destination starts fully transparent (result = srcAlpha*srcAlpha instead of srcAlpha),
    // corrupting the baked texture's alpha channel — e.g. a 50%-alpha child bakes to 25% alpha
    // instead of 50%. This is the standard "premultiply on bake" blend used industry-wide when
    // rendering straight-alpha content onto a transparent render target (#1696).
    private static readonly BlendState _bakeToRenderTargetBlendState = new BlendState
    {
        ColorSourceBlend = Gum.Blend.SourceAlpha,
        ColorDestinationBlend = Gum.Blend.InverseSourceAlpha,
        AlphaSourceBlend = Gum.Blend.One,
        AlphaDestinationBlend = Gum.Blend.InverseSourceAlpha,
    };

    public bool IsUsingPremultipliedAlpha
    {
        get; set;
    }
    = false;

    private static bool _usePremultipliedAlpha;

    /// <summary>
    /// Raised when <see cref="UsePremultipliedAlpha"/> changes. Used to push the value to the
    /// registered in-memory font creator.
    /// </summary>
    public static event Action<bool>? UsePremultipliedAlphaChanged;

    /// <summary>
    /// The single switch for a premultiplied-alpha pipeline (issue #6154). When true:
    /// <list type="bullet">
    /// <item><see cref="NormalBlendState"/> becomes <c>BlendState.AlphaBlend</c> (back to
    /// <c>NonPremultiplied</c> when set false).</item>
    /// <item>Textures Gum loads from a file, URL or bitmap are premultiplied after load
    /// (<c>SurfaceFormat.Color</c> only; ContentManager textures are left alone).</item>
    /// <item><see cref="BleedTransparentTextureEdgesOnLoad"/> is ignored, since the bleed is wrong on
    /// premultiplied data.</item>
    /// <item>A font creator implementing <c>IPremultipliableFontCreator</c> is told to produce
    /// premultiplied atlases.</item>
    /// </list>
    /// Defaults to false (straight alpha). Set it once at startup, before loading content or creating
    /// fonts; textures and fonts that already exist are not converted.
    /// </summary>
    public static bool UsePremultipliedAlpha
    {
        get => _usePremultipliedAlpha;
        set
        {
            if (_usePremultipliedAlpha == value)
            {
                return;
            }

            _usePremultipliedAlpha = value;
            NormalBlendState = value ? BlendState.AlphaBlend : BlendState.NonPremultiplied;
            UsePremultipliedAlphaChanged?.Invoke(value);
        }
    }

    /// <summary>
    /// Use the custom effect for rendering. This setting takes priority if 
    /// both UseCustomEffectRendering and UseBasicEffectRendering are enabled.
    /// </summary>
    public static bool UseCustomEffectRendering 
    {
        get => RendererSettings.UseCustomEffectRendering;
        set => RendererSettings.UseCustomEffectRendering = value;
    }
    public static bool UseBasicEffectRendering 
    { 
        get => RendererSettings.UseBasicEffectRendering;
        set => RendererSettings.UseBasicEffectRendering = value;
    }
    public static bool UsingEffect => RendererSettings.UsingEffect;

    public static CustomEffectManager CustomEffectManager { get; } = new CustomEffectManager();

    /// <summary>
    /// When this is enabled texture colors will be translated to linear space before 
    /// any other shader operations are performed. This is useful for games with 
    /// lighting and other special shader effects. If the colors are left in gamma 
    /// space the shader calculations will crush the colors and not look like natural 
    /// lighting. Delinearization must be done by the developer in the last render 
    /// step when rendering to the screen. This technique is called gamma correction.
    /// Requires using the custom effect. Disabled by default.
    /// </summary>
    public static bool LinearizeTextures { get; set; }

    // Vic says March 29 2020
    // For some reason the rendering
    // in the tool works differently than
    // in-game. Not sure if this is a DesktopGL
    // vs XNA thing, but I traced it down to the zoom thing.
    // I'm going to add a bool here to control it.
    public static bool ApplyCameraZoomOnWorldTranslation { get; set; } = false;

    /// <summary>
    /// The sampling filter applied when drawing. With several <c>GumService</c> instances this is the
    /// filter of the first one; a later service keeps its project's filter on its own renderer instead.
    /// </summary>
    public static TextureFilter TextureFilter { get; set; } = TextureFilter.Point;

    // This renderer's filter when it differs from the static one (a service that is not the first).
    internal TextureFilter? TextureFilterOverride { get; set; }

    internal TextureFilter EffectiveTextureFilter => TextureFilterOverride ?? TextureFilter;

    /// <summary>
    /// When true (the default), textures loaded from file bleed their edge color into
    /// fully-transparent texels on load (see <see cref="Content.TextureEdgeBleed"/>). This stops the
    /// non-premultiplied pipeline from darkening anti-aliased edges toward black when sampled with
    /// <see cref="Microsoft.Xna.Framework.Graphics.TextureFilter.Linear"/> — most visibly on font
    /// atlases (issue #3691). Only affects the RGB of texels whose alpha is 0, so it is visually a
    /// no-op under Point filtering. Set false to skip the per-load pass.
    /// </summary>
    public static bool BleedTransparentTextureEdgesOnLoad { get; set; } = true;

#endregion

    public Renderer()
    {

        _layers = new List<Layer>();
        _layersReadOnly = new ReadOnlyCollection<Layer>(_layers);
        mCamera = new RenderingLibrary.Camera();
        RenderStateChangeStatistics = new RenderStateChangeStatistics();

    }

    // The SystemManagers this renderer belongs to, set by Initialize. Falls back to
    // SystemManagers.Default for a renderer that was never initialized.
    private SystemManagers? _systemManagers;
    private SystemManagers OwnManagers => _systemManagers ?? SystemManagers.Default;

    public void Initialize(GraphicsDevice graphicsDevice, SystemManagers managers)
    {
        _systemManagers = managers;
        renderTargetService = new RenderTargetService();

        mCamera.ClientWidth = graphicsDevice.Viewport.Width;
        mCamera.ClientHeight = graphicsDevice.Viewport.Height;
        mCamera.ClientLeft = graphicsDevice.Viewport.X;
        mCamera.ClientTop = graphicsDevice.Viewport.Y;

                // for open gl (desktop gl) this should be 0
                // for DirectX it should be 0.5 I believe....
#if DIRECTX_RENDERING
        Camera.PixelPerfectOffsetX = .5f;
        Camera.PixelPerfectOffsetY = .5f;
#else
        Camera.PixelPerfectOffsetX = .0f;
        Camera.PixelPerfectOffsetY = .0f;
#endif


        _layers.Add(new Layer());
        _layers[0].Name = "Main Layer";

        mGraphicsDevice = graphicsDevice;

        spriteRenderer.Initialize(graphicsDevice);
        CustomEffectManager.Initialize(graphicsDevice);

        mSinglePixelTexture = new Texture2D(mGraphicsDevice, 1, 1, false, SurfaceFormat.Color);
        Microsoft.Xna.Framework.Color[] pixels = new Microsoft.Xna.Framework.Color[1];
        pixels[0] = Microsoft.Xna.Framework.Color.White;
        mSinglePixelTexture.SetData<Microsoft.Xna.Framework.Color>(pixels);
        mSinglePixelTexture.Name = "Rendering Library Single Pixel Texture";

        mDottedLineTexture = new Texture2D(mGraphicsDevice, 2, 1, false, SurfaceFormat.Color);
        mDottedLineTexture.Name = "Renderer Dotted Line Texture";
        pixels = new Microsoft.Xna.Framework.Color[2];
        pixels[0] = Microsoft.Xna.Framework.Color.White;
        pixels[1] = Microsoft.Xna.Framework.Color.Transparent;
        mDottedLineTexture.SetData<Microsoft.Xna.Framework.Color>(pixels);
    }

    public void Uninitialize()
    {
        renderTargetService?.DisposeAll();
        _scratchRenderTargets.DisposeAll();

        mSinglePixelTexture?.Dispose();
        mSinglePixelTexture = null!;

        mDottedLineTexture?.Dispose();
        mDottedLineTexture = null!;

        // The effect manager is device-bound and shared, so the last service out resets it.
        if (!global::Gum.GumContext.HasLiveContextOtherThan(global::Gum.GumContext.Current))
        {
            CustomEffectManager.Reset();
        }
    }

    #region Add/Remove Layers

    public Layer AddLayer()
    {
        Layer layer = new Layer();
        _layers.Add(layer);
        return layer;
    }

    public void AddLayer(Layer layer) => _layers.Add(layer);

    public void InsertLayer(int index, Layer layer) => _layers.Insert(index, layer);

    public void RemoveLayer(Layer layer) => _layers.Remove(layer);


    //public void AddLayer(SortableLayer sortableLayer, Layer masterLayer)
    //{
    //    if (masterLayer == null)
    //    {
    //        masterLayer = LayersWritable[0];
    //    }

    //    masterLayer.Add(sortableLayer);
    //}

    #endregion

    /// <summary>
    /// Opens a host-frame draw batch for render-target cache lifecycle. Sweeps unused GPU
    /// targets from prior frames exactly once. Hosts normally rely on
    /// <see cref="SystemManagers.Activity"/> advancing time each frame instead of calling
    /// this directly; use it when Gum draws without a preceding Activity pass.
    /// </summary>
    public void BeginFrame()
    {
        lock (LockObject)
        {
            TrySweepUnusedRenderTargetsAtFrameBoundary();
        }
    }

    /// <summary>
    /// Optional frame end for hosts that issue multiple Gum draw batches without advancing
    /// Activity time. Resets the once-per-frame sweep token so the next
    /// <see cref="BeginFrame"/> or draw call can sweep again.
    /// </summary>
    public void EndFrame()
    {
        lock (LockObject)
        {
            _renderTargetSweepCompletedForHostFrame = false;
            _allLayersPreRenderedForHostFrame = false;
            _referencedRenderTargetsCollectedForHostFrame = false;
            _perfStatsResetForHostFrame = false;
        }
    }

    internal void NotifyHostFrameAdvanced()
    {
        lock (LockObject)
        {
            _renderTargetSweepCompletedForHostFrame = false;
            _allLayersPreRenderedForHostFrame = false;
            _referencedRenderTargetsCollectedForHostFrame = false;
            _perfStatsResetForHostFrame = false;
        }
    }

    // Immediate-mode counterpart to Draw(SystemManagers)'s unconditional
    // ClearPerformanceRecordingVariables() call: Begin/Draw/End (what GumBatch wraps) can run
    // multiple cycles per host frame (one per camera, plus a screen-level overlay pass is a real
    // shape - see FRB2's GumRenderBatch), so resetting on every Begin would wipe out earlier
    // cycles' stats instead of accumulating them across the frame. Reset once, on the first Begin
    // after a host frame boundary, then let AddDrawCalls/RecordShapeBatchBegin accumulate normally.
    private void TryResetPerformanceStatsForHostFrame()
    {
        if (_perfStatsResetForHostFrame)
        {
            return;
        }

        ClearPerformanceRecordingVariables();
        _perfStatsResetForHostFrame = true;
    }

    private void TrySweepUnusedRenderTargetsAtFrameBoundary()
    {
        if (_renderTargetSweepCompletedForHostFrame)
        {
            return;
        }

        renderTargetService.ClearUnusedRenderTargetsLastFrame();
        _scratchRenderTargets.ClearUnusedLastFrame();
        _renderTargetSweepCompletedForHostFrame = true;
    }

    /// <summary>
    /// Bakes render targets and binds <see cref="IRenderTargetTextureReferencer"/> textures for
    /// the supplied layers without compositing them. Per-layer hosts (or FRB drawing Gum layers
    /// across multiple draw calls) should call this once per frame with every layer that can
    /// supply a <see cref="IRenderTargetTextureReferencer.RenderTargetTextureSource"/> before
    /// any <see cref="Draw(SystemManagers, Layer)"/> compositing pass.
    /// </summary>
    public void PreRenderLayers(IReadOnlyList<Layer> layers)
    {
        lock (LockObject)
        {
            PreRenderLayersCore(layers);
            _allLayersPreRenderedForHostFrame = true;
        }
    }

    /// <summary>
    /// Bakes render targets for roots drawn through <see cref="GumBatch"/> (or
    /// <see cref="Begin"/>/<see cref="Draw(IRenderableIpso)"/>/<see cref="End"/>), which does not
    /// bake them itself. Bakes every <see cref="IRenderableIpso.IsRenderTarget"/> container under
    /// <paramref name="roots"/>, including targets referenced by a
    /// <see cref="IRenderTargetTextureReferencer.RenderTargetTextureSource"/> in the roots. The
    /// roots do not need to be in a <see cref="Layer"/>. Call it once per frame (or once per
    /// batch of roots) before the <c>Begin</c> that draws them, never between <c>Begin</c> and
    /// <c>End</c>.
    /// </summary>
    /// <param name="roots">The roots about to be drawn.</param>
    public void PreRenderRoots(IEnumerable<IRenderableIpso> roots)
    {
        lock (LockObject)
        {
            _preRenderRootsBuffer.Clear();
            _preRenderRootsBuffer.AddRange(roots);

            mCamera.ClientWidth = InitializedGraphicsDevice.Viewport.Width;
            mCamera.ClientHeight = InitializedGraphicsDevice.Viewport.Height;
            mCamera.ClientLeft = InitializedGraphicsDevice.Viewport.X;
            mCamera.ClientTop = InitializedGraphicsDevice.Viewport.Y;

            TrySweepUnusedRenderTargetsAtFrameBoundary();

            mRenderStateVariables.BlendState = Renderer.NormalBlendState;
            mRenderStateVariables.Wrap = false;
            mRenderStateVariables.Filtering = EffectiveTextureFilter == TextureFilter.Linear;

            // Collect the layers' references first so the flag is set; the roots' references are
            // added on top and survive until the next host frame.
            EnsureReferencedRenderTargetsCollected();
            CollectReferencedRenderTargets(_preRenderRootsBuffer);

            PreRender(_preRenderRootsBuffer);
            _preRenderRootsBuffer.Clear();
        }
    }

    private void TryPreRenderAllLayersForHostFrame()
    {
        if (_allLayersPreRenderedForHostFrame)
        {
            return;
        }

        PreRenderLayersCore(_layers);
        _allLayersPreRenderedForHostFrame = true;
    }

    private void PreRenderLayersCore(IReadOnlyList<Layer> layers)
    {
        EnsureReferencedRenderTargetsCollected();

        for (int i = 0; i < layers.Count; i++)
        {
            SetFilteringForLayer(layers[i]);
            PreRender(layers[i].Renderables);
        }
    }

    private void SetFilteringForLayer(Layer layer)
    {
        if (layer.IsLinearFilteringEnabled != null)
        {
            mRenderStateVariables.Filtering = layer.IsLinearFilteringEnabled.Value;
        }
        else
        {
            mRenderStateVariables.Filtering = EffectiveTextureFilter == TextureFilter.Linear;
        }
    }

    public void Draw(SystemManagers managers)
    {
        ClearPerformanceRecordingVariables();
        // Already reset for this frame, so a render-target bake's Begin must not reset again.
        _perfStatsResetForHostFrame = true;
        // The frame root: a Begin left open by an earlier exception must not swallow this frame's counts.
        _drawCountScopeDepth = 0;
        _immediateModeDrawCountStarts.Clear();

        if (managers == null)
        {
            managers = OwnManagers;
        }

        long drawCountStart = EnterDrawCountScope();
        try
        {
            Draw(managers, _layers);

            ForceEnd();
            EndFrame();
        }
        finally
        {
            ExitDrawCountScope(drawCountStart);
        }
    }

    // Draw calls are summed from a before/after delta of GraphicsDevice.Metrics.DrawCount, which only
    // resets on Present (never mid-pass, e.g. from the Clear calls render-target baking issues), so a
    // delta across a whole pass is safe even when the pass bakes render targets. Only the outermost
    // scope records, so a render-target bake's own Begin/End (or a Draw(Layer) inside a bigger scope)
    // does not add the same draw calls a second time (#6841). FNA's GraphicsDevice has no Metrics API
    // (confirmed against FNA-XNA/FNA source), so DrawCallCount stays at 0 on FNA until wired some other way.
    private int _drawCountScopeDepth;

    private long EnterDrawCountScope()
    {
        _drawCountScopeDepth++;
#if !FNA
        return GraphicsDevice?.Metrics.DrawCount ?? 0;
#else
        return 0;
#endif
    }

    private void ExitDrawCountScope(long drawCountStart)
    {
        _drawCountScopeDepth--;
#if !FNA
        if (_drawCountScopeDepth == 0 && GraphicsDevice != null)
        {
            RenderStateChangeStatistics.AddDrawCalls((int)(InitializedGraphicsDevice.Metrics.DrawCount - drawCountStart));
        }
#endif
    }

    /// <summary>
    /// For integration tests — whether <paramref name="owner"/> still has a cached offscreen
    /// render target in this renderer's <see cref="RenderTargetService"/>.
    /// </summary>
    internal bool HasCachedRenderTarget(IRenderableIpso owner)
    {
        return renderTargetService.HasCachedRenderTarget(owner);
    }

    /// <summary>
    /// For integration tests — how many container bakes (children rendered into a container's target) this
    /// renderer has run. The extra shader pass of a manual-mode refresh is part of the same bake.
    /// </summary>
    internal int RenderTargetBakeCount { get; private set; }

    /// <summary>
    /// For integration tests — how many render targets this renderer holds in total (container caches plus
    /// the scratch targets a manual-mode refresh renders through).
    /// </summary>
    internal int AllocatedRenderTargetCount => renderTargetService.CachedCount + _scratchRenderTargets.Count;

    public void Draw(SystemManagers managers, Layer layer)
    {
        // So that 2 controls don't render at the same time.
        lock (LockObject)
        {
            // This path has no per-frame Clear of its own, so the first layer drawn in a host frame
            // starts the frame's counters. Without it LastFrameDrawStates and the draw-state counters
            // grew for the life of the process (#6841).
            TryResetPerformanceStatsForHostFrame();
            long drawCountStart = EnterDrawCountScope();
            try
            {
                DrawLayerCore(managers, layer);
            }
            finally
            {
                ExitDrawCountScope(drawCountStart);
            }
        }
    }

    private void DrawLayerCore(SystemManagers managers, Layer layer)
    {
        mCamera.ClientWidth = InitializedGraphicsDevice.Viewport.Width;
        mCamera.ClientHeight = InitializedGraphicsDevice.Viewport.Height;
        mCamera.ClientLeft = InitializedGraphicsDevice.Viewport.X;
        mCamera.ClientTop = InitializedGraphicsDevice.Viewport.Y;

        TrySweepUnusedRenderTargetsAtFrameBoundary();

        var oldSampler = InitializedGraphicsDevice.SamplerStates[0];

        mRenderStateVariables.BlendState = Renderer.NormalBlendState;
        mRenderStateVariables.Wrap = false;

        TryPreRenderAllLayersForHostFrame();

        SetFilteringForLayer(layer);
        PreRender(layer.Renderables);

        SetFilteringForLayer(layer);
        RenderLayer(managers, layer, prerender:false);

        if (oldSampler != null)
        {
            InitializedGraphicsDevice.SamplerStates[0] = oldSampler;
        }
    }

    public void Draw(SystemManagers managers, List<Layer> layers)
    {
        // So that 2 controls don't render at the same time.
        lock (LockObject)
        {
            if (GraphicsDevice != null)
            {
                mCamera.ClientWidth = GraphicsDevice.Viewport.Width;
                mCamera.ClientHeight = GraphicsDevice.Viewport.Height;
                mCamera.ClientLeft = GraphicsDevice.Viewport.X;
                mCamera.ClientTop = GraphicsDevice.Viewport.Y;
            }

            TrySweepUnusedRenderTargetsAtFrameBoundary();


            mRenderStateVariables.BlendState = Renderer.NormalBlendState;
            mRenderStateVariables.Wrap = false;

            PreRenderLayersCore(layers);

            for (int i = 0; i < layers.Count; i++)
            {
                Layer layer = layers[i];
                SetFilteringForLayer(layer);
                RenderLayer(managers, layer, prerender:false);
            }
        }
    }

    void IRenderer.RenderLayer(RenderingLibrary.ISystemManagers managers, RenderingLibrary.Graphics.Layer layer, bool prerender)
    {
        RenderLayer((SystemManagers)managers, layer, prerender);
    }
    


    internal void RenderLayer(SystemManagers managers, Layer layer, bool prerender = true)
    {
        //////////////////Early Out////////////////////////////////
        if (layer.Renderables.Count == 0)
        {
            return;
        }
        ///////////////End Early Out///////////////////////////////

        if (prerender)
        {
            PreRender(layer.Renderables);
        }


        layer.SortRenderables();

        // Build phase: flatten the (already Z-sorted) layer into a sequence of DrawCommands.
        // Submit phase: walk that sequence, issuing the actual SpriteBatch / orchestrator
        // calls. Splitting these phases is what #2879's batch-grouped orderer needs — and
        // by itself it produces byte-identical output via HierarchicalOrderer (the default).
        // The render-target bake shares the same build-then-submit shape via SubmitBake; the
        // recursive Render/Draw helpers below remain only for the GumBatch immediate-mode path.
        // The list is built before the SpriteBatch begins so a manual-mode container the list
        // draws can be baked first; a bake changes the render target, which cannot happen once
        // the batch has begun.
        if (SiblingOrdering is ILayerClipBoundsOrderer layerOrderer)
        {
            layerOrderer.BuildDrawList(layer, _scratchCommands,
                new ClipBoundsSource(mCamera, layer).WithOffscreenCullMargin(OffscreenCullMarginInPixels));
        }
        else
        {
            SiblingOrdering.BuildDrawList(layer, _scratchCommands, mCamera);
        }
        BakeManualContainersInDrawList(_scratchCommands);

        spriteRenderer.BeginSpriteBatch(mRenderStateVariables, layer, BeginType.Push, mCamera, null);
        Submit(_scratchCommands, managers, layer);

        _batchOrchestrator.FlushAndReset(managers);

#if !NET8_0_OR_GREATER
        spriteRenderer.EndSpriteBatch();
#else
        // The full EndSpriteBatch pop (with its End()/currentParameters reset) is intentionally
        // skipped on NET8+ — the frame-level ForceEnd flushes instead. But the matching
        // BeginSpriteBatch(Push) above still adds a state-stack entry, so without balancing it here
        // mStateStack grows one entry per layer per frame on the Draw(Layer)/Draw(List<Layer>) paths
        // that never run the per-frame ClearPerformanceRecordingVariables reset — an unbounded leak
        // rooted by the long-lived Renderer (#3515). Remove just the pushed entry, preserving the
        // NET8+ currentParameters carry-over that the frame-level flush relies on.
        spriteRenderer.RemoveLastStateStackEntry();
#endif
    }


    // Immediate mode calls:
    /// <summary>
    /// How <see cref="Draw(IRenderableIpso)"/> calls between a <see cref="Begin"/>/<see cref="End"/>
    /// pair are submitted. Mirrors MonoGame's own <c>SpriteSortMode.Immediate</c>/<c>Deferred</c>
    /// distinction for the same reason: batching needs more than one draw visible at once.
    /// </summary>
    public enum GumBatchDrawMode
    {
        /// <summary>
        /// Each <see cref="Draw(IRenderableIpso)"/> call submits immediately, in call order. The
        /// default - existing behavior for every caller that doesn't opt into <see cref="Deferred"/>.
        /// </summary>
        Immediate,

        /// <summary>
        /// <see cref="Draw(IRenderableIpso)"/> calls accumulate instead of submitting immediately.
        /// At <see cref="End"/> they are stable-sorted by <c>IRenderableIpso.Z</c> (same
        /// algorithm as <see cref="Layer.SortRenderables"/>) and run through the active
        /// <see cref="SiblingOrdering"/> as if they were siblings in one layer, so separate
        /// <see cref="Draw(IRenderableIpso)"/> calls can batch together (e.g. with
        /// <see cref="BatchKeyGroupedOrderer"/>). A raw draw issued directly on the wrapped
        /// <c>SpriteBatch</c> between <see cref="Begin"/> and <see cref="End"/> no longer shares a
        /// submission-order guarantee with Gum's own (now-deferred) draws - the same caveat
        /// MonoGame gives for its own <c>SpriteSortMode.Deferred</c>.
        /// </summary>
        Deferred,
    }

    public void Begin(Microsoft.Xna.Framework.Matrix? spriteBatchMatrix = null, GumBatchDrawMode mode = GumBatchDrawMode.Immediate)
    {
        _immediateModeDrawMode = mode;
        TryResetPerformanceStatsForHostFrame();
        // A stack, so nested Begin/End cycles each close their own scope; only the outermost records.
        _immediateModeDrawCountStarts.Push(EnterDrawCountScope());

        spriteRenderer.ForcedMatrix = spriteBatchMatrix;
        spriteRenderer.BeginSpriteBatch(mRenderStateVariables, _layers[0], BeginType.Push, mCamera, null);
    }


    public void Draw(IRenderableIpso renderable)
    {
        // The layered Draw paths run a full PreRender pass on layer.Renderables before
        // BeginSpriteBatch (see Draw(SystemManagers, Layer) and RenderLayer). That pass is
        // what fires hooks like RenderableShapeBase.PreRender -> AposShapeRuntime.PreRender,
        // which is where the runtime's StrokeWidth (and ScreenPixel resolution) gets pushed
        // onto the contained renderable.
        //
        // The GumBatch entry path (Renderer.Begin/Draw/End) had no equivalent walk, so any
        // GumBatch consumer (FRB2 GumRenderBatch, immediate-mode samples) saw shape runtimes
        // render with their renderable's default values. Invoke the PreRender walk here.
        //
        // We deliberately do NOT do the IsRenderTarget rendering pass here: BeginSpriteBatch
        // has already started the outer SpriteBatch by the time we arrive, and
        // RenderToRenderTarget would change the render target and start its own SpriteBatch
        // cycle, breaking the outer one. Callers bake render targets with PreRenderRoots before
        // Begin; one drawn here unbaked is reported once (TryReportUnbakedGumBatchRenderTarget).
        InvokePreRenderRecursively(renderable);

        if (_immediateModeDrawMode == GumBatchDrawMode.Deferred)
        {
            // Accumulate instead of submitting now. Flushed at End() via the same
            // SortByZ + SiblingOrdering.BuildDrawList + Submit pipeline RenderLayer uses, so
            // draws from separate Draw() calls in this cycle can batch together.
            _deferredImmediateModeRoots.Add(renderable);
        }
        else
        {
            ContainerAlpha.Current = ContainerAlpha.ForRoot(renderable);
            Draw(OwnManagers, _layers[0], renderable);
            ContainerAlpha.Current = 1;
        }
    }

    private void InvokePreRenderRecursively(IRenderableIpso renderable)
    {
        if (!renderable.Visible && !renderable.IsRenderTarget)
        {
            return;
        }

        renderable.PreRender(OwnManagers);

        var children = renderable.Children;
        if (children != null)
        {
            var count = children.Count;
            for (int i = 0; i < count; i++)
            {
                InvokePreRenderRecursively(children[i]);
            }
        }
    }

    public void End()
    {
        // Checked before any flush or draw-count bookkeeping so a stray End leaves no state behind.
        if (spriteRenderer.RenderStateStackDepth == 0)
        {
            throw new InvalidOperationException(SpriteBatchStack.EndWithoutBeginMessage);
        }

        if (_deferredImmediateModeRoots.Count > 0)
        {
            try
            {
                Layer.SortByZ(_deferredImmediateModeRoots);
                SiblingOrdering.BuildDrawList(
                    _deferredImmediateModeRoots, _deferredImmediateModeCommands, new ClipBoundsSource(mCamera, _layers[0]).WithOffscreenCullMargin(OffscreenCullMarginInPixels));
                Submit(_deferredImmediateModeCommands, OwnManagers, _layers[0]);
            }
            finally
            {
                // Both lists must be dropped even when a renderable's Render throws out of Submit.
                // Otherwise the next End() re-submits this cycle's roots on top of its own - a
                // stale draw in whatever frame follows an exception the game catches and continues
                // from (#4584). Clearing the commands here also releases this cycle's renderable
                // references instead of holding them until the next BuildDrawList overwrites them.
                _deferredImmediateModeRoots.Clear();
                _deferredImmediateModeCommands.Clear();
            }
        }

        // Mirror RenderLayer's end-of-walk: flush any pending custom batch and reset state
        // before ending SpriteBatch. Without this, the next Renderer.Begin cycle inherits
        // the dangling owner/key — causing custom-batch draws (e.g. Apos.Shapes shapes)
        // to leak across cycles and flush at non-deterministic times. This matters most
        // for consumers that do many small Begin/End cycles (FRB2's GumRenderable, the
        // immediate-mode samples).
        _batchOrchestrator.FlushAndReset(OwnManagers);

        spriteRenderer.EndSpriteBatch();

        // Cleared only once everything this cycle submits has gone through. Every
        // re-BeginSpriteBatch (a clip enter/exit, an orchestrator flush) composes ForcedMatrix
        // into the transform it hands the SpriteBatch, and in Deferred mode all of those happen
        // inside the Submit above - so clearing any earlier drops the caller's matrix on exactly
        // the draws that needed it. Begin always reassigns it (null included), so no cycle can
        // inherit a stale matrix from this one.
        spriteRenderer.ForcedMatrix = null;

        // Only the outermost scope records, so a nested Begin/End or a render-target bake during
        // Draw(SystemManagers) does not add draw calls the enclosing delta already contains.
        if (_immediateModeDrawCountStarts.Count > 0)
        {
            ExitDrawCountScope(_immediateModeDrawCountStarts.Pop());
        }
    }


    private void PreRender(IList<IRenderableIpso> renderables)
    {
#if FULL_DIAGNOSTICS
        if (renderables == null)
        {
            throw new ArgumentNullException("renderables");
        }
#endif

        var count = renderables.Count;
        if(count== 0)
        {
            return;
        }

        EnsureReferencedRenderTargetsCollected();

        for (int i = 0; i < count; i++)
        {
            var renderable = renderables[i];
            bool shouldBakeRenderTarget = ShouldRenderToRenderTarget(renderable);
            if (renderable.Visible || shouldBakeRenderTarget)
            {

                renderable.PreRender(OwnManagers);

                if (shouldBakeRenderTarget && TryGetManualBakePlan(renderable, out ManualBakePlan plan))
                {
                    PreRenderManualContainer(renderable, plan);
                    continue;
                }

                // Some Gum objects, like GraphicalUiElements, may not have children if the object hasn't
                // yet been assigned a visual. Just skip over it...
                if ((renderable.Visible || shouldBakeRenderTarget) && renderable.Children != null)
                {
                    PreRenderChildren(renderable);
                }
                if (shouldBakeRenderTarget)
                {
                    RenderToRenderTarget(renderable, OwnManagers);
                }
            }
        }
    }

    private void PreRenderChildren(IRenderableIpso container)
    {
        if (!container.IsRenderTarget)
        {
            PreRender(container.Children);
            return;
        }

        _preRenderRenderTargetDepth++;
        try
        {
            PreRender(container.Children);
        }
        finally
        {
            _preRenderRenderTargetDepth--;
        }
    }

    /// <summary>What a manual-mode container needs this frame: the whole-bounds pixel size, zoom and refresh version.</summary>
    private readonly struct ManualBakePlan
    {
        public ManualBakePlan(IRenderTargetRenderable settings, IRenderableIpso owner, int width, int height, float zoom)
        {
            Settings = settings;
            Owner = owner;
            Width = width;
            Height = height;
            Zoom = zoom;
        }

        public IRenderTargetRenderable Settings { get; }
        public IRenderableIpso Owner { get; }
        public int Width { get; }
        public int Height { get; }
        public float Zoom { get; }
        public int RefreshVersion => Settings.RenderTargetRefreshVersion;
        public bool HasArea => Width > 0 && Height > 0;
    }

    // Past this a whole-bounds cache is not attempted (a texture this large fails on many devices), and the
    // container keeps today's every-frame behavior, which only bakes the part inside the camera.
    private const int MaxManualRenderTargetSize = 8192;

    // The largest side a texture is guaranteed to have on the profile (XNA's documented limits), never above
    // MaxManualRenderTargetSize. A bigger container takes the every-frame path.
    internal static int GetMaxManualRenderTargetSize(GraphicsProfile profile) =>
        profile == GraphicsProfile.Reach ? 2048 : System.Math.Min(4096, MaxManualRenderTargetSize);

    private static IRenderTargetRenderable? GetRenderTargetRenderable(IRenderableIpso renderable) =>
        (renderable as IRenderTargetRenderable)
        ?? ((renderable as Gum.Wireframe.GraphicalUiElement)?.RenderableComponent as IRenderTargetRenderable);

    // True when the container is in manual mode and small enough to cache whole.
    private bool TryGetManualBakePlan(IRenderableIpso renderable, out ManualBakePlan plan)
    {
        plan = default;
        IRenderTargetRenderable? settings = GetRenderTargetRenderable(renderable);
        if (settings == null || settings.RenderTargetRefreshMode != RenderTargetRefreshMode.Manual)
        {
            return false;
        }

        float zoom = Camera.Zoom;
        int width = Math.MathFunctions.RoundToInt((renderable.GetAbsoluteRight() - renderable.GetAbsoluteLeft()) * zoom);
        int height = Math.MathFunctions.RoundToInt((renderable.GetAbsoluteBottom() - renderable.GetAbsoluteTop()) * zoom);
        int maxSize = GetMaxManualRenderTargetSize(InitializedGraphicsDevice.GraphicsProfile);
        if (width > maxSize || height > maxSize)
        {
            return false;
        }

        plan = new ManualBakePlan(settings, ResolveRenderTargetCacheOwner(renderable), width, height, zoom);
        return true;
    }

    // A container outside the camera is not drawn, so it is not baked and its cache is released. A turned
    // container's rectangle is not on the screen axes, so it always counts as on camera.
    private bool IsOnCamera(IRenderableIpso renderable)
    {
        if (renderable.IsRenderTargetTurned())
        {
            return true;
        }

        return renderable.GetAbsoluteLeft() < Camera.AbsoluteRight
            && renderable.GetAbsoluteRight() > Camera.AbsoluteLeft
            && renderable.GetAbsoluteTop() < Camera.AbsoluteBottom
            && renderable.GetAbsoluteBottom() > Camera.AbsoluteTop;
    }

    // Whether the draw list of the enclosing render-target bake leaves this renderable out: a clipping container
    // between it and that render target does not overlap its bounds. Mirrors the
    // orderer's off-screen cull in world space; a turned container is never judged culled.
    private static bool IsClippedAwayInsideAncestorBake(IRenderableIpso renderable)
    {
        if (!CameraScissorExtensions.CullOffscreenWhenClipped || renderable.IsRenderTargetTurned())
        {
            return false;
        }

        float left = renderable.GetAbsoluteLeft();
        float right = renderable.GetAbsoluteRight();
        float top = renderable.GetAbsoluteTop();
        float bottom = renderable.GetAbsoluteBottom();

        for (IRenderableIpso? ancestor = renderable.Parent; ancestor != null; ancestor = ancestor.Parent)
        {
            if (ancestor.IsRenderTarget)
            {
                return false;
            }

            if (ancestor.ClipsChildren
                && (right <= ancestor.GetAbsoluteLeft() || left >= ancestor.GetAbsoluteRight()
                    || bottom <= ancestor.GetAbsoluteTop() || top >= ancestor.GetAbsoluteBottom()))
            {
                return true;
            }
        }

        return false;
    }

    private CachedRenderTargetImage? GetValidManualImage(in ManualBakePlan plan) =>
        renderTargetService.GetValidImage(plan.Owner, plan.Width, plan.Height, plan.Zoom, plan.RefreshVersion);

    // PreRender of a manual container. A valid cache skips the whole subtree (its children are not drawn
    // this frame). A container the main pass will draw is baked when that pass's draw list is built, because
    // only then is it known to be drawn (not clipped away); one drawn inside an ancestor's bake, or read by a
    // Sprite.RenderTargetTextureSource, is baked here, post-order like every other nested bake.
    private void PreRenderManualContainer(IRenderableIpso renderable, in ManualBakePlan plan)
    {
        if (!plan.HasArea || GetValidManualImage(plan) != null)
        {
            return;
        }

        bool nested = _preRenderRenderTargetDepth > 0;
        EnsureReferencedRenderTargetsCollected();
        bool referenced = _referencedRenderTargetOwners.Contains(plan.Owner);
        if (nested && !referenced && IsClippedAwayInsideAncestorBake(renderable))
        {
            // The ancestor's bake never draws it, so baking would only build a target the sweep then releases.
            return;
        }

        if (nested || referenced)
        {
            BakeManualContainer(renderable, plan);
        }
    }

    private void BakeManualContainersInDrawList(List<DrawCommand> commands)
    {
        int count = commands.Count;
        for (int i = 0; i < count; i++)
        {
            DrawCommand command = commands[i];
            IRenderableIpso target = command.Target;
            if (command.Kind != DrawCommandKind.DrawRenderable || !target.IsRenderTarget)
            {
                continue;
            }

            if (TryGetManualBakePlan(target, out ManualBakePlan plan)
                && plan.HasArea && IsOnCamera(target) && GetValidManualImage(plan) == null)
            {
                BakeManualContainer(target, plan);
            }
        }
    }

    private void BakeManualContainer(IRenderableIpso renderable, in ManualBakePlan plan)
    {
        if (renderable.Children != null)
        {
            PreRenderChildren(renderable);
        }

        RenderToManualRenderTarget(renderable, plan, OwnManagers);
    }

    private void EnsureReferencedRenderTargetsCollected()
    {
        if (_referencedRenderTargetsCollectedForHostFrame)
        {
            return;
        }

        _referencedRenderTargetOwners.Clear();
        for (int i = 0; i < _layers.Count; i++)
        {
            CollectReferencedRenderTargets(_layers[i].Renderables);
        }

        _referencedRenderTargetsCollectedForHostFrame = true;
    }

    private void CollectReferencedRenderTargets(IList<IRenderableIpso> renderables)
    {
        int count = renderables.Count;
        for (int i = 0; i < count; i++)
        {
            IRenderableIpso renderable = renderables[i];
            if (renderable.Visible && renderable is IRenderTargetTextureReferencer textureReferencer &&
                textureReferencer.RenderTargetTextureSource != null)
            {
                _referencedRenderTargetOwners.Add(
                    ResolveRenderTargetCacheOwner(textureReferencer.RenderTargetTextureSource));
            }

            if (renderable.Visible && renderable.Children != null)
            {
                CollectReferencedRenderTargets(renderable.Children);
            }
        }
    }

    private bool ShouldRenderToRenderTarget(IRenderableIpso renderable)
    {
        if (!renderable.IsRenderTarget)
        {
            return false;
        }

        if (renderable.Visible)
        {
            return true;
        }

        EnsureReferencedRenderTargetsCollected();
        return _referencedRenderTargetOwners.Contains(ResolveRenderTargetCacheOwner(renderable));
    }

    /// <summary>
    /// Returns the baked offscreen render target cached for the given render-target container, or
    /// null if none exists. A <see cref="Sprite"/> pulls its
    /// <see cref="Sprite.RenderTargetTextureSource"/> content through this at draw time — the sprite's
    /// pixel source. Mirrors raylib's <c>Renderer.TryGetBakedRenderTargetFor</c>.
    /// </summary>
    public RenderTarget2D? TryGetBakedRenderTargetFor(IRenderableIpso container)
    {
        // A manual container's cached image is the post-effect result, and a sprite reading it counts as drawing it.
        if (TryGetManualBakePlan(container, out ManualBakePlan plan))
        {
            CachedRenderTargetImage? image = plan.HasArea ? GetValidManualImage(plan) : null;
            if (image == null)
            {
                return null;
            }

            renderTargetService.MarkUsed(plan.Owner);
            return image.Texture;
        }

        return renderTargetService.GetExistingRenderTarget(ResolveRenderTargetCacheOwner(container));
    }

    private static IRenderableIpso ResolveRenderTargetCacheOwner(IRenderableIpso source)
    {
        if (source is GraphicalUiElement gue && gue.RenderableComponent is IRenderableIpso contained)
        {
            return contained;
        }

        return source;
    }

    GumBatch? gumBatch;

    // True only while RenderToRenderTarget's nested Draw call is baking a subtree over a
    // transparent clear. Tells AdjustRenderStates/AdjustNonClipRenderStates to substitute
    // _bakeToRenderTargetBlendState wherever a renderable would otherwise resolve to
    // NormalBlendState (#1696).
    bool _isBakingRenderTarget = false;

    /// <summary>
    /// True while <see cref="RenderToRenderTarget"/> is baking a render-target container's
    /// children. Batchers that resolve their own blend (Apos.Shapes) read this to apply
    /// <see cref="AdjustBlendStateForRenderTargetBake"/>.
    /// </summary>
    public bool IsBakingRenderTarget => _isBakingRenderTarget;

    /// <summary>
    /// Set while drawing a frame into a target cleared to transparent that is saved as an image (the tool's
    /// Export as Image, <c>gumcli screenshot</c>). Every draw then uses the blend states of a render-target
    /// bake, so the target ends up holding premultiplied color with correct alpha, the same as a
    /// render-target container's own target. The caller un-premultiplies the pixels before saving a
    /// straight-alpha PNG. Without it the straight pipeline's NonPremultiplied blend writes alpha as
    /// srcA * srcA over the transparent clear.
    /// </summary>
    public bool IsDrawingToTransparentTarget { get; set; }

    /// <summary>
    /// Whether draws use the render-target bake blend states (<see cref="AdjustBlendStateForRenderTargetBake"/>):
    /// while baking a render-target container, or while <see cref="IsDrawingToTransparentTarget"/>.
    /// </summary>
    public bool UsesRenderTargetBakeBlendStates => _isBakingRenderTarget || IsDrawingToTransparentTarget;

    // #5696: bake targets carry a stencil buffer only when something baked into them draws through
    // it (alpha-mask shapes). A nested render target bakes into its own target, so it ends the scan.
    private static bool SubtreeRequiresStencil(IRenderableIpso container)
    {
        var children = container.Children;
        if (children == null)
        {
            return false;
        }

        for (int i = 0; i < children.Count; i++)
        {
            IRenderableIpso child = children[i];
            if (!child.Visible)
            {
                continue;
            }

            IRenderableIpso resolved = ResolveRenderTargetCacheOwner(child);
            if (resolved is IStencilRenderable { RequiresStencilBuffer: true })
            {
                return true;
            }

            if (!child.IsRenderTarget && SubtreeRequiresStencil(child))
            {
                return true;
            }
        }

        return false;
    }

    // Once per Renderer (one per SystemManagers, so in practice once per GraphicsDevice): the
    // back buffer's usage is a device setting, and a game that draws every frame would otherwise
    // repeat the message every frame. After the first report this is a single bool test.
    private bool _hasReportedDiscardingRestoreTarget;

    /// <summary>
    /// #6461: baking an IsRenderTarget container switches to its render target and then back to
    /// whatever was bound (the back buffer, or a user render target). If that target uses
    /// <see cref="RenderTargetUsage.DiscardContents"/> the device clears it on the switch back, so
    /// everything drawn before Gum in the frame disappears. Gum does not change the setting (it is
    /// the game's), so this reports it, once, through the same channel as Gum's other runtime
    /// warnings. Returns true only for the call that reported.
    /// </summary>
    internal bool TryReportDiscardingRestoreTarget(Texture? restoreTarget) =>
        TryReportDiscardingRestoreTarget(
            restoreTarget is RenderTarget2D boundTarget
                ? boundTarget.RenderTargetUsage
                : InitializedGraphicsDevice.PresentationParameters.RenderTargetUsage);

    internal bool TryReportDiscardingRestoreTarget(RenderTargetUsage restoreTargetUsage)
    {
        if (_hasReportedDiscardingRestoreTarget || restoreTargetUsage != RenderTargetUsage.DiscardContents)
        {
            return false;
        }

        _hasReportedDiscardingRestoreTarget = true;
        CustomSetPropertyOnRenderable.RaisePropertyAssignmentError(
            "An IsRenderTarget container (or TextRenderingMode.RenderTarget text) is being drawn while the render target Gum returns to " +
            "discards its contents, so anything drawn before Gum in this frame will be cleared. " +
            "Set RenderTargetUsage.PreserveContents on the back buffer " +
            "(graphics.PreparingDeviceSettings, PresentationParameters.RenderTargetUsage) or on " +
            "the render target you draw into to keep it.");
        return true;
    }

    private bool _hasReportedUnbakedGumBatchRenderTarget;

    /// <summary>
    /// #9410: an IsRenderTarget container drawn through GumBatch that nothing baked draws an empty target.
    /// Reports it once per Renderer through the same channel as Gum's other runtime warnings. Returns true only
    /// for the call that reported.
    /// </summary>
    internal bool TryReportUnbakedGumBatchRenderTarget()
    {
        if (_hasReportedUnbakedGumBatchRenderTarget)
        {
            return false;
        }

        _hasReportedUnbakedGumBatchRenderTarget = true;
        CustomSetPropertyOnRenderable.RaisePropertyAssignmentError(
            "An IsRenderTarget container is being drawn through GumBatch without being baked this frame, so it draws " +
            "empty. Call Renderer.PreRenderRoots with the roots before GumBatch.Begin.");
        return true;
    }

    // The render-target container whose subtree is being baked right now, null outside a bake.
    // A clip rectangle drawn inside the bake of a turned container is expressed in the container's
    // upright space, not in the world (#6618).
    private IRenderableIpso? _bakedContainer;

    // Holds the one binding GetBoundRenderTarget reads into, so asking which target is bound does
    // not allocate an array per bake (#7619).
    private RenderTargetBinding[]? _boundTargetScratch;

    /// <summary>
    /// The first render target currently bound to the device, or null when the back buffer is.
    /// </summary>
    internal Texture? GetBoundRenderTarget()
    {
        GraphicsDevice device = InitializedGraphicsDevice;
#if MONOGAME
        // GetRenderTargets() returns a new array on every call. The overload that fills a caller's
        // array needs one of the exact length, so only the common single-target case uses it.
        int targetCount = device.RenderTargetCount;
        if (targetCount == 0)
        {
            return null;
        }

        if (targetCount == 1)
        {
            RenderTargetBinding[] scratch = _boundTargetScratch ??= new RenderTargetBinding[1];
            device.GetRenderTargets(scratch);
            Texture? bound = scratch[0].RenderTarget;
            scratch[0] = default;
            return bound;
        }
#endif
        return device.GetRenderTargets().FirstOrDefault().RenderTarget;
    }

    private void RenderToRenderTarget(IRenderableIpso renderable, SystemManagers systemManagers)
    {
        // Cache key must match what TryGetBakedRenderTargetFor resolves for a
        // RenderTargetTextureSource reference (#3451) — always the contained renderable, not the
        // GraphicalUiElement wrapper a nested container is walked as (#816). Unresolved, a nested
        // source bakes under the wrapper while the referencing Sprite looks up the raw renderable
        // and misses.
        bool wholeBounds = BakesWholeBounds(renderable);
        var renderTarget = renderTargetService.GetRenderTargetFor(
            InitializedGraphicsDevice, ResolveRenderTargetCacheOwner(renderable), Camera,
            needsStencil: SubtreeRequiresStencil(renderable), clampToCamera: !wholeBounds);

        if(renderTarget != null)
        {
            BakeSubtreeInto(renderable, systemManagers, renderTarget, clampToCamera: !wholeBounds, effectSource: null);
        }
    }

    // An every-frame container normally bakes only its on-camera part. One read by a visible
    // RenderTargetTextureSource bakes its whole bounds, because the reader shows all of it wherever the
    // container is (#8987); so does one inside such a container's bake, whose camera is that container's whole
    // rectangle rather than the screen. Past the profile's texture size limit the camera clamp stays, and a
    // container inside a clamped bake is clamped too. The bake and the draw both ask this, so the target size
    // and the draw origin agree.
    private bool BakesWholeBounds(IRenderableIpso renderable)
    {
        EnsureReferencedRenderTargetsCollected();
        if (_referencedRenderTargetOwners.Count == 0)
        {
            return false;
        }

        int maxSize = GetMaxManualRenderTargetSize(InitializedGraphicsDevice.GraphicsProfile);
        float zoom = Camera.Zoom;
        // Walks the chain of enclosing render targets: each one bakes inside the next, so every one up to the
        // referenced container must fit the limit.
        for (IRenderableIpso? current = renderable; current != null; current = current.Parent)
        {
            if (!current.IsRenderTarget)
            {
                continue;
            }

            if (Math.MathFunctions.RoundToInt((current.GetAbsoluteRight() - current.GetAbsoluteLeft()) * zoom) > maxSize
                || Math.MathFunctions.RoundToInt((current.GetAbsoluteBottom() - current.GetAbsoluteTop()) * zoom) > maxSize)
            {
                return false;
            }

            if (_referencedRenderTargetOwners.Contains(ResolveRenderTargetCacheOwner(current)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Bakes a <see cref="RenderTargetRefreshMode.Manual"/> container into its cached image: the whole
    /// bounds, not clamped to the camera, so the image stays complete when the container scrolls or the
    /// camera moves. With a render-target effect the children go into a pooled scratch target first and the
    /// effect is applied once while writing the final image; without one the children bake straight into it.
    /// </summary>
    private void RenderToManualRenderTarget(IRenderableIpso renderable, in ManualBakePlan plan, SystemManagers systemManagers)
    {
        bool needsStencil = SubtreeRequiresStencil(renderable);
        Effect? effect = plan.Settings.RenderTargetEffect as Effect;

        // With an effect the final image needs no stencil: only the children draw through it.
        RenderTarget2D? image = renderTargetService.AcquireImageTarget(
            InitializedGraphicsDevice, plan.Owner, plan.Width, plan.Height, needsStencil && effect == null);
        if (image == null)
        {
            return;
        }

        if (effect == null)
        {
            BakeSubtreeInto(renderable, systemManagers, image, clampToCamera: false, effectSource: null);
        }
        else
        {
            RenderTarget2D scratch = _scratchRenderTargets.Get(InitializedGraphicsDevice, plan.Width, plan.Height, needsStencil);
            BakeSubtreeInto(renderable, systemManagers, scratch, clampToCamera: false, effectSource: null);
            BakeSubtreeInto(renderable, systemManagers, image, clampToCamera: false, effectSource: scratch);
        }

        renderTargetService.CommitImage(plan.Owner, image, plan.Zoom, plan.RefreshVersion);
    }

    /// <summary>
    /// Binds <paramref name="renderTarget"/>, rebases the camera onto the container, and draws into it either the
    /// container's subtree or, with <paramref name="effectSource"/>, that already baked texture through the
    /// container's render-target effect. The previous target and camera are restored afterwards.
    /// </summary>
    private void BakeSubtreeInto(IRenderableIpso renderable, SystemManagers systemManagers, RenderTarget2D renderTarget,
        bool clampToCamera, RenderTarget2D? effectSource)
    {
        Texture? oldRenderTarget = GetBoundRenderTarget();
        var oldCameraWidth = Camera.ClientWidth;
        var oldCameraHeight = Camera.ClientHeight;
        var oldCameraClientLeft = Camera.ClientLeft;
        var oldCameraClientTop = Camera.ClientTop;

        var oldCameraX = Camera.X;
        var oldCameraY = Camera.Y;
        var oldViewport = InitializedGraphicsDevice.Viewport;

        if (effectSource == null)
        {
            RenderTargetBakeCount++;
        }

        // The target restored after the bake is the one currently bound: a user render target,
        // or the back buffer when none is.
        TryReportDiscardingRestoreTarget(oldRenderTarget);

        InitializedGraphicsDevice.SetRenderTarget(renderTarget);

        InitializedGraphicsDevice.Clear(Microsoft.Xna.Framework.Color.Transparent);

        var oldX = renderable.GetAbsoluteLeft();
        var oldY = renderable.GetAbsoluteTop();

        var cameraLeft = Camera.AbsoluteLeft;
        var cameraTop = Camera.AbsoluteTop;


        Camera.ClientWidth = (int)renderTarget.Width;
        Camera.ClientHeight = (int)renderTarget.Height;
        Camera.ClientLeft = 0;
        Camera.ClientTop = 0;

        // A turned container bakes its whole rectangle, so its target is never clamped to the
        // camera (see GetRenderTargetBounds).
        bool isTurned = renderable.IsRenderTargetTurned();
        var left = isTurned || !clampToCamera ? oldX : System.Math.Max(cameraLeft, oldX);
        var top = isTurned || !clampToCamera ? oldY : System.Math.Max(cameraTop, oldY);

        Camera.X = left;
        Camera.Y = top;
        if(Camera.CameraCenterOnScreen == CameraCenterOnScreen.Center)
        {
            Camera.X += (renderTarget.Width / 2.0f)/Camera.Zoom;
            Camera.Y += (renderTarget.Height / 2.0f) / Camera.Zoom;
        }

        // Internally the sprite rendering system snaps to the pixel, so we need to do the same thing:

        var effectivePixelOffsetX = Camera.PixelPerfectOffsetX;
        var effectivePixelOffsetY = Camera.PixelPerfectOffsetY;

        // CurrentZoom only becomes meaningful once a SpriteBatch has begun, but the bake runs
        // in PreRender — before the frame's first BeginSpriteBatch. Fall back to the camera's
        // own zoom so the snap below doesn't divide by zero and push Camera.X/Y to NaN, which
        // then propagates into every world->screen scissor computed inside the bake.
        var snapZoom = CurrentZoom > 0 ? CurrentZoom : Camera.Zoom;

        Camera.X = Math.MathFunctions.RoundToInt(Camera.X * snapZoom) / snapZoom + effectivePixelOffsetX / snapZoom;
        Camera.Y = Math.MathFunctions.RoundToInt(Camera.Y * snapZoom) / snapZoom + effectivePixelOffsetY / snapZoom;


        gumBatch = gumBatch ?? new GumBatch(OwnManagers);


        // Children draw turned by the container's absolute rotation; turning them back about the
        // container's origin bakes them upright, and DrawRenderTargetToScreen turns the whole
        // image (#6602). Gum rotation is counterclockwise, which is CreateRotationZ(-angle) on a
        // Y-down screen, so undoing it is +angle. The effect pass draws one upright image, so it
        // takes no turn.
        var absoluteRotation = renderable.GetAbsoluteRotation();
        Microsoft.Xna.Framework.Matrix? undoRotation = null;
        if (absoluteRotation != 0 && effectSource == null)
        {
            undoRotation =
                Microsoft.Xna.Framework.Matrix.CreateTranslation(-oldX, -oldY, 0) *
                Microsoft.Xna.Framework.Matrix.CreateRotationZ(Microsoft.Xna.Framework.MathHelper.ToRadians(absoluteRotation)) *
                Microsoft.Xna.Framework.Matrix.CreateTranslation(oldX, oldY, 0);
        }
        gumBatch.Begin(undoRotation);

        if (effectSource != null)
        {
            // The image lands at the camera's origin, which is the container's snapped top-left. A premultiplied
            // blend over the transparent clear leaves the effect's output unchanged.
            IRenderTargetRenderable? effectOwner = GetRenderTargetRenderable(renderable);
            BlitRenderTarget(renderable, effectOwner, effectSource, new Rectangle(0, 0, effectSource.Width, effectSource.Height),
                Camera.AbsoluteLeft, Camera.AbsoluteTop, alpha: 255, rotation: 0,
                effectOwner?.RenderTargetEffect as Effect, BlendState.AlphaBlend, systemManagers, _layers[0]);
        }
        else
        {
            //gumBatch.Draw(renderable);
            //systemManagers.Renderer.Draw(renderable);
            // Children with the default (unconfigured) blend would otherwise resolve to
            // NormalBlendState, whose alpha factors square alpha over the transparent clear
            // above. _isBakingRenderTarget tells AdjustRenderStates/AdjustNonClipRenderStates to
            // substitute the bake-safe blend for that case instead (#1696). A child with an
            // explicitly custom BlendState is unaffected, same as the composite-back override.
            // A plain set/reset is safe: PreRender bakes post-order (a nested render target is baked
            // before its parent starts) and SubmitBake only blits an already-baked nested target, so
            // a bake never starts inside another one (#5677).
            _isBakingRenderTarget = true;
            _bakedContainer = renderable;
            SubmitBake(renderable, systemManagers, _layers[0]);
            _bakedContainer = null;
            _isBakingRenderTarget = false;
        }

        gumBatch.End();
        InitializedGraphicsDevice.SetRenderTarget(oldRenderTarget as RenderTarget2D);

        Camera.ClientWidth = oldCameraWidth;
        Camera.ClientHeight = oldCameraHeight;
        Camera.X = oldCameraX;
        Camera.Y = oldCameraY;
        Camera.ClientLeft = oldCameraClientLeft;
        Camera.ClientTop = oldCameraClientTop;

        InitializedGraphicsDevice.Viewport = oldViewport;

        // Uncomment this to test saving...
        //if (!System.IO.File.Exists("Output.png"))
        //{
        //    using var stream = System.IO.File.OpenWrite("Output.png");
        //    renderTarget.SaveAsPng(stream, renderTarget.Width, renderTarget.Height);
        //}
    }

    /// <summary>
    /// Bake submit phase: draws a render-target container and its subtree into the offscreen target
    /// <see cref="RenderToRenderTarget"/> has already bound. The subtree goes through
    /// <see cref="SiblingOrdering"/>'s subtree entry point so the bake shares the main pass's
    /// visibility, off-screen-cull, clip and traversal semantics instead of running its own
    /// recursive walk (#4154). <see cref="RenderToRenderTarget"/> has already rebased the camera
    /// into render-target-local space, so the scissor and cull-bounds mappings are the ordinary
    /// camera ones.
    /// </summary>
    private void SubmitBake(IRenderableIpso container, SystemManagers managers, Layer layer)
    {
        bool clips = container.ClipsChildren;
        if (clips)
        {
            BeginClipScope(layer, container, managers);
        }

        // The container's own visual bakes first: a runtime container's InvisibleRenderable draws
        // nothing, but the editor's LineRectangle-backed container draws its outline.
        AdjustNonClipRenderStates(mRenderStateVariables, layer, container, managers);
        _batchOrchestrator.OnRenderable(container, managers);
        container.Render(managers);

        var children = container.Children;
        if (children != null && children.Count > 0)
        {
            SiblingOrdering.BuildDrawList(children, _bakeCommands, new ClipBoundsSource(Camera, layer, container).WithOffscreenCullMargin(OffscreenCullMarginInPixels));
            Submit(_bakeCommands, managers, layer);
        }

        if (clips)
        {
            EndClipScope(layer, container, managers);
        }
    }

    private void Render(IList<IRenderableIpso> whatToRender, SystemManagers managers, Layer layer)
    {
        var count = whatToRender.Count;
        for (int i = 0; i < count; i++)
        {
            var renderable = whatToRender[i];
            Draw(managers, layer, renderable);
        }
    }


    Sprite renderTargetRenderableSprite = new Sprite((Texture2D?)null);

    readonly BatchOrchestrator _batchOrchestrator = new();

    // Reused across layers and frames so the build phase does not allocate per frame
    // after warm-up. The renderer owns the buffer; the orderer writes into it.
    readonly List<DrawCommand> _scratchCommands = new List<DrawCommand>();

    // Separate buffer for the render-target bake so a bake can never stomp the main pass's
    // in-flight command list. Bakes run post-order in PreRender and are never re-entrant, so a
    // single buffer serves all of them.
    readonly List<DrawCommand> _bakeCommands = new List<DrawCommand>();

    // Tracks clip state during Submit so EndClip can restore the rect that BeginClip saw.
    // Balanced by construction (the orderer always emits matched BeginClip/EndClip pairs),
    // so this is empty at the end of every Submit call.
    readonly Stack<Rectangle?> _clipScopeStack = new Stack<Rectangle?>();

    // The ClipMode.Bounds rectangle the legacy walk is inside, in scissor space; null outside one.
    Rectangle? _immediateBoundsClip;

    // Legacy recursive walk, still used by the GumBatch immediate-mode path (Renderer.Draw).
    // The layered main pass and the render-target bake both go through the shared
    // SiblingOrdering build phase plus Submit instead.
    private void Draw(SystemManagers managers, Layer layer, IRenderableIpso renderable)
    {
        if (renderable.Visible)
        {
            // Inside a ClipMode.Bounds clip (#8797), the rule the orderers use decides what draws.
            Rectangle? outerBoundsClip = _immediateBoundsClip;
            bool drawsSelf = true;
            if (outerBoundsClip.HasValue)
            {
                BoundsClipResult result = CameraScissorExtensions.GetBoundsClipResult(
                    Camera.GetScissorRectangleFor(layer, renderable, _bakedContainer), outerBoundsClip.Value);
                if (result == BoundsClipResult.Skip)
                {
                    return;
                }
                drawsSelf = result == BoundsClipResult.Draw;
            }

            var oldClip = mRenderStateVariables.ClipRectangle;
            AdjustRenderStates(mRenderStateVariables, layer, renderable, managers);
            bool didClipChange = oldClip != mRenderStateVariables.ClipRectangle;

            if (CameraScissorExtensions.ClipsByBounds(renderable))
            {
                // No scissor: children are tested against this rectangle, narrowed by the clips around it.
                Rectangle thisClip = Camera.GetScissorRectangleFor(layer, renderable, _bakedContainer);
                if (mRenderStateVariables.ClipRectangle.HasValue)
                {
                    thisClip = Rectangle.Intersect(thisClip, mRenderStateVariables.ClipRectangle.Value);
                }
                _immediateBoundsClip = outerBoundsClip.HasValue ? Rectangle.Intersect(thisClip, outerBoundsClip.Value) : thisClip;
            }
            else if (renderable.ClipsChildren)
            {
                // A scissor inside a Bounds clip cuts its own children instead.
                _immediateBoundsClip = null;
            }

            try
            {
                if (renderable.IsRenderTarget)
                {
                    if (drawsSelf)
                    {
                        DrawRenderTargetContainer(renderable, managers, layer);
                    }
                }
                else
                {
                    if (drawsSelf)
                    {
                        _batchOrchestrator.OnRenderable(renderable, managers);

                        _currentRenderLayer = layer;
                        renderable.Render(managers);
                    }

                    if (RenderUsingHierarchy)
                    {
                        float ownAlpha = ContainerAlpha.Current;
                        ContainerAlpha.Current = ContainerAlpha.ForChildren(renderable, ownAlpha);
                        Render(renderable.Children, managers, layer);
                        ContainerAlpha.Current = ownAlpha;
                    }
                }
            }
            finally
            {
                _immediateBoundsClip = outerBoundsClip;
            }

            if (didClipChange)
            {
                mRenderStateVariables.ClipRectangle = oldClip;

                _batchOrchestrator.FlushAndReset(managers);

                spriteRenderer.BeginSpriteBatch(mRenderStateVariables, layer, BeginType.Begin, mCamera, $"Un-set {renderable} Clip");
            }
        }
    }

    // GetScissorRectangleFor moved to Camera.cs as an extension method
    // (CameraScissorExtensions.GetScissorRectangleFor) so Raylib/Sokol/Skia
    // backends can share the world->screen scissor math.


    /// <summary>
    /// Main-pass submit phase: walks the flat <see cref="DrawCommand"/> list produced by
    /// <see cref="SiblingOrdering"/> and issues the corresponding SpriteBatch / orchestrator
    /// calls. The orderer is responsible for visibility, ClipsChildren bracketing, and
    /// hierarchy traversal; this method only translates commands into device calls.
    /// </summary>
    private void Submit(IReadOnlyList<DrawCommand> commands, SystemManagers managers, Layer layer)
    {
        int count = commands.Count;
        for (int i = 0; i < count; i++)
        {
            DrawCommand command = commands[i];

            // A render-target container's own ClipsChildren already cropped its bake, and its
            // composite is only that baked image. Clipping the composite again with the container's
            // unturned rectangle would cut a turned container (#6618), so it joins no clip scope,
            // as on raylib.
            if (command.Target.IsRenderTarget && command.Kind != DrawCommandKind.DrawRenderable)
            {
                continue;
            }

            switch (command.Kind)
            {
                case DrawCommandKind.BeginClip:
                    BeginClipScope(layer, command.Target, managers, command.EnclosingBoundsClip);
                    break;
                case DrawCommandKind.DrawRenderable:
                    ContainerAlpha.Current = command.InheritedAlpha;
                    SubmitDrawRenderable(command.Target, managers, layer);
                    ContainerAlpha.Current = 1;
                    break;
                case DrawCommandKind.EndClip:
                    EndClipScope(layer, command.Target, managers);
                    break;
            }
        }
    }

    /// <summary>
    /// Draws a render-target container for the main pass (or the legacy immediate walk). An every-frame
    /// container blits the target its bake just refreshed, through its effect if it has one. A manual
    /// container draws its cached image as a plain sprite and marks itself used, which is what keeps the
    /// cache alive; a container with no valid cache draws nothing.
    /// </summary>
    private void DrawRenderTargetContainer(IRenderableIpso renderable, SystemManagers managers, Layer layer)
    {
        if (TryGetManualBakePlan(renderable, out ManualBakePlan plan))
        {
            // Inside an ancestor's bake the camera is that ancestor's region, which already decides what is drawn.
            if (plan.HasArea && (_isBakingRenderTarget || IsOnCamera(renderable)))
            {
                CachedRenderTargetImage? image = GetValidManualImage(plan);
                if (image != null)
                {
                    renderTargetService.MarkUsed(plan.Owner);
                    DrawCachedRenderTarget(renderable, image, plan, managers, layer);
                }
            }

            return;
        }

        // Resolved cache key — see the matching comment in RenderToRenderTarget (#3451).
        IRenderableIpso owner = ResolveRenderTargetCacheOwner(renderable);
        // A bake marks its owner used, so an owner still unmarked inside a GumBatch cycle was not baked since the
        // last sweep (GumBatch cannot bake: its SpriteBatch is already open).
        bool isUnbakedGumBatchDraw = _immediateModeDrawCountStarts.Count > 0 && !renderTargetService.IsMarkedUsed(owner);
        bool wholeBounds = BakesWholeBounds(renderable);
        var renderTarget = renderTargetService.GetRenderTargetFor(
            InitializedGraphicsDevice, owner, Camera, clampToCamera: !wholeBounds);

        if (renderTarget != null)
        {
            if (isUnbakedGumBatchDraw)
            {
                TryReportUnbakedGumBatchRenderTarget();
            }

            DrawRenderTargetToScreen(renderable, renderTarget, wholeBounds, managers, layer);
        }
    }

    /// <summary>
    /// Blits a render-target container's cached texture to the screen. When the container has a
    /// <see cref="RenderableBase.RenderTargetEffect"/>, that shader is bound for this single
    /// draw so it post-processes the whole container; otherwise the texture is drawn normally.
    /// </summary>
    private void DrawRenderTargetToScreen(IRenderableIpso renderable, RenderTarget2D renderTarget, bool wholeBounds,
        SystemManagers managers, Layer layer)
    {
        // The bake is upright and unclamped for a turned container, so the blit turns it by the
        // container's absolute rotation about its origin (#6602). Inside a parent's bake the parent's
        // undo matrix takes its share back off. A whole-bounds bake (#8987) also starts at the container's origin.
        bool isUnclamped = wholeBounds || renderable.IsRenderTargetTurned();
        float x = isUnclamped ? renderable.GetAbsoluteX() : System.Math.Max(renderable.GetAbsoluteX(), Camera.AbsoluteLeft);
        float y = isUnclamped ? renderable.GetAbsoluteY() : System.Math.Max(renderable.GetAbsoluteY(), Camera.AbsoluteTop);

        // The main-pass walk yields the contained renderable for a top-level render target, but the
        // GraphicalUiElement wrapper for a nested one. The effect slot lives on the shared
        // IRenderTargetRenderable interface (implemented by the runtime's RenderableBase containers
        // AND the editor's LineRectangle containers), so read it directly off the renderable, or off
        // the wrapper's contained RenderableComponent.
        IRenderTargetRenderable? effectOwner = GetRenderTargetRenderable(renderable);

        // The blit must composite with a premultiplied blend since the target's contents are
        // premultiplied by construction (see CreateRenderTargetCompositeTint). Only the container's own
        // default (unconfigured) blend and Additive are swapped, see GetRenderTargetCompositeBlendState.
        BlendState? compositeBlendState = GetRenderTargetCompositeBlendState(mRenderStateVariables.BlendState);

        BlitRenderTarget(renderable, effectOwner, renderTarget, null, x, y,
            renderable.Alpha, renderable.GetAbsoluteRotation(),
            effectOwner?.RenderTargetEffect as Effect, compositeBlendState, managers, layer);
    }

    /// <summary>
    /// Draws a manual container's cached image as a plain sprite: no effect (it is already in the image), at the
    /// container's whole-bounds origin, so a moved container just draws where it now is.
    /// </summary>
    private void DrawCachedRenderTarget(IRenderableIpso renderable, CachedRenderTargetImage image, in ManualBakePlan plan,
        SystemManagers managers, Layer layer)
    {
        BlendState? compositeBlendState = GetRenderTargetCompositeBlendState(mRenderStateVariables.BlendState);

        BlitRenderTarget(renderable, plan.Settings, image.Texture, image.SourceRectangle,
            renderable.GetAbsoluteX(), renderable.GetAbsoluteY(),
            renderable.Alpha, renderable.GetAbsoluteRotation(),
            renderTargetEffect: null, compositeBlendState, managers, layer);
    }

    private void BlitRenderTarget(IRenderableIpso renderable, IRenderTargetRenderable? effectOwner, RenderTarget2D renderTarget,
        Rectangle? sourceRectangle, float x, float y, int alpha, float rotation, Effect? renderTargetEffect,
        BlendState? compositeBlendState, SystemManagers managers, Layer layer)
    {
        // The container composites at its own alpha times its Container ancestors' (ContainerAlpha). Folded in
        // here because the tint below may be premultiplied, so Sprite.Render must not scale it again.
        var renderableAlpha = ContainerAlpha.Apply(alpha);
        float inheritedAlpha = ContainerAlpha.Current;
        ContainerAlpha.Current = 1;
        renderableAlpha = System.Math.Min(255, renderableAlpha);
        renderableAlpha = System.Math.Max(0, renderableAlpha);

        // RenderToRenderTarget always bakes children over a transparent clear, so the target's
        // contents are premultiplied regardless of Renderer.NormalBlendState. A straight-white
        // tint would re-lighten group alpha on top of that, so the tint must be premultiplied too
        // (#1696) — otherwise group alpha renders too light relative to the same content drawn
        // directly.
        var color = CreateRenderTargetCompositeTint(renderableAlpha);

        renderTargetRenderableSprite.X = x;
        renderTargetRenderableSprite.Y = y;
        renderTargetRenderableSprite.Width = (sourceRectangle?.Width ?? renderTarget.Width) / Camera.Zoom;
        renderTargetRenderableSprite.Height = (sourceRectangle?.Height ?? renderTarget.Height) / Camera.Zoom;

        if (renderTargetEffect == null && compositeBlendState == null)
        {
            Sprite.Render(managers, spriteRenderer, renderTargetRenderableSprite, renderTarget, color, sourceRectangle, rotationInDegrees: rotation, objectCausingRendering: renderable);
        }
        else
        {
            // Bind the container's post-process shader and/or force a premultiplied blend for just
            // this blit. Flush whatever batch is open (sprites or a custom Apos.Shapes batch) so
            // prior draws paint first, re-begin the SpriteBatch with the override(s), draw the
            // target, then re-begin with the normal state so following renderables are unaffected.
            // Mirrors the mid-walk clip-change flush in Draw/AdjustRenderStates.
            _batchOrchestrator.FlushAndReset(managers);

            var previousBlendState = mRenderStateVariables.BlendState;
            if (compositeBlendState != null)
            {
                mRenderStateVariables.BlendState = compositeBlendState;
            }

            // Set before BeginSpriteBatch: a shared effect keeps the last container's values until
            // SpriteBatch applies them when this batch ends.
            ApplyShaderParameters(effectOwner?.ShaderParameters, renderTargetEffect);
            // One canvas pixel in the texture's UV space: the target is baked at the camera zoom, so it has
            // zoom times more texels per canvas pixel.
            if (effectOwner?.ShaderParameters?.TryGetValue(ShaderParameterCollection.TexelSizeName, out _) != true)
            {
                renderTargetEffect?.Parameters[ShaderParameterCollection.TexelSizeName]?.SetValue(
                    new Vector2(Camera.Zoom / renderTarget.Width, Camera.Zoom / renderTarget.Height));
            }
            // A shader ShadowDusk converted from SkSL declares its host contract: the child's texel size and
            // iResolution, the drawn size in canvas pixels. A user-set value of either wins.
            if (effectOwner?.ShaderParameters?.TryGetValue(ShaderParameterCollection.SpriteTextureTexelSizeName, out _) != true)
            {
                renderTargetEffect?.Parameters[ShaderParameterCollection.SpriteTextureTexelSizeName]?.SetValue(
                    new Vector2(Camera.Zoom / renderTarget.Width, Camera.Zoom / renderTarget.Height));
            }
            if (effectOwner?.ShaderParameters?.TryGetValue(ShaderParameterCollection.ResolutionName, out _) != true)
            {
                renderTargetEffect?.Parameters[ShaderParameterCollection.ResolutionName]?.SetValue(
                    new Vector3(renderTargetRenderableSprite.Width, renderTargetRenderableSprite.Height, 1));
            }

            spriteRenderer.BeginSpriteBatch(mRenderStateVariables, layer, BeginType.Begin, mCamera, renderable, effectOverride: renderTargetEffect);
            Sprite.Render(managers, spriteRenderer, renderTargetRenderableSprite, renderTarget, color, sourceRectangle, rotationInDegrees: rotation, objectCausingRendering: renderable);

            mRenderStateVariables.BlendState = previousBlendState;
            spriteRenderer.BeginSpriteBatch(mRenderStateVariables, layer, BeginType.Begin, mCamera, renderable);
        }

        ContainerAlpha.Current = inheritedAlpha;
    }

    /// <summary>
    /// Copies a container's shader parameter values onto its effect. A name the effect does not
    /// declare is skipped, so one parameter set can drive effects that use different subsets.
    /// </summary>
    internal static void ApplyShaderParameters(ShaderParameterCollection? parameters, Effect? effect)
    {
        if (effect == null)
        {
            return;
        }

        // A shared effect keeps the last values written to it, so what an earlier container set and
        // this one did not goes back to the value the effect held before Gum first wrote it (its compiled
        // default, or what the application set since) before this container's values go on.
        ShaderParameterHistory history = ShaderParameterHistory.For(effect);
        foreach (KeyValuePair<string, ShaderParameterValue> stale in history.TakeStale(parameters))
        {
            EffectParameter? staleParameter = effect.Parameters[stale.Key];
            if (staleParameter != null)
            {
                // Observe before asking for the restore value: a game change since Gum's last write must
                // become the baseline first, or the old baseline would be written over it.
                ObserveLive(history, stale.Key, staleParameter);
                SetEffectParameter(staleParameter, history.GetRestoreValue(stale.Key, stale.Value));
                RecordHeld(history, stale.Key, staleParameter);
            }
        }

        if (parameters == null)
        {
            return;
        }

        foreach (KeyValuePair<string, ShaderParameterValue> pair in parameters)
        {
            EffectParameter? parameter = effect.Parameters[pair.Key];
            if (parameter == null)
            {
                continue;
            }

            string isSetName = ShaderParameterCollection.GetIsSetName(pair.Key);
            EffectParameter? isSetParameter = effect.Parameters[isSetName];
            if (isSetParameter != null)
            {
                WriteTracked(history, isSetName, isSetParameter, ShaderParameterValue.FromFloat(1f));
            }
            history.Record(isSetName, ShaderParameterValue.FromFloat(1f));
            history.Record(pair.Key, pair.Value);
            WriteTracked(history, pair.Key, parameter, pair.Value);
        }
    }

    // Writes one parameter and keeps the history current: what the effect holds just before is the baseline (or a
    // new one, when the application changed it since Gum's last write), and what it holds just after is what the
    // next write is compared against. A parameter that cannot be read is only written.
    private static void WriteTracked(ShaderParameterHistory history, string name, EffectParameter parameter, ShaderParameterValue value)
    {
        ObserveLive(history, name, parameter);
        SetEffectParameter(parameter, value);
        RecordHeld(history, name, parameter);
    }

    private static void ObserveLive(ShaderParameterHistory history, string name, EffectParameter parameter)
    {
        if (EffectShaderParameters.TryReadValue(parameter, out ShaderParameterValue live))
        {
            history.ObserveLive(name, live);
        }
    }

    private static void RecordHeld(ShaderParameterHistory history, string name, EffectParameter parameter)
    {
        if (EffectShaderParameters.TryReadValue(parameter, out ShaderParameterValue held))
        {
            history.RecordHeld(name, held);
        }
    }

    private static void SetEffectParameter(EffectParameter parameter, ShaderParameterValue value)
    {
        switch (value.Kind)
        {
            case ShaderParameterKind.Int:
                parameter.SetValue((int)value.X);
                break;
            case ShaderParameterKind.Bool:
                parameter.SetValue(value.X != 0f);
                break;
            default:
                switch (value.Count)
                {
                    case 1:
                        parameter.SetValue(value.X);
                        break;
                    case 2:
                        parameter.SetValue(new Vector2(value.X, value.Y));
                        break;
                    case 3:
                        parameter.SetValue(new Vector3(value.X, value.Y, value.Z));
                        break;
                    default:
                        parameter.SetValue(new Vector4(value.X, value.Y, value.Z, value.W));
                        break;
                }
                break;
        }
    }

    /// <summary>
    /// Draws an extra additive pass over an already-drawn sprite so an authored
    /// <c>Gum.Graphics.Animation.AnimationFrameColorOperation.Add</c> frame renders as
    /// "tex.rgb + tint.rgb, tex.a" without a custom shader (#4792 Gap 2) — a ColorTextureAlpha draw
    /// of the same geometry, blended with <see cref="BlendState.AddColorPreserveDestinationAlpha"/>
    /// so color adds onto what the normal pass already drew while alpha is left untouched. Mirrors
    /// <see cref="DrawRenderTargetToScreen"/>'s effect-override blit: flush whatever is pending,
    /// begin with the override, draw, then begin again with the restored ambient state so sibling
    /// renderables later in the walk aren't affected.
    /// </summary>
    internal void DrawAdditiveColorOverlay(SystemManagers managers, IRenderableIpso ipso, Texture2D? texture,
        Color tintColor, Rectangle? sourceRectangle, bool flipVertical, float rotationInDegrees, bool flipDiagonal)
    {
        var layer = CurrentRenderLayer;

        _batchOrchestrator.FlushAndReset(managers);

        var previousBlendState = mRenderStateVariables.BlendState;
        var previousColorOperation = mRenderStateVariables.ColorOperation;

        mRenderStateVariables.BlendState = BlendState.AddColorPreserveDestinationAlpha;
        mRenderStateVariables.ColorOperation = ColorOperation.ColorTextureAlpha;

        spriteRenderer.BeginSpriteBatch(mRenderStateVariables, layer, BeginType.Begin, mCamera, ipso);
        Sprite.Render(managers, spriteRenderer, ipso, texture, tintColor, sourceRectangle, flipVertical,
            rotationInDegrees, flipDiagonal: flipDiagonal);

        mRenderStateVariables.BlendState = previousBlendState;
        mRenderStateVariables.ColorOperation = previousColorOperation;
        spriteRenderer.BeginSpriteBatch(mRenderStateVariables, layer, BeginType.Begin, mCamera, ipso);
    }

    private void SubmitDrawRenderable(IRenderableIpso renderable, SystemManagers managers, Layer layer)
    {
        // Non-clip state (blend / color / wrap) is reapplied here. Clip-scope handling is
        // factored out into BeginClipScope/EndClipScope, which Submit invokes via the
        // BeginClip / EndClip commands emitted by the orderer.
        AdjustNonClipRenderStates(mRenderStateVariables, layer, renderable, managers);

        if (renderable.IsRenderTarget)
        {
            // Main pass: draw the cached texture baked by the prerender phase. We never
            // call SetRenderTarget here — that only happens in PreRender / RenderToRenderTarget.
            DrawRenderTargetContainer(renderable, managers, layer);
        }
        else
        {
            _batchOrchestrator.OnRenderable(renderable, managers);
            _currentRenderLayer = layer;
            renderable.Render(managers);
        }
    }

    private void BeginClipScope(Layer layer, IRenderableIpso renderable, SystemManagers managers, Rectangle? enclosingBoundsClip = null)
    {
        _clipScopeStack.Push(mRenderStateVariables.ClipRectangle);

        var clipRectangle = Camera.GetScissorRectangleFor(layer, renderable, _bakedContainer);
        // A Bounds clip sets no scissor, so a scissor nested in one is kept inside it here (#8797).
        if (enclosingBoundsClip.HasValue)
        {
            clipRectangle = Rectangle.Intersect(clipRectangle, enclosingBoundsClip.Value);
        }
        var adjustedRectangle = mRenderStateVariables.ClipRectangle != null
            ? Rectangle.Intersect(clipRectangle, mRenderStateVariables.ClipRectangle.Value)
            : clipRectangle;

        if (mRenderStateVariables.ClipRectangle == null || adjustedRectangle != mRenderStateVariables.ClipRectangle.Value)
        {
            mRenderStateVariables.ClipRectangle = adjustedRectangle;

            // Mirror the clip-exit flush in EndClipScope: end any in-flight custom batch
            // before restarting SpriteBatch with the new scissor. Without this, an
            // Apos.Shapes batch opened by an earlier sibling stays open with stale scissor
            // state. See .claude/skills/gum-monogame-rendering "Mid-Walk Scissor Change
            // Must Flush the Open Custom Batch".
            _batchOrchestrator.FlushAndReset(managers);

            spriteRenderer.BeginSpriteBatch(mRenderStateVariables, layer, BeginType.Begin, mCamera, renderable);
        }
    }

    // Diagnostic label for the clip-exit BeginSpriteBatch. A shared constant instead of a per-frame
    // interpolation ($"Un-set {renderable} Clip") — the latter allocated a fresh string every clip
    // exit, one of the idle Draw allocation sources (#1934). DrawStateSummary.FromDrawStates only
    // checks that ObjectChangingState is a string (not its content) to bucket a begin as a clip exit,
    // so a constant preserves that categorization exactly.
    private const string ClipExitStateLabel = "Un-set Clip";

    private void EndClipScope(Layer layer, IRenderableIpso renderable, SystemManagers managers)
    {
        var previousClip = _clipScopeStack.Pop();
        if (previousClip != mRenderStateVariables.ClipRectangle)
        {
            mRenderStateVariables.ClipRectangle = previousClip;

            _batchOrchestrator.FlushAndReset(managers);

            spriteRenderer.BeginSpriteBatch(mRenderStateVariables, layer, BeginType.Begin, mCamera, ClipExitStateLabel);
        }
    }

    // Whether Sprite.Render and BitmapFont.DrawTextLines scale a color's RGB by its alpha before
    // drawing: on a premultiplied pipeline without a custom effect, unless the renderable being
    // drawn opts out through IRenderable.SkipColorPremultiply (not available before .NET 8).
    internal static bool ShouldPremultiplyColor(object? renderable)
    {
        if (UseCustomEffectRendering || !IsPremultipliedPipeline)
        {
            return false;
        }

#if NET8_0_OR_GREATER
        if (renderable is IRenderable { SkipColorPremultiply: true })
        {
            return false;
        }
#endif

        return true;
    }

    // The tint DrawRenderTargetToScreen hands to Sprite.Render. It must reach the blit premultiplied
    // exactly once. On a premultiplied pipeline without a custom effect, Sprite.Render premultiplies
    // the tint itself, so passing an already-premultiplied one scaled color by alpha twice (a 50%
    // container drew its content at 25%). Elsewhere Sprite.Render passes the tint through, so it is
    // premultiplied here.
    public static System.Drawing.Color CreateRenderTargetCompositeTint(int alpha) =>
        ShouldPremultiplyColor(null)
            ? System.Drawing.Color.FromArgb(alpha, 255, 255, 255)
            : System.Drawing.Color.FromArgb(alpha, alpha, alpha, alpha);

    // The blend the composite-back blit substitutes for the container's own, or null to keep it. The
    // target is premultiplied by construction, so Additive (SourceAlpha, One) would apply the group
    // alpha a second time on top of the tint (a 50% container added 25%, #6277); a premultiplied
    // additive adds the target once, as Skia's Plus does. Other custom blends are left alone; making
    // them correct against premultiplied content is that container's own concern (#1696). Additive
    // on a premultiplied pipeline (FRB) already resolves to AdditivePremultiplied, so it stays as is.
    internal static BlendState? GetRenderTargetCompositeBlendState(BlendState? blendState)
    {
        if (IsUnconfiguredRenderTargetCompositeBlend(blendState))
        {
            return BlendState.AlphaBlend;
        }

        if (blendState != null && !IsPremultipliedPipeline && IsFieldEquivalent(blendState, BlendState.Additive))
        {
            return BlendState.AdditivePremultiplied;
        }

        // #8263: same reason as Additive; the premultiplied target is subtracted once.
        if (blendState != null && !IsPremultipliedPipeline && IsFieldEquivalent(blendState, BlendState.Subtract))
        {
            return BlendState.SubtractPremultiplied;
        }

        return null;
    }

    // Whether a render-target container's blend is its unconfigured default, so the composite-back
    // blit can substitute a premultiplied blend. A container's renderable defaults to
    // NonPremultiplied (RenderableBase.BlendState), which equals NormalBlendState on a straight-alpha
    // pipeline but not on FRB's premultiplied one (NormalBlendState == AlphaBlend). Without this the
    // blit read the default as a deliberately custom blend and drew the premultiplied target with
    // straight alpha, multiplying its color by alpha a second time (a 50% target came out at 25%).
    public static bool IsUnconfiguredRenderTargetCompositeBlend(BlendState? blendState) =>
        (blendState != null && IsFieldEquivalent(blendState, Renderer.NormalBlendState))
        || blendState == _bakeToRenderTargetBlendState
        || blendState == BlendState.NonPremultiplied;

    // While baking a render target's children over a transparent clear, an unconfigured child
    // (whose blend resolves to NormalBlendState) needs _bakeToRenderTargetBlendState so its
    // straight-alpha color premultiplies onto the transparent target (#1696). But when the pipeline
    // is already premultiplied (NormalBlendState == AlphaBlend, e.g. FRB's GumIdb), Sprite.Render
    // has already premultiplied the color, so premultiplying again during the bake would double-
    // darken it (a 50%-alpha child would bake to 25% color). In that case the ambient AlphaBlend
    // already accumulates correctly over the transparent clear, so leave the blend unchanged.
    //
    // MinAlpha (e.g. GameUiSamples' ManaOrb wave mask) is a second, narrower case under the same
    // straight-alpha pipeline: it deliberately leaves color untouched and only clips alpha
    // (ColorSourceBlend=Zero, ColorDestinationBlend=One), so after it reduces a pixel's alpha, that
    // pixel's leftover color is still premultiplied against its OLD (higher) alpha rather than its
    // new one — violating the premultiplied-by-construction invariant the composite-back blit in
    // DrawRenderTargetToScreen relies on, which bled the leftover color through as if the pixel
    // were still opaque instead of masked out (#4091). Swap to MinAlphaPremultiplied, whose
    // Min-for-color-too formula drops the leftover color to whatever the mask's own
    // (premultiplied-authored) texture color contributes instead.
    //
    // #5673/#5682: the #4091 MinAlphaPremultiplied swap only worked for a fully transparent mask
    // (its color Min is a no-op against a white source), so a partially transparent MinAlpha mask,
    // and ReplaceAlpha generally, still left the old color. MinAlpha and ReplaceAlpha now scale
    // destination color by source alpha (BlendState.*OnPremultipliedTarget), in lockstep with the
    // alpha they write.
    //
    // SubtractAlpha (#5671) is the same class of fault: it lowers destination alpha but keeps the
    // destination color, so the leftover premultiplied color brightens at composite instead of
    // being cut. Swap to a destination-out that scales color and alpha together. Public (unlike
    // the rest of this seam) so the Apos.Shapes batcher, which resolves its own blend and never
    // reaches AdjustRenderStates, can apply the same swap.
    public static BlendState AdjustBlendStateForRenderTargetBake(BlendState renderBlendState, bool isBakingRenderTarget)
    {
        if (!isBakingRenderTarget)
        {
            return renderBlendState;
        }

        if (IsPremultipliedPipeline)
        {
            // Premultiplied pipeline (FRB): ToBlendState hands out the *Premultiplied mask states, and
            // SubtractAlphaPremultiplied already is a destination-out. ReplaceAlphaPremultiplied and
            // MinAlphaPremultiplied are not: they replace/Min the destination color with the mask's own
            // color, so a white mask whitens the baked color instead of scaling it. Scale it by the
            // mask alpha like the straight pipeline does.
            if (IsFieldEquivalent(renderBlendState, BlendState.MinAlphaPremultiplied))
            {
                return BlendState.MinAlphaOnPremultipliedTarget;
            }

            if (IsFieldEquivalent(renderBlendState, BlendState.ReplaceAlphaPremultiplied))
            {
                return BlendState.ReplaceAlphaOnPremultipliedTarget;
            }

            return renderBlendState;
        }

        if (IsFieldEquivalent(renderBlendState, Renderer.NormalBlendState))
        {
            return _bakeToRenderTargetBlendState;
        }

        if (IsFieldEquivalent(renderBlendState, BlendState.MinAlpha))
        {
            return BlendState.MinAlphaOnPremultipliedTarget;
        }

        if (IsFieldEquivalent(renderBlendState, BlendState.ReplaceAlpha))
        {
            return BlendState.ReplaceAlphaOnPremultipliedTarget;
        }

        if (IsFieldEquivalent(renderBlendState, BlendState.SubtractAlpha))
        {
            return BlendState.SubtractAlphaFromPremultipliedTarget;
        }

        return renderBlendState;
    }

    // Blend states arrive here as field-identical but distinct instances (an XNA round trip, a
    // hand-built copy, a custom NormalBlendState), so they are compared by value, never by reference.
    private static bool IsFieldEquivalent(BlendState blendState, BlendState preset) =>
        Gum.RenderingLibrary.BlendExtensions.IsSameBlend(blendState, preset);

    // A premultiplied pipeline (FRB, UsePremultipliedAlpha) is one whose Normal blend is AlphaBlend.
    internal static bool IsPremultipliedPipeline => IsFieldEquivalent(NormalBlendState, BlendState.AlphaBlend);

    /// <summary>
    /// True for ReplaceAlpha and MinAlpha, on either pipeline: the blends that rewrite the destination's
    /// alpha from the source's, and so apply to a whole bounds rather than only the pixels drawn (#6237).
    /// </summary>
    internal static bool IsAlphaOnlyBlend(BlendState? blendState)
    {
        if (blendState == null)
        {
            return false;
        }

        // Same split as AdjustBlendStateForRenderTargetBake: the premultiplied pipeline hands out the
        // *Premultiplied states, and ReplaceAlphaPremultiplied is field-identical to Opaque.
        return IsPremultipliedPipeline
            ? IsFieldEquivalent(blendState, BlendState.ReplaceAlphaPremultiplied)
                || IsFieldEquivalent(blendState, BlendState.MinAlphaPremultiplied)
            : IsFieldEquivalent(blendState, BlendState.ReplaceAlpha)
                || IsFieldEquivalent(blendState, BlendState.MinAlpha);
    }

    private void AdjustNonClipRenderStates(RenderStateVariables renderState, Layer layer, IRenderableIpso renderable, SystemManagers managers)
    {
        // A renderable with its own batch (Apos.Shapes) begins that batch with its own blend, so
        // its blend, color operation and wrap mean nothing to SpriteBatch, and restarting
        // SpriteBatch for it costs an End and a Begin into the shape and another on the way back
        // out. An empty key keeps the old behavior, since such a renderable may draw through
        // SpriteBatch itself.
        string batchKey = renderable.BatchKey;
        if (!renderable.IsRenderTarget && batchKey.Length > 0 && batchKey != SpriteBatchRenderableBase.SpriteBatchKey)
        {
            return;
        }

        BlendState renderBlendState = renderable.BlendState ?? Renderer.NormalBlendState;
        renderBlendState = AdjustBlendStateForRenderTargetBake(renderBlendState, UsesRenderTargetBakeBlendStates);
        bool wrap = renderable.Wrap;
        bool shouldResetStates = false;

        if (renderState.BlendState != renderBlendState)
        {
            renderState.BlendState = renderBlendState;
            shouldResetStates = true;
        }

        if (renderState.ColorOperation != renderable.ColorOperation)
        {
            renderState.ColorOperation = renderable.ColorOperation;
            shouldResetStates = true;
        }

        if (renderState.Wrap != wrap)
        {
            renderState.Wrap = wrap;
            shouldResetStates = true;
        }

        if (shouldResetStates)
        {
            spriteRenderer.BeginSpriteBatch(renderState, layer, BeginType.Begin, mCamera, renderable);
        }
    }

    private void AdjustRenderStates(RenderStateVariables renderState, Layer layer, IRenderableIpso renderable, SystemManagers managers)
    {
        BlendState renderBlendState = renderable.BlendState ?? Renderer.NormalBlendState;
        bool wrap = renderable.Wrap;
        bool shouldResetStates = false;
        bool didClipChange = false;

        renderBlendState = AdjustBlendStateForRenderTargetBake(renderBlendState, UsesRenderTargetBakeBlendStates);
        if (renderState.BlendState != renderBlendState)
        {
            // This used to set this, but not sure why...I think it should set the renderBlendState:
            //renderState.BlendState = renderable.BlendState;
            renderState.BlendState = renderBlendState;

            shouldResetStates = true;

        }

        if(renderState.ColorOperation != renderable.ColorOperation)
        {
            renderState.ColorOperation = renderable.ColorOperation;
            shouldResetStates = true;
        }

        if (renderState.Wrap != wrap)
        {
            renderState.Wrap = wrap;
            shouldResetStates = true;
        }

        // A render-target container's composite is already cropped by its bake (#6618).
        // A Bounds clipper (#8797) sets no scissor; Draw tests its children instead.
        if (renderable.ClipsChildren && !renderable.IsRenderTarget && !CameraScissorExtensions.ClipsByBounds(renderable))
        {
            var clipRectangle = Camera.GetScissorRectangleFor(layer, renderable, _bakedContainer);
            // A scissor inside a Bounds clip stays inside it.
            if (_immediateBoundsClip.HasValue)
            {
                clipRectangle = Rectangle.Intersect(clipRectangle, _immediateBoundsClip.Value);
            }

            if (renderState.ClipRectangle == null || clipRectangle != renderState.ClipRectangle.Value)
            {
                var adjustedRectangle = renderState.ClipRectangle != null
                    ? Rectangle.Intersect(clipRectangle, renderState.ClipRectangle.Value)
                    : clipRectangle;

                renderState.ClipRectangle = adjustedRectangle;
                shouldResetStates = true;
                didClipChange = true;
            }

        }


        if (shouldResetStates)
        {
            // Mirror the clip-exit flush in Draw: end any in-flight custom batch before
            // restarting SpriteBatch with the new scissor. Without this, an Apos.Shapes
            // batch opened earlier in the walk (e.g. a sibling scrollbar thumb) stays
            // open; the first shape descendant inside the clip has a matching BatchKey
            // so OnRenderable is a no-op and its draw queues into the stale-scissor
            // ShapeBatch, bleeding past the clip. Clip-only: blend / color / wrap don't
            // propagate to ShapeBatch state (each sb.Begin captures its own).
            //
            // Contract: BatchOrchestratorTests.ShapeAfterFlush_FiresFreshStartBatch_
            // EvenWhenKeyMatchesPreFlushKey. Architectural rationale + pitfall checklist:
            // .claude/skills/gum-monogame-rendering/SKILL.md "Mid-Walk Scissor Change
            // Must Flush the Open Custom Batch".
            if (didClipChange)
            {
                _batchOrchestrator.FlushAndReset(managers);
            }
            spriteRenderer.BeginSpriteBatch(renderState, layer, BeginType.Begin, mCamera, renderable);
        }
    }

    // ConstrainRectangle removed — replaced with System.Drawing.Rectangle.Intersect,
    // which has identical math for the overlapping case and returns Rectangle.Empty
    // (rather than negative dims) when rects don't overlap.

    // Made public to allow custom renderable objects to be removed:
    public void RemoveRenderable(IRenderableIpso renderable)
    {
        foreach (Layer layer in this.Layers)
        {
            if (layer.Renderables.Contains(renderable))
            {
                layer.Remove(renderable);
            }
        }
    }

    //public void RemoveLayer(SortableLayer sortableLayer)
    //{
    //    RemoveRenderable(sortableLayer);
    //}

    public void ClearPerformanceRecordingVariables()
    {
        spriteRenderer.ClearPerformanceRecordingVariables();
        RenderStateChangeStatistics.Reset();

        // Same reset cadence as the two statistics above (every Draw(SystemManagers) call on the
        // layered path, once per host frame on the immediate-mode path via
        // TryResetPerformanceStatsForHostFrame) - see BatchKeyGroupedOrderer.ResetBreakTally.
        if (SiblingOrdering is BatchKeyGroupedOrderer orderer)
        {
            orderer.ResetBreakTally();
        }
    }

    /// <summary>
    /// Ends the current SpriteBatchif it hasn't yet been ended. This is needed for projects which may need the
    /// rendering to end itself so that they can start sprite batch.
    /// </summary>
    public void ForceEnd()
    {
        long drawCountStart = EnterDrawCountScope();
        try
        {
            this.spriteRenderer.End();
        }
        finally
        {
            ExitDrawCountScope(drawCountStart);
        }
    }
}

#region RenderTargetService

class RenderTargetService : RenderTargetServiceBase<RenderTarget2D>
{
    private GraphicsDevice? _graphicsDeviceForCreate;
    private bool _stencilForCreate;

    protected override RenderTarget2D Create(int width, int height)
    {
        // _graphicsDeviceForCreate is staged by GetRenderTargetFor before delegating to the
        // base — RenderTarget2D's ctor requires a GraphicsDevice that the generic base can't
        // know about. Cleared after Create runs so a stale reference can't be reused.
        var device = _graphicsDeviceForCreate
            ?? throw new System.InvalidOperationException(
                "GraphicsDevice was not staged before Create — use GetRenderTargetFor.");
        // Depth24Stencil8 only when a baked shape needs the stencil (#5689, #5696); no depth testing
        // is enabled anywhere, so the depth bits go unused.
        DepthFormat depthFormat = _stencilForCreate ? DepthFormat.Depth24Stencil8 : DepthFormat.None;
        return new RenderTarget2D(device, width, height, false, SurfaceFormat.Color, depthFormat);
    }

    protected override void Destroy(RenderTarget2D renderTarget) => renderTarget.Dispose();

    protected override int GetWidth(RenderTarget2D renderTarget) => renderTarget.Width;

    protected override int GetHeight(RenderTarget2D renderTarget) => renderTarget.Height;

    public RenderTarget2D? GetExistingRenderTarget(IRenderableIpso renderable)
    {
        var renderTarget = TryGetExisting(renderable);
        return renderTarget is { IsDisposed: false } ? renderTarget : null;
    }

    /// <param name="needsStencil">True when this bake draws something that needs a stencil buffer.
    /// A cached target without one is replaced; a target that already has one keeps it (including
    /// across a resize), so a container never thrashes between the two. Blit-only callers pass false
    /// and get whatever the bake made.</param>
    /// <param name="graphicsDevice">The device a new target is created on.</param>
    /// <param name="renderable">The container's cache owner.</param>
    /// <param name="camera">The camera the target is clamped to.</param>
    /// <param name="clampToCamera">False sizes the target to the container's whole bounds (#8987).</param>
    public RenderTarget2D? GetRenderTargetFor(GraphicsDevice graphicsDevice, IRenderableIpso renderable, Camera camera,
        bool needsStencil = false, bool clampToCamera = true)
    {
        // Shared clamp+size helper (#3478) — the same one raylib's bake/composite path uses — so the
        // camera-visible-bounds math can't drift between backends. GetFor returns null for a
        // non-positive size (off-camera / degenerate), which the callers treat as "render nothing".
        var bounds = camera.GetRenderTargetBounds(renderable, clampToCamera);

        // A container that left manual mode drops its cached image; the target is rebuilt for the
        // camera-clamped size this path bakes at.
        if (_images.Count > 0 && _images.ContainsKey(renderable))
        {
            Remove(renderable);
        }

        return GetOrCreate(graphicsDevice, renderable, bounds.Width, bounds.Height, needsStencil, markUsed: true);
    }

    private RenderTarget2D? GetOrCreate(GraphicsDevice graphicsDevice, IRenderableIpso owner, int width, int height, bool needsStencil, bool markUsed)
    {
        RenderTarget2D? existing = TryGetExisting(owner);
        bool existingHasStencil = existing is { IsDisposed: false, DepthStencilFormat: not DepthFormat.None };
        if (needsStencil && existing != null && !existingHasStencil)
        {
            Remove(owner);
        }

        _graphicsDeviceForCreate = graphicsDevice;
        _stencilForCreate = needsStencil || existingHasStencil;
        try
        {
            return GetFor(owner, width, height, markUsed);
        }
        finally
        {
            _graphicsDeviceForCreate = null;
        }
    }

    // Cached results of manual-mode containers, by owner. The target itself lives in the base class's
    // dictionary, so the frame-boundary sweep releases it; OnReleased drops the matching entry.
    private readonly Dictionary<IRenderableIpso, CachedRenderTargetImage> _images = new();

    protected override void OnReleased(IRenderableIpso owner) => _images.Remove(owner);

    /// <summary>
    /// The cached image for <paramref name="owner"/> if it was baked at exactly this size, zoom and refresh
    /// version; null when it has to be baked. Does not mark the owner used.
    /// </summary>
    public CachedRenderTargetImage? GetValidImage(IRenderableIpso owner, int width, int height, float zoom, int refreshVersion)
    {
        if (_images.TryGetValue(owner, out CachedRenderTargetImage? image)
            && !image.Texture.IsDisposed && !image.Texture.IsContentLost
            && image.Texture.Width == width && image.Texture.Height == height
            && image.Zoom == zoom && image.RefreshVersion == refreshVersion)
        {
            return image;
        }

        return null;
    }

    /// <summary>
    /// The target a manual-mode bake renders its final image into, sized to the container's whole bounds.
    /// Neither this nor <see cref="CommitImage"/> marks the owner used: only drawing it does.
    /// </summary>
    public RenderTarget2D? AcquireImageTarget(GraphicsDevice graphicsDevice, IRenderableIpso owner, int width, int height, bool needsStencil)
    {
        return GetOrCreate(graphicsDevice, owner, width, height, needsStencil, markUsed: false);
    }

    public void CommitImage(IRenderableIpso owner, RenderTarget2D target, float zoom, int refreshVersion)
    {
        _images[owner] = new CachedRenderTargetImage(target, new Rectangle(0, 0, target.Width, target.Height), zoom, refreshVersion);
    }
}

/// <summary>
/// The cached result of a manual-mode render-target container: a texture and the rectangle of it that holds the
/// image. Today the rectangle is always the whole target; keeping both lets a later pass place cached images in an
/// atlas or in a region of a user-supplied target without changing how they are drawn.
/// </summary>
internal sealed class CachedRenderTargetImage
{
    public CachedRenderTargetImage(RenderTarget2D texture, Rectangle sourceRectangle, float zoom, int refreshVersion)
    {
        Texture = texture;
        SourceRectangle = sourceRectangle;
        Zoom = zoom;
        RefreshVersion = refreshVersion;
    }

    public RenderTarget2D Texture { get; }
    public Rectangle SourceRectangle { get; }

    /// <summary>Camera zoom the image was baked at.</summary>
    public float Zoom { get; }

    /// <summary>The container's refresh version the image was baked at.</summary>
    public int RefreshVersion { get; }
}

/// <summary>
/// Render targets a manual-mode refresh renders through before the container's effect writes the final image,
/// shared by exact size and released by the frame-boundary sweep when a frame did not use them.
/// </summary>
internal sealed class ScratchRenderTargetPool
{
    private readonly Dictionary<(int Width, int Height, bool Stencil), RenderTarget2D> _targets = new();
    private readonly HashSet<(int Width, int Height, bool Stencil)> _usedThisFrame = new();
    private readonly List<(int Width, int Height, bool Stencil)> _keysToRemove = new();

    public int Count => _targets.Count;

    public RenderTarget2D Get(GraphicsDevice graphicsDevice, int width, int height, bool needsStencil)
    {
        var key = (width, height, needsStencil);
        _usedThisFrame.Add(key);
        if (_targets.TryGetValue(key, out RenderTarget2D? existing) && !existing.IsDisposed)
        {
            return existing;
        }

        RenderTarget2D created = new(graphicsDevice, width, height, false, SurfaceFormat.Color,
            needsStencil ? DepthFormat.Depth24Stencil8 : DepthFormat.None);
        _targets[key] = created;
        return created;
    }

    public void ClearUnusedLastFrame()
    {
        _keysToRemove.Clear();
        foreach (var key in _targets.Keys)
        {
            if (!_usedThisFrame.Contains(key))
            {
                _keysToRemove.Add(key);
            }
        }

        foreach (var key in _keysToRemove)
        {
            _targets[key].Dispose();
            _targets.Remove(key);
        }

        _usedThisFrame.Clear();
    }

    public void DisposeAll()
    {
        foreach (RenderTarget2D target in _targets.Values)
        {
            target.Dispose();
        }

        _targets.Clear();
        _usedThisFrame.Clear();
    }
}

#endregion

#region GumBatch

public class GumBatch
{
    enum GumBatchState
    {
        NotRendering,
        BeginCalled
    }


    GumBatchState State;
    SystemManagers systemManagers;
    Text internalTextForRendering;

    /// <summary>
    /// The underlying MonoGame <see cref="SpriteBatch"/> that this GumBatch wraps. Use this
    /// to issue your own SpriteBatch draw calls between <see cref="Begin"/> and <see cref="End"/>
    /// without having to manage a separate SpriteBatch. The instance is stable for the lifetime
    /// of this GumBatch; Gum mutates its state (clip regions, blend, etc.) but never swaps the
    /// instance mid-frame. Callers are responsible for any state interaction with Gum's own draws.
    /// </summary>
    public SpriteBatch SpriteBatch => systemManagers.Renderer.SpriteRenderer.SpriteBatch;

    public GumBatch() : this(SystemManagers.Default)
    {
    }

    internal GumBatch(SystemManagers managers)
    {
        if(managers == null)
        {
            throw new InvalidOperationException("SystemManagers is null - did you remember to initialize Gum?");
        }
        systemManagers = managers;
        internalTextForRendering = new Text(systemManagers);
    }

    public void Begin(Matrix? spriteBatchMatrix = null, Renderer.GumBatchDrawMode mode = Renderer.GumBatchDrawMode.Immediate)
    {
        if(State == GumBatchState.BeginCalled)
        {
            throw new InvalidOperationException("Begin has already been called. You must call End before calling Begin again.");
        }

        State = GumBatchState.BeginCalled;

        systemManagers.Renderer.Camera.ClientWidth = systemManagers.Renderer.InitializedGraphicsDevice.Viewport.Width;
        systemManagers.Renderer.Camera.ClientHeight = systemManagers.Renderer.InitializedGraphicsDevice.Viewport.Height;
        systemManagers.Renderer.Camera.ClientLeft = systemManagers.Renderer.InitializedGraphicsDevice.Viewport.X;
        systemManagers.Renderer.Camera.ClientTop = systemManagers.Renderer.InitializedGraphicsDevice.Viewport.Y;

        systemManagers.Renderer.Begin(spriteBatchMatrix, mode);
    }

    public void DrawString(BitmapFont font, string text, Microsoft.Xna.Framework.Vector2 position, Microsoft.Xna.Framework.Color color)
    {
        if (State == GumBatchState.NotRendering)
        {
            throw new InvalidOperationException("You must call Begin before calling DrawString");
        }

        internalTextForRendering.BitmapFont = font;
        internalTextForRendering.Width = null;
        internalTextForRendering.RawText = text;
        internalTextForRendering.X = position.X;
        internalTextForRendering.Y = position.Y;
        internalTextForRendering.Color = color.ToSystemDrawing();
        Draw(internalTextForRendering);
    }

    public void Draw(IRenderableIpso renderable)
    {
        if(State == GumBatchState.NotRendering)
        {
            throw new InvalidOperationException("You must call Begin before calling Draw");
        }

        systemManagers.Renderer.Draw(renderable);
    }

    public void End()
    {
        if(State == GumBatchState.NotRendering)
        {
            throw new InvalidOperationException("You must call Begin before calling End");
        }
        State = GumBatchState.NotRendering;

        systemManagers.Renderer.End();
    }


}

#endregion

#region Custom effect support

/// <summary>
/// Manages custom effects from the custom shader file. Main purposes:
/// <list type="number">
/// <item><description>Caches effect parameters and techniques to avoid lookups during rendering.</description></item>
/// <item><description>Handles compatibility between old and new effect specifications with automatic fallback.</description></item>
/// <item><description>Provides methods to retrieve techniques based on:
/// <list type="bullet">
/// <item><description>Texture filtering (Point/Linear)</description></item>
/// <item><description>Color source (VertexColor/ColorModifier)</description></item>
/// <item><description>Color operation (Add, Subtract, Modulate, etc.)</description></item>
/// <item><description>Gamma correction (Linearize)</description></item>
/// </list>
/// </description></item>
/// </list>
/// This class is designed for use by renderers and custom graphics code.
/// </summary>
public class CustomEffectManager
{
    Effect _effect = null!;

    // Cached effect members to avoid list lookups while rendering
    public EffectParameter ParameterCurrentTexture = null!;
    public EffectParameter ParameterViewProj = null!;
    public EffectParameter? ParameterColorModifier;

    bool _effectHasNewformat;

    EffectTechnique? _techniqueTexture;
    EffectTechnique? _techniqueAdd;
    EffectTechnique? _techniqueSubtract;
    EffectTechnique? _techniqueModulate;
    EffectTechnique? _techniqueModulate2X;
    EffectTechnique? _techniqueModulate4X;
    EffectTechnique? _techniqueInverseTexture;
    EffectTechnique? _techniqueColor;
    EffectTechnique? _techniqueColorTextureAlpha;
    EffectTechnique? _techniqueInterpolateColor;

    EffectTechnique? _techniqueTexture_CM;
    EffectTechnique? _techniqueAdd_CM;
    EffectTechnique? _techniqueSubtract_CM;
    EffectTechnique? _techniqueModulate_CM;
    EffectTechnique? _techniqueModulate2X_CM;
    EffectTechnique? _techniqueModulate4X_CM;
    EffectTechnique? _techniqueInverseTexture_CM;
    EffectTechnique? _techniqueColor_CM;
    EffectTechnique? _techniqueColorTextureAlpha_CM;
    EffectTechnique? _techniqueInterpolateColor_CM;

    EffectTechnique? _techniqueTexture_LN;
    EffectTechnique? _techniqueAdd_LN;
    EffectTechnique? _techniqueSubtract_LN;
    EffectTechnique? _techniqueModulate_LN;
    EffectTechnique? _techniqueModulate2X_LN;
    EffectTechnique? _techniqueModulate4X_LN;
    EffectTechnique? _techniqueInverseTexture_LN;
    EffectTechnique? _techniqueColor_LN;
    EffectTechnique? _techniqueColorTextureAlpha_LN;
    EffectTechnique? _techniqueInterpolateColor_LN;

    EffectTechnique? _techniqueTexture_LN_CM;
    EffectTechnique? _techniqueAdd_LN_CM;
    EffectTechnique? _techniqueSubtract_LN_CM;
    EffectTechnique? _techniqueModulate_LN_CM;
    EffectTechnique? _techniqueModulate2X_LN_CM;
    EffectTechnique? _techniqueModulate4X_LN_CM;
    EffectTechnique? _techniqueInverseTexture_LN_CM;
    EffectTechnique? _techniqueColor_LN_CM;
    EffectTechnique? _techniqueColorTextureAlpha_LN_CM;
    EffectTechnique? _techniqueInterpolateColor_LN_CM;

    EffectTechnique? _techniqueTexture_Linear;
    EffectTechnique? _techniqueAdd_Linear;
    EffectTechnique? _techniqueSubtract_Linear;
    EffectTechnique? _techniqueModulate_Linear;
    EffectTechnique? _techniqueModulate2X_Linear;
    EffectTechnique? _techniqueModulate4X_Linear;
    EffectTechnique? _techniqueInverseTexture_Linear;
    EffectTechnique? _techniqueColor_Linear;
    EffectTechnique? _techniqueColorTextureAlpha_Linear;
    EffectTechnique? _techniqueInterpolateColor_Linear;

    EffectTechnique? _techniqueTexture_Linear_CM;
    EffectTechnique? _techniqueAdd_Linear_CM;
    EffectTechnique? _techniqueSubtract_Linear_CM;
    EffectTechnique? _techniqueModulate_Linear_CM;
    EffectTechnique? _techniqueModulate2X_Linear_CM;
    EffectTechnique? _techniqueModulate4X_Linear_CM;
    EffectTechnique? _techniqueInverseTexture_Linear_CM;
    EffectTechnique? _techniqueColor_Linear_CM;
    EffectTechnique? _techniqueColorTextureAlpha_Linear_CM;
    EffectTechnique? _techniqueInterpolateColor_Linear_CM;

    EffectTechnique? _techniqueTexture_Linear_LN;
    EffectTechnique? _techniqueAdd_Linear_LN;
    EffectTechnique? _techniqueSubtract_Linear_LN;
    EffectTechnique? _techniqueModulate_Linear_LN;
    EffectTechnique? _techniqueModulate2X_Linear_LN;
    EffectTechnique? _techniqueModulate4X_Linear_LN;
    EffectTechnique? _techniqueInverseTexture_Linear_LN;
    EffectTechnique? _techniqueColor_Linear_LN;
    EffectTechnique? _techniqueColorTextureAlpha_Linear_LN;
    EffectTechnique? _techniqueInterpolateColor_Linear_LN;

    EffectTechnique? _techniqueTexture_Linear_LN_CM;
    EffectTechnique? _techniqueAdd_Linear_LN_CM;
    EffectTechnique? _techniqueSubtract_Linear_LN_CM;
    EffectTechnique? _techniqueModulate_Linear_LN_CM;
    EffectTechnique? _techniqueModulate2X_Linear_LN_CM;
    EffectTechnique? _techniqueModulate4X_Linear_LN_CM;
    EffectTechnique? _techniqueInverseTexture_Linear_LN_CM;
    EffectTechnique? _techniqueColor_Linear_LN_CM;
    EffectTechnique? _techniqueColorTextureAlpha_Linear_LN_CM;
    EffectTechnique? _techniqueInterpolateColor_Linear_LN_CM;

    public Effect Effect
    {
        get { return _effect; }
        set
        {
            _effect = value;

            var parameterViewProj = GetParameterSafe("ViewProj");
            if (parameterViewProj == null) // ViewProj is required. Throw exception if null.
            {
                throw new InvalidOperationException("Shader.xnb must contain a parameter called ViewProj.");
            }

            ParameterViewProj = parameterViewProj;

            var parameterCurrentTexture = GetParameterSafe("CurrentTexture");
            if (parameterCurrentTexture == null) // CurrentTexture is required. Throw exception if null.
            {
                throw new InvalidOperationException("Shader.xnb must contain a parameter called CurrentTexture.");
            }

            ParameterCurrentTexture = parameterCurrentTexture;

            ParameterColorModifier = GetParameterSafe("ColorModifier");

            // Let's check if the shader has the new format (which includes
            // separate versions of techniques for Point and Linear filtering).
            // We try to cache the first technique in order to do so.
            _techniqueTexture = GetTechniqueSafe("Texture_Point");

            if (_techniqueTexture != null)
            {
                _effectHasNewformat = true;

                //_techniqueTexture = GetTechniqueSafe("Texture_Point"); // This has been already cached
                _techniqueAdd = GetTechniqueSafe("Add_Point");
                _techniqueSubtract = GetTechniqueSafe("Subtract_Point");
                _techniqueModulate = GetTechniqueSafe("Modulate_Point");
                _techniqueModulate2X = GetTechniqueSafe("Modulate2X_Point");
                _techniqueModulate4X = GetTechniqueSafe("Modulate4X_Point");
                _techniqueInverseTexture = GetTechniqueSafe("InverseTexture_Point");
                _techniqueColor = GetTechniqueSafe("Color_Point");
                _techniqueColorTextureAlpha = GetTechniqueSafe("ColorTextureAlpha_Point");
                _techniqueInterpolateColor = GetTechniqueSafe("InterpolateColor_Point");

                _techniqueTexture_CM = GetTechniqueSafe("Texture_Point_CM");
                _techniqueAdd_CM = GetTechniqueSafe("Add_Point_CM");
                _techniqueSubtract_CM = GetTechniqueSafe("Subtract_Point_CM");
                _techniqueModulate_CM = GetTechniqueSafe("Modulate_Point_CM");
                _techniqueModulate2X_CM = GetTechniqueSafe("Modulate2X_Point_CM");
                _techniqueModulate4X_CM = GetTechniqueSafe("Modulate4X_Point_CM");
                _techniqueInverseTexture_CM = GetTechniqueSafe("InverseTexture_Point_CM");
                _techniqueColor_CM = GetTechniqueSafe("Color_Point_CM");
                _techniqueColorTextureAlpha_CM = GetTechniqueSafe("ColorTextureAlpha_Point_CM");
                _techniqueInterpolateColor_CM = GetTechniqueSafe("InterpolateColor_Point_CM");

                _techniqueTexture_LN = GetTechniqueSafe("Texture_Point_LN");
                _techniqueAdd_LN = GetTechniqueSafe("Add_Point_LN");
                _techniqueSubtract_LN = GetTechniqueSafe("Subtract_Point_LN");
                _techniqueModulate_LN = GetTechniqueSafe("Modulate_Point_LN");
                _techniqueModulate2X_LN = GetTechniqueSafe("Modulate2X_Point_LN");
                _techniqueModulate4X_LN = GetTechniqueSafe("Modulate4X_Point_LN");
                _techniqueInverseTexture_LN = GetTechniqueSafe("InverseTexture_Point_LN");
                _techniqueColor_LN = GetTechniqueSafe("Color_Point_LN");
                _techniqueColorTextureAlpha_LN = GetTechniqueSafe("ColorTextureAlpha_Point_LN");
                _techniqueInterpolateColor_LN = GetTechniqueSafe("InterpolateColor_Point_LN");

                _techniqueTexture_LN_CM = GetTechniqueSafe("Texture_Point_LN_CM");
                _techniqueAdd_LN_CM = GetTechniqueSafe("Add_Point_LN_CM");
                _techniqueSubtract_LN_CM = GetTechniqueSafe("Subtract_Point_LN_CM");
                _techniqueModulate_LN_CM = GetTechniqueSafe("Modulate_Point_LN_CM");
                _techniqueModulate2X_LN_CM = GetTechniqueSafe("Modulate2X_Point_LN_CM");
                _techniqueModulate4X_LN_CM = GetTechniqueSafe("Modulate4X_Point_LN_CM");
                _techniqueInverseTexture_LN_CM = GetTechniqueSafe("InverseTexture_Point_LN_CM");
                _techniqueColor_LN_CM = GetTechniqueSafe("Color_Point_LN_CM");
                _techniqueColorTextureAlpha_LN_CM = GetTechniqueSafe("ColorTextureAlpha_Point_LN_CM");
                _techniqueInterpolateColor_LN_CM = GetTechniqueSafe("InterpolateColor_Point_LN_CM");

                _techniqueTexture_Linear = GetTechniqueSafe("Texture_Linear");
                _techniqueAdd_Linear = GetTechniqueSafe("Add_Linear");
                _techniqueSubtract_Linear = GetTechniqueSafe("Subtract_Linear");
                _techniqueModulate_Linear = GetTechniqueSafe("Modulate_Linear");
                _techniqueModulate2X_Linear = GetTechniqueSafe("Modulate2X_Linear");
                _techniqueModulate4X_Linear = GetTechniqueSafe("Modulate4X_Linear");
                _techniqueInverseTexture_Linear = GetTechniqueSafe("InverseTexture_Linear");
                _techniqueColor_Linear = GetTechniqueSafe("Color_Linear");
                _techniqueColorTextureAlpha_Linear = GetTechniqueSafe("ColorTextureAlpha_Linear");
                _techniqueInterpolateColor_Linear = GetTechniqueSafe("InterpolateColor_Linear");

                _techniqueTexture_Linear_CM = GetTechniqueSafe("Texture_Linear_CM");
                _techniqueAdd_Linear_CM = GetTechniqueSafe("Add_Linear_CM");
                _techniqueSubtract_Linear_CM = GetTechniqueSafe("Subtract_Linear_CM");
                _techniqueModulate_Linear_CM = GetTechniqueSafe("Modulate_Linear_CM");
                _techniqueModulate2X_Linear_CM = GetTechniqueSafe("Modulate2X_Linear_CM");
                _techniqueModulate4X_Linear_CM = GetTechniqueSafe("Modulate4X_Linear_CM");
                _techniqueInverseTexture_Linear_CM = GetTechniqueSafe("InverseTexture_Linear_CM");
                _techniqueColor_Linear_CM = GetTechniqueSafe("Color_Linear_CM");
                _techniqueColorTextureAlpha_Linear_CM = GetTechniqueSafe("ColorTextureAlpha_Linear_CM");
                _techniqueInterpolateColor_Linear_CM = GetTechniqueSafe("InterpolateColor_Linear_CM");

                _techniqueTexture_Linear_LN = GetTechniqueSafe("Texture_Linear_LN");
                _techniqueAdd_Linear_LN = GetTechniqueSafe("Add_Linear_LN");
                _techniqueSubtract_Linear_LN = GetTechniqueSafe("Subtract_Linear_LN");
                _techniqueModulate_Linear_LN = GetTechniqueSafe("Modulate_Linear_LN");
                _techniqueModulate2X_Linear_LN = GetTechniqueSafe("Modulate2X_Linear_LN");
                _techniqueModulate4X_Linear_LN = GetTechniqueSafe("Modulate4X_Linear_LN");
                _techniqueInverseTexture_Linear_LN = GetTechniqueSafe("InverseTexture_Linear_LN");
                _techniqueColor_Linear_LN = GetTechniqueSafe("Color_Linear_LN");
                _techniqueColorTextureAlpha_Linear_LN = GetTechniqueSafe("ColorTextureAlpha_Linear_LN");
                _techniqueInterpolateColor_Linear_LN = GetTechniqueSafe("InterpolateColor_Linear_LN");

                _techniqueTexture_Linear_LN_CM = GetTechniqueSafe("Texture_Linear_LN_CM");
                _techniqueAdd_Linear_LN_CM = GetTechniqueSafe("Add_Linear_LN_CM");
                _techniqueSubtract_Linear_LN_CM = GetTechniqueSafe("Subtract_Linear_LN_CM");
                _techniqueModulate_Linear_LN_CM = GetTechniqueSafe("Modulate_Linear_LN_CM");
                _techniqueModulate2X_Linear_LN_CM = GetTechniqueSafe("Modulate2X_Linear_LN_CM");
                _techniqueModulate4X_Linear_LN_CM = GetTechniqueSafe("Modulate4X_Linear_LN_CM");
                _techniqueInverseTexture_Linear_LN_CM = GetTechniqueSafe("InverseTexture_Linear_LN_CM");
                _techniqueColor_Linear_LN_CM = GetTechniqueSafe("Color_Linear_LN_CM");
                _techniqueColorTextureAlpha_Linear_LN_CM = GetTechniqueSafe("ColorTextureAlpha_Linear_LN_CM");
                _techniqueInterpolateColor_Linear_LN_CM = GetTechniqueSafe("InterpolateColor_Linear_LN_CM");
            }
            else
            {
                _effectHasNewformat = false;

                _techniqueTexture = GetTechniqueSafe("Texture");
                _techniqueAdd = GetTechniqueSafe("Add");
                _techniqueSubtract = GetTechniqueSafe("Subtract");
                _techniqueModulate = GetTechniqueSafe("Modulate");
                _techniqueModulate2X = GetTechniqueSafe("Modulate2X");
                _techniqueModulate4X = GetTechniqueSafe("Modulate4X");
                _techniqueInverseTexture = GetTechniqueSafe("InverseTexture");
                _techniqueColor = GetTechniqueSafe("Color");
                _techniqueColorTextureAlpha = GetTechniqueSafe("ColorTextureAlpha");
                _techniqueInterpolateColor = GetTechniqueSafe("InterpolateColor");
            }
        }
    }

    EffectParameter? GetParameterSafe(string parameterName)
    {
        if (_effect == null)
            return null;

        for (int i = 0; i < _effect.Parameters.Count; i++)
        {
            var parameter = _effect.Parameters[i];
            if (parameter.Name == parameterName)
                return parameter;
        }

        return null;
    }

    EffectTechnique? GetTechniqueSafe(string techniqueName)
    {
        if (_effect == null)
            return null;

        for (int i = 0; i < _effect.Techniques.Count; i++)
        {
            var technique = _effect.Techniques[i];
            if (technique.Name == techniqueName)
                return technique;
        }

        return null;
    }

    public class ServiceContainer : IServiceProvider
    {
        #region Fields

        Dictionary<Type, object?> services = new Dictionary<Type, object?>();

        #endregion

        #region Methods

        public void AddService<T>(T service)
        {
            services.Add(typeof(T), service);
        }

        public object? GetService(Type serviceType)
        {
            object? service;

            services.TryGetValue(serviceType, out service);

            return service;
        }

        #endregion
    }

    static ContentManager? mContentManager;

    // The optional custom shader is probed for existence to avoid a noisy load exception when
    // no shader ships. The path must be anchored to baseDirectory (the app base directory, where
    // ContentManager loads title-relative content from) and NOT the process working directory:
    // launching via a Windows file association sets the working directory to the opened file's
    // folder, which made a working-directory-relative probe miss a shipped Content/Shader.xnb (#3694).
    // A macOS .app ships content in Contents/Resources/ instead (#5450).
    internal static bool CustomShaderFileExists(string baseDirectory) =>
        ToolsUtilities.FileManager.ResolveExistingFilePath(
            System.IO.Path.Combine(baseDirectory, "Content", "Shader.xnb")) != null;

    public void Initialize(GraphicsDevice graphicsDevice)
    {
        if (mContentManager == null)
        {
            mContentManager = new ContentManager(
                              new ServiceProvider(
                                   new DeviceManager(graphicsDevice)));
        }

        // Loads the Shader.xnb effect file. The shader is optional; if missing,
        // the application won't be able to use custom effects.
        // On desktop OSes we can check File.Exists to avoid a noisy exception.
        // On other platforms (e.g., consoles/mobile using TitleContainer), skip the
        // check and fall through to the try-catch.
        // Shader should be capitalized.
        var _canCheckFileExists = OperatingSystem.IsWindows()
            || OperatingSystem.IsLinux()
            || OperatingSystem.IsMacOS();

        if (_canCheckFileExists && !CustomShaderFileExists(AppContext.BaseDirectory))
        {
            Debug.WriteLine("'Content/Shader.xnb' not found. Custom rendering is not available.");
        }
        else
        {
            // On platforms where we can't probe the filesystem (Blazor WASM, console targets),
            // we have to attempt the load to find out if a shader is present. If none is shipped
            // (the common case), the load fails and the browser logs the underlying 404. Surface
            // a heads-up so developers seeing that 404 in DevTools recognize it as benign.
            Console.WriteLine(
                "[Gum] Attempting to load optional 'Content/Shader.xnb'. If your project does " +
                "not ship a custom shader, any 404 for this file is expected and benign.");

            try
            {
                Effect = mContentManager.Load<Effect>("Content/Shader");
            }
            catch
            {
                Debug.WriteLine("'Content/Shader.xnb' could not be loaded. Custom rendering is not available.");
            }
        }
    }

    public void Reset()
    {
        _effect?.Dispose();
        _effect = null!;

        ParameterCurrentTexture = null!;
        ParameterViewProj = null!;
        ParameterColorModifier = null;

        _techniqueTexture = null;
        _techniqueAdd = null;
        _techniqueSubtract = null;
        _techniqueModulate = null;
        _techniqueModulate2X = null;
        _techniqueModulate4X = null;
        _techniqueInverseTexture = null;
        _techniqueColor = null;
        _techniqueColorTextureAlpha = null;
        _techniqueInterpolateColor = null;

        _techniqueTexture_CM = null;
        _techniqueAdd_CM = null;
        _techniqueSubtract_CM = null;
        _techniqueModulate_CM = null;
        _techniqueModulate2X_CM = null;
        _techniqueModulate4X_CM = null;
        _techniqueInverseTexture_CM = null;
        _techniqueColor_CM = null;
        _techniqueColorTextureAlpha_CM = null;
        _techniqueInterpolateColor_CM = null;

        _techniqueTexture_LN = null;
        _techniqueAdd_LN = null;
        _techniqueSubtract_LN = null;
        _techniqueModulate_LN = null;
        _techniqueModulate2X_LN = null;
        _techniqueModulate4X_LN = null;
        _techniqueInverseTexture_LN = null;
        _techniqueColor_LN = null;
        _techniqueColorTextureAlpha_LN = null;
        _techniqueInterpolateColor_LN = null;

        _techniqueTexture_LN_CM = null;
        _techniqueAdd_LN_CM = null;
        _techniqueSubtract_LN_CM = null;
        _techniqueModulate_LN_CM = null;
        _techniqueModulate2X_LN_CM = null;
        _techniqueModulate4X_LN_CM = null;
        _techniqueInverseTexture_LN_CM = null;
        _techniqueColor_LN_CM = null;
        _techniqueColorTextureAlpha_LN_CM = null;
        _techniqueInterpolateColor_LN_CM = null;

        _techniqueTexture_Linear = null;
        _techniqueAdd_Linear = null;
        _techniqueSubtract_Linear = null;
        _techniqueModulate_Linear = null;
        _techniqueModulate2X_Linear = null;
        _techniqueModulate4X_Linear = null;
        _techniqueInverseTexture_Linear = null;
        _techniqueColor_Linear = null;
        _techniqueColorTextureAlpha_Linear = null;
        _techniqueInterpolateColor_Linear = null;

        _techniqueTexture_Linear_CM = null;
        _techniqueAdd_Linear_CM = null;
        _techniqueSubtract_Linear_CM = null;
        _techniqueModulate_Linear_CM = null;
        _techniqueModulate2X_Linear_CM = null;
        _techniqueModulate4X_Linear_CM = null;
        _techniqueInverseTexture_Linear_CM = null;
        _techniqueColor_Linear_CM = null;
        _techniqueColorTextureAlpha_Linear_CM = null;
        _techniqueInterpolateColor_Linear_CM = null;

        _techniqueTexture_Linear_LN = null;
        _techniqueAdd_Linear_LN = null;
        _techniqueSubtract_Linear_LN = null;
        _techniqueModulate_Linear_LN = null;
        _techniqueModulate2X_Linear_LN = null;
        _techniqueModulate4X_Linear_LN = null;
        _techniqueInverseTexture_Linear_LN = null;
        _techniqueColor_Linear_LN = null;
        _techniqueColorTextureAlpha_Linear_LN = null;
        _techniqueInterpolateColor_Linear_LN = null;

        _techniqueTexture_Linear_LN_CM = null;
        _techniqueAdd_Linear_LN_CM = null;
        _techniqueSubtract_Linear_LN_CM = null;
        _techniqueModulate_Linear_LN_CM = null;
        _techniqueModulate2X_Linear_LN_CM = null;
        _techniqueModulate4X_Linear_LN_CM = null;
        _techniqueInverseTexture_Linear_LN_CM = null;
        _techniqueColor_Linear_LN_CM = null;
        _techniqueColorTextureAlpha_Linear_LN_CM = null;
        _techniqueInterpolateColor_Linear_LN_CM = null;

        mContentManager = null;
    }

    // A shader in the old format has no _LN or _Linear techniques, so a variant can be null.
    static EffectTechnique? GetTechniqueVariant(bool useDefaultOrPointFilter, EffectTechnique? point, EffectTechnique? pointLinearized, EffectTechnique? linear, EffectTechnique? linearLinearized)
    {
        return useDefaultOrPointFilter ?
            (Renderer.LinearizeTextures ? pointLinearized : point) :
            (Renderer.LinearizeTextures ? linearLinearized : linear);
    }

    public EffectTechnique? GetVertexColorTechniqueFromColorOperation(ColorOperation value, bool? useDefaultOrPointFilter = null)
    {
        if (_effect == null)
            throw new InvalidOperationException("The effect hasn't been set.");

        EffectTechnique? technique = null;

        bool useDefaultOrPointFilterInternal;

        if (_effectHasNewformat)
        {
            // If the shader has the new format both point and linear are available
            if (!useDefaultOrPointFilter.HasValue)
            {
                // Filter not specified, we don't seem to have general setting for
                // filtering in Gum so we'll use the default.
                useDefaultOrPointFilterInternal = true;
            }
            else
            {
                // Filter specified
                useDefaultOrPointFilterInternal = useDefaultOrPointFilter.Value;
            }
        }
        else
        {
            // If the shader doesn't have the new format only one version of
            // the techniques are available, probably using point filtering.
            useDefaultOrPointFilterInternal = true;
        }

        // Only Modulate and ColorTextureAlpha are available in Gum at the moment
        switch (value)
        {
            //case ColorOperation.Texture:
            //    technique = GetTechniqueVariant(
            //    useDefaultOrPointFilterInternal, _techniqueTexture, _techniqueTexture_LN, _techniqueTexture_Linear, _techniqueTexture_Linear_LN); break;

            //case ColorOperation.Add:
            //    technique = GetTechniqueVariant(
            //    useDefaultOrPointFilterInternal, _techniqueAdd, _techniqueAdd_LN, _techniqueAdd_Linear, _techniqueAdd_Linear_LN); break;

            //case ColorOperation.Subtract:
            //    technique = GetTechniqueVariant(
            //    useDefaultOrPointFilterInternal, _techniqueSubtract, _techniqueSubtract_LN, _techniqueSubtract_Linear, _techniqueSubtract_Linear_LN); break;

            case ColorOperation.Modulate:
                technique = GetTechniqueVariant(
                useDefaultOrPointFilterInternal, _techniqueModulate, _techniqueModulate_LN, _techniqueModulate_Linear, _techniqueModulate_Linear_LN); break;

            //case ColorOperation.Modulate2X:
            //    technique = GetTechniqueVariant(
            //    useDefaultOrPointFilterInternal, _techniqueModulate2X, _techniqueModulate2X_LN, _techniqueModulate2X_Linear, _techniqueModulate2X_Linear_LN); break;

            //case ColorOperation.Modulate4X:
            //    technique = GetTechniqueVariant(
            //    useDefaultOrPointFilterInternal, _techniqueModulate4X, _techniqueModulate4X_LN, _techniqueModulate4X_Linear, _techniqueModulate4X_Linear_LN); break;

            //case ColorOperation.InverseTexture:
            //    technique = GetTechniqueVariant(
            //    useDefaultOrPointFilterInternal, _techniqueInverseTexture, _techniqueInverseTexture_LN, _techniqueInverseTexture_Linear, _techniqueInverseTexture_Linear_LN); break;

            //case ColorOperation.Color:
            //    technique = GetTechniqueVariant(
            //    useDefaultOrPointFilterInternal, _techniqueColor, _techniqueColor_LN, _techniqueColor_Linear, _techniqueColor_Linear_LN); break;

            case ColorOperation.ColorTextureAlpha:
                technique = GetTechniqueVariant(
                useDefaultOrPointFilterInternal, _techniqueColorTextureAlpha, _techniqueColorTextureAlpha_LN, _techniqueColorTextureAlpha_Linear, _techniqueColorTextureAlpha_Linear_LN); break;

            //case ColorOperation.InterpolateColor:
            //    technique = GetTechniqueVariant(
            //    useDefaultOrPointFilterInternal, _techniqueInterpolateColor, _techniqueInterpolateColor_LN, _techniqueInterpolateColor_Linear, _techniqueInterpolateColor_Linear_LN); break;

            default: throw new InvalidOperationException();
        }

        return technique;
    }

    public EffectTechnique? GetColorModifierTechniqueFromColorOperation(ColorOperation value, bool? useDefaultOrPointFilter = null)
    {
        if (_effect == null)
            throw new InvalidOperationException("The effect hasn't been set.");

        EffectTechnique? technique = null;

        bool useDefaultOrPointFilterInternal;

        if (_effectHasNewformat)
        {
            // If the shader has the new format both point and linear are available
            if (!useDefaultOrPointFilter.HasValue)
            {
                // Filter not specified, we don't seem to have general setting for
                // filtering in Gum so we'll use the default.
                useDefaultOrPointFilterInternal = true;
            }
            else
            {
                // Filter specified
                useDefaultOrPointFilterInternal = useDefaultOrPointFilter.Value;
            }
        }
        else
        {
            // If the shader doesn't have the new format only one version of
            // the techniques are available, probably using point filtering.
            useDefaultOrPointFilterInternal = true;
        }

        switch (value)
        {
            //case ColorOperation.Texture:
            //    technique = GetTechniqueVariant(
            //    useDefaultOrPointFilterInternal, _techniqueTexture_CM, _techniqueTexture_LN_CM, _techniqueTexture_Linear_CM, _techniqueTexture_Linear_LN_CM); break;

            //case ColorOperation.Add:
            //    technique = GetTechniqueVariant(
            //    useDefaultOrPointFilterInternal, _techniqueAdd_CM, _techniqueAdd_LN_CM, _techniqueAdd_Linear_CM, _techniqueAdd_Linear_LN_CM); break;

            //case ColorOperation.Subtract:
            //    technique = GetTechniqueVariant(
            //    useDefaultOrPointFilterInternal, _techniqueSubtract_CM, _techniqueSubtract_LN_CM, _techniqueSubtract_Linear_CM, _techniqueSubtract_Linear_LN_CM); break;

            case ColorOperation.Modulate:
                technique = GetTechniqueVariant(
                useDefaultOrPointFilterInternal, _techniqueModulate_CM, _techniqueModulate_LN_CM, _techniqueModulate_Linear_CM, _techniqueModulate_Linear_LN_CM); break;

            //case ColorOperation.Modulate2X:
            //    technique = GetTechniqueVariant(
            //    useDefaultOrPointFilterInternal, _techniqueModulate2X_CM, _techniqueModulate2X_LN_CM, _techniqueModulate2X_Linear_CM, _techniqueModulate2X_Linear_LN_CM); break;

            //case ColorOperation.Modulate4X:
            //    technique = GetTechniqueVariant(
            //    useDefaultOrPointFilterInternal, _techniqueModulate4X_CM, _techniqueModulate4X_LN_CM, _techniqueModulate4X_Linear_CM, _techniqueModulate4X_Linear_LN_CM); break;

            //case ColorOperation.InverseTexture:
            //    technique = GetTechniqueVariant(
            //    useDefaultOrPointFilterInternal, _techniqueInverseTexture_CM, _techniqueInverseTexture_LN_CM, _techniqueInverseTexture_Linear_CM, _techniqueInverseTexture_Linear_LN_CM); break;

            //case ColorOperation.Color:
            //    technique = GetTechniqueVariant(
            //    useDefaultOrPointFilterInternal, _techniqueColor_CM, _techniqueColor_LN_CM, _techniqueColor_Linear_CM, _techniqueColor_Linear_LN_CM); break;

            case ColorOperation.ColorTextureAlpha:
                technique = GetTechniqueVariant(
                useDefaultOrPointFilterInternal, _techniqueColorTextureAlpha_CM, _techniqueColorTextureAlpha_LN_CM, _techniqueColorTextureAlpha_Linear_CM, _techniqueColorTextureAlpha_Linear_LN_CM); break;

            //case ColorOperation.InterpolateColor:
            //    technique = GetTechniqueVariant(
            //    useDefaultOrPointFilterInternal, _techniqueInterpolateColor_CM, _techniqueInterpolateColor_LN_CM, _techniqueInterpolateColor_Linear_CM, _techniqueInterpolateColor_Linear_LN_CM); break;

            default: throw new InvalidOperationException();
        }

        return technique;
    }
}

public class DeviceManager : IGraphicsDeviceService
{
    public DeviceManager(GraphicsDevice device)
    {
        GraphicsDevice = device;
    }

    public GraphicsDevice GraphicsDevice { get; }

#pragma warning disable CS0067 // required by IGraphicsDeviceService; this wraps an existing device and never raises them
    public event EventHandler<EventArgs>? DeviceCreated;
    public event EventHandler<EventArgs>? DeviceDisposing;
#pragma warning restore CS0067

    private EventHandler<EventArgs>? deviceReset;
    event EventHandler<EventArgs> IGraphicsDeviceService.DeviceReset
    {
        add
        {
            lock (this)
            {
                deviceReset += value;
            }
        }
        remove
        {
            lock (this)
            {
                deviceReset -= value;
            }
        }
    }

#pragma warning disable CS0067 // required by IGraphicsDeviceService; this wraps an existing device and never raises them
    public event EventHandler<EventArgs>? DeviceResetting;
#pragma warning restore CS0067
}

public class ServiceProvider : IServiceProvider
{
    private readonly IGraphicsDeviceService deviceService;

    public ServiceProvider(IGraphicsDeviceService deviceService)
    {
        this.deviceService = deviceService;
    }

    public object GetService(Type serviceType)
    {
        return deviceService;
    }
}

#endregion
