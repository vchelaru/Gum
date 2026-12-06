using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace RenderingLibrary.Graphics;

/// <summary>
/// Default <see cref="IRenderableOrderer"/>. Emits a depth-first pre-order walk that mirrors
/// the legacy recursive main-pass walk in <c>Renderer</c>: visit each visible renderable,
/// emit a <see cref="DrawCommandKind.DrawRenderable"/>, and recurse into children when
/// <see cref="Renderer.RenderUsingHierarchy"/> is true. A node with
/// <see cref="IRenderableIpso.ClipsChildren"/> is bracketed by <see cref="DrawCommandKind.BeginClip"/>
/// / <see cref="DrawCommandKind.EndClip"/>. <see cref="IRenderableIpso.IsRenderTarget"/> nodes
/// short-circuit child recursion — their children were already baked into the cached texture
/// by the prerender phase and re-walking them would draw their pixels twice.
/// </summary>
public sealed class HierarchicalOrderer : IRenderableOrderer, ILayerClipBoundsOrderer
{
    /// <summary>Shared stateless instance.</summary>
    public static readonly HierarchicalOrderer Instance = new HierarchicalOrderer();

    /// <summary>
    /// The <see cref="ClipMode.Bounds"/> test (#8797) shared by both orderers. Returns false when
    /// <paramref name="renderable"/> crosses the edge of the active Bounds clip and could fit inside it,
    /// so it is skipped with its subtree. Otherwise <paramref name="drawsSelf"/> says whether it draws
    /// itself: false when it is larger than the clip, whose children are then tested one by one.
    /// Outside a Bounds clip, or without a scissor mapping, everything draws.
    /// </summary>
    internal static bool TestBoundsClip(
        IRenderableIpso renderable,
        ClipBoundsSource clipBounds,
        System.Drawing.Rectangle? activeClip,
        bool insideBoundsClip,
        out bool drawsSelf)
    {
        drawsSelf = true;
        if (!insideBoundsClip || !activeClip.HasValue || !clipBounds.CanResolveScissorRectangle)
        {
            return true;
        }

        return IsInsideBoundsClip(clipBounds.GetScissorRectangle(renderable), activeClip.Value, out drawsSelf);
    }

    private static bool IsInsideBoundsClip(System.Drawing.Rectangle bounds, System.Drawing.Rectangle activeClip, out bool drawsSelf)
    {
        BoundsClipResult result = CameraScissorExtensions.GetBoundsClipResult(bounds, activeClip);
        drawsSelf = result == BoundsClipResult.Draw;
        return result != BoundsClipResult.Skip;
    }

    /// <summary>
    /// Whether the children of <paramref name="renderable"/> are tested against a Bounds clip: it is a
    /// Bounds clipper itself, or it sits inside one and is not a scissor clipper (a scissor inside a
    /// Bounds clip cuts its own children instead).
    /// </summary>
    internal static bool ChildrenInsideBoundsClip(IRenderableIpso renderable, bool insideBoundsClip) =>
        renderable.ClipsChildren
            ? CameraScissorExtensions.ClipsByBounds(renderable)
            : insideBoundsClip;

    /// <summary>
    /// True for a plain container: a bare <see cref="InvisibleRenderable"/> (or a
    /// <c>GraphicalUiElement</c> wrapping one) that is not a render target, does not clip, and has
    /// default alpha, blend and color operation. It draws nothing, so the orderers leave it out of
    /// the draw list and walk only its children; submitting it would only cost a render-state check
    /// and a batch-key check per container. A derived renderable may draw, so it is never skipped.
    /// Also true for a renderable (or an element wrapping one) whose <c>IRenderable.RendersNothing</c>
    /// is true this frame, such as a fully transparent shape.
    /// </summary>
    internal static bool DrawsNothing(IRenderableIpso renderable) =>
        DrawsNothingItself(renderable) && !renderable.ClipsChildren;

    /// <summary>
    /// When false, every scissor clip container sets its scissor, as before #8673. Internal so the
    /// performance tests can measure the check against its absence.
    /// </summary>
    internal static bool SkipUnneededScissor = true;

