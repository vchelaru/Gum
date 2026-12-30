using Gum;
using Gum.Renderables;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RenderingLibrary.Graphics;
public class Renderer : IRenderer
{
    /// <summary>
    /// Whether renderable objects should call Render
    /// on contained children. This is true by default, 
    /// results in a hierarchical rendering order.
    /// </summary>
    public static bool RenderUsingHierarchy = true;

    /// <summary>
    /// When true (the default), the render walk skips any renderable that falls entirely outside
    /// the active clip rectangle, along with its subtree — avoiding draw work for scrolled-off
    /// content in clipping containers (#2998). Set false to render all clipped content; this is a
    /// diagnostic escape hatch, not a routine toggle, so report cases that need it. Forwards to the
    /// backend-agnostic <see cref="CameraScissorExtensions.CullOffscreenWhenClipped"/>.
    /// </summary>
    public static bool CullOffscreenWhenClipped
    {
        get => CameraScissorExtensions.CullOffscreenWhenClipped;
        set => CameraScissorExtensions.CullOffscreenWhenClipped = value;
    }

    List<Layer> _layers;
    ReadOnlyCollection<Layer> _layersReadOnly;

    // Raylib's BeginScissorMode replaces the active scissor rather than intersecting,
    // so we must track ancestors and intersect manually for nested ClipsChildren.
    Stack<System.Drawing.Rectangle> _scissorStack = new();

    // Per-render-target-container offscreen textures, keyed by the container's contained
    // renderable (issue #3434). Baked in a pre-pass before the outer BeginMode2D and composited
    // back in place during the main walk. Reuses the shared RenderTargetServiceBase lifecycle
    // (exact-size recreation on resize + frame-boundary sweep) exactly like ShadowBlur.
    readonly Gum.Renderables.RenderTextureService _renderTargetService = new();

    // True while baking a render-target container's subtree into its offscreen texture. Inside a
    // bake, GetScissorRectangleFor rebases scissor rects into RT-local space (the clamped top-left is
    // the RT origin) so a ClipsChildren descendant clips correctly within the RT (#3440).
    bool _isBakingRenderTarget;

    // The active bake's clamped top-left in world coords, captured so the bake-local scissor and
    // cull-bounds mappings can convert a descendant's absolute bounds into RT-local pixels. Only
    // meaningful while _isBakingRenderTarget is true; bakes are never re-entrant (post-order means
    // an inner RT is fully baked before its outer one begins), so single fields suffice.
    float _bakeLeft;
    float _bakeTop;

    // The render-target container being baked. A turned container bakes its children upright, so a
    // descendant's clip and cull rectangles are turned back about the container before they are
    // rebased onto the bake origin (#6618).
    IRenderableIpso? _bakeContainer;

    // Reused across bakes so a bake doesn't allocate a fresh scissor stack each frame. Swapped in
    // for the duration of a bake and restored afterward; balanced push/pop leaves it empty.
    readonly Stack<System.Drawing.Rectangle> _bakeScissorStack = new();

    // Reused across layers and frames so the build phase does not allocate per frame after
    // warm-up, mirroring the xnalike Renderer's _scratchCommands (#4154). The renderer owns
    // the buffer; the orderer writes into it.
    readonly List<DrawCommand> _scratchCommands = new();

    // Separate buffer for the render-target bake so a bake can never stomp the main pass's
    // in-flight command list. Bakes run post-order and are never re-entrant, so one buffer
    // serves all of them.
    readonly List<DrawCommand> _bakeCommands = new();

    // Cached bake rectangle mappings and the layer they read. Allocated once rather than as
    // per-bake lambdas: a closure per BuildDrawList call is exactly the per-frame allocation the
    // main pass was fixed for (#4190). Only read while a bake is running, which is never
    // re-entrant, so a single layer field is enough.
    readonly Func<IRenderableIpso, System.Drawing.Rectangle> _bakeScissorRectangleMapping;
    readonly Func<IRenderableIpso, System.Drawing.Rectangle> _bakeCullTestBoundsMapping;
    Layer? _bakeLayer;

    // Set during the PreRender walk (which already traverses the whole visible tree) when any
    // render-target container is present, so the bake pre-pass is skipped entirely for the common
    // case of screens with no render targets — no extra full traversal.
    bool _frameHasRenderTarget;

