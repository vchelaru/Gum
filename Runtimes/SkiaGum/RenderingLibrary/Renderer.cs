using Gum;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Math;
using SkiaGum.Content;
using SkiaGum.Renderables;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection.Emit;

namespace RenderingLibrary.Graphics
{
    public class Renderer : IRenderer
    {

        List<Layer> _layers = new List<Layer>();
        readonly ReadOnlyCollection<Layer> mLayersReadOnly;
        public ReadOnlyCollection<Layer> Layers
        {
            get
            {
                return mLayersReadOnly;
            }
        }

        public Layer MainLayer => _layers.Count > 0
            ? _layers[0]
            : throw new InvalidOperationException("The Renderer has no layers. Call Initialize first.");

        public Layer AddLayer()
        {
            Layer layer = new Layer();
            _layers.Add(layer);
            return layer;
        }

        public void AddLayer(Layer layer) => _layers.Add(layer);

        public void RemoveLayer(Layer layer) => _layers.Remove(layer);

        /// <summary>
        /// Whether renderable objects should call Render
        /// on contained children. This is true by default, 
        /// results in a hierarchical rendering order.
        /// </summary>
        public static bool RenderUsingHierarchy = true;

        /// <summary>
        /// Use the custom effect for rendering. This setting takes priority if
        /// both UseCustomEffectRendering and UseBasicEffectRendering are enabled.
        /// </summary>
        public static bool UseCustomEffectRendering { get; set; } = false;
        public static bool UseBasicEffectRendering { get; set; } = true;
        public static bool UsingEffect { get { return UseCustomEffectRendering || UseBasicEffectRendering; } }

        /// <summary>
        /// The <see cref="BlendState"/> that <see cref="Gum.RenderingLibrary.Blend.Normal"/> resolves
        /// to via <see cref="Gum.RenderingLibrary.BlendExtensions.ToBlendState"/>. Mirrors the XNA and
        /// raylib renderers' own <c>NormalBlendState</c> so <c>ContainerRuntime.Blend</c> round-trips
        /// on Skia too (#3989).
        /// </summary>
        public static BlendState NormalBlendState { get; set; } = BlendState.NonPremultiplied;

        /// <summary>
        /// How Sprite and NineSlice textures are sampled when drawn at a size other than their own:
        /// <see cref="SKFilterMode.Nearest"/> (point, the default) or <see cref="SKFilterMode.Linear"/>.
        /// Mirrors the MonoGame renderer's <c>TextureFilter</c>. Set from the project's
        /// <c>TextureFilter</c> when GumService loads a project (issue #5231).
        /// </summary>
        public static SKFilterMode TextureFilter { get; set; } = SKFilterMode.Nearest;

        /// <summary>
        /// The sampling Sprite and NineSlice pass to their image draws, built from <see cref="TextureFilter"/>.
        /// </summary>
        internal static SKSamplingOptions TextureSampling => new SKSamplingOptions(TextureFilter, SKMipmapMode.None);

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

        public Camera Camera { get; private set; }

        public Renderer()
        {
            // The same origin MonoGame, raylib and Sokol use. Center only looked like top-left here
            // because nothing set the camera's client size.
            Camera = new Camera { CameraCenterOnScreen = CameraCenterOnScreen.TopLeft };
            mLayersReadOnly = new ReadOnlyCollection<Layer>(_layers);
            _getScissorRectangle = GetScissorRectangle;
            _getCullTestBounds = GetCullTestBounds;
        }
        public bool ClearsCanvas { get; set; } = true;

        // Per-render-target-container offscreen surfaces (#3988), baked in a pre-pass and composited
        // in place during the main walk. Cache keyed by the container's contained renderable; swept
        // once per frame via RenderTargetServiceBase, exactly like the raylib/MonoGame renderers.
        readonly SkiaRenderTargetService _renderTargetService = new SkiaRenderTargetService();

        // This frame's baked surfaces, keyed by the same contained-renderable owner. Rebuilt each
        // top-level Draw. The composite pass draws a surface directly; a snapshot is only made when
        // something needs an image (a Sprite pulling its RenderTargetTextureSource, or an effect).
        readonly Dictionary<IRenderableIpso, SKSurface> _bakedSurfaces = new Dictionary<IRenderableIpso, SKSurface>();

        // Snapshots of the baked surfaces made on demand this frame, disposed with them.
        readonly Dictionary<IRenderableIpso, SKImage> _bakedImages = new Dictionary<IRenderableIpso, SKImage>();

        // Reused for every composite so a frame without effects allocates no paint.
        readonly SKPaint _compositePaint = new SKPaint();

        // The camera zoom each baked image was drawn at. An image is zoom times larger than its
        // container in pixels, so the composite shrinks it back to the container's canvas-unit
        // rectangle and the zoomed canvas draws it 1:1 (#6985).
        readonly Dictionary<IRenderableIpso, float> _bakedZooms = new Dictionary<IRenderableIpso, float>();

        // Cache owners of render-target containers referenced by a visible Sprite's
        // RenderTargetTextureSource, so an invisible-but-referenced container still bakes (#1643).
        readonly HashSet<IRenderableIpso> _referencedRenderTargetOwners = new HashSet<IRenderableIpso>();

        SystemManagers? _ownManagers;

        public void Initialize(SystemManagers managers)
        {
            _ownManagers = managers;
            _layers.Add(new Layer());
            _layers[0].Name = "Main Layer";
        }

        public void Draw(SystemManagers? managers)
        {
            managers ??= SystemManagers.Default
                ?? throw new InvalidOperationException("No SystemManagers was passed and SystemManagers.Default is null.");

            Draw(managers, _layers);
        }

        public void Draw(SystemManagers managers, List<Layer> layers)
        {
            BeginHostFrame(managers);
            foreach(var layer in layers)
            {
                DrawTopLevel(layer.Renderables, managers, layer);
            }
        }

        // This syntax is a little different than standard Gum, but we're moving in that direction incrementally:
        public void Draw(IList<IRenderableIpso> whatToRender, SystemManagers managers)
        {
            BeginHostFrame(managers);
            DrawTopLevel(whatToRender, managers, layer: null);
        }

        public void Draw(ObservableCollection<IRenderableIpso> whatToRender, SystemManagers managers)
        {
            BeginHostFrame(managers);
            DrawTopLevel(whatToRender, managers, layer: null);
        }

        // Set by the once-per-frame work and reset by NotifyHostFrameAdvanced, so GumBatch cycles
        // (several Begin/End pairs per frame) run it at most once per host frame, and never after a
        // full-scene Draw already did. Mirrors the XNA Renderer's host-frame latches.
        bool _hostFrameStarted;

        // Set when a GumBatch Begin ran the frame work this frame, so the full-scene Draw that follows
        // does not sweep again: a second sweep finds nothing marked used since the first and destroys
        // every render-target surface. Draw consumes it, so a host that never calls Update still
        // sweeps once per frame.
        bool _batchStartedHostFrame;

        // Called once per host frame by GumService.Update.
        internal void NotifyHostFrameAdvanced()
        {
            _hostFrameStarted = false;
            _batchStartedHostFrame = false;
        }

        // Once per full-scene Draw: drop last frame's snapshots, sweep offscreen surfaces whose owner
        // wasn't baked last frame (removed, hidden, or resized), then clear. Mirrors the
        // raylib/MonoGame RenderTargetService pattern (#3988). Clearing here rather than per layer
        // keeps earlier layers of the same frame.
        private void BeginHostFrame(SystemManagers managers)
        {
            if (_batchStartedHostFrame)
            {
                _batchStartedHostFrame = false;
            }
            else
            {
                StartHostFrameRenderTargets();
            }

            if (ClearsCanvas)
            {
                managers.Canvas.Clear();
            }
        }

        /// <summary>
        /// Counters for the last host frame's draw calls, the same API the MonoGame and raylib renderers
        /// expose. Reset once per host frame (each full-scene <c>Draw</c>, or the first GumBatch call
        /// after <c>GumService.Update</c>), so GumBatch cycles within one frame add up.
        /// </summary>
        public RenderStateChangeStatistics RenderStateChangeStatistics { get; } = new RenderStateChangeStatistics();