    /// <summary>
    /// #8673: whether AppendRenderables may drop the scissor of <paramref name="clipper"/> (a
    /// <see cref="ClipMode.Scissor"/> clip container) after walking its children, if it cut nothing. Under the
    /// cull margin contract (<see cref="ClipBoundsSource.OffscreenCullMarginInPixels"/>) every subtree draws
    /// within its box plus the margin, so it is enough that each visible direct child sits at least the margin
    /// inside the clip, or so far outside that the off-screen cull drops it. The check is one level deep by
    /// design: a descendant placed past its parent's box plus the margin breaks the contract and draws
    /// unclipped. A turned child is tested by the box its turned corners cover. The container's own drawing sits
    /// inside its own scissor, so with a margin above 0 it must draw nothing itself. Not used inside a Bounds
    /// clip, where the scissor also stands in for the enclosing Bounds test. BatchKeyGroupedOrderer keeps every
    /// scissor: a separate pass over the children cost more than the Begins it saved.
    /// </summary>
    private static bool MaySkipScissor(IRenderableIpso clipper, ClipBoundsSource clipBounds, bool insideBoundsClip) =>
        SkipUnneededScissor
        && !insideBoundsClip
        && !clipper.IsRenderTarget
        && clipBounds.CanResolveScissorRectangle
        && clipBounds.CanResolveCullTestBounds
        && (clipBounds.OffscreenCullMarginInPixels == 0 || DrawsNothingItself(clipper));

    // The axis-aligned box covering bounds turned by rotationDegrees (counterclockwise, Gum's convention)
    // about its top-left corner, where a renderable's own rotation turns it.
    private static System.Drawing.Rectangle GetRotatedBounds(System.Drawing.Rectangle bounds, float rotationDegrees)
    {
        double radians = rotationDegrees * System.Math.PI / 180;
        double cos = System.Math.Cos(radians);
        double sin = System.Math.Sin(radians);
        // Corners (w,0), (0,h) and (w,h) relative to the top-left, with Y down: x' = x cos + y sin, y' = y cos - x sin.
        double wx = bounds.Width * cos, wy = -bounds.Width * sin;
        double hx = bounds.Height * sin, hy = bounds.Height * cos;
        double minX = System.Math.Min(0, System.Math.Min(wx, System.Math.Min(hx, wx + hx)));
        double maxX = System.Math.Max(0, System.Math.Max(wx, System.Math.Max(hx, wx + hx)));
        double minY = System.Math.Min(0, System.Math.Min(wy, System.Math.Min(hy, wy + hy)));
        double maxY = System.Math.Max(0, System.Math.Max(wy, System.Math.Max(hy, wy + hy)));
        return System.Drawing.Rectangle.FromLTRB(
            bounds.Left + (int)System.Math.Floor(minX), bounds.Top + (int)System.Math.Floor(minY),
            bounds.Left + (int)System.Math.Ceiling(maxX), bounds.Top + (int)System.Math.Ceiling(maxY));
    }

    // DrawsNothing without the clip exclusion: whether the renderable's own Render draws nothing.
    private static bool DrawsNothingItself(IRenderableIpso renderable)
    {
        // Cheapest rejection first: most renderables draw, and the contained object's type plus
        // RendersNothing reject them before the virtual state reads and the per-type Render lookup.
        Gum.Wireframe.GraphicalUiElement? element = renderable as Gum.Wireframe.GraphicalUiElement;
        object? contained = element != null ? element.RenderableComponent : renderable;
        if (contained == null)
        {
            return false;
        }

        if (contained.GetType() == typeof(InvisibleRenderable))
        {
            // InvisibleRenderable does not override RendersNothing, so only its state decides.
            if (renderable.Alpha != 255 || renderable.ColorOperation != ColorOperation.Modulate)
            {
                return false;
            }
            Gum.BlendState? blend = ((IRenderable)renderable).BlendState;
            if (blend != null && blend != Renderer.NormalBlendState)
            {
                return false;
            }
        }
#if NET8_0_OR_GREATER
        else if (!(contained is IRenderable drawn && drawn.RendersNothing))
        {
            return false;
        }
#else
        else
        {
            return false;
        }
#endif

        return !renderable.IsRenderTarget
            && (element == null || RendersOnlyItsContainedObject(element));
    }

    // Per element type: whether its Render is GraphicalUiElement's own, which only renders the
    // contained object. A subclass that overrides Render may draw, so its containers are emitted.
    // Read on the render thread only.
    private static readonly Dictionary<System.Type, bool> _rendersOnlyContainedByType = new();

