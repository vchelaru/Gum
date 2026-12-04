using System;
using System.Collections.Generic;

namespace RenderingLibrary.Graphics;

/// <summary>
/// Resolves the clip rectangle a <see cref="IRenderableIpso.ClipsChildren"/> renderable establishes,
/// and the bounds the off-screen cull (#2998) tests against, for one draw-list build.
/// <para>
/// A struct rather than an interface, deliberately: the render path rebuilds the draw list every
/// frame, so this must not allocate — an interface would mean either a per-call implementation
/// object or boxing. Declared here rather than in its own file so the type travels with
/// <see cref="IRenderableOrderer"/> through the per-consumer <c>Compile Include</c> links that
/// already carry it (RaylibGum, FRB), matching why <c>CameraScissorExtensions</c> lives in
/// <c>Camera.cs</c>.
/// </para>
/// <para>
/// Two forms. A <see cref="Camera"/> plus optional <see cref="Layer"/> covers the main pass and the
/// xnalike render-target bake, whose camera is already rebased into target-local space. A pair of
/// caller-supplied delegates covers a caller that maps rectangles itself — raylib's bake, which
/// rebases into render-target-local pixels from its own bake origin. The default value supplies no
/// mapping at all: no clip narrowing and no culling, which is what order-only unit tests want.
/// </para>
/// </summary>
public readonly struct ClipBoundsSource
{
    private readonly Camera? _camera;
    private readonly IRenderableIpso? _bakedContainer;
    private readonly WorldToScreenTransform _worldToScreen;
    private readonly Func<IRenderableIpso, System.Drawing.Rectangle>? _getScissorRectangle;
    private readonly Func<IRenderableIpso, System.Drawing.Rectangle>? _getCullTestBounds;
    private readonly PlacedRectangleMapping? _getPlacedScissorRectangle;
    private readonly PlacedRectangleMapping? _getPlacedCullTestBounds;

    /// <summary>
    /// Maps through <paramref name="camera"/>, in the coordinate space that camera currently
    /// describes. <paramref name="layer"/> is honored for its <c>LayerCameraSettings</c> when
    /// supplied.
    /// </summary>
    public ClipBoundsSource(Camera camera, Layer? layer = null)
        : this(camera, layer, bakedContainer: null)
    {
    }

    /// <summary>
    /// Maps through <paramref name="camera"/> while drawing the bake of
    /// <paramref name="bakedContainer"/>, whose children bake upright when the container is turned,
    /// so a descendant's clip and cull rectangles are turned back the same way (#6618).
    /// </summary>
    public ClipBoundsSource(Camera camera, Layer? layer, IRenderableIpso? bakedContainer)
    {
        _camera = camera;
        _bakedContainer = bakedContainer;
        // Resolved once for the whole walk: the camera and layer don't change while a draw list builds
        _worldToScreen = camera.GetWorldToScreenTransform(layer);
        _getScissorRectangle = null;
        _getCullTestBounds = null;
        _getPlacedScissorRectangle = null;
        _getPlacedCullTestBounds = null;
        OffscreenCullMarginInPixels = 0;
    }

    /// <summary>
    /// Maps through caller-supplied delegates, for a caller drawing in a space no
    /// <see cref="Camera"/> describes. <paramref name="getCullTestBounds"/> is optional and falls
    /// back to <paramref name="getScissorRectangle"/>; supply it separately only when the drawn
    /// extent can exceed the declared bounds (wrapped text, #4144).
    /// <para>
    /// Callers on the render path should cache the delegates rather than passing lambdas inline,
    /// which allocates a closure per call.
    /// </para>
    /// </summary>
    public ClipBoundsSource(
        Func<IRenderableIpso, System.Drawing.Rectangle>? getScissorRectangle,
        Func<IRenderableIpso, System.Drawing.Rectangle>? getCullTestBounds = null)
    {
        _camera = null;
        _bakedContainer = null;
        _worldToScreen = default;
        _getScissorRectangle = getScissorRectangle;
        _getCullTestBounds = getCullTestBounds ?? getScissorRectangle;
        _getPlacedScissorRectangle = null;
        _getPlacedCullTestBounds = null;
        OffscreenCullMarginInPixels = 0;
    }

    /// <summary>
    /// Maps through caller-supplied delegates that receive the renderable's absolute left, top and
    /// rotation, which the walk carries down from the parent instead of each call walking the parent
    /// chain. For a caller whose clip turns with the renderable (Skia). Cache the delegates.
    /// </summary>
    public ClipBoundsSource(
        PlacedRectangleMapping getScissorRectangle,
        PlacedRectangleMapping? getCullTestBounds = null)
    {
        _camera = null;
        _bakedContainer = null;
        _worldToScreen = default;
        _getScissorRectangle = null;
        _getCullTestBounds = null;
        _getPlacedScissorRectangle = getScissorRectangle;
        _getPlacedCullTestBounds = getCullTestBounds ?? getScissorRectangle;
        OffscreenCullMarginInPixels = 0;
    }

    private ClipBoundsSource(ClipBoundsSource source, int offscreenCullMarginInPixels)
    {
        _camera = source._camera;
        _bakedContainer = source._bakedContainer;
        _worldToScreen = source._worldToScreen;
        _getScissorRectangle = source._getScissorRectangle;
        _getCullTestBounds = source._getCullTestBounds;
        _getPlacedScissorRectangle = source._getPlacedScissorRectangle;
        _getPlacedCullTestBounds = source._getPlacedCullTestBounds;
        OffscreenCullMarginInPixels = offscreenCullMarginInPixels;
    }

    /// <summary>
    /// How far, in pixels, any element's drawn subtree may reach past its own box, as the renderer's
    /// <c>OffscreenCullMarginInPixels</c> promises. The off-screen cull keeps anything within this margin
    /// of the clip, and a scissor clip container whose visible direct children all sit at least this far
    /// inside its edges skips its scissor (#8673). 0 unless set with <see cref="WithOffscreenCullMargin"/>.
    /// </summary>
    internal int OffscreenCullMarginInPixels { get; }

    /// <summary>
    /// A copy of this source with <see cref="OffscreenCullMarginInPixels"/> set to <paramref name="marginInPixels"/>.
    /// </summary>
    internal ClipBoundsSource WithOffscreenCullMargin(int marginInPixels) => new ClipBoundsSource(this, marginInPixels);

    /// <summary>
    /// Whether a clip rectangle can be resolved. When false the walk cannot narrow the active clip
    /// for descendants, so it leaves it unchanged.
    /// </summary>
    public bool CanResolveScissorRectangle => _camera != null || _getScissorRectangle != null || _getPlacedScissorRectangle != null;

    /// <summary>
    /// Whether cull-test bounds can be resolved. When false the off-screen cull is skipped entirely
    /// and the full walk is emitted.
    /// </summary>
    public bool CanResolveCullTestBounds => _camera != null || _getCullTestBounds != null || _getPlacedCullTestBounds != null;

    /// <summary>
    /// The clip rectangle <paramref name="renderable"/> establishes. Only call when
    /// <see cref="CanResolveScissorRectangle"/> is true.
    /// </summary>
    public System.Drawing.Rectangle GetScissorRectangle(IRenderableIpso renderable) =>
        _camera != null
            ? _camera.GetScissorRectangleFor(_worldToScreen, renderable, _bakedContainer)
            : _getPlacedScissorRectangle != null
                ? _getPlacedScissorRectangle(renderable, renderable.GetAbsoluteLeft(), renderable.GetAbsoluteTop(), renderable.GetAbsoluteRotation())
                : _getScissorRectangle!(renderable);

    /// <summary>
    /// The bounds the off-screen cull tests against for <paramref name="renderable"/>. Only call
    /// when <see cref="CanResolveCullTestBounds"/> is true.
    /// </summary>
    public System.Drawing.Rectangle GetCullTestBounds(IRenderableIpso renderable) =>
        _camera != null
            ? _camera.GetCullTestBoundsFor(_worldToScreen, renderable, _bakedContainer)
            : _getPlacedCullTestBounds != null
                ? _getPlacedCullTestBounds(renderable, renderable.GetAbsoluteLeft(), renderable.GetAbsoluteTop(), renderable.GetAbsoluteRotation())
                : _getCullTestBounds!(renderable);

    /// <summary>
    /// Whether the rectangles read a renderable's absolute position (a camera, or placed delegates).
    /// Only then is it worth carrying absolute positions down a walk for the overloads below.
    /// </summary>
    internal bool TracksPosition => _camera != null || _getPlacedScissorRectangle != null;

    /// <summary>
    /// Whether the rectangles also read the absolute rotation, so the walk carries it down too.
    /// </summary>
    internal bool TracksRotation => _getPlacedScissorRectangle != null;

    /// <summary>
    /// <see cref="GetScissorRectangle(IRenderableIpso)"/> for a renderable whose absolute left and
    /// top the caller already has.
    /// </summary>
    internal System.Drawing.Rectangle GetScissorRectangle(IRenderableIpso renderable, float absoluteLeft, float absoluteTop, float absoluteRotation) =>
        _camera != null
            ? _camera.GetScissorRectangleFor(_worldToScreen, renderable, _bakedContainer, absoluteLeft, absoluteTop)
            : _getPlacedScissorRectangle!(renderable, absoluteLeft, absoluteTop, absoluteRotation);

    /// <summary>
    /// <see cref="GetCullTestBounds(IRenderableIpso)"/> for a renderable whose absolute left and top
    /// the caller already has.
    /// </summary>
    internal System.Drawing.Rectangle GetCullTestBounds(IRenderableIpso renderable, float absoluteLeft, float absoluteTop, float absoluteRotation) =>
        _camera != null
            ? _camera.GetCullTestBoundsFor(_worldToScreen, renderable, _bakedContainer, absoluteLeft, absoluteTop)
            : _getPlacedCullTestBounds!(renderable, absoluteLeft, absoluteTop, absoluteRotation);
}