        SpriteAtlasBatch? _spriteBatch;

        // Consecutive same-image sprites draw through one DrawAtlas call (#7826).
        internal SpriteAtlasBatch SpriteBatch => _spriteBatch ??= new SpriteAtlasBatch(RenderStateChangeStatistics);

        // Greater than zero while a public draw entry point runs. Sprites batch only then, and the outermost
        // entry point flushes before returning, so no sprite is left pending when control goes back to the
        // host (a host draw in between, a sprite's Render called directly, a Draw outside a cycle).
        int _drawScopeDepth;

        // The batch sprites add to, or null outside a draw entry point, where a sprite draws on its own.
        internal SpriteAtlasBatch? ActiveSpriteBatch => _drawScopeDepth > 0 ? SpriteBatch : null;

        NineSliceVertexBatch? _nineSliceBatch;

        // Same-image NineSlices draw through one DrawVertices call on a GPU canvas (#8153).
        internal NineSliceVertexBatch NineSliceBatch => _nineSliceBatch ??= new NineSliceVertexBatch(RenderStateChangeStatistics, TextBatch);

        /// <summary>Test hook: false draws every NineSlice with its own lattice, as before #8153.</summary>
        internal bool BatchesNineSlices { get; set; } = true;

        // The batch NineSlices add to and texts defer into, or null outside a draw entry point.
        internal NineSliceVertexBatch? ActiveNineSliceBatch => _drawScopeDepth > 0 && BatchesNineSlices ? NineSliceBatch : null;

        TextBlobBatch? _textBatch;

        // Consecutive plain texts draw as one merged text blob on a GPU canvas (#8156).
        internal TextBlobBatch TextBatch => _textBatch ??= new TextBlobBatch(RenderStateChangeStatistics);

        /// <summary>Test hook: false draws every text on its own, as before #8156.</summary>
        internal bool BatchesTexts
        {
            get => TextBatch.IsEnabled;
            set => TextBatch.IsEnabled = value;
        }

        // The batch plain texts add to, or null outside a draw entry point.
        internal TextBlobBatch? ActiveTextBatch => _drawScopeDepth > 0 && BatchesTexts ? TextBatch : null;

        private void EnterDrawScope() => _drawScopeDepth++;

        private void ExitDrawScope()
        {
            _drawScopeDepth--;
            if (_drawScopeDepth == 0)
            {
                FlushBatches();
            }
        }

        // Draws whatever the NineSlice, text and sprite batches hold. At most one of them is pending at a time.
        private void FlushBatches()
        {
            _nineSliceBatch?.Flush();
            _textBatch?.Flush();
            _spriteBatch?.Flush();
        }

        private void StartHostFrameRenderTargets()
        {
            RenderStateChangeStatistics.Reset();
            _nineSliceBatch?.BeginFrame();
            _textBatch?.BeginFrame();
            DisposeBakedImages();
            _referencedRenderTargetOwners.Clear();
            _renderTargetService.ClearUnusedRenderTargetsLastFrame();
            _hostFrameStarted = true;
        }

        // Per layer of a full-scene Draw: bake this layer's render targets, then walk it under the
        // layer's camera.
        private void DrawTopLevel(IList<IRenderableIpso> whatToRender, SystemManagers managers, Layer? layer)
        {
            _referencedRenderTargetOwners.Clear();
            EnterDrawScope();
            try
            {
                // Before the camera transform is applied to the screen canvas.
                BakeRenderTargets(whatToRender, managers, layer);

                ApplyCamera(managers.Canvas, layer, matrix: null);
                try
                {
                    DrawList(whatToRender, managers, GetLayerClipSpace(layer), layer);
                }
                finally
                {
                    // Undoes this layer's camera so the next layer (or the next frame) starts from a
                    // clean matrix (#4330), even when a Render throws.
                    RestoreCamera(managers.Canvas);
                }
            }
            finally
            {
                ExitDrawScope();
            }
        }

        // The canvas matrix the active camera was applied on top of (the host's own transform) and
        // the caller matrix applied with it. RenderLayer swaps the active camera for its layer's
        // own on top of these, the way MonoGame's RenderLayer begins its layer's camera absolutely
        // rather than composing it with the camera of the layer it is drawn in.
        SKMatrix? _cameraBaseMatrix;
        SKMatrix? _cameraCallerMatrix;

        // Greater than zero while a render target's children bake. A layer drawn then (a
        // SortableLayer among them) draws in render-target space like the other children, the way
        // MonoGame's bake rebases its camera into that space.
        int _bakeDepth;

        // Saves the canvas, then applies the camera and, when given, a caller matrix applied before it
        // (the same order MonoGame composes GumBatch's matrix with the camera view:
        // matrix * cameraView). Every caller undoes it with RestoreCamera.
        private void ApplyCamera(SKCanvas canvas, Layer? layer, SKMatrix? matrix)
        {
            // Issue #4330: SKCanvas is a persistent, mutate-in-place matrix stack -- unlike a fresh
            // matrix passed per frame (XNALIKE's SpriteBatch.Begin) or an explicit begin/end pair
            // (raylib's BeginMode2D/EndMode2D), Scale/Translate calls accumulate onto whatever the
            // previous cycle applied unless undone. Without this Save and the caller's Restore, a
            // non-1 Camera.Zoom compounded every frame.
            _cameraBaseMatrix = canvas.TotalMatrix;
            _cameraCallerMatrix = matrix;
            canvas.Save();

            // Each layer gets its own effective camera position/zoom from LayerCameraSettings
            // (falling back to the main camera when the layer has none set), so a screen-space
            // HUD layer renders fixed on screen (#4367). A null layer (the public Draw(IList<...>)/
            // Draw(ObservableCollection<...>) overloads, which have no Layer) uses the main camera.
            float effectiveZoom = Camera.Zoom;
            float effectiveCameraX = Camera.X;
            float effectiveCameraY = Camera.Y;
            if (layer != null)
            {
                layer.GetEffectiveCamera(Camera, out effectiveCameraX, out effectiveCameraY, out effectiveZoom);
            }

            if (effectiveZoom != 1)
            {
                canvas.Scale(effectiveZoom);
            }

            var translateX = -effectiveCameraX;
            var translateY = -effectiveCameraY;

            if(Camera.CameraCenterOnScreen == CameraCenterOnScreen.Center)
            {
                translateX += (Camera.ClientWidth / 2.0f);
                translateY += (Camera.ClientHeight / 2.0f);
            }

            if(translateX != 0 || translateY != 0)
            {
                canvas.Translate(translateX, translateY);
            }

            if (matrix.HasValue)
            {
                SKMatrix callerMatrix = matrix.Value;
                canvas.Concat(in callerMatrix);
            }
        }

        #region Immediate mode (GumBatch)

        /// <summary>
        /// How <see cref="Draw(IRenderableIpso)"/> calls between a <see cref="Begin"/>/<see cref="End"/>
        /// pair are submitted. Same shape as the MonoGame renderer's enum.
        /// </summary>
        public enum GumBatchDrawMode
        {
            /// <summary>
            /// Each <see cref="Draw(IRenderableIpso)"/> call draws immediately, in call order.
            /// </summary>
            Immediate,

            /// <summary>
            /// <see cref="Draw(IRenderableIpso)"/> calls accumulate and draw at <see cref="End"/>,
            /// stable-sorted by <c>IRenderableIpso.Z</c> (equal Z keeps call order), the same order
            /// MonoGame's Deferred mode produces.
            /// </summary>
            Deferred,
        }

        SKCanvas? _cycleCanvas;
        GumBatchDrawMode _cycleMode;
        readonly List<IRenderableIpso> _deferredRoots = new List<IRenderableIpso>();

        // The one root an immediate-mode Draw hands the orderer.
        readonly List<IRenderableIpso> _singleRoot = new List<IRenderableIpso>(1);

        /// <summary>
        /// Starts an immediate-mode cycle on <see cref="SystemManagers.Canvas"/>: applies the camera
        /// and, when given, <paramref name="matrix"/> before it. Does not clear the canvas, and does
        /// not dispose render-target textures a full-scene Draw baked earlier in the same frame.
        /// </summary>
        public void Begin(SKMatrix? matrix = null, GumBatchDrawMode mode = GumBatchDrawMode.Immediate)
        {
            SKCanvas canvas = OwnManagers.Canvas;
            TryStartHostFrameForBatch();
            _cycleCanvas = canvas;
            _cycleMode = mode;
            ApplyCamera(canvas, MainLayer, matrix);
        }

