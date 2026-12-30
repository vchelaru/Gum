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
public static class GumServiceKernSmithExtensions
{
    private static readonly object Gate = new object();
    private static bool _registered;
    private static KernSmithFontCreator? _automaticCreator;
    private static bool _automaticFontGrowthBeforeInstall;

    /// <summary>
    /// Makes every GumService install a default KernSmith font creator once its graphics device is ready, unless a font
    /// creator is already installed, and remove it on the last Uninitialize.
    /// </summary>
    /// <remarks>
    /// Called by the module initializer the package compiles into the game project; game code does not call it.
    /// Calling it again does nothing.
    /// </remarks>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public static void Register()
    {
        lock (Gate)
        {
            if (_registered)
            {
                return;
            }
            _registered = true;
        }
        GumServiceEvents.AddGraphicsDeviceReady(GumAddOnOrder.KernSmith, OnGraphicsDeviceReady);
        GumServiceEvents.AddUninitializing(GumAddOnOrder.KernSmith, OnUninitializing);
    }

    /// <summary>The creator the package installed, or null when it has not installed one. For tests.</summary>
    internal static KernSmithFontCreator? AutomaticCreator => _automaticCreator;

    private static void OnGraphicsDeviceReady(IGumService service)
    {
        if (service is GumService gumService && CustomSetPropertyOnRenderable.InMemoryFontCreator == null)
        {
            _automaticFontGrowthBeforeInstall = global::Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth;
            _automaticCreator = new KernSmithFontCreator(GetGraphicsDevice(gumService), GumFontGenerator.SelectBackend());
            Install(_automaticCreator);
        }
    }

    // A creator the game installed itself (UseKernSmith with options) stays, as it did before the package set itself up,
    // but its fallback fonts are for this run only.
    private static void OnUninitializing(IGumService service, bool isLastService)
    {
        if (isLastService && CustomSetPropertyOnRenderable.InMemoryFontCreator is KernSmithFontCreator creator)
        {
            creator.SetFallbackFonts(Array.Empty<string>());
        }
        if (isLastService && _automaticCreator != null)
        {
            if (CustomSetPropertyOnRenderable.InMemoryFontCreator == _automaticCreator)
            {
                CustomSetPropertyOnRenderable.InMemoryFontCreator = null;
                global::Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth = _automaticFontGrowthBeforeInstall;
            }
            _automaticCreator = null;
        }
    }

    /// <summary>Does nothing. Referencing the package sets KernSmith up with the default backend.</summary>
    /// <param name="gumService">Unused.</param>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    // Obsoleted 2026-12-18. Keep until at least 2027-06-18.
    [Obsolete("Referencing the KernSmith package sets it up, so this call does nothing; delete it. To choose a rasterizer " +
        "backend or an atlas, call the UseKernSmith overload that takes one. Obsoleted December 2026, removed no earlier than June 2027.")]
    public static T UseKernSmith<T>(this T gumService) where T : GumService => gumService;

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

    /// <summary>
    /// Sets the fonts that draw the letters a text's own <c>Font</c> does not have, such as Japanese names in a Latin
    /// font. The list is for all texts, and each letter comes from the first font in it that has the letter. Call after
    /// <c>Initialize</c>, and after assigning a font creator of your own; a later <c>UseKernSmith</c> keeps the list.
    /// The last <c>Uninitialize</c> clears it.
    /// Texts that already show '?' for a letter the list has are updated. <c>TextRuntime.UseAutomaticFontGrowth</c> is
    /// turned on.
    /// </summary>
    /// <param name="gumService">The initialized service.</param>
    /// <param name="fonts">Family names or font files, as <c>TextRuntime.Font</c> takes, in the order to try them. They
    /// replace the fonts of an earlier call, and none clears the list. Letters already added to a font stay as they are.</param>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    /// <exception cref="InvalidOperationException">The service has not been initialized, or the font creator the game
    /// assigned is not a <see cref="KernSmithFontCreator"/>.</exception>
    /// <exception cref="FontParsingException">A family is neither registered nor installed.</exception>
    public static T UseFallbackFonts<T>(this T gumService, params string[] fonts) where T : GumService
    {
        GetGraphicsDevice(gumService);
        if (CustomSetPropertyOnRenderable.InMemoryFontCreator == null)
        {
            gumService.UseKernSmith(backend: null);
        }
        if (CustomSetPropertyOnRenderable.InMemoryFontCreator is not KernSmithFontCreator creator)
        {
            throw new InvalidOperationException(
                $"UseFallbackFonts needs a KernSmithFontCreator, but the font creator is a {CustomSetPropertyOnRenderable.InMemoryFontCreator!.GetType().Name}.");
        }

        creator.SetFallbackFonts(fonts);
        global::Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth = true;
        global::Gum.GueDeriving.TextRuntime.RetryMissingCharacters();
        return gumService;
    }

    private static void Install(KernSmithFontCreator creator)
    {
        if (CustomSetPropertyOnRenderable.InMemoryFontCreator is KernSmithFontCreator previous)
        {
            creator.SetFallbackFonts(previous.FallbackFonts);
        }
        global::Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth = true;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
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
