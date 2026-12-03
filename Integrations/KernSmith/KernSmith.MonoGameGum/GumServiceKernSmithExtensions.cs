using System;
using Gum.Wireframe;
using KernSmith;
using KernSmith.Gum;

namespace Gum;

/// <summary>
/// Enables KernSmith in-memory font generation for a Gum game.
/// </summary>
public static class GumServiceKernSmithExtensions
{
    /// <summary>
    /// Makes Gum rasterize fonts in memory with KernSmith instead of loading pre-generated
    /// <c>.fnt</c> and <c>.png</c> files. Every font packs into one shared atlas, which grows up to 4096x4096
    /// and then adds pages, and turns on <c>TextRuntime.UseAutomaticFontGrowth</c> so text adds the characters
    /// it needs. Call once, after <c>Initialize</c>, because the font textures are created on the service's
    /// graphics device.
    /// </summary>
    /// <param name="gumService">The initialized service whose graphics device creates the font textures.</param>
    /// <param name="backend">
    /// Optional rasterizer backend override. When null, FreeType is used, except on browser-wasm where
    /// StbTrueType is selected (the <c>KernSmith.Rasterizers.StbTrueType</c> package must be referenced).
    /// </param>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    /// <exception cref="InvalidOperationException">The service has not been initialized, so it has no graphics device.</exception>
    public static T UseKernSmith<T>(this T gumService, RasterizerBackend? backend = null) where T : GumService
    {
        Install(new KernSmithFontCreator(GetGraphicsDevice(gumService), backend ?? GumFontGenerator.SelectBackend()));
        return gumService;
    }

    /// <summary>
    /// Makes Gum rasterize fonts in memory with KernSmith, packing every font into
    /// <paramref name="atlas"/> instead of the default atlas (which grows up to 4096x4096, then adds pages).
    /// Call once, after <c>Initialize</c>.
    /// </summary>
    /// <param name="gumService">The initialized service whose graphics device creates the font textures.</param>
    /// <param name="atlas">The atlas every font packs into, such as one from <see cref="IncrementalAtlas.ForRegion"/>.</param>
    /// <param name="atlasTexture">
    /// For a <see cref="IncrementalAtlas.ForRegion"/> atlas, the texture the region is in, which glyphs
    /// are written into. Null when the font creator allocates the pages.
    /// </param>
    /// <param name="backend">Optional rasterizer backend override, as for the other overload.</param>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    /// <exception cref="InvalidOperationException">The service has not been initialized, so it has no graphics device.</exception>
    public static T UseKernSmith<T>(this T gumService, IncrementalAtlas atlas,
        Microsoft.Xna.Framework.Graphics.Texture2D? atlasTexture = null, RasterizerBackend? backend = null) where T : GumService
    {
        Install(new KernSmithFontCreator(GetGraphicsDevice(gumService), atlas, atlasTexture, backend ?? GumFontGenerator.SelectBackend()));
        return gumService;
    }

    private static void Install(KernSmithFontCreator creator)
    {
        global::Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth = true;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
    }

    private static Microsoft.Xna.Framework.Graphics.GraphicsDevice GetGraphicsDevice(GumService gumService)
    {
        if (gumService == null)
        {
            throw new ArgumentNullException(nameof(gumService));
        }

        return (gumService.IsInitialized ? gumService.Renderer.GraphicsDevice : null)
            ?? throw new InvalidOperationException(
                "UseKernSmith was called before the GumService was initialized, so it has no graphics device. Call Initialize first.");
    }
}