        /// <summary>
        /// Draws <paramref name="renderable"/> and its children between <see cref="Begin"/> and
        /// <see cref="End"/>. Render-target containers drawn this way are not baked; bake them with
        /// <see cref="PreRenderRoots"/> before <see cref="Begin"/>.
        /// </summary>
        public void Draw(IRenderableIpso renderable)
        {
            if (renderable.Visible)
            {
                renderable.PreRender();
                if (renderable.Children != null)
                {
                    PreRender(renderable.Children);
                }
            }

            if (_cycleMode == GumBatchDrawMode.Deferred)
            {
                // Visibility is checked at End, like MonoGame's deferred flush.
                _deferredRoots.Add(renderable);
            }
            else if (renderable.Visible)
            {
                // Immediate mode and a Draw outside a cycle draw before returning, so a host draw
                // between two calls lands between them.
                EnterDrawScope();
                _singleRoot.Add(renderable);
                try
                {
                    DrawRoots(_singleRoot, OwnManagers, GetLayerClipSpace(MainLayer));
                }
                finally
                {
                    _singleRoot.Clear();
                    ExitDrawScope();
                }
            }
        }

        /// <summary>
        /// Ends the cycle started by <see cref="Begin"/>: in <see cref="GumBatchDrawMode.Deferred"/>
        /// draws the accumulated renderables sorted by Z, then restores the canvas matrix Begin changed.
        /// </summary>
        public void End()
        {
            EnterDrawScope();
            try
            {
                if (_deferredRoots.Count > 0)
                {
                    // The same stable Z sort MonoGame's deferred flush uses. Layer 0's
                    // SecondarySortOnY is not applied there either, so equal Z keeps call order.
                    Layer.SortByZ(_deferredRoots);
                    DrawRoots(_deferredRoots, OwnManagers, GetLayerClipSpace(MainLayer));
                }
            }
            finally
            {
                ExitDrawScope();
                // Cleared and restored even when a Render throws, so the next cycle neither redraws
                // this cycle's roots (#4584) nor inherits its matrix.
                _deferredRoots.Clear();
                // A Draw outside a Begin/End pair draws immediately instead of queuing for an End
                // that may never come.
                _cycleMode = GumBatchDrawMode.Immediate;
                if (_cycleCanvas != null)
                {
                    RestoreCamera(_cycleCanvas);
                }
                _cycleCanvas = null;
            }
        }

        readonly List<IRenderableIpso> _preRenderRootsBuffer = new List<IRenderableIpso>();

        /// <summary>
        /// Bakes render targets for roots drawn through <see cref="GumBatch"/> (or
        /// <see cref="Begin"/>/<see cref="Draw(IRenderableIpso)"/>/<see cref="End"/>), which does not
        /// bake them itself. Bakes every <see cref="IRenderableIpso.IsRenderTarget"/> container under
        /// <paramref name="roots"/>, including targets referenced by a
        /// <see cref="IRenderTargetTextureReferencer.RenderTargetTextureSource"/> in the roots, and
        /// keeps their surfaces from being swept. The roots do not need to be in a <see cref="Layer"/>.
        /// Call it once per frame (or once per batch of roots) before the <c>Begin</c> that draws
        /// them, never between <c>Begin</c> and <c>End</c>.
        /// </summary>
        /// <param name="roots">The roots about to be drawn.</param>
        public void PreRenderRoots(IEnumerable<IRenderableIpso> roots)
        {
            _preRenderRootsBuffer.Clear();
            _preRenderRootsBuffer.AddRange(roots);
            EnterDrawScope();
            try
            {
                TryStartHostFrameForBatch();
                // Adds to this frame's referenced owners rather than replacing them, like MonoGame,
                // so a sprite in an earlier call keeps its invisible source baking in a later one.
                BakeRenderTargets(_preRenderRootsBuffer, OwnManagers, layer: null);
            }
            finally
            {
                ExitDrawScope();
                _preRenderRootsBuffer.Clear();
            }
        }

        // The first GumBatch call of a host frame (Begin or PreRenderRoots) runs the frame work, so
        // the full-scene Draw that may follow does not sweep again.
        private void TryStartHostFrameForBatch()
        {
            if (!_hostFrameStarted)
            {
                StartHostFrameRenderTargets();
                _batchStartedHostFrame = true;
            }
        }

        SystemManagers OwnManagers => _ownManagers
            ?? throw new InvalidOperationException("The Renderer has not been initialized. Call SystemManagers.Initialize first.");

        #endregion

        // A layer's top-level list is sorted after PreRender, like MonoGame's RenderLayer: a stable
        // sort on Z (then Y with SecondarySortOnY), every frame, so a PreRender that moves an element
        // sorts on the moved value. Children are never sorted.
        void DrawList(IList<IRenderableIpso> whatToRender, SystemManagers managers, SKMatrix clipSpace, Layer? layerToSort = null, bool prerender = true)
        {
            if (prerender)
            {
                PreRender(whatToRender);
            }
            layerToSort?.SortRenderables();

            DrawRoots(whatToRender, managers, clipSpace);
        }

        // One command list per nesting depth: a renderable's Render can draw a layer (a SortableLayer), which
        // builds and submits its own list while the outer one is still being submitted.
        readonly List<List<DrawCommand>> _commandLists = new List<List<DrawCommand>>();
        int _commandListDepth;

        // The clippers the submit step has put on the canvas, outermost first, so EndClip restores the one before.
        readonly Stack<IRenderableIpso?> _outerClippers = new Stack<IRenderableIpso?>();

        // The space the orderer's clip and cull rectangles are in, read by the two delegates below while a list
        // builds. A list never builds while another builds, so one field is enough.
        SKMatrix _clipBoundsSpace = SKMatrix.Identity;

        // Cached so a build allocates no closure.
        readonly Func<IRenderableIpso, System.Drawing.Rectangle> _getScissorRectangle;
        readonly Func<IRenderableIpso, System.Drawing.Rectangle> _getCullTestBounds;

        // The clip space of the render target being baked, for a layer drawn during the bake.
        SKMatrix _bakeClipSpace = SKMatrix.Identity;

        // Canvas units scaled by the zoom the layer draws at, so the orderer's rectangles are in pixels and the
        // shared cull margin means pixels as on the other runtimes.
        private SKMatrix GetLayerClipSpace(Layer? layer)
        {
            float zoom = Camera.Zoom;
            if (layer != null)
            {
                layer.GetEffectiveCamera(Camera, out _, out _, out zoom);
            }
            return SKMatrix.CreateScale(zoom, zoom);
        }

        // Builds the draw list for roots with the shared orderer, which decides visibility, culling, Bounds clips
        // and clip brackets the same way it does for MonoGame and raylib, then submits it to the canvas.
        private void DrawRoots(IList<IRenderableIpso> roots, SystemManagers managers, SKMatrix clipSpace)
        {
            if (_commandListDepth == _commandLists.Count)
            {
                _commandLists.Add(new List<DrawCommand>());
            }
            List<DrawCommand> commands = _commandLists[_commandListDepth];
            _commandListDepth++;
            try
            {
                _clipBoundsSpace = clipSpace;
                _placementCount = 0;
                try
                {
                    HierarchicalOrderer.Instance.BuildDrawList(roots, commands,
                        new ClipBoundsSource(_getScissorRectangle, _getCullTestBounds));
                }
                finally
                {
                    // Placements hold only while nothing moves, which is during one build.
                    System.Array.Clear(_placementOwners, 0, _placementCount);
                    _placementCount = 0;
                }
                Submit(commands, managers, clipSpace);
            }
            finally
            {
                commands.Clear();
                _commandListDepth--;
            }
        }

        // The clip rectangle the canvas applies for a renderable, as an axis-aligned box: turned with the renderable
        // the way ClipTo turns the clip, so a rotated clipper culls against what it really cuts.
        private System.Drawing.Rectangle GetScissorRectangle(IRenderableIpso renderable)
        {
            return GetClipSpaceRectangle(renderable, top: 0, bottom: renderable.Height);
        }

