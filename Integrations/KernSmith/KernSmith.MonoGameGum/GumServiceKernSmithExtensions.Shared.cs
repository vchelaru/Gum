using System;
using KernSmith;
using KernSmith.Gum;
using RenderingLibrary;
#if RAYLIB
using RaylibGum.Renderables;
using PlatformFontCreator = KernSmith.Gum.KernSmithRaylibFontCreator;
#else
using Gum.Wireframe;
using PlatformFontCreator = KernSmith.Gum.KernSmithFontCreator;
#endif

namespace Gum;

// The part that is the same on every platform. KernSmith.KniGum, KernSmith.FnaGum and KernSmith.RaylibGum link this file.
public static partial class GumServiceKernSmithExtensions
{
    private static readonly object Gate = new object();
    private static bool _registered;
    private static PlatformFontCreator? _automaticCreator;

    // What the first UseFallbackFonts replaced, for the last Uninitialize.
    private static bool? _fontGrowthBeforeFallbackFonts;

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
    internal static PlatformFontCreator? AutomaticCreator => _automaticCreator;

    // A creator the game installed itself (UseKernSmith with a backend or an atlas) stays, as it did before the package set itself up,
    // but its fallback fonts are for this run only.
    private static void OnUninitializing(IGumService service, bool isLastService)
    {
        if (isLastService && CustomSetPropertyOnRenderable.InMemoryFontCreator is PlatformFontCreator creator)
        {
            creator.SetFallbackFonts(Array.Empty<string>());
        }
        if (isLastService && _fontGrowthBeforeFallbackFonts is bool growth)
        {
            global::Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth = growth;
            _fontGrowthBeforeFallbackFonts = null;
        }
        if (isLastService && _automaticCreator != null)
        {
            if (CustomSetPropertyOnRenderable.InMemoryFontCreator == _automaticCreator)
            {
                CustomSetPropertyOnRenderable.InMemoryFontCreator = null;
                OnAutomaticCreatorRemoved();
            }
            _automaticCreator = null;
        }
    }

    // Both are only for a platform whose creator turns font growth on.
    static partial void OnAutomaticCreatorRemoved();

    static partial void OnInstalling();

    /// <summary>Does nothing. Referencing the package sets KernSmith up with the default backend.</summary>
    /// <param name="gumService">Unused.</param>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    // Obsoleted 2026-12-18. Keep until at least 2027-06-18.
    [Obsolete("Referencing the KernSmith package sets it up, so this call does nothing; delete it. To choose a rasterizer " +
        "backend, call the UseKernSmith overload that takes one. Obsoleted December 2026, removed no earlier than June 2027.")]
    public static T UseKernSmith<T>(this T gumService) where T : GumService => gumService;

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
    /// assigned is not a <see cref="PlatformFontCreator"/>.</exception>
    /// <exception cref="FontParsingException">A family is neither registered nor installed.</exception>
    public static T UseFallbackFonts<T>(this T gumService, params string[] fonts) where T : GumService
    {
        ThrowIfNotInitialized(gumService, nameof(UseFallbackFonts));
        if (CustomSetPropertyOnRenderable.InMemoryFontCreator == null)
        {
            gumService.UseKernSmith(backend: null);
        }
        if (CustomSetPropertyOnRenderable.InMemoryFontCreator is not PlatformFontCreator creator)
        {
            throw new InvalidOperationException(
                $"UseFallbackFonts needs a {typeof(PlatformFontCreator).Name}, but the font creator is a {CustomSetPropertyOnRenderable.InMemoryFontCreator!.GetType().Name}.");
        }

        creator.SetFallbackFonts(fonts);
        _fontGrowthBeforeFallbackFonts ??= global::Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth;
        global::Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth = true;
        global::Gum.GueDeriving.TextRuntime.RetryMissingCharacters();
        return gumService;
    }

    private static void Install(PlatformFontCreator creator)
    {
        if (CustomSetPropertyOnRenderable.InMemoryFontCreator is PlatformFontCreator previous)
        {
            creator.SetFallbackFonts(previous.FallbackFonts);
        }
        OnInstalling();
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
    }
}
