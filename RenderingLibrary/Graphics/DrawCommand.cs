namespace RenderingLibrary.Graphics;

/// <summary>
/// The kind of operation a <see cref="DrawCommand"/> instructs the renderer to perform.
/// </summary>
public enum DrawCommandKind
{
    /// <summary>Render the <see cref="DrawCommand.Target"/> renderable.</summary>
    DrawRenderable,
    /// <summary>Enter the scissor / clip scope established by <see cref="DrawCommand.Target"/>.</summary>
    BeginClip,
    /// <summary>Exit the scissor / clip scope established by <see cref="DrawCommand.Target"/>.</summary>
    EndClip,
}

/// <summary>
/// One entry in the flat command list produced by
/// <see cref="IRenderableOrderer.BuildDrawList(Layer, System.Collections.Generic.List{DrawCommand}, Camera?)"/>
/// (or its subtree-rooted overload) and consumed by <c>Renderer.Submit</c>. Splits the main-pass
/// render path into a build phase (tree walk produces the list) and a submit phase (renderer
/// iterates the list).
/// </summary>
public readonly struct DrawCommand
{
    /// <summary>Initializes a new draw command.</summary>
    public DrawCommand(DrawCommandKind kind, IRenderableIpso target)
        : this(kind, target, null)
    {
    }

    /// <summary>Initializes a new draw command whose clip is bounded by an enclosing ClipMode.Bounds clip.</summary>
    public DrawCommand(DrawCommandKind kind, IRenderableIpso target, System.Drawing.Rectangle? enclosingBoundsClip)
        : this(kind, target, enclosingBoundsClip, 1)
    {
    }

    /// <summary>Initializes a new draw command that draws at <paramref name="inheritedAlpha"/> times its own alpha.</summary>
    public DrawCommand(DrawCommandKind kind, IRenderableIpso target, System.Drawing.Rectangle? enclosingBoundsClip, float inheritedAlpha)
    {
        Kind = kind;
        Target = target;
        EnclosingBoundsClip = enclosingBoundsClip;
        InheritedAlpha = inheritedAlpha;
    }

    /// <summary>The kind of operation to perform.</summary>
    public DrawCommandKind Kind { get; }

    /// <summary>The renderable this command targets.</summary>
    public IRenderableIpso Target { get; }

    /// <summary>
    /// For a <see cref="DrawCommandKind.BeginClip"/> inside a ClipMode.Bounds clip, that clip's rectangle in
    /// scissor space. A Bounds clip sets no scissor, so the renderer intersects the new scissor with it to
    /// keep the nested clip inside the Bounds container. Null otherwise.
    /// </summary>
    public System.Drawing.Rectangle? EnclosingBoundsClip { get; }

    /// <summary>
    /// For a <see cref="DrawCommandKind.DrawRenderable"/>, the product (0 to 1) of the alpha of the Container
    /// ancestors of <see cref="Target"/>, computed by <see cref="ContainerAlpha.ForChildren"/>. 1 otherwise.
    /// </summary>
    public float InheritedAlpha { get; }
}