        // Like GetScissorRectangle, widened for wrapped text taller than its own height (#4144).
        private System.Drawing.Rectangle GetCullTestBounds(IRenderableIpso renderable)
        {
            float top = 0;
            float bottom = renderable.Height;
            CameraScissorExtensions.ExpandWorldTopBottomForWrappedTextExcess(renderable, ref top, ref bottom);
            return GetClipSpaceRectangle(renderable, top, bottom);
        }

        // The renderable's local rectangle from top to bottom, placed and turned as GetClipTransform does, in the clip
        // space. This runs for every renderable inside a clip, so it walks the parents once for position and rotation
        // together, and an unturned renderable in an unturned space skips the matrices.
        private System.Drawing.Rectangle GetClipSpaceRectangle(IRenderableIpso renderable, float top, float bottom)
        {
            GetAbsolutePlacement(renderable, out float x, out float y, out float rotation);
            float width = renderable.Width;
            SKMatrix space = _clipBoundsSpace;
            if (rotation == 0 && space.SkewX == 0 && space.SkewY == 0)
            {
                return ToPixelRectangle(
                    space.ScaleX * x + space.TransX,
                    space.ScaleY * (top + y) + space.TransY,
                    space.ScaleX * (width + x) + space.TransX,
                    space.ScaleY * (bottom + y) + space.TransY);
            }

            SKMatrix toClipSpace = space.PreConcat(SKMatrix.CreateTranslation(x, y)
                .PreConcat(SKMatrix.CreateRotationDegrees(-rotation)));
            SKRect rect = toClipSpace.MapRect(new SKRect(0, top, width, bottom));
            return ToPixelRectangle(rect.Left, rect.Top, rect.Right, rect.Bottom);
        }

        // The absolute placements found so far in this build along the path from the outermost renderable asked
        // about to the latest one. The orderer asks in depth-first order, so a renderable's parent is almost always
        // on this path, and its placement is the parent's plus its own instead of a walk to the root.
        IRenderableIpso?[] _placementOwners = new IRenderableIpso?[16];
        float[] _placementXs = new float[16];
        float[] _placementYs = new float[16];
        float[] _placementRotations = new float[16];
        int _placementCount;

        // GetAbsoluteX, GetAbsoluteY and GetAbsoluteRotation, summed in the same order those do, so the result is the same.
        private void GetAbsolutePlacement(IRenderableIpso renderable, out float x, out float y, out float rotation)
        {
            IRenderableIpso? parent = renderable.Parent;
            int parentIndex = -1;
            if (parent != null)
            {
                for (int i = _placementCount - 1; i >= 0; i--)
                {
                    if (ReferenceEquals(_placementOwners[i], parent))
                    {
                        parentIndex = i;
                        break;
                    }
                }
            }

            if (parentIndex >= 0)
            {
                x = renderable.X + _placementXs[parentIndex];
                y = renderable.Y + _placementYs[parentIndex];
                rotation = renderable.Rotation + _placementRotations[parentIndex];
            }
            else
            {
                WalkAbsolutePlacement(renderable, out x, out y, out rotation);
            }

            // The path now ends at this renderable.
            int index = parentIndex + 1;
            if (index == _placementOwners.Length)
            {
                int length = _placementOwners.Length * 2;
                System.Array.Resize(ref _placementOwners, length);
                System.Array.Resize(ref _placementXs, length);
                System.Array.Resize(ref _placementYs, length);
                System.Array.Resize(ref _placementRotations, length);
            }
            for (int i = index + 1; i < _placementCount; i++)
            {
                _placementOwners[i] = null;
            }
            _placementOwners[index] = renderable;
            _placementXs[index] = x;
            _placementYs[index] = y;
            _placementRotations[index] = rotation;
            _placementCount = index + 1;
        }

        private static void WalkAbsolutePlacement(IRenderableIpso renderable, out float x, out float y, out float rotation)
        {
            IRenderableIpso? parent = renderable.Parent;
            if (parent == null)
            {
                x = renderable.X;
                y = renderable.Y;
                rotation = renderable.Rotation;
                return;
            }

            WalkAbsolutePlacement(parent, out float parentX, out float parentY, out float parentRotation);
            x = renderable.X + parentX;
            y = renderable.Y + parentY;
            rotation = renderable.Rotation + parentRotation;
        }

        // Rounds half away from zero, as the camera's scissor rectangles do on MonoGame and raylib.
        private static System.Drawing.Rectangle ToPixelRectangle(float left, float top, float right, float bottom)
        {
            int x = MathFunctions.RoundToInt(left);
            int y = MathFunctions.RoundToInt(top);
            return new System.Drawing.Rectangle(x, y, MathFunctions.RoundToInt(right) - x, MathFunctions.RoundToInt(bottom) - y);
        }

        // Submits the orderer's commands: a clip bracket saves the canvas and clips it to the turned, pixel-snapped
        // rectangle, a render-target container composites its baked image, anything else renders.
        private void Submit(List<DrawCommand> commands, SystemManagers managers, SKMatrix clipSpace)
        {
            SKCanvas canvas = managers.Canvas;
            int outerClipperCount = _outerClippers.Count;
            try
            {
                int count = commands.Count;
                for (int i = 0; i < count; i++)
                {
                    DrawCommand command = commands[i];
                    IRenderableIpso target = command.Target;

                    // A render-target container composites its baked image in place of its children (baked in the
                    // pre-pass, #3988), and its own ClipsChildren clip has nothing left to cut.
                    if (target.IsRenderTarget)
                    {
                        if (command.Kind == DrawCommandKind.DrawRenderable)
                        {
                            FlushBatches();
                            CompositeRenderTarget(target, managers);
                        }
                        continue;
                    }

                    switch (command.Kind)
                    {
                        case DrawCommandKind.BeginClip:
                            FlushBatches();
                            canvas.Save();
                            canvas.ClipTo(target);
                            // A Bounds clip sets no canvas clip, so a scissor nested in one is kept inside it here.
                            if (command.EnclosingBoundsClip is System.Drawing.Rectangle enclosingBoundsClip
                                && clipSpace.TryInvert(out SKMatrix toCanvas))
                            {
                                canvas.ClipRect(toCanvas.MapRect(new SKRect(enclosingBoundsClip.Left, enclosingBoundsClip.Top,
                                    enclosingBoundsClip.Right, enclosingBoundsClip.Bottom)));
                            }
                            _outerClippers.Push(ClipAppliedByWalk);
                            ClipAppliedByWalk = target;
                            break;
                        case DrawCommandKind.DrawRenderable:
                            RenderOne(target, managers);
                            break;
                        case DrawCommandKind.EndClip:
                            ClipAppliedByWalk = _outerClippers.Pop();
                            FlushBatches();
                            canvas.Restore();
                            break;
                    }
                }
            }
            finally
            {
                // A Render that throws leaves its clips open; close them so the caller's canvas state holds.
                while (_outerClippers.Count > outerClipperCount)
                {
                    ClipAppliedByWalk = _outerClippers.Pop();
                    canvas.Restore();
                }
            }
        }

        /// <summary>
        /// The clipper whose clip this renderer's walk has put on the canvas for the renderable being drawn: the
        /// nearest renderable at or above it, inside the walk, that clips its children. Null when the walk applied
        /// none, which includes a renderable drawn outside any walk, the root of a GumBatch draw, and the children
        /// of a render-target bake (the offscreen canvas carries no clip from above the target). Text compares it
        /// with its own effective clipper to skip re-applying a clip that is already there (#8148).
        /// </summary>
        internal IRenderableIpso? ClipAppliedByWalk { get; private set; }