    private static bool RendersOnlyItsContainedObject(Gum.Wireframe.GraphicalUiElement element)
    {
        System.Type type = element.GetType();
        if (!_rendersOnlyContainedByType.TryGetValue(type, out bool rendersOnlyContained))
        {
            System.Action<ISystemManagers> render = element.Render;
            rendersOnlyContained = render.Method.DeclaringType == typeof(Gum.Wireframe.GraphicalUiElement);
            _rendersOnlyContainedByType[type] = rendersOnlyContained;
        }
        return rendersOnlyContained;
    }

    /// <inheritdoc/>
    public void BuildDrawList(Layer layer, List<DrawCommand> destination, Camera? camera = null) =>
        ((ILayerClipBoundsOrderer)this).BuildDrawList(layer, destination, camera != null ? new ClipBoundsSource(camera, layer) : default);

    void ILayerClipBoundsOrderer.BuildDrawList(Layer layer, List<DrawCommand> destination, ClipBoundsSource clipBounds)
    {
        destination.Clear();


        AppendRenderables(layer.Renderables, clipBounds, null, false, null, 0, 0, 0, destination, null, float.NaN);
    }

    /// <inheritdoc/>
    public void BuildDrawList(
        IList<IRenderableIpso> roots,
        List<DrawCommand> destination,
        ClipBoundsSource clipBounds = default)
    {
        destination.Clear();
        AppendRenderables(roots, clipBounds, null, false, null, 0, 0, 0, destination, null, float.NaN);
    }

    /// <summary>
    /// Whether <paramref name="renderable"/>'s absolute placement is its own plus <paramref name="walkParent"/>'s:
    /// its Parent is the walk parent, or the renderable the walk parent (a GraphicalUiElement) contains, as for a
    /// shape runtime's slot renderables. A contained renderable's Parent is its element's Parent and its X, Y and
    /// rotation are the element's, so the two have the same absolute placement.
    /// </summary>
    private static bool IsPlacedUnder(IRenderableIpso renderable, IRenderableIpso walkParent)
    {
        IRenderableIpso? parent = renderable.Parent;
        return parent == walkParent
            || (parent != null && walkParent is IHasRenderableComponent element && parent == element.RenderableComponent);
    }


