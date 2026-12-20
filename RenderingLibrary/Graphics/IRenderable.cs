using BlendState = Gum.BlendState;

namespace RenderingLibrary.Graphics;

public interface IRenderable
{
    BlendState? BlendState { get; }

    bool Wrap { get; }

    void Render(ISystemManagers managers);

    /// <summary>
    /// Perform logic which needs to occur before a SpriteBatch has been started
    /// </summary>
    void PreRender();

    /// <summary>
    /// Called by a renderer in place of <see cref="PreRender()"/>, passing the managers of the
    /// renderer doing the drawing. Calls <see cref="PreRender()"/> by default.
    /// </summary>
    void PreRender(ISystemManagers managers) => PreRender();

#if NET8_0_OR_GREATER
    public string BatchKey => string.Empty;

    /// <summary>
    /// True when <see cref="Render"/> would draw nothing this frame (for example a shape with a
    /// fully transparent color and no stroke). The orderers then leave it out of the draw list and
    /// walk only its children. Read after <see cref="PreRender()"/>. Default false.
    /// </summary>
    public bool RendersNothing => false;

    /// <summary>
    /// When true, <c>Sprite.Render</c> and <c>BitmapFont.DrawTextLines</c> pass this renderable's
    /// <c>Color</c> to the draw call as set, even on a premultiplied pipeline (where they would
    /// otherwise scale the RGB by the alpha). For a renderable that begins its own batch with its
    /// own effect and reads the vertex color's alpha as something other than opacity. Default false.
    /// </summary>
    public bool SkipColorPremultiply => false;

    /// <summary>
    /// Finer-grained grouping hint read only by <c>BatchKeyGroupedOrderer</c> (e.g. a
    /// Texture2D reference) — unlike <see cref="BatchKey"/>, <c>BatchOrchestrator</c> never
    /// reads this, so it carries no flush cost. Null means "no finer grouping than BatchKey."
    /// The orderer buckets entries in dictionaries by this key, so a key type that overrides
    /// <c>Equals</c> must also override <c>GetHashCode</c>.
    /// </summary>
    public object? BatchSortKey => null;

    public void StartBatch(ISystemManagers systemManagers) { }
    public void EndBatch(ISystemManagers systemManagers) { }
#else
    string BatchKey { get; }

    object? BatchSortKey { get; }

    void StartBatch(ISystemManagers systemManagers);
    void EndBatch(ISystemManagers systemManagers);
#endif
}