    // Cache owners of render-target containers referenced by a visible Sprite's
    // RenderTargetTextureSource. Collected once per Draw (before PreRender) so an INVISIBLE but
    // referenced container still bakes — mirrors MonoGame's #1643 fix (Renderer.cs). Unlike MonoGame
    // this needs no per-host-frame caching: raylib bakes all layers in a single pass per Draw, so one
    // collection per Draw suffices (#3452).
    readonly HashSet<IRenderableIpso> _referencedRenderTargetOwners = new();

#if XNALIKE
    SpriteRenderer spriteRenderer = new SpriteRenderer();
#endif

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
            if (SystemManagers.Default == null)
            {
                throw new InvalidOperationException(
                    "The SystemManagers.Default is null. You must either specify the default SystemManagers, or use a custom SystemsManager if your app has multiple SystemManagers.");
            }
            return SystemManagers.Default.Renderer;

        }
    }
    Camera _camera = new Camera();
    public Camera Camera => _camera;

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
    /// The raylib <see cref="Camera2D"/> currently established via <c>BeginMode2D</c> for the pass in
    /// progress — the main-walk camera during the main walk, or a render-target container's bake
    /// camera while that container's subtree is baking. Exposed so a mid-walk offscreen consumer
    /// (e.g. <see cref="ShadowBlurRenderer"/>) can re-establish it after its own
    /// <c>BeginTextureMode</c>/<c>EndTextureMode</c> passes, which raylib's <c>EndTextureMode</c>
    /// resets to identity (issue #3460). Primarily for internal renderer/renderable use.
    /// </summary>
    public Camera2D ActiveCamera2D { get; private set; }

    /// <summary>
    /// The render texture a render-target container's bake is currently drawing into via
    /// <c>BeginTextureMode</c>, or <c>null</c> during the main walk (which draws to the screen).
    /// Exposed so a mid-walk offscreen consumer (e.g. <see cref="ShadowBlurRenderer"/>) can
    /// re-establish it after its own <c>BeginTextureMode</c>/<c>EndTextureMode</c> passes, which
    /// raylib's <c>EndTextureMode</c> unconditionally unbinds and does not restore an enclosing
    /// render texture (issue #3464 — the render-target analogue of #3460's camera clobber).
    /// Primarily for internal renderer/renderable use.
    /// </summary>
    public RenderTexture2D? ActiveRenderTexture { get; private set; }

    /// <summary>
    /// Per-renderable shadow-blur service. Owns the Gaussian shader and the per-renderable
    /// render textures (issue #2865). Renderables call <c>Renderer.Self.ShadowBlur.Draw(this, ...)</c>
    /// from their <c>Render</c> method; the renderer sweeps unused entries at the top of every
    /// frame via <see cref="ShadowBlurRenderer.ClearUnusedRenderTargetsLastFrame"/>.
    /// </summary>
    public ShadowBlurRenderer ShadowBlur { get; }

    /// <summary>
    /// The shader for <see cref="ColorOperation.ColorTextureAlpha"/>: the texture acts as an alpha
    /// mask filled with the element's tint color (issue #3486).
    /// </summary>
    public Gum.Renderables.ColorOperationShader ColorTextureAlphaShader { get; }

    /// <summary>
    /// The shader for <see cref="ColorOperation.Add"/>: the tint's RGB is added to the texture's
    /// (issue #7845).
    /// </summary>
    public Gum.Renderables.ColorOperationShader AddColorOperationShader { get; }

    /// <summary>
    /// The shader a sprite or nine-slice binds for <paramref name="colorOperation"/>, or null for
    /// Modulate (the default), which draws unshaded.
    /// </summary>
    public Gum.Renderables.ColorOperationShader? GetColorOperationShader(ColorOperation colorOperation) => colorOperation switch
    {
        ColorOperation.ColorTextureAlpha => ColorTextureAlphaShader,
        ColorOperation.Add => AddColorOperationShader,
        _ => null,
    };

    /// <summary>
    /// Per-frame render-state-change counters for this renderer, including the authoritative
    /// <see cref="RenderStateChangeStatistics.DrawCallCount"/> measured via the owned RenderBatch.
    /// Reset at the start of each <see cref="Draw(SystemManagers)"/> and readable afterward to
    /// gauge how well a frame batches.
    /// </summary>
    public RenderStateChangeStatistics RenderStateChangeStatistics { get; private set; }

    /// <summary>
    /// Owns a private raylib <c>RenderBatch</c> and counts the GPU draw calls issued during a Gum
    /// render pass. Renderables that issue raylib state changes (blend / scissor / render-target /
    /// shader) must route them through this counter's wrapper methods so the count stays accurate.
    /// </summary>
    public BatchDrawCallCounter BatchDrawCallCounter { get; private set; }

    public static BlendState NormalBlendState
    {
        get;
        set;
    } = BlendState.NonPremultiplied;


    public Layer MainLayer => _layers[0];
    public ReadOnlyCollection<Layer> Layers => _layersReadOnly;

    public Layer AddLayer()
    {
        Layer layer = new Layer();
        _layers.Add(layer);
        return layer;
    }

    public void AddLayer(Layer layer) => _layers.Add(layer);

    public void RemoveLayer(Layer layer) => _layers.Remove(layer);

    public Renderer()
    {
        _layers = new List<Layer>();
        _layersReadOnly = new ReadOnlyCollection<Layer>(_layers);
        _layers.Add(new Layer());
        ShadowBlur = new ShadowBlurRenderer();
        ColorTextureAlphaShader = Gum.Renderables.ColorOperationShader.CreateColorTextureAlpha();
        AddColorOperationShader = Gum.Renderables.ColorOperationShader.CreateAdd();
        RenderStateChangeStatistics = new RenderStateChangeStatistics();
        BatchDrawCallCounter = new BatchDrawCallCounter();
        _bakeScissorRectangleMapping = renderable => GetScissorRectangleFor(_bakeLayer, renderable);
        _bakeCullTestBoundsMapping = renderable => GetCullTestBoundsFor(_bakeLayer, renderable);
    }


    /// <summary>
    /// Set while drawing a frame into a texture cleared to transparent that is saved as an image
    /// (<c>gumcli screenshot --backend raylib</c>). Each layer then draws inside the same premultiply
    /// pass a render-target bake uses, so the texture holds premultiplied color with correct alpha; the
    /// caller un-premultiplies it before saving a straight-alpha PNG. Without it raylib's
    /// <c>BlendMode.Alpha</c> writes alpha as srcA * srcA over the transparent clear (#7992).
    /// </summary>
    public bool IsDrawingToTransparentTarget { get; set; }

    internal void Draw(SystemManagers systemManagers)
    {
        Draw(systemManagers, _layers);
    }

    // Every frame-boundary step below runs unconditionally, because this Draw is the host frame on
    // raylib — there is no GumBatch here issuing several Begin/Draw/End cycles per frame. That is
    // why this Renderer has no BeginFrame/EndFrame/NotifyHostFrameAdvanced and none of the
    // _*ForHostFrame latch flags the XNA Renderer carries: those exist purely to make this work
    // happen once across multiple cycles. Deliberate, not a porting gap (#4598).
    private void Draw(SystemManagers managers, List<Layer> layers)
    {
        // Frame-boundary RT sweep — release per-renderable shadow RTs whose owner wasn't drawn
        // last frame (renderable removed, hidden, or resized). Mirrors the MonoGame RenderTargetService
        // pattern in RenderingLibrary/Graphics/Renderer.cs.
        ShadowBlur.ClearUnusedRenderTargetsLastFrame();

        // Same frame-boundary sweep for render-target-container textures (#3434). A container that
        // stopped being an RT, was removed, hidden, or resized has its offscreen texture reclaimed.
        _renderTargetService.ClearUnusedRenderTargetsLastFrame();

        // Clear last frame's counts before the pass; the owned-batch counter repopulates
        // DrawCallCount as it banks each flush below.
        RenderStateChangeStatistics.Reset();

        // Reset per-frame; PreRender flips this true if it encounters any render-target container,
        // which is the only thing that makes the bake pre-pass run (#3434 perf fast-out).
        _frameHasRenderTarget = false;

        // Collect the render-target containers referenced by visible Sprites before PreRender so an
        // invisible-but-referenced container still bakes (#3452). Runs every Draw; raylib bakes all
        // layers in one pass so no per-host-frame caching is needed (unlike MonoGame).
        _referencedRenderTargetOwners.Clear();
        for (int i = 0; i < layers.Count; i++)
        {
            CollectReferencedRenderTargets(layers[i].Renderables);
        }

        // GetRenderWidth/Height (physical framebuffer pixels) rather than GetScreenWidth/Height
        // (logical/DPI-unaware size) to match XNALIKE's BackBufferWidth/Height convention (#3572).
        _camera.ClientWidth = Raylib.GetRenderWidth();
        _camera.ClientHeight = Raylib.GetRenderHeight();

        // Substitute our owned RenderBatch for raylib's default so its draw counter can be read,
        // then route the mode/scissor state changes below through the counter so each batch flush
        // is banked into RenderStateChangeStatistics.DrawCallCount.
        BatchDrawCallCounter.BeginPass(RenderStateChangeStatistics);

        // The host may have called Draw inside its own BeginTextureMode (rendering Gum into a render
        // texture). raylib's EndTextureMode, which every render-target bake and blurred shadow runs,
        // unbinds whatever texture is active and restores nothing, so the rest of the frame would
        // land on the screen instead. Record the host's texture so it can be rebound (#7290). Its size
        // comes from GetRenderWidth/Height, which raylib reports as the bound texture's size while
        // one is active, the same size the camera above already uses.
        RenderTexture2D? hostRenderTexture = GetHostRenderTexture();
        ActiveRenderTexture = hostRenderTexture;

        // Pre-pass, BEFORE the outer BeginMode2D: resolve layout-time properties, then bake every
        // render-target container's subtree into its offscreen texture. Baking must happen outside
        // the outer camera's active Mode2D — the RT bake runs its own BeginTextureMode +
        // BeginMode2D, and the outer camera matrix would otherwise leak into it. This mirrors how
        // the MonoGame renderer runs its render-target PreRender before BeginSpriteBatch (#3434).
        for (int i = 0; i < layers.Count; i++)
        {
            Layer layer = layers[i];
            // Walk the visual tree calling PreRender on every visible IRenderable before
            // drawing the layer. Mirrors SkiaGum's Renderer.PreRender pattern. This is the
            // canonical hook for runtimes that need camera/zoom-aware resolution of
            // properties (e.g. StrokeWidthUnits = ScreenPixel on CircleRuntime /
            // RectangleRuntime / PolygonRuntime — see #2757). Without it those runtimes had
            // to push StrokeWidth immediately in the setter as a workaround.
            PreRender(layer.Renderables, managers);
        }

        // Only bake if PreRender saw at least one render-target container this frame — screens with
        // none skip the whole extra tree traversal.
        if (_frameHasRenderTarget)
        {
            for (int i = 0; i < layers.Count; i++)
            {
                BakeRenderTargetsInSubtree(layers[i].Renderables, layers[i], managers);
            }
        }

        if (_frameHasRenderTarget && hostRenderTexture.HasValue)
        {
            // The bakes above each ended with EndTextureMode, which unbound the host's texture.
            BatchDrawCallCounter.BeginTextureMode(hostRenderTexture.Value);
        }

        for (int i = 0; i < layers.Count; i++)
        {
            Layer layer = layers[i];
            if (layer.IsLinearFilteringEnabled != null)
            {
                //mRenderStateVariables.Filtering = layer.IsLinearFilteringEnabled.Value;
            }
            else
            {
                //mRenderStateVariables.Filtering = TextureFilter == TextureFilter.Linear;
            }

            // Each layer gets its own Camera2D built from its LayerCameraSettings (position/zoom/
            // IsInScreenSpace) falling back to the main camera when unset, so a screen-space HUD
            // layer actually renders fixed on screen instead of panning/zooming with everything
            // else (#4367). Record the active one so a mid-walk offscreen consumer can re-establish
            // it after its own EndTextureMode resets the modelview (issue #3460).
            Camera2D layerCamera2D = GetCamera2DForLayer(layer);
            ActiveCamera2D = layerCamera2D;
            BatchDrawCallCounter.BeginMode2D(layerCamera2D);
            if (IsDrawingToTransparentTarget)
            {
                BatchDrawCallCounter.BeginRenderTargetBlend();
            }

            RenderLayer(managers, layer, prerender: false);

            if (IsDrawingToTransparentTarget)
            {
                BatchDrawCallCounter.EndRenderTargetBlend();
            }
            BatchDrawCallCounter.EndMode2D();
        }

        ActiveRenderTexture = null;
        BatchDrawCallCounter.EndPass();
    }

    // The render texture the host bound with BeginTextureMode before calling Draw, or null when
    // drawing straight to the screen. raylib exposes only the active framebuffer id and its size,
    // which is all BeginTextureMode reads from a RenderTexture2D to bind it again.
    private static RenderTexture2D? GetHostRenderTexture()
    {
        uint framebufferId = Rlgl.GetActiveFramebuffer();
        if (framebufferId == 0)
        {
            return null;
        }

        return new RenderTexture2D
        {
            Id = framebufferId,
            Texture = new Texture2D { Width = Raylib.GetRenderWidth(), Height = Raylib.GetRenderHeight() },
        };
    }

    // Builds the Camera2D used to draw a single layer, factoring in LayerCameraSettings on top of
    // the main camera (#4367). The Offset (where the target maps to on screen) always follows the
    // main camera's CameraCenterOnScreen -- LayerCameraSettings has no center-mode override of its
    // own -- matching Layer.GetEffectiveCamera's ground truth already used for hit-testing/scissor.
    private Camera2D GetCamera2DForLayer(Layer layer)
    {
        layer.GetEffectiveCamera(_camera, out float effectiveX, out float effectiveY, out float effectiveZoom);

        return new Camera2D
        {
            Zoom = effectiveZoom,
            Target = new System.Numerics.Vector2(effectiveX, effectiveY),
            Offset = _camera.CameraCenterOnScreen == CameraCenterOnScreen.Center
                ? new System.Numerics.Vector2(_camera.ClientWidth / 2f, _camera.ClientHeight / 2f)
                : System.Numerics.Vector2.Zero,
            Rotation = 0,
        };
    }

    public void RenderLayer(ISystemManagers managers, Layer layer, bool prerender = true)
    {

        layer.SortRenderables();

        Render(layer.Renderables, managers, layer);
    }

    // Recursive PreRender walk — mirrors SkiaGum.Renderer.PreRender. Hidden subtrees are
    // skipped (no need to resolve unit-aware properties for things that won't draw). Both the
    // layer's ReadOnlyCollection and a renderable's ObservableCollection<IRenderableIpso>
    // implement IList<IRenderableIpso>, so one overload covers both.
    private void PreRender(System.Collections.Generic.IList<IRenderableIpso> renderables, ISystemManagers managers)
    {
        for (int i = 0; i < renderables.Count; i++)
        {
            IRenderableIpso renderable = renderables[i];
            // An invisible render-target container still needs its subtree PreRendered (and must flip
            // _frameHasRenderTarget) when a visible Sprite references it, so the bake pre-pass runs and
            // resolves its children's layout-time properties (#3452).
            bool isReferencedRenderTarget = renderable.IsRenderTarget && IsReferencedRenderTargetOwner(renderable);
            if (!renderable.Visible && !isReferencedRenderTarget)
            {
                continue;
            }
            if (renderable.IsRenderTarget)
            {
                _frameHasRenderTarget = true;
            }
            renderable.PreRender(managers);
            if (renderable.Children != null)
            {
                PreRender(renderable.Children, managers);
            }
        }
    }

    // Populates _referencedRenderTargetOwners with the cache owner of every render-target container
    // referenced by a visible Sprite's RenderTargetTextureSource. Both a top-level Sprite (the walk
    // hands the contained Sprite directly) and a nested one (a SpriteRuntime wrapping the Sprite)
    // implement IRenderTargetTextureReferencer, so one interface test covers both — the same detection
    // path the xnalike and Skia Renderers use (#3992). See #3452 / #1643.
    private void CollectReferencedRenderTargets(System.Collections.Generic.IList<IRenderableIpso> renderables)
    {
        for (int i = 0; i < renderables.Count; i++)
        {
            IRenderableIpso renderable = renderables[i];
            if (!renderable.Visible)
            {
                continue;
            }

            if (renderable is IRenderTargetTextureReferencer textureReferencer &&
                textureReferencer.RenderTargetTextureSource != null)
            {
                _referencedRenderTargetOwners.Add(
                    ResolveRenderTargetCacheOwner(textureReferencer.RenderTargetTextureSource));
            }

            if (renderable.Children != null)
            {
                CollectReferencedRenderTargets(renderable.Children);
            }
        }
    }

    // Whether the given render-target container is referenced by a visible Sprite this Draw. Resolves
    // to the container's cache owner so both the GraphicalUiElement wrapper and the contained
    // renderable form match the keys stored during collection (#3452).
    private bool IsReferencedRenderTargetOwner(IRenderableIpso renderable) =>
        _referencedRenderTargetOwners.Contains(ResolveRenderTargetCacheOwner(renderable));

    private void Render(ReadOnlyCollection<IRenderableIpso> renderables, ISystemManagers managers, Layer layer)
    {
        _scissorStack.Clear();

        // Build phase: flatten the (already Z-sorted) layer into a sequence of DrawCommands via
        // the shared HierarchicalOrderer -- the same builder MonoGame/KNI/FNA use for their main
        // pass (#4154). Submit phase below walks that sequence, issuing the raylib-specific
        // scissor stack / BatchDrawCallCounter / render-target composite calls. BakeRenderTarget
        // uses the same build-then-submit shape via the orderer's subtree entry point, so raylib
        // has a single walk implementation.
        ((ILayerClipBoundsOrderer)HierarchicalOrderer.Instance).BuildDrawList(layer, _scratchCommands,
            new ClipBoundsSource(_camera, layer).WithOffscreenCullMargin(OffscreenCullMarginInPixels));
        Submit(_scratchCommands, layer, managers);
    }

    /// <summary>
    /// Main-pass submit phase: walks the flat <see cref="DrawCommand"/> list produced by
    /// <see cref="HierarchicalOrderer"/> and issues the corresponding raylib scissor / draw
    /// calls. The orderer is responsible for visibility, off-screen culling, ClipsChildren
    /// bracketing, and hierarchy traversal; this method only translates commands into raylib
    /// calls.
    /// </summary>
    private void Submit(List<DrawCommand> commands, Layer layer, ISystemManagers managers)
    {
        int count = commands.Count;
        for (int i = 0; i < count; i++)
        {
            DrawCommand command = commands[i];

            // Outlined texts leave their blend open, so a row of them stays in one draw call (#10040).
            Text? text = command.Kind == DrawCommandKind.DrawRenderable
                ? ((command.Target as GraphicalUiElement)?.RenderableComponent ?? command.Target) as Text
                : null;
            bool keepsPremultipliedBlend = text?.DrawsWithPremultipliedBlend == true;
            if (command.Kind == DrawCommandKind.DrawRenderable && !keepsPremultipliedBlend)
            {
                BatchDrawCallCounter.EndPremultipliedBlend();
            }

            // A render-target container always renders as a single composited unit (its subtree
            // was already baked into an offscreen texture during the pre-pass) and never
            // participates in the scissor stack, even if it also has ClipsChildren set.
            // The orderer brackets ClipsChildren independently of IsRenderTarget
            // (see HierarchicalOrdererTests.BuildDrawList_IsRenderTargetNodeWithClipsChildren_
            // StillBracketsButDoesNotRecurse), so this guard applies uniformly across BeginClip /
            // DrawRenderable / EndClip rather than assuming the brackets are already absent. Covered
            // by ClipWalkConformanceTests.Draw_TopLevelRenderTargetContainerWithClipsChildren_
            // CompositesOnceWithoutDoubleDrawingChildren (#4154).
            if (command.Target.IsRenderTarget)
            {
                if (command.Kind == DrawCommandKind.DrawRenderable)
                {
                    ContainerAlpha.Current = command.InheritedAlpha;
                    CompositeRenderTarget(command.Target);
                    ContainerAlpha.Current = 1;
                }
                continue;
            }

            switch (command.Kind)
            {
                case DrawCommandKind.BeginClip:
                    BeginClipScope(layer, command.Target, command.EnclosingBoundsClip);
                    break;
                case DrawCommandKind.DrawRenderable:
                    ContainerAlpha.Current = command.InheritedAlpha;
                    KeepsPremultipliedBlend = keepsPremultipliedBlend;
                    command.Target.Render(managers);
                    KeepsPremultipliedBlend = false;
                    ContainerAlpha.Current = 1;
                    break;
                case DrawCommandKind.EndClip:
                    EndClipScope();
                    break;
            }
        }
        BatchDrawCallCounter.EndPremultipliedBlend();
    }

    /// <summary>
    /// Whether an outlined text leaves the premultiplied blend open for the next one. False for a text drawn outside
    /// this renderer's walk, which has to restore the blend itself.
    /// </summary>
    internal bool KeepsPremultipliedBlend { get; private set; }

    // #4155: pushed before the element's own Render() -- BeginClip precedes DrawRenderable in the
    // orderer's command list, so a clipping element's own draw is bounded by its own clip.
    private void BeginClipScope(Layer layer, IRenderableIpso element, System.Drawing.Rectangle? enclosingBoundsClip)
    {
        System.Drawing.Rectangle rect = GetScissorRectangleFor(layer, element);
        // A Bounds clip sets no scissor, so a scissor nested in one is kept inside it here (#8797).
        if (enclosingBoundsClip.HasValue)
        {
            rect = System.Drawing.Rectangle.Intersect(rect, enclosingBoundsClip.Value);
        }
        System.Drawing.Rectangle effective = _scissorStack.Count > 0
            ? System.Drawing.Rectangle.Intersect(_scissorStack.Peek(), rect)
            : rect;
        _scissorStack.Push(effective);
        BatchDrawCallCounter.BeginScissorMode(effective.X, effective.Y, effective.Width, effective.Height);
    }

    private void EndClipScope()
    {
        _scissorStack.Pop();
        if (_scissorStack.Count > 0)
        {
            System.Drawing.Rectangle parent = _scissorStack.Peek();
            BatchDrawCallCounter.BeginScissorMode(parent.X, parent.Y, parent.Width, parent.Height);
        }
        else
        {
            BatchDrawCallCounter.EndScissorMode();
        }
    }

    // Scissor rectangle for a clipping element, in whatever coordinate space the current pass uses:
    // screen space normally, RT-local pixel space during a bake. During a bake drawing is redirected
    // into the container's offscreen framebuffer via an offset BeginMode2D, so a descendant's clip
    // rect must be expressed relative to the bake origin (the clamped top-left). raylib's
    // BeginScissorMode takes top-left coordinates and applies its own Y flip; passing the RT-local
    // top-left rect directly clips the correct rows on both hardware GL and software GL (Mesa
    // llvmpipe) — no screen-height compensation is needed (that was the #3436 mistake, #3440).
    private System.Drawing.Rectangle GetScissorRectangleFor(Layer? layer, IRenderableIpso element)
    {
        if (!_isBakingRenderTarget)
        {
            return _camera.GetScissorRectangleFor(layer, element);
        }

        element.GetAbsoluteBoundsInBake(_bakeContainer,
            out float worldLeft, out float worldTop, out float worldRight, out float worldBottom);
        float zoom = _camera.Zoom;
        int left = global::RenderingLibrary.Math.MathFunctions.RoundToInt((worldLeft - _bakeLeft) * zoom);
        int top = global::RenderingLibrary.Math.MathFunctions.RoundToInt((worldTop - _bakeTop) * zoom);
        int right = global::RenderingLibrary.Math.MathFunctions.RoundToInt((worldRight - _bakeLeft) * zoom);
        int bottom = global::RenderingLibrary.Math.MathFunctions.RoundToInt((worldBottom - _bakeTop) * zoom);
        return new System.Drawing.Rectangle(left, top, right - left, bottom - top);
    }

    // Like GetScissorRectangleFor, but for renderables whose actual drawn extent can exceed their
    // own declared bounds (e.g. a multi-line TextBox's Text, whose Height is fixed to its visible
    // box while it scrolls via Y — see CameraScissorExtensions.ExpandWorldTopBottomForWrappedTextExcess),
    // widens the world Top/Bottom before either the camera or bake-local transform below. Used only
    // for the off-screen cull decision above (#4144); GetScissorRectangleFor itself is unchanged and
    // still drives the actual scissor/clip application.
    private System.Drawing.Rectangle GetCullTestBoundsFor(Layer? layer, IRenderableIpso element)
    {
        if (!_isBakingRenderTarget)
        {
            return _camera.GetCullTestBoundsFor(layer, element);
        }

        element.GetAbsoluteBoundsInBake(_bakeContainer,
            out float worldLeft, out float worldTop, out float worldRight, out float worldBottom);
        CameraScissorExtensions.ExpandWorldTopBottomForWrappedTextExcess(element, ref worldTop, ref worldBottom);

        float zoom = _camera.Zoom;
        int left = global::RenderingLibrary.Math.MathFunctions.RoundToInt((worldLeft - _bakeLeft) * zoom);
        int top = global::RenderingLibrary.Math.MathFunctions.RoundToInt((worldTop - _bakeTop) * zoom);
        int right = global::RenderingLibrary.Math.MathFunctions.RoundToInt((worldRight - _bakeLeft) * zoom);
        int bottom = global::RenderingLibrary.Math.MathFunctions.RoundToInt((worldBottom - _bakeTop) * zoom);
        return new System.Drawing.Rectangle(left, top, right - left, bottom - top);
    }

    // Post-order (innermost-first) walk that bakes every render-target container's subtree into an
    // offscreen texture before the main compositing walk. Post-order so a nested inner RT is baked
    // before its outer container, which then composites the inner's finished texture while baking.
    private void BakeRenderTargetsInSubtree(
        System.Collections.Generic.IList<IRenderableIpso> renderables, Layer layer, ISystemManagers managers)
    {
        for (int i = 0; i < renderables.Count; i++)
        {
            IRenderableIpso renderable = renderables[i];
            // An invisible container is normally skipped (it draws nothing to screen), but a
            // referenced one still bakes so a visible Sprite can sample its cached texture (#3452).
            bool isReferencedRenderTarget = renderable.IsRenderTarget && IsReferencedRenderTargetOwner(renderable);
            if (!renderable.Visible && !isReferencedRenderTarget)
            {
                continue;
            }

            if (renderable.Children != null)
            {
                BakeRenderTargetsInSubtree(renderable.Children, layer, managers);
            }

            if (renderable.IsRenderTarget)
            {
                BakeRenderTarget(renderable, layer, managers);
            }
        }
    }

    // Bakes a single render-target container's child subtree into its cached offscreen texture.
    // Children draw at their absolute world coordinates; an offset BeginMode2D targeting the
    // container's clamped top-left maps those into RT-local pixel space. Children are rendered under
    // a premultiply blend (straight src -> premultiplied dst) so the texture composites back without
    // the double-blend dark fringe — see CompositeRenderTarget for the matching premultiplied blit.
    // A degenerate (zero-size) clamp bakes nothing; the composite path then renders nothing either,
    // so the subtree does not appear (matching MonoGame, #3478).
    private void BakeRenderTarget(IRenderableIpso container, Layer layer, ISystemManagers managers)
    {
        // Shared clamp+size helper (#3478) — MonoGame's GetRenderTargetFor uses the same one — so the
        // camera-visible-bounds math is identical across backends by construction.
        RenderTargetBounds bounds = _camera.GetRenderTargetBounds(container);

        // Skip the bake when the container clamps to a non-positive size — a 0-sized pre-layout
        // container, or (the #3475 case) one positioned entirely off-camera. This size guard is what
        // actually stops the off-camera bake: GetFor returns default(RenderTexture2D) for a
        // non-positive size, but because RenderTexture2D is a value type that default does NOT read as
        // null through the RenderTexture2D? local below — RenderTargetServiceBase's TRenderTarget? is
        // an unconstrained nullable, not a Nullable<>, so a plain (even zeroed) struct lifts to a
        // non-null nullable and the `== null` check can never fire here. Without this guard,
        // BeginTextureMode would bind the zeroed texture's FBO id 0 (the default framebuffer) and the
        // ClearBackground below would wipe the whole window to transparent black. Mirrors the matching
        // guard in CompositeRenderTarget.
        if (!bounds.HasVisibleArea)
        {
            return;
        }

        IRenderableIpso cacheOwner = ResolveRenderTargetCacheOwner(container);
        RenderTexture2D? renderTexture = _renderTargetService.GetFor(cacheOwner, bounds.Width, bounds.Height);
        if (renderTexture == null)
        {
            return;
        }

        BatchDrawCallCounter counter = BatchDrawCallCounter;

        // Children draw turned by their absolute rotation, so the bake undoes the container's own
        // absolute rotation about its origin (its absolute top-left, the pivot it turns about) and
        // the texture holds the upright container; CompositeRenderTarget turns it back (#6617,
        // MonoGame's undoRotation matrix). raylib's Camera2D rotates clockwise for a positive angle
        // and Gum counterclockwise, so the container's rotation passes through unchanged. A turned
        // container's bounds are unclamped (GetRenderTargetBounds), so Left/Top is that origin.
        Camera2D bakeCamera = new Camera2D
        {
            Target = new System.Numerics.Vector2(bounds.Left, bounds.Top),
            Offset = System.Numerics.Vector2.Zero,
            Zoom = _camera.Zoom,
            Rotation = container.GetAbsoluteRotation(),
        };

        // Swap in the reusable bake scissor stack (avoids a per-bake allocation) so the main-walk
        // scissor stack is isolated from the bake, and capture the bake origin so the scissor mapping
        // can rebase a ClipsChildren descendant's clip rect into RT-local space (#3440).
        Stack<System.Drawing.Rectangle> savedScissorStack = _scissorStack;
        _bakeScissorStack.Clear();
        _scissorStack = _bakeScissorStack;
        bool wasBaking = _isBakingRenderTarget;
        float savedBakeLeft = _bakeLeft;
        float savedBakeTop = _bakeTop;
        IRenderableIpso? savedBakeContainer = _bakeContainer;
        _isBakingRenderTarget = true;
        _bakeContainer = container;
        _bakeLeft = bounds.Left;
        _bakeTop = bounds.Top;

        // Record the bake camera as the active one so a blurred dropshadow drawn inside this bake
        // re-establishes the bake transform (not the main-walk camera) after its offscreen passes
        // (issue #3460). Restored to the main-walk camera before the main BeginMode2D below.
        Camera2D savedActiveCamera = ActiveCamera2D;
        ActiveCamera2D = bakeCamera;

        // Record this bake's render texture as the active one so a blurred dropshadow drawn inside
        // this bake re-establishes it (not the screen) after its own offscreen BeginTextureMode/
        // EndTextureMode passes, which unconditionally unbind whatever render texture was active
        // (issue #3464). Restored to the enclosing bake's texture (or null) below.
        RenderTexture2D? savedActiveRenderTexture = ActiveRenderTexture;
        ActiveRenderTexture = renderTexture;

        counter.BeginTextureMode(renderTexture.Value);
        Raylib.ClearBackground(new Color((byte)0, (byte)0, (byte)0, (byte)0));
        counter.BeginMode2D(bakeCamera);
        // Establish the premultiply pass as the ambient blend for the whole subtree. If a child
        // toggles blend (a Sprite with an explicit Blend, or a nested render-target composite), the
        // counter re-establishes this pass on EndBlendMode so later siblings still bake premultiplied.
        counter.BeginRenderTargetBlend();

        ObservableCollection<IRenderableIpso> children = container.Children;
        if (children != null && children.Count > 0)
        {
            // Same shared builder the main pass uses, entered at this container's subtree instead of
            // at a Layer (#4154). The RT-local scissor / cull-bounds mappings are what let the bake
            // express its own coordinate space through the shared walk.
            _bakeLayer = layer;
            HierarchicalOrderer.Instance.BuildDrawList(
                children,
                _bakeCommands,
                new ClipBoundsSource(_bakeScissorRectangleMapping, _bakeCullTestBoundsMapping).WithOffscreenCullMargin(OffscreenCullMarginInPixels));
            Submit(_bakeCommands, layer, managers);
        }

        counter.EndRenderTargetBlend();
        counter.EndMode2D();
        counter.EndTextureMode();

        _isBakingRenderTarget = wasBaking;
        _bakeLeft = savedBakeLeft;
        _bakeTop = savedBakeTop;
        _bakeContainer = savedBakeContainer;
        _scissorStack = savedScissorStack;
        ActiveCamera2D = savedActiveCamera;
        ActiveRenderTexture = savedActiveRenderTexture;
    }

    // Composites a render-target container's baked texture at the container's clamped rectangle,
    // honoring the container's blend and group alpha (#3434, item 2). When there is no valid baked
    // texture (degenerate/off-camera clamp) it renders nothing — the container's subtree simply does
    // not appear, matching MonoGame (#3478). The baked texture is premultiplied, so Normal blend
    // composites with AlphaPremultiply and Additive uses the premultiplied-additive pass; group alpha
    // is applied by tinting every channel (a premultiplied texture must scale rgb and alpha together).
    private void CompositeRenderTarget(IRenderableIpso container)
    {
        IRenderableIpso cacheOwner = ResolveRenderTargetCacheOwner(container);
        RenderTexture2D? renderTexture = _renderTargetService.TryGetExisting(cacheOwner);

        // Same shared clamp+size helper the bake used (#3478), so the composite rectangle matches the
        // baked one exactly. HasVisibleArea is the real "no valid baked texture" guard, and it also
        // gates the renderTexture.Value read below: a positive on-screen clamp means the bake pre-pass
        // created and cached a texture this frame, so renderTexture is a genuine one here. A
        // `renderTexture == null` check would be DEAD — TryGetExisting returns default(RenderTexture2D)
        // for an uncached owner, and because RenderTexture2D is a value type that default lifts to a
        // NON-null RenderTexture2D? (see RenderTargetServiceBase.GetFor's value-type footgun note and
        // the matching guard in BakeRenderTarget, #3475).
        RenderTargetBounds bounds = _camera.GetRenderTargetBounds(container);
        if (!bounds.HasVisibleArea)
        {
            return;
        }

        // Its own alpha times its Container ancestors' (ContainerAlpha); the tint is premultiplied, so every channel.
        byte alpha = (byte)ContainerAlpha.Apply(container.Alpha);
        Color tint = new Color(alpha, alpha, alpha, alpha);

        BatchDrawCallCounter counter = BatchDrawCallCounter;
        Gum.RenderingLibrary.Blend? compositeBlend = GetCompositeBlend(cacheOwner);
        if (compositeBlend == Gum.RenderingLibrary.Blend.Additive)
        {
            counter.BeginBlendModeAdditivePremultiplied();
        }
        else if (compositeBlend == Gum.RenderingLibrary.Blend.Subtract)
        {
            counter.BeginBlendModeSubtractPremultiplied();
        }
        else
        {
            counter.BeginBlendMode(BlendMode.AlphaPremultiply);
        }

        // Optional post-process shader (ContainerRuntime.RenderTargetEffect / SourceShaderFile,
        // #3465): bind it around the single composite blit so it post-processes the whole baked
        // container, mirroring MonoGame's DrawRenderTargetToScreen. The effect slot lives on the
        // shared IRenderTargetRenderable — here the InvisibleRenderable resolved as the cache owner.
        Raylib_cs.Shader? renderTargetShader =
            (cacheOwner as IRenderTargetRenderable)?.RenderTargetEffect as Raylib_cs.Shader?;
        if (renderTargetShader != null)
        {
            ShaderParameterCollection? shaderParameters = (cacheOwner as IRenderTargetRenderable)?.ShaderParameters;
            ApplyShaderParameters(shaderParameters, renderTargetShader.Value);
            int texelSizeLocation = Raylib.GetShaderLocation(renderTargetShader.Value, ShaderParameterCollection.TexelSizeName);
            if (texelSizeLocation >= 0 && shaderParameters?.TryGetValue(ShaderParameterCollection.TexelSizeName, out _) != true)
            {
                // One canvas pixel in the baked texture's UV space (it is baked at the camera zoom), for shaders
                // that step whole pixels.
                Raylib.SetShaderValue(renderTargetShader.Value, texelSizeLocation,
                    new System.Numerics.Vector2(_camera.Zoom / renderTexture.Value.Texture.Width, _camera.Zoom / renderTexture.Value.Texture.Height),
                    ShaderUniformDataType.Vec2);
            }
            counter.BeginShaderMode(renderTargetShader.Value);
        }

        // Negative source height flips the v range: an RT is stored bottom-up in GL coordinates, so
        // reading it with height -h yields the upright content (same idiom as ShadowBlurRenderer).
        // The texture holds the upright container (see BakeRenderTarget), so the blit turns it by the
        // container's absolute rotation about its origin. DrawTexturePro turns clockwise for a
        // positive angle, Gum counterclockwise, hence the negation (as Sprite does).
        Raylib.DrawTexturePro(
            renderTexture.Value.Texture,
            new Rectangle(0, 0, bounds.Width, -bounds.Height),
            GetCompositeDestination(bounds, _camera.Zoom),
            System.Numerics.Vector2.Zero,
            -container.GetAbsoluteRotation(),
            tint);

        if (renderTargetShader != null)
        {
            counter.EndShaderMode();
        }
        counter.EndBlendMode();
    }

    // Where the baked texture lands in world space. The texture is bounds.Width x bounds.Height pixels
    // (the world size rounded to whole pixels), so the blit is texel for pixel only when the destination
    // is that same size in world units. Using the fractional world size instead squeezes or stretches the
    // texture by up to half a pixel, and a pixel row whose centre sits on the destination's edge (a
    // fractional bottom of .5) is dropped on some GL drivers (#7073). MonoGame sizes its blit from the
    // texture the same way (Renderer.DrawRenderTargetToScreen).
    internal static Rectangle GetCompositeDestination(RenderTargetBounds bounds, float zoom) =>
        new Rectangle(bounds.Left, bounds.Top, bounds.Width / zoom, bounds.Height / zoom);

    // Sets a container's own values on its shader just before the composite blit. A name the shader
    // does not declare has no location and is skipped. Raylib cannot read a uniform's declared type,
    // so the value's kind picks the upload type.
    private static void ApplyShaderParameters(ShaderParameterCollection? parameters, Raylib_cs.Shader shader)
    {
        // A shared shader keeps the last values written to it, so what an earlier container set and
        // this one did not goes back to its unset value before this container's values go on. The
        // unset value is the default the shader declares (RaylibShaderDefaults), or zero when it
        // declares none.
        ShaderUniformDefaults? defaults = RaylibShaderDefaults.TryGet(shader);
        ShaderParameterHistory history = ShaderParameterHistory.For(HistoryKey(shader.Id));
        foreach (KeyValuePair<string, ShaderParameterValue> stale in history.TakeStale(parameters))
        {
            int staleLocation = Raylib.GetShaderLocation(shader, stale.Key);
            if (staleLocation >= 0 && defaults?.TryGetValue(stale.Key, out _) != true)
            {
                SetShaderUniform(shader, staleLocation, ShaderParameterValue.ZeroLike(stale.Value));
            }
        }

        // A uniform nothing has written yet is zero in GLSL, so every declared default this container
        // does not set is written, including the first time the shader draws.
        if (defaults != null)
        {
            foreach (ShaderUniformDefault declared in defaults)
            {
                int defaultLocation = Raylib.GetShaderLocation(shader, declared.Name);
                if (defaultLocation >= 0 && parameters?.TryGetValue(declared.Name, out _) != true)
                {
                    RaylibShaderDefaults.Write(shader, defaultLocation, declared);
                }
            }
        }

        if (parameters == null)
        {
            return;
        }

        foreach (KeyValuePair<string, ShaderParameterValue> pair in parameters)
        {
            int location = Raylib.GetShaderLocation(shader, pair.Key);
            if (location < 0)
            {
                continue;
            }

            string isSetName = ShaderParameterCollection.GetIsSetName(pair.Key);
            int isSetLocation = Raylib.GetShaderLocation(shader, isSetName);
            if (isSetLocation >= 0)
            {
                Raylib.SetShaderValue(shader, isSetLocation, 1f, ShaderUniformDataType.Float);
                history.Record(isSetName, ShaderParameterValue.FromFloat(1f));
            }

            history.Record(pair.Key, pair.Value);
            SetShaderUniform(shader, location, pair.Value);
        }
    }

    // Raylib's Shader is a struct, so the history is keyed by one boxed object per shader id.
    private static readonly Dictionary<uint, object> _historyKeys = new Dictionary<uint, object>();

    private static object HistoryKey(uint shaderId)
    {
        if (!_historyKeys.TryGetValue(shaderId, out object? key))
        {
            key = new object();
            _historyKeys[shaderId] = key;
        }
        return key;
    }

    // Raylib cannot read a uniform's declared type, so the value's kind picks the upload type.
    private static void SetShaderUniform(Raylib_cs.Shader shader, int location, ShaderParameterValue value)
    {
        switch (value.Kind)
        {
            case ShaderParameterKind.Int:
            case ShaderParameterKind.Bool:
                Raylib.SetShaderValue(shader, location, (int)value.X, ShaderUniformDataType.Int);
                break;
            default:
                switch (value.Count)
                {
                    case 1:
                        Raylib.SetShaderValue(shader, location, value.X, ShaderUniformDataType.Float);
                        break;
                    case 2:
                        Raylib.SetShaderValue(shader, location, new System.Numerics.Vector2(value.X, value.Y), ShaderUniformDataType.Vec2);
                        break;
                    case 3:
                        Raylib.SetShaderValue(shader, location, new System.Numerics.Vector3(value.X, value.Y, value.Z), ShaderUniformDataType.Vec3);
                        break;
                    default:
                        Raylib.SetShaderValue(shader, location, new System.Numerics.Vector4(value.X, value.Y, value.Z, value.W), ShaderUniformDataType.Vec4);
                        break;
                }
                break;
        }
    }

    // For a nested render-target container the walk hands us the GraphicalUiElement wrapper; for a
    // top-level one it hands us the contained InvisibleRenderable directly. The RT cache key is
    // always the contained renderable so both forms resolve to the same texture (#3434 gotcha #8).
    private static IRenderableIpso ResolveRenderTargetCacheOwner(IRenderableIpso source)
    {
        if (source is GraphicalUiElement gue && gue.RenderableComponent is IRenderableIpso contained)
        {
            return contained;
        }

        return source;
    }

    // The container's blend. The baked texture is premultiplied, so Additive and Subtract composite
    // the premultiplied color directly (BeginBlendModeAdditivePremultiplied/SubtractPremultiplied)
    // rather than weighting it by source alpha a second time. Other blends composite premultiplied-over.
    private static Gum.RenderingLibrary.Blend? GetCompositeBlend(IRenderableIpso cacheOwner)
    {
        return cacheOwner is RenderableBase renderable
            ? Gum.RenderingLibrary.BlendExtensions.ToBlend(renderable.BlendState)
            : null;
    }

    /// <summary>
    /// Whether a baked offscreen texture is currently cached for the given render-target container.
    /// Resolves the container's cache owner internally. Intended for tests and diagnostics.
    /// </summary>
    public bool HasBakedRenderTargetFor(IRenderableIpso container) =>
        _renderTargetService.HasCachedRenderTarget(ResolveRenderTargetCacheOwner(container));

    /// <summary>
    /// Returns the baked offscreen texture cached for the given render-target container, or
    /// <c>null</c> if none exists. Resolves the container's cache owner internally. Intended for
    /// tests and diagnostics that need to sample what was baked.
    /// </summary>
    public RenderTexture2D? TryGetBakedRenderTargetFor(IRenderableIpso container) =>
        _renderTargetService.TryGetExisting(ResolveRenderTargetCacheOwner(container));

}
