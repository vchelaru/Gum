#if XNALIKE
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;

namespace Gum.GueDeriving;

/// <summary>
/// A slot renderable that runs its owning runtime's <see cref="GraphicalUiElement.PreRender()"/> when the
/// renderer's PreRender walk reaches it. The renderer adds the renderable to the layer, not the runtime,
/// so without an owner the runtime never resolves its stroke width and units onto its slots. Shape
/// runtimes set the owner whenever a renderable becomes their contained object, which covers
/// construction and <see cref="GraphicalUiElement.Clone"/> alike. Internal so it stays
/// off the public API.
/// </summary>
internal interface IPreRenderOwnedRenderable
{
    GraphicalUiElement? PreRenderOwner { get; set; }
}

internal static class PreRenderOwnership
{
    /// <summary>
    /// Called from a shape runtime's <c>OnContainedObjectSet</c> so its contained slot runs its PreRender.
    /// </summary>
    public static void Assign(IRenderable? containedObject, GraphicalUiElement owner)
    {
        if (containedObject is IPreRenderOwnedRenderable owned)
        {
            owned.PreRenderOwner = owner;
        }
    }

    /// <summary>
    /// Runs the owner's PreRender from its slot's own. A replaced slot keeps its owner, so this checks that
    /// <paramref name="renderable"/> is still the contained one.
    /// </summary>
    public static void PreRenderOwnerOf(IPreRenderOwnedRenderable renderable, ISystemManagers? drawingManagers)
    {
        GraphicalUiElement? owner = renderable.PreRenderOwner;
        if (owner != null && ReferenceEquals(owner.RenderableComponent, renderable))
        {
            owner.PreRender(drawingManagers);
        }
    }
}
#endif
