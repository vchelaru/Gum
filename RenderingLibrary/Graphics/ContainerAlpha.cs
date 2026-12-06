namespace RenderingLibrary.Graphics;

/// <summary>
/// The alpha a renderable inherits from its Container ancestors. An element draws at its own alpha
/// times the product of the alpha of every Container above it (<see cref="IFadesChildrenRenderable"/>).
/// Other parents pass the product through unchanged. A render-target container fades its children
/// once, when it composites, so they start a fresh product inside it.
/// The orderers compute the value while walking the tree and store it on each
/// <see cref="DrawCommand"/>; the renderer sets <see cref="Current"/> before drawing the command, and
/// each runtime's draw calls multiply their alpha by it.
/// </summary>
public static class ContainerAlpha
{
    /// <summary>
    /// The inherited alpha (0 to 1) of the renderable being drawn now. 1 outside a draw. Read on the
    /// render thread only.
    /// </summary>
    public static float Current { get; set; } = 1;

    /// <summary>
    /// The inherited alpha the children of <paramref name="renderable"/> draw with, given the alpha
    /// <paramref name="renderable"/> itself inherited.
    /// </summary>
    public static float ForChildren(IRenderableIpso renderable, float inherited)
    {
        if (renderable.IsRenderTarget)
        {
            return 1;
        }
        object? contained = renderable is IHasRenderableComponent element ? element.RenderableComponent : renderable;
        if (contained is IFadesChildrenRenderable fades && fades.FadesChildren)
        {
            int alpha = renderable.Alpha;
            if (alpha < 255)
            {
                return inherited * (alpha <= 0 ? 0 : alpha / 255f);
            }
        }
        return inherited;
    }

    /// <summary>
    /// The inherited alpha of a renderable the walk starts at (a layer's renderable, or a render target's
    /// child), from its parent chain up to the first render target.
    /// </summary>
    public static float ForRoot(IRenderableIpso renderable)
    {
        float product = 1;
        IRenderableIpso? parent = renderable.Parent;
        while (parent != null && !parent.IsRenderTarget)
        {
            product = ForChildren(parent, product);
            parent = parent.Parent;
        }
        return product;
    }

    /// <summary>Scales the alpha of a straight (not premultiplied) color by <see cref="Current"/>.</summary>
    public static System.Drawing.Color ApplyTo(System.Drawing.Color color) =>
        Current >= 1 ? color : System.Drawing.Color.FromArgb(Apply(color.A), color.R, color.G, color.B);

    /// <summary>Scales a 0-255 alpha by <see cref="Current"/>.</summary>
    public static int Apply(int alpha)
    {
        float current = Current;
        return current >= 1 ? alpha : (int)((alpha * current) + 0.5f);
    }
}