/// <summary>
/// Maps a renderable to a rectangle from its absolute left, top and rotation (the values of
/// <c>GetAbsoluteLeft</c>, <c>GetAbsoluteTop</c> and <c>GetAbsoluteRotation</c>), which the caller
/// already has. See <see cref="ClipBoundsSource(PlacedRectangleMapping, PlacedRectangleMapping?)"/>.
/// </summary>
public delegate System.Drawing.Rectangle PlacedRectangleMapping(
    IRenderableIpso renderable, float absoluteLeft, float absoluteTop, float absoluteRotation);

/// <summary>
/// The built-in orderers' <see cref="Layer"/> entry point that takes the whole <see cref="ClipBoundsSource"/>,
/// so the renderer can pass per-build inputs such as the cull margin (#8673) without widening the public
/// <see cref="IRenderableOrderer"/>. A custom orderer gets <see cref="IRenderableOrderer.BuildDrawList(Layer, List{DrawCommand}, Camera?)"/>
/// and a margin of 0.
/// </summary>
internal interface ILayerClipBoundsOrderer
{
    void BuildDrawList(Layer layer, List<DrawCommand> destination, ClipBoundsSource clipBounds);
}

/// <summary>
/// Produces the flat <see cref="DrawCommand"/> sequence for a render pass. Pluggable so that
/// alternative orderings (e.g. batch-grouped) can be swapped in without touching the renderer's
/// submit phase. The default implementation is <see cref="HierarchicalOrderer"/>, which
/// preserves the legacy depth-first walk.
/// </summary>
public interface IRenderableOrderer
{
    /// <summary>
    /// Builds the ordered command list for <paramref name="layer"/> into the caller-owned
    /// <paramref name="destination"/>. Implementations MUST clear <paramref name="destination"/>
    /// before appending so the renderer can pool a single buffer across layers and frames.
    /// </summary>
    /// <param name="layer">The layer whose renderables are flattened into the ordered draw commands.</param>
    /// <param name="destination">Caller-owned buffer; cleared, then filled with the ordered commands.</param>
    /// <param name="camera">
    /// The render camera, used for the off-screen cull (#2998): renderables falling entirely
    /// outside an active clip rectangle are skipped. Optional — when null (e.g. order-only unit
    /// tests) no culling is performed and the full walk is emitted.
    /// </param>
    void BuildDrawList(Layer layer, List<DrawCommand> destination, Camera? camera = null);

    /// <summary>
    /// Builds the ordered command list for an arbitrary subtree of renderables — e.g. a
    /// render-target container's children being baked into an offscreen texture — rather than a
    /// <see cref="Layer"/>'s top-level renderables. Lets a caller outside the main render pass
    /// reuse the same visibility / off-screen-cull / <see cref="IRenderableIpso.ClipsChildren"/> /
    /// hierarchy-traversal semantics as <see cref="BuildDrawList(Layer, List{DrawCommand}, Camera?)"/>
    /// without requiring a <see cref="Layer"/>, in whatever coordinate space it is drawing into.
    /// </summary>
    /// <param name="roots">The top-level renderables of the subtree to flatten.</param>
    /// <param name="destination">Caller-owned buffer; cleared, then filled with the ordered commands.</param>
    /// <param name="clipBounds">
    /// How to resolve clip and cull-test rectangles for this subtree. Defaults to no mapping, which
    /// performs no clip narrowing and no culling — matching the <c>camera == null</c> behavior of
    /// the <see cref="Layer"/> overload.
    /// </param>
    void BuildDrawList(
        IList<IRenderableIpso> roots,
        List<DrawCommand> destination,
        ClipBoundsSource clipBounds = default);
}