    // Returns whether every visible, non-culled renderable in the list sits inside skipTestInner (#8673), when one is given:
    // the clip of the parent shrunk by the margin. The test reuses the cull's bounds, so it costs a
    // comparison per child.
    private static bool AppendRenderables(
        IList<IRenderableIpso> renderables,
        ClipBoundsSource clipBounds,
        System.Drawing.Rectangle? activeClip,
        bool insideBoundsClip,
        IRenderableIpso? positionedParent,
        float parentLeft,
        float parentTop,
        float parentRotation,
        List<DrawCommand> destination,
        System.Drawing.Rectangle? skipTestInner,
        float inheritedAlpha)
    {
        bool allInside = true;
        int count = renderables.Count;
        for (int i = 0; i < count; i++)
        {
            IRenderableIpso renderable = renderables[i];
            if (!renderable.Visible)
            {
                continue;
            }

            // NaN marks a root of the walk, which may still sit under a Container that is not on the layer.
            float alpha = float.IsNaN(inheritedAlpha) ? ContainerAlpha.ForRoot(renderable) : inheritedAlpha;

            // A camera or placed mapping reads the absolute position (and a placed one the absolute
            // rotation), which walks the parent chain. Inside a clip (and on a clipper, which maps its
            // own scissor rectangle) it is built from the parent's instead: X + parent's absolute X is
            // exactly what GetAbsoluteX computes when the walk's parent is the renderable's Parent, and
            // the same holds for Y and rotation. Anywhere else nothing reads it.
            bool tracksPosition = clipBounds.TracksPosition && (activeClip.HasValue || renderable.ClipsChildren);
            float left = 0;
            float top = 0;
            float rotation = 0;
            if (tracksPosition)
            {
                if (positionedParent != null && IsPlacedUnder(renderable, positionedParent))
                {
                    left = renderable.X + parentLeft;
                    top = renderable.Y + parentTop;
                    if (clipBounds.TracksRotation)
                    {
                        rotation = renderable.Rotation + parentRotation;
                    }
                }
                else
                {
                    left = renderable.GetAbsoluteLeft();
                    top = renderable.GetAbsoluteTop();
                    if (clipBounds.TracksRotation)
                    {
                        rotation = renderable.GetAbsoluteRotation();
                    }
                }
            }

            // #2998 off-screen cull: when a clip is active, skip this renderable and its whole
            // subtree if its bounds fall entirely outside the clip. Gated on a resolvable mapping
            // (the render path) so the mapping-less order-only unit tests are unaffected.
            bool culls = activeClip.HasValue
                && CameraScissorExtensions.CullOffscreenWhenClipped
                && clipBounds.CanResolveCullTestBounds;
            if (culls || skipTestInner.HasValue)
            {
                System.Drawing.Rectangle bounds = tracksPosition
                    ? clipBounds.GetCullTestBounds(renderable, left, top, rotation)
                    : clipBounds.GetCullTestBounds(renderable);
                if (culls && CameraScissorExtensions.IsFullyOutside(bounds, activeClip!.Value, clipBounds.OffscreenCullMarginInPixels))
                {
                    continue;
                }
                if (allInside && skipTestInner.HasValue)
                {
                    System.Drawing.Rectangle inner = skipTestInner.Value;
                    if (renderable.Rotation != 0)
                    {
                        // The cull bounds are the unrotated box; a child turned within its clip is tested
                        // by the box its turned corners cover.
                        bounds = GetRotatedBounds(bounds, renderable.Rotation);
                    }
                    allInside = bounds.Left >= inner.Left && bounds.Top >= inner.Top
                        && bounds.Right <= inner.Right && bounds.Bottom <= inner.Bottom;
                }
            }

            bool drawsSelf = true;
            if (insideBoundsClip && activeClip.HasValue && clipBounds.CanResolveScissorRectangle
                && !IsInsideBoundsClip(
                    tracksPosition
                        ? clipBounds.GetScissorRectangle(renderable, left, top, rotation)
                        : clipBounds.GetScissorRectangle(renderable),
                    activeClip.Value,
                    out drawsSelf))
            {
                continue;
            }

            bool clipsByBounds = CameraScissorExtensions.ClipsByBounds(renderable);
            bool clips = renderable.ClipsChildren && !clipsByBounds;
            // The scissor is emitted first and dropped after the children if none of them crossed it.
            int beginClipIndex = destination.Count;
            bool maySkipScissor = clips && MaySkipScissor(renderable, clipBounds, insideBoundsClip);
            if (clips)
            {
                destination.Add(new DrawCommand(DrawCommandKind.BeginClip, renderable, insideBoundsClip ? activeClip : null));
            }

            if (drawsSelf && !DrawsNothing(renderable))
            {
                destination.Add(new DrawCommand(DrawCommandKind.DrawRenderable, renderable, null, alpha));
            }

            bool childrenInside = true;
            if (Renderer.RenderUsingHierarchy && !renderable.IsRenderTarget)
            {
                ObservableCollection<IRenderableIpso> children = renderable.Children;
                if (children != null && children.Count > 0)
                {
                    // Entering a clipper narrows the active clip for descendants (intersect, mirroring
                    // Renderer.AdjustRenderStates). Without a mapping we can't compute it, so leave it null.
                    System.Drawing.Rectangle? childClip = activeClip;
                    System.Drawing.Rectangle? childSkipTestInner = null;
                    if (renderable.ClipsChildren && clipBounds.CanResolveScissorRectangle)
                    {
                        System.Drawing.Rectangle thisClip = tracksPosition
                            ? clipBounds.GetScissorRectangle(renderable, left, top, rotation)
                            : clipBounds.GetScissorRectangle(renderable);
                        childClip = activeClip.HasValue
                            ? System.Drawing.Rectangle.Intersect(activeClip.Value, thisClip)
                            : thisClip;
                        if (maySkipScissor)
                        {
                            int margin = clipBounds.OffscreenCullMarginInPixels;
                            childSkipTestInner = System.Drawing.Rectangle.FromLTRB(
                                thisClip.Left + margin, thisClip.Top + margin, thisClip.Right - margin, thisClip.Bottom - margin);
                        }
                    }
                    childrenInside = AppendRenderables(children, clipBounds, childClip, ChildrenInsideBoundsClip(renderable, insideBoundsClip),
                        tracksPosition ? renderable : null, left, top, rotation, destination, childSkipTestInner,
                        ContainerAlpha.ForChildren(renderable, alpha));
                }
            }

            if (clips)
            {
                if (maySkipScissor && childrenInside)
                {
                    destination.RemoveAt(beginClipIndex);
                }
                else
                {
                    destination.Add(new DrawCommand(DrawCommandKind.EndClip, renderable));
                }
            }
        }
        return allInside;
    }
}
