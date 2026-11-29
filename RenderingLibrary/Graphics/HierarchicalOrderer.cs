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
public sealed class HierarchicalOrderer : IRenderableOrderer
{
    /// <summary>Shared stateless instance.</summary>
    public static readonly HierarchicalOrderer Instance = new HierarchicalOrderer();

    /// <summary>
    /// True for a plain container: a bare <see cref="InvisibleRenderable"/> (or a
    /// <c>GraphicalUiElement</c> wrapping one) that is not a render target, does not clip, and has
    /// default alpha, blend and color operation. It draws nothing, so the orderers leave it out of
    /// the draw list and walk only its children; submitting it would only cost a render-state check
    /// and a batch-key check per container. A derived renderable may draw, so it is never skipped.
    /// Also true for a renderable (or an element wrapping one) whose <c>IRenderable.RendersNothing</c>
    /// is true this frame, such as a fully transparent shape.
    /// </summary>
    internal static bool DrawsNothing(IRenderableIpso renderable)
    {
        if (renderable.IsRenderTarget || renderable.ClipsChildren)
        {
            return false;
        }

        object? contained = renderable;
        if (renderable is Gum.Wireframe.GraphicalUiElement element)
        {
            if (!RendersOnlyItsContainedObject(element))
            {
                return false;
            }
            contained = element.RenderableComponent;
        }

#if NET8_0_OR_GREATER
        if (contained is IRenderable drawn && drawn.RendersNothing)
        {
            return true;
        }
#endif

        if (renderable.Alpha != 255 || renderable.ColorOperation != ColorOperation.Modulate)
        {
            return false;
        }
        if (contained == null || contained.GetType() != typeof(InvisibleRenderable))
        {
            return false;
        }

        Gum.BlendState? blend = ((IRenderable)renderable).BlendState;
        return blend == null || blend == Renderer.NormalBlendState;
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
    public void BuildDrawList(Layer layer, List<DrawCommand> destination, Camera? camera = null)
    {
        destination.Clear();

        ClipBoundsSource clipBounds = camera != null
            ? new ClipBoundsSource(camera, layer)
            : default;

        AppendRenderables(layer.Renderables, clipBounds, null, destination);
    }

    /// <inheritdoc/>
    public void BuildDrawList(
        IList<IRenderableIpso> roots,
        List<DrawCommand> destination,
        ClipBoundsSource clipBounds = default)
    {
        destination.Clear();
        AppendRenderables(roots, clipBounds, null, destination);
    }

    private static void AppendRenderables(
        IList<IRenderableIpso> renderables,
        ClipBoundsSource clipBounds,
        System.Drawing.Rectangle? activeClip,
        List<DrawCommand> destination)
    {
        int count = renderables.Count;
        for (int i = 0; i < count; i++)
        {
            IRenderableIpso renderable = renderables[i];
            if (!renderable.Visible)
            {
                continue;
            }

            // #2998 off-screen cull: when a clip is active, skip this renderable and its whole
            // subtree if its bounds fall entirely outside the clip. Gated on a resolvable mapping
            // (the render path) so the mapping-less order-only unit tests are unaffected.
            if (clipBounds.CanResolveCullTestBounds
                && activeClip.HasValue
                && CameraScissorExtensions.CullOffscreenWhenClipped
                && CameraScissorExtensions.IsFullyOutside(
                    clipBounds.GetCullTestBounds(renderable),
                    activeClip.Value,
                    CameraScissorExtensions.OffscreenCullMarginInPixels))
            {
                continue;
            }

            bool clips = renderable.ClipsChildren;
            if (clips)
            {
                destination.Add(new DrawCommand(DrawCommandKind.BeginClip, renderable));
            }

            if (!DrawsNothing(renderable))
            {
                destination.Add(new DrawCommand(DrawCommandKind.DrawRenderable, renderable));
            }

            if (Renderer.RenderUsingHierarchy && !renderable.IsRenderTarget)
            {
                ObservableCollection<IRenderableIpso> children = renderable.Children;
                if (children != null && children.Count > 0)
                {
                    // Entering a clipper narrows the active clip for descendants (intersect, mirroring
                    // Renderer.AdjustRenderStates). Without a mapping we can't compute it, so leave it null.
                    System.Drawing.Rectangle? childClip = activeClip;
                    if (clips && clipBounds.CanResolveScissorRectangle)
                    {
                        System.Drawing.Rectangle thisClip = clipBounds.GetScissorRectangle(renderable);
                        childClip = activeClip.HasValue
                            ? System.Drawing.Rectangle.Intersect(activeClip.Value, thisClip)
                            : thisClip;
                    }
                    AppendRenderables(children, clipBounds, childClip, destination);
                }
            }

            if (clips)
            {
                destination.Add(new DrawCommand(DrawCommandKind.EndClip, renderable));
            }
        }
    }
}