        // Sprites add themselves to SpriteBatch, NineSlices to NineSliceBatch and plain texts to TextBatch; anything else
        // that draws flushes them first so draw order holds. A NineSlice or Text decides itself whether it joins (or
        // defers past) the pending NineSlice batch or flushes it, and a Text whether it joins the text batch. Containers
        // draw nothing, so draws in separate containers still share a batch.
        private void RenderOne(IRenderableIpso renderable, SystemManagers managers)
        {
            IRenderableIpso inner = renderable is GraphicalUiElement element && element.RenderableComponent is IRenderableIpso contained
                ? contained
                : renderable;
            if (inner is Sprite)
            {
                _nineSliceBatch?.Flush();
                _textBatch?.Flush();
            }
            else if (inner is not InvisibleRenderable)
            {
                if (inner is not global::SkiaGum.Text)
                {
                    if (inner is not NineSlice)
                    {
                        _nineSliceBatch?.Flush();
                    }
                    // A NineSlice draws over the texts before it, whether it batches or not.
                    _textBatch?.Flush();
                }
                _spriteBatch?.Flush();
            }
            renderable.Render(managers);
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
            for (int i = 0; i < count; i++)
            {
                var renderable = renderables[i];
                if (renderable.Visible)
                {
                    renderable.PreRender();

                    // Some Gum objects, like GraphicalUiElements, may not have children if the object hasn't
                    // yet been assigned a visual. Just skip over it...
                    if (renderable.Visible && renderable.Children != null)
                    {
                        PreRender(renderable.Children);
                    }
                }
            }
        }

        private void PreRender(ObservableCollection<IRenderableIpso> renderables)
        {
#if FULL_DIAGNOSTICS
            if (renderables == null)
            {
                throw new ArgumentNullException("renderables");
            }
#endif

            var count = renderables.Count;
            for (int i = 0; i < count; i++)
            {
                var renderable = renderables[i];
                if (renderable.Visible)
                {
                    renderable.PreRender();

                    // Some Gum objects, like GraphicalUiElements, may not have children if the object hasn't
                    // yet been assigned a visual. Just skip over it...
                    if (renderable.Visible && renderable.Children != null)
                    {
                        PreRender(renderable.Children);
                    }
                }
            }
        }

        /// <summary>
        /// Whether an offscreen texture is currently baked for the given render-target container.
        /// Resolves the container's cache owner internally. Intended for tests and diagnostics.
        /// </summary>
        public bool HasBakedRenderTargetFor(IRenderableIpso container)
            => _bakedSurfaces.ContainsKey(ResolveRenderTargetCacheOwner(container));

        /// <summary>
        /// The offscreen texture baked for the given render-target container this frame, or null if
        /// none exists. Resolves the container's cache owner internally. Used by a Sprite pulling its
        /// <c>RenderTargetTextureSource</c>, and by tests.
        /// </summary>
        public SKImage? TryGetBakedRenderTargetFor(IRenderableIpso container)
            => GetBakedImage(ResolveRenderTargetCacheOwner(container));

        // The snapshot of the owner's baked surface, made the first time it is asked for this frame.
        // The snapshot stays valid across the frame via SkiaSharp copy-on-write; the persistent
        // surface is only re-cleared next frame, after DisposeBakedImages frees this snapshot.
        private SKImage? GetBakedImage(IRenderableIpso owner)
        {
            if (_bakedImages.TryGetValue(owner, out SKImage? image))
            {
                return image;
            }

            if (!_bakedSurfaces.TryGetValue(owner, out SKSurface? surface))
            {
                return null;
            }

            image = surface.Snapshot();
            _bakedImages[owner] = image;
            return image;
        }

        /// <summary>
        /// For tests: how many container bakes (children rendered into a container's surface) this
        /// renderer has run. A manual-mode refresh with an effect counts once; its effect pass is part of the bake.
        /// </summary>
        internal int RenderTargetBakeCount { get; private set; }

        /// <summary>For tests: how many times the render-target tree scans ran (they are skipped when nothing can be a render target).</summary>
        internal int RenderTargetScanCount { get; private set; }

        // For tests: whether a manual-mode cached image is held for the container.
        internal bool HasManualRenderTargetImage(IRenderableIpso container)
            => _renderTargetService.HasImage(ResolveRenderTargetCacheOwner(container));

        // The cached offscreen surface for a render-target container, for tests.
        internal SKSurface? TryGetRenderTargetSurfaceFor(IRenderableIpso container)
            => _renderTargetService.TryGetExisting(ResolveRenderTargetCacheOwner(container))?.Surface;

        // Shutdown: frees every cached render-target surface and drops the context references. The GL context
        // must still be current for GPU surfaces.
        internal void ReleaseRenderTargets()
        {
            DisposeBakedImages();
            _referencedRenderTargetOwners.Clear();
            _renderTargetService.DisposeAll();
        }

        private void DisposeBakedImages()
        {
            foreach (SKImage image in _bakedImages.Values)
            {
                try
                {
                    image?.Dispose();
                }
                catch (System.Exception)
                {
                    // Shutdown must not throw; a GPU image of a dead context is leaked instead.
                }
            }
            _bakedImages.Clear();
            _bakedSurfaces.Clear();
            _bakedZooms.Clear();
        }

        // Populates _referencedRenderTargetOwners with the cache owner of every render-target
        // container referenced by a visible Sprite's RenderTargetTextureSource. Both a top-level
        // Sprite (handed directly) and a nested one (a SpriteRuntime wrapping the Sprite) implement
        // IRenderTargetTextureReferencer, so one interface test covers both — the same detection path
        // the xnalike and raylib Renderers use (#3992).
        private void CollectReferencedRenderTargets(IList<IRenderableIpso> renderables)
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
                    _referencedRenderTargetOwners.Add(ResolveRenderTargetCacheOwner(textureReferencer.RenderTargetTextureSource));
                }

