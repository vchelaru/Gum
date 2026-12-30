using System;
using Gum.Wireframe;
using KernSmith;
using KernSmith.Gum;
using RenderingLibrary;

namespace Gum;

/// <summary>
/// KernSmith in-memory font generation for a Gum game. Referencing the package sets it up: the package adds a module
/// initializer to the game project that calls <see cref="Register"/>, and every Initialize then installs a
/// <see cref="KernSmithFontCreator"/> with the default backend (FreeType, or StbTrueType in the browser) unless a font
/// creator is already installed.
/// </summary>
public static partial class GumServiceKernSmithExtensions
{
    private static bool _automaticFontGrowthBeforeInstall;

    private static void OnGraphicsDeviceReady(IGumService service)
    {
        if (service is GumService gumService && CustomSetPropertyOnRenderable.InMemoryFontCreator == null)
        {
            _automaticFontGrowthBeforeInstall = global::Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth;
            _automaticCreator = new KernSmithFontCreator(GetGraphicsDevice(gumService), GumFontGenerator.SelectBackend());
            Install(_automaticCreator);
        }
    }

    static partial void OnAutomaticCreatorRemoved() =>
        global::Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth = _automaticFontGrowthBeforeInstall;

    static partial void OnInstalling() => global::Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth = true;

    private static void ThrowIfNotInitialized(GumService gumService, string caller) => GetGraphicsDevice(gumService, caller);

    /// <summary>
    /// Replaces the font creator the package installed with one that rasterizes through <paramref name="backend"/>.
    /// Only needed to choose a backend other than the default (FreeType, or StbTrueType in the browser). Call after
    /// <c>Initialize</c>, because the font textures are created on the service's graphics device. Every font packs into
    /// one shared atlas, which grows up to 4096x4096 and then adds pages, and <c>TextRuntime.UseAutomaticFontGrowth</c>
    /// is turned on so text adds the characters it needs.
    /// </summary>
    /// <param name="gumService">The initialized service whose graphics device creates the font textures.</param>
    /// <param name="backend">The rasterizer backend; a backend other than FreeType or StbTrueType needs its
    /// <c>KernSmith.Rasterizers.*</c> package. Null keeps the creator the package installed, or installs one on the
    /// default backend when there is none.</param>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    /// <exception cref="InvalidOperationException">The service has not been initialized, so it has no graphics device.</exception>
    public static T UseKernSmith<T>(this T gumService, RasterizerBackend? backend = null) where T : GumService
    {
        Microsoft.Xna.Framework.Graphics.GraphicsDevice graphicsDevice = GetGraphicsDevice(gumService);
        if (backend == null && _automaticCreator != null && CustomSetPropertyOnRenderable.InMemoryFontCreator == _automaticCreator)
        {
            global::Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth = true;
        }
        else
        {
            Install(new KernSmithFontCreator(graphicsDevice, backend ?? GumFontGenerator.SelectBackend()));
        }
        return gumService;
    }

    /// <summary>
    /// Replaces the font creator the package installed with one that packs every font into <paramref name="atlas"/>
    /// instead of the default atlas (which grows up to 4096x4096, then adds pages). Call after <c>Initialize</c>.
    /// </summary>
    /// <param name="gumService">The initialized service whose graphics device creates the font textures.</param>
    /// <param name="atlas">The atlas every font packs into, such as one from <see cref="IncrementalAtlas.ForRegion"/>.</param>
    /// <param name="atlasTexture">
    /// For a <see cref="IncrementalAtlas.ForRegion"/> atlas, the texture the region is in, which glyphs
    /// are written into. Null when the font creator allocates the pages.
    /// </param>
    /// <param name="backend">Optional rasterizer backend; null uses the default (FreeType, or StbTrueType in the browser).</param>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    /// <exception cref="InvalidOperationException">The service has not been initialized, so it has no graphics device.</exception>
    public static T UseKernSmith<T>(this T gumService, IncrementalAtlas atlas,
        Microsoft.Xna.Framework.Graphics.Texture2D? atlasTexture = null, RasterizerBackend? backend = null) where T : GumService
    {
        Install(new KernSmithFontCreator(GetGraphicsDevice(gumService), atlas, atlasTexture, backend ?? GumFontGenerator.SelectBackend()));
        return gumService;
    }

    private static Microsoft.Xna.Framework.Graphics.GraphicsDevice GetGraphicsDevice(GumService gumService,
        [System.Runtime.CompilerServices.CallerMemberName] string caller = "")
    {
        if (gumService == null)
        {
            throw new ArgumentNullException(nameof(gumService));
        }

        return (gumService.IsInitialized ? gumService.Renderer.GraphicsDevice : null)
            ?? throw new InvalidOperationException(
                $"{caller} was called before the GumService was initialized, so it has no graphics device. Call Initialize first.");
    }
}