                if (renderable.Children != null)
                {
                    CollectReferencedRenderTargets(renderable.Children);
                }
            }
        }

        private bool IsReferencedRenderTargetOwner(IRenderableIpso renderable)
            => _referencedRenderTargetOwners.Contains(ResolveRenderTargetCacheOwner(renderable));

        // Whether the tree contains any render-target container that needs baking this frame — a
        // visible one, or an invisible one referenced by a visible Sprite. Lets screens with no
        // render targets skip the bake walk entirely.
        private bool HasAnyRenderTarget(IList<IRenderableIpso> renderables)
        {
            for (int i = 0; i < renderables.Count; i++)
            {
                IRenderableIpso renderable = renderables[i];
                bool isReferenced = renderable.IsRenderTarget && IsReferencedRenderTargetOwner(renderable);
                if (!renderable.Visible && !isReferenced)
                {
                    continue;
                }

                if (renderable.IsRenderTarget)
                {
                    return true;
                }

                if (renderable.Children != null && HasAnyRenderTarget(renderable.Children))
                {
                    return true;
                }
            }
            return false;
        }

        // Post-order (innermost-first) bake of every render-target container, so a nested inner
        // target is baked before its outer one; the outer bake then composites the inner's finished
        // texture while walking its children.
        private void BakeRenderTargetsInSubtree(IList<IRenderableIpso> renderables, SystemManagers managers, float zoom)
        {
            for (int i = 0; i < renderables.Count; i++)
            {
                IRenderableIpso renderable = renderables[i];
                bool isReferenced = renderable.IsRenderTarget && IsReferencedRenderTargetOwner(renderable);
                if (!renderable.Visible && !isReferenced)
                {
                    continue;
                }

                // A valid manual cache draws as one image, so its children are neither baked nor drawn this frame.
                if (renderable.Children != null && !HasValidManualImage(renderable, zoom))
                {
                    BakeRenderTargetsInSubtree(renderable.Children, managers, zoom);
                }

                if (renderable.IsRenderTarget)
                {
                    BakeRenderTarget(renderable, managers, zoom);
                }
            }
        }

        // Bakes a single render-target container's child subtree into its cached offscreen surface,
        // then snapshots it for this frame. Children draw in the surface's local pixel space via an
        // offset translate; content outside the surface is clipped, truncating overflow to the
        // render-target size. A non-positive size bakes nothing (the composite then draws nothing).
        private void BakeRenderTarget(IRenderableIpso container, SystemManagers managers, float zoom)
        {
            if (MathFunctions.RoundToInt(container.Width) <= 0 || MathFunctions.RoundToInt(container.Height) <= 0)
            {
                return;
            }

            IRenderableIpso owner = ResolveRenderTargetCacheOwner(container);
            if (TryGetManualBakePlan(container, owner, zoom, out ManualBakePlan plan))
            {
                BakeManualRenderTarget(container, managers, plan);
                return;
            }

            // A container that left manual mode drops its cached image, so the surface is rebuilt for this path.
            if (_renderTargetService.HasImage(owner))
            {
                _renderTargetService.Remove(owner);
            }

            // The surface holds the container at the camera's zoom, so it is zoom times its size in
            // canvas units (rounded up so the last partial pixel is not cut off).
            // The fraction keeps the container's fractional device-pixel offset inside the surface so
            // the composite lands on whole pixels, the way the same content draws without a render target.
            GetDevicePixelFraction(container, zoom, out float fractionX, out float fractionY);
            int width = (int)System.Math.Ceiling(container.Width * zoom + fractionX);
            int height = (int)System.Math.Ceiling(container.Height * zoom + fractionY);

            _renderTargetService.UseContext(managers.Canvas.Context);
            SkiaRenderTarget? renderTarget = _renderTargetService.GetFor(owner, width, height);
            if (renderTarget == null)
            {
                return;
            }

            RenderTargetBakeCount++;
            BakeChildrenInto(container, managers, renderTarget.Surface, zoom, fractionX, fractionY);
            RegisterBakedSurface(owner, renderTarget.Surface, zoom);
        }

        // Renders the container's children into the surface, in the surface's local pixel space.
        private void BakeChildrenInto(IRenderableIpso container, SystemManagers managers, SKSurface surface,
            float zoom, float fractionX, float fractionY)
        {
            float left = container.GetAbsoluteX();
            float top = container.GetAbsoluteY();

            // Whatever is pending belongs to the canvas drawn before the bake.
            FlushBatches();
            SKCanvas offscreenCanvas = surface.Canvas;
            offscreenCanvas.Clear(SKColors.Transparent);
            offscreenCanvas.Save();
            offscreenCanvas.Translate(fractionX, fractionY);
            if (zoom != 1)
            {
                offscreenCanvas.Scale(zoom);
            }
            offscreenCanvas.Translate(-left, -top);
            // Children draw turned by the container's absolute rotation; turning them back about the
            // container's origin bakes them upright, and the composite turns the whole image (#6588).
            // Gum rotation is counterclockwise and Skia's is clockwise, so undoing it is +rotation.
            offscreenCanvas.RotateDegrees(container.GetAbsoluteRotation(), left, top);

            SKCanvas screenCanvas = managers.Canvas;
            managers.Canvas = offscreenCanvas;
            _bakeDepth++;
            IRenderableIpso? screenClipper = ClipAppliedByWalk;
            ClipAppliedByWalk = null;
            // The orderer's rectangles turn the children back upright as the canvas does, at the bake's zoom.
            SKMatrix outerBakeClipSpace = _bakeClipSpace;
            _bakeClipSpace = SKMatrix.CreateScale(zoom, zoom)
                .PreConcat(SKMatrix.CreateRotationDegrees(container.GetAbsoluteRotation(), left, top));
            try
            {
                DrawList(container.Children, managers, _bakeClipSpace);
            }
            finally
            {
                _bakeClipSpace = outerBakeClipSpace;
                ClipAppliedByWalk = screenClipper;
                FlushBatches();
                _bakeDepth--;
                managers.Canvas = screenCanvas;
                offscreenCanvas.Restore();
            }
        }

        private bool HasValidManualImage(IRenderableIpso renderable, float zoom)
        {
            if (!renderable.IsRenderTarget)
            {
                return false;
            }

            IRenderableIpso owner = ResolveRenderTargetCacheOwner(renderable);
            return TryGetManualBakePlan(renderable, owner, zoom, out ManualBakePlan plan) &&
                _renderTargetService.GetValidImageTarget(owner, plan.ContainerWidth, plan.ContainerHeight, plan.Zoom, plan.RefreshVersion) != null;
        }

        // Records the surface as this frame's baked result for the owner. A second bake in the same frame
        // (PreRenderRoots then a full-scene Draw) replaces the first, so a snapshot made from it is dropped.
        private void RegisterBakedSurface(IRenderableIpso owner, SKSurface surface, float zoom)
        {
            if (_bakedImages.TryGetValue(owner, out SKImage? previous))
            {
                previous.Dispose();
                _bakedImages.Remove(owner);
            }
            _bakedSurfaces[owner] = surface;
            _bakedZooms[owner] = zoom;
        }

        /// <summary>What a manual-mode container needs this frame: its pixel size, the zoom and the refresh version.</summary>
        private readonly struct ManualBakePlan
        {
            public ManualBakePlan(IRenderTargetRenderable settings, IRenderableIpso owner, int width, int height, float containerWidth, float containerHeight, float zoom)
            {
                Settings = settings;
                Owner = owner;
                Width = width;
                Height = height;
                ContainerWidth = containerWidth;
                ContainerHeight = containerHeight;
                Zoom = zoom;
            }

            public IRenderTargetRenderable Settings { get; }
            public IRenderableIpso Owner { get; }
            public int Width { get; }
            public int Height { get; }
            public float ContainerWidth { get; }
            public float ContainerHeight { get; }
            public float Zoom { get; }
            public int RefreshVersion => Settings.RenderTargetRefreshVersion;
        }

        // Past this many pixels on a side a whole-container cache is not attempted (the same side the MonoGame
        // renderer allows on its HiDef profile), and the container keeps the every-frame behavior.
        private const int MaxManualRenderTargetSize = 4096;

        // True when the container is in manual mode and small enough to cache whole.
        private static bool TryGetManualBakePlan(IRenderableIpso container, IRenderableIpso owner, float zoom, out ManualBakePlan plan)
        {
            plan = default;
            if (owner is not IRenderTargetRenderable settings || settings.RenderTargetRefreshMode != RenderTargetRefreshMode.Manual)
            {
                return false;
            }

            int width = MathFunctions.RoundToInt(container.Width);
            int height = MathFunctions.RoundToInt(container.Height);
            if (MathFunctions.RoundToInt(container.Width * zoom) > MaxManualRenderTargetSize ||
                MathFunctions.RoundToInt(container.Height * zoom) > MaxManualRenderTargetSize)
            {
                return false;
            }

            plan = new ManualBakePlan(settings, owner, width, height, container.Width, container.Height, zoom);
            return true;
        }

        // Bakes a manual container once into its cached surface and reuses it until the size, zoom or refresh
        // version changes. A reused cache is registered as this frame's baked result without drawing the children.
        // With a render-target effect the children go into a scratch surface and the effect writes the final
        // image once, so the composite draws the cache as it is.
        private void BakeManualRenderTarget(IRenderableIpso container, SystemManagers managers, in ManualBakePlan plan)
        {
            IRenderableIpso owner = plan.Owner;
            SkiaRenderTarget? cached = _renderTargetService.GetValidImageTarget(
                owner, plan.ContainerWidth, plan.ContainerHeight, plan.Zoom, plan.RefreshVersion);
            if (cached != null)
            {
                _renderTargetService.MarkUsed(owner);
                RegisterBakedSurface(owner, cached.Surface, plan.Zoom);
                return;
            }

            float zoom = plan.Zoom;
            GetDevicePixelFraction(container, zoom, out float fractionX, out float fractionY);
            int width = (int)System.Math.Ceiling(container.Width * zoom + fractionX);
            int height = (int)System.Math.Ceiling(container.Height * zoom + fractionY);
            _renderTargetService.UseContext(managers.Canvas.Context);
            SkiaRenderTarget? image = _renderTargetService.GetFor(owner, width, height);
            if (image == null)
            {
                return;
            }

            RenderTargetBakeCount++;
            if (plan.Settings.RenderTargetEffect is SKRuntimeEffect)
            {
                using SKSurface scratch = _renderTargetService.CreateSurface(width, height);
                BakeChildrenInto(container, managers, scratch, zoom, fractionX, fractionY);
                using SKImage source = scratch.Snapshot();

                SKCanvas canvas = image.Surface.Canvas;
                canvas.Clear(SKColors.Transparent);
                canvas.Save();
                if (zoom != 1)
                {
                    canvas.Scale(zoom);
                }
                using SKPaint paint = new SKPaint();
                SKRect destination = new SKRect(0, 0, width / zoom, height / zoom);
                DrawRenderTargetImage(null, destination, paint, owner, 0, 0, plan.Width, plan.Height, zoom, canvas, source);
                canvas.Restore();
            }
            else
            {
                BakeChildrenInto(container, managers, image.Surface, zoom, fractionX, fractionY);
            }

            _renderTargetService.CommitImage(owner,
                new SkiaCachedImage(plan.ContainerWidth, plan.ContainerHeight, zoom, plan.RefreshVersion, fractionX, fractionY));
            RegisterBakedSurface(owner, image.Surface, zoom);
        }

        // Bakes every render-target container's subtree under whatToRender into its offscreen
        // surface, marking it used so the next sweep keeps it. Render-target containers referenced
        // by a visible Sprite are collected first, so an invisible-but-referenced container still
        // bakes (#1643). Each bake swaps managers.Canvas to its own offscreen canvas and restores it.
        private void BakeRenderTargets(IList<IRenderableIpso> whatToRender, SystemManagers managers, Layer? layer)
        {
            // No renderable is a render target (a Sprite can only reference one that is), so both scans below would find nothing.
            if (!RenderTargetUsageHandle.AnyLive)
            {
                return;
            }

            // Selects the cache of the canvas being drawn to before any manual-cache validity check.
            _renderTargetService.UseContext(managers.CanvasOrNull?.Context);
            RenderTargetScanCount++;
            CollectReferencedRenderTargets(whatToRender);
            if (HasAnyRenderTarget(whatToRender))
            {
                // The zoom the layer will draw at, so the bake has one pixel per screen pixel.
                float zoom = Camera.Zoom;
                if (layer != null)
                {
                    layer.GetEffectiveCamera(Camera, out _, out _, out zoom);
                }
                BakeRenderTargetsInSubtree(whatToRender, managers, zoom > 0 ? zoom : 1);
            }
        }

        // Composites a render-target container's baked texture at the container's rectangle, honoring
        // group alpha and the container's Blend. No valid baked texture (degenerate size, or
        // off-screen) => draws nothing, so the subtree simply does not appear.
        private void CompositeRenderTarget(IRenderableIpso container, SystemManagers managers)
        {
            IRenderableIpso owner = ResolveRenderTargetCacheOwner(container);
            if (!_bakedSurfaces.TryGetValue(owner, out SKSurface? surface))
            {
                return;
            }

            int width = MathFunctions.RoundToInt(container.Width);
            int height = MathFunctions.RoundToInt(container.Height);
            if (width <= 0 || height <= 0)
            {
                return;
            }

            // The image is zoom times larger than the container, so it covers image / zoom canvas units.
            float zoom = _bakedZooms.TryGetValue(owner, out float bakedZoom) ? bakedZoom : 1;

            // Skia surfaces are premultiplied, so the baked color composites with the same blend a
            // shape with that Blend uses (ApplyBlend; Normal is the default SrcOver, which needs no
            // straight-vs-premultiplied correction unlike the XNA/raylib bake blend handling). An
            // unconfigured or unrecognized BlendState composites as Normal. Group alpha tints the
            // whole texture via the paint's alpha channel either way.
            byte alpha = (byte)System.Math.Clamp(container.Alpha, 0, 255);
            // The paint is shared across composites, so clear what the last one set that this one may not.
            SKPaint paint = _compositePaint;
            paint.Shader = null;
            paint.Blender = null;
            paint.Color = new SKColor(255, 255, 255, alpha);
            paint.ApplyBlend(Gum.RenderingLibrary.BlendExtensions.ToBlend(owner.BlendState)
                ?? Gum.RenderingLibrary.Blend.Normal);

            float left = container.GetAbsoluteX();
            float top = container.GetAbsoluteY();

            // A manual container's surface was baked offset by the fraction of the position it had then; a
            // moved container is composited with that same fraction, not its current one.
            bool isManual = _renderTargetService.TryGetImage(owner, out SkiaCachedImage? cachedImage);
            float fractionX;
            float fractionY;
            if (isManual)
            {
                fractionX = cachedImage!.FractionX;
                fractionY = cachedImage.FractionY;
            }
            else
            {
                GetDevicePixelFraction(container, zoom, out fractionX, out fractionY);
            }
            float imageLeft = left - fractionX / zoom;
            float imageTop = top - fractionY / zoom;
            SKRectI surfaceBounds = surface.Canvas.DeviceClipBounds;
            SKRect destination = new SKRect(imageLeft, imageTop, imageLeft + surfaceBounds.Width / zoom, imageTop + surfaceBounds.Height / zoom);

            // The bake is upright, so turn the composite by the container's absolute rotation about
            // its origin (#6588). The shaded path's child shader stays in this local space too.
            SKCanvas canvas = managers.Canvas;
            canvas.Save();
            canvas.RotateDegrees(-container.GetAbsoluteRotation(), left, top);
            try
            {
                // The effect of a manual container is already in its cached image.
                DrawRenderTargetImage(surface, destination, paint, owner, imageLeft, imageTop, width, height, zoom, canvas,
                    sourceImage: null, applyEffect: !isManual);
                RenderStateChangeStatistics.RecordDrawCall();
            }
            finally
            {
                canvas.Restore();
            }
        }

        // The part of the container's device-pixel position (absolute position times zoom) past a whole
        // pixel. A rotated container has no pixel grid to align to, so it gets none.
        private static void GetDevicePixelFraction(IRenderableIpso container, float zoom, out float fractionX, out float fractionY)
        {
            if (container.GetAbsoluteRotation() != 0)
            {
                fractionX = 0;
                fractionY = 0;
                return;
            }

            float deviceX = container.GetAbsoluteX() * zoom;
            float deviceY = container.GetAbsoluteY() * zoom;
            fractionX = deviceX - (float)System.Math.Floor(deviceX);
            fractionY = deviceY - (float)System.Math.Floor(deviceY);
        }

        // sourceImage is the image the effect reads, or null to snapshot the owner's baked surface; surface is
        // only drawn directly when there is no effect to apply.
        private void DrawRenderTargetImage(SKSurface? surface, SKRect destination, SKPaint paint,
            IRenderableIpso owner, float left, float top, int width, int height, float zoom, SKCanvas canvas,
            SKImage? sourceImage = null, bool applyEffect = true)
        {
            // Optional post-process shader (ContainerRuntime.RenderTargetEffect / SourceShaderFile,
            // #3998). The effect is image-independent (declares a `uniform shader SpriteTexture`
            // child, the same texture name MonoGame .fx/.slang shaders use) -- the baked image is
            // only known here, at composite time, so it is bound as that child shader input on this
            // call rather than cached on the effect.
            SKRuntimeEffect? effect = applyEffect ? (owner as IRenderTargetRenderable)?.RenderTargetEffect as SKRuntimeEffect : null;
            if (effect == null)
            {
                // The surface is drawn as it stands, so no image is made; mapping its pixels onto the
                // destination is the same translate and shrink DrawImage does with a destination rect.
                canvas.Save();
                canvas.Translate(destination.Left, destination.Top);
                canvas.Scale(1 / zoom);
                surface!.Draw(canvas, 0, 0, SKSamplingOptions.Default, paint);
                canvas.Restore();
                return;
            }

            SKImage image = sourceImage ?? GetBakedImage(owner)!;

            // SKCanvas.DrawImage ignores paint.Shader -- a paint's shader only takes effect on a
            // shape-drawing call, so the shaded path switches to DrawRect and feeds the baked image
            // in as the effect's "SpriteTexture" child shader instead of passing it as the image arg.
            // A plain image.ToShader() has an identity local matrix, so it samples using the raw
            // canvas/device coordinate passed to the runtime effect's main() -- correct only when
            // destination starts at (0, 0). The baked image's local (0, 0) corresponds to this
            // container's absolute (left, top), so the child shader needs a matching translation;
            // without it, any non-origin container reads the wrong (typically out-of-bounds,
            // edge-clamped) region of the baked image instead of its own contents (#4001).
            // The draw happens in the image's own space (the canvas is translated to its corner), so the
            // coordinate the effect receives, and the UV a converted shader derives from it, run from 0
            // at the container's top left whatever its position.
            using SKShader imageShader = image.ToShader(
                SKShaderTileMode.Clamp, SKShaderTileMode.Clamp,
                SKMatrix.CreateScale(1 / zoom, 1 / zoom));
            using SKRuntimeEffectUniforms uniforms = new SKRuntimeEffectUniforms(effect);
            using SKRuntimeEffectChildren children = new SKRuntimeEffectChildren(effect);
            children["SpriteTexture"] = imageShader;

            // ShadowDusk converts a shader that reads COLOR0 or does UV arithmetic into SkSL that
            // declares these two uniforms, and an unset uniform reads as zero. White reproduces the
            // untinted result, and the container size is the size of the image being drawn.
            if (effect.Uniforms.Contains("ShadowDusk_Color"))
            {
                uniforms["ShadowDusk_Color"] = new float[] { 1f, 1f, 1f, 1f };
            }
            if (effect.Uniforms.Contains("ShadowDusk_Resolution"))
            {
                uniforms["ShadowDusk_Resolution"] = new float[] { width, height };
            }
            ShaderParameterCollection? shaderParameters = (owner as IRenderTargetRenderable)?.ShaderParameters;
            ZeroUnsetUniforms(effect, uniforms, shaderParameters);
            ApplyShaderParameters(shaderParameters, effect, uniforms);
            if (effect.Uniforms.Contains(ShaderParameterCollection.TexelSizeName) &&
                shaderParameters?.TryGetValue(ShaderParameterCollection.TexelSizeName, out _) != true)
            {
                // One container pixel as a fraction, for shaders that step whole pixels.
                uniforms[ShaderParameterCollection.TexelSizeName] = new float[] { 1f / width, 1f / height };
            }
            using SKShader combinedShader = effect.ToShader(uniforms, children);
            paint.Shader = combinedShader;
            canvas.Save();
            canvas.Translate(left, top);
            canvas.DrawRect(new SKRect(0, 0, destination.Width, destination.Height), paint);
            canvas.Restore();
        }

        // A new uniform block starts with whatever bytes the allocator returned. An unset parameter reads
        // as the default its shader declares (SkiaGum.SkiaRuntimeEffectDefaults, registered by the loader
        // that compiled the effect), or as zero when it declares none, the same as the tool shows it.
        // The ShadowDusk_ uniforms Gum already filled are skipped.
        private static void ZeroUnsetUniforms(
            SKRuntimeEffect effect, SKRuntimeEffectUniforms uniforms, ShaderParameterCollection? parameters)
        {
            ShaderUniformDefaults? defaults = SkiaRuntimeEffectDefaults.TryGet(effect);
            foreach (string name in effect.Uniforms)
            {
                if (name.StartsWith("ShadowDusk_", System.StringComparison.Ordinal) ||
                    (parameters != null && parameters.TryGetValue(name, out _)))
                {
                    continue;
                }

                if (defaults != null && defaults.TryGetValue(name, out ShaderUniformDefault? declared) && declared != null)
                {
                    WriteDefault(uniforms, declared);
                    continue;
                }

                // The component count is not exposed, so the one whose size the uniform accepts wins.
                for (int count = 1; count <= 4; count++)
                {
                    try
                    {
                        if (count == 1)
                        {
                            uniforms[name] = 0f;
                        }
                        else
                        {
                            uniforms[name] = new float[count];
                        }
                        break;
                    }
                    catch (System.Exception)
                    {
                    }
                }
            }
        }

        private static void WriteDefault(SKRuntimeEffectUniforms uniforms, ShaderUniformDefault declared)
        {
            float[] values = declared.Values;
            if (declared.Kind == ShaderParameterKind.Int)
            {
                int[] ints = new int[values.Length];
                for (int i = 0; i < ints.Length; i++)
                {
                    ints[i] = (int)values[i];
                }
                if (ints.Length == 1) uniforms[declared.Name] = ints[0];
                else uniforms[declared.Name] = ints;
            }
            else if (values.Length == 1)
            {
                uniforms[declared.Name] = values[0];
            }
            else
            {
                uniforms[declared.Name] = values;
            }
        }

        // Copies the container's own values into this blit's uniforms. A name the effect does not
        // declare is skipped, so one parameter set can drive effects that use different subsets.
        private static void ApplyShaderParameters(
            ShaderParameterCollection? parameters, SKRuntimeEffect effect, SKRuntimeEffectUniforms uniforms)
        {
            if (parameters == null)
            {
                return;
            }

            foreach (KeyValuePair<string, ShaderParameterValue> pair in parameters)
            {
                if (!effect.Uniforms.Contains(pair.Key))
                {
                    continue;
                }

                string isSetName = ShaderParameterCollection.GetIsSetName(pair.Key);
                if (effect.Uniforms.Contains(isSetName))
                {
                    uniforms[isSetName] = 1f;
                }

                ShaderParameterValue value = pair.Value;
                if (value.Kind == ShaderParameterKind.Float && value.Count == 1)
                {
                    uniforms[pair.Key] = value.X;
                }
                else if (value.Kind == ShaderParameterKind.Float)
                {
                    uniforms[pair.Key] = value.Count switch
                    {
                        2 => new float[] { value.X, value.Y },
                        3 => new float[] { value.X, value.Y, value.Z },
                        _ => new float[] { value.X, value.Y, value.Z, value.W },
                    };
                }
                else
                {
                    uniforms[pair.Key] = (int)value.X;
                }
            }
        }

        // For a nested render-target container the walk hands the GraphicalUiElement wrapper; for a
        // top-level one it hands the contained renderable directly. The cache key is always the
        // contained renderable so both forms resolve to the same texture.
        private static IRenderableIpso ResolveRenderTargetCacheOwner(IRenderableIpso source)
        {
            if (source is GraphicalUiElement gue && gue.RenderableComponent is IRenderableIpso contained)
            {
                return contained;
            }
            return source;
        }

        private void RestoreCamera(SKCanvas canvas)
        {
            FlushBatches();
            canvas.Restore();
            _cameraBaseMatrix = null;
            _cameraCallerMatrix = null;
        }

        /// <summary>
        /// Draws <paramref name="layer"/> on the current canvas under the layer's own camera, like
        /// MonoGame's RenderLayer: PreRenders it (unless <paramref name="prerender"/> is false), sorts
        /// it by Z, then draws it. A <see cref="SortableLayer"/> drawn as a renderable inside another
        /// layer comes through here.
        /// </summary>
        public void RenderLayer(ISystemManagers managers, Layer layer, bool prerender = true)
        {
            if (layer.Renderables.Count == 0)
            {
                return;
            }

            // A host may call this directly, so it flushes before returning when it is the outermost draw.
            EnterDrawScope();
            try
            {
                RenderLayerInScope((SystemManagers)managers, layer, prerender);
            }
            finally
            {
                ExitDrawScope();
            }
        }

        private void RenderLayerInScope(SystemManagers skiaManagers, Layer layer, bool prerender)
        {
            SKCanvas canvas = skiaManagers.Canvas;
            SKMatrix? outerBaseMatrix = _cameraBaseMatrix;
            SKMatrix? outerCallerMatrix = _cameraCallerMatrix;

            if (prerender)
            {
                // MonoGame's PreRender bakes render targets too. The bake draws on its own offscreen
                // canvas, so it is safe in the middle of the outer layer's walk.
                BakeRenderTargets(layer.Renderables, skiaManagers, layer);
            }

            if (_bakeDepth > 0)
            {
                DrawList(layer.Renderables, skiaManagers, _bakeClipSpace, layer, prerender);
                return;
            }

            canvas.Save();
            if (outerBaseMatrix.HasValue)
            {
                // Drops the camera of the layer this one is drawn in, keeping the host's transform.
                canvas.SetMatrix(outerBaseMatrix.Value);
            }
            ApplyCamera(canvas, layer, outerCallerMatrix);
            try
            {
                DrawList(layer.Renderables, skiaManagers, GetLayerClipSpace(layer), layer, prerender);
            }
            finally
            {
                FlushBatches();
                canvas.Restore();
                canvas.Restore();
                _cameraBaseMatrix = outerBaseMatrix;
                _cameraCallerMatrix = outerCallerMatrix;
            }
        }
    }
}
