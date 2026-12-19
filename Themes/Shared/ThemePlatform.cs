#if RAYLIB
using RaylibGum.Renderables;
using KernSmith.Gum;
#elif SKIA
using SkiaGum.Content.Fonts;
#else
using Gum.Wireframe;
using RenderingLibrary;
using KernSmith;
using KernSmith.Gum;
#endif
using System;

namespace Gum.Themes;

/// <summary>
/// Isolates the per-backend differences a Gum theme needs at <c>Apply</c> time so each theme's
/// body stays platform-agnostic and source-shared across its MonoGame/KNI, raylib, and Skia
/// project variants. This file is the single home for the <c>#if RAYLIB</c> / <c>#if SKIA</c>
/// branches; the theme classes that link it stay free of platform conditionals.
/// </summary>
internal static class ThemePlatform
{
    /// <summary>
    /// Assigns the backend-appropriate KernSmith in-memory font creator so themed controls can
    /// rasterize their fonts (system or embedded) at runtime without shipping <c>.fnt</c> files.
    /// On MonoGame/KNI the graphics device is resolved from the active Gum renderer, so this must
    /// be called after Gum has been initialized (<c>GumService.Initialize</c>). No-op on Skia:
    /// <c>SystemManagers.Initialize()</c> already routes RichTextKit's font resolution through
    /// <see cref="GumFontMapper"/> (<c>Topten.RichTextKit.FontMapper.Default</c>), so there is no
    /// separate in-memory font creator to wire the way the bitmap-font-atlas backends need (#3671).
    /// </summary>
    /// <remarks>
    /// A KernSmith creator that is already installed (the KernSmith package's own, or one the game made with an atlas or
    /// backend) is kept. Themes reference KernSmith with PrivateAssets="buildTransitive", so a game that only references a
    /// theme gets KernSmith from this call, not from the package setting itself up.
    /// </remarks>
    public static void WireInMemoryFontCreator()
    {
#if RAYLIB
        if (CustomSetPropertyOnRenderable.InMemoryFontCreator is not KernSmithRaylibFontCreator)
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator(GumFontGenerator.SelectBackend());
        }
#elif SKIA
        // No-op -- see summary above.
#else
        GumService service = global::RenderingLibrary.IGumService.Default as GumService
            ?? throw new InvalidOperationException(
                "Gum must be initialized (GumService.Initialize) before applying a theme.");
        if (CustomSetPropertyOnRenderable.InMemoryFontCreator is not KernSmithFontCreator)
        {
            global::Gum.GueDeriving.TextRuntime.UseAutomaticFontGrowth = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(
                service.Renderer.GraphicsDevice!, GumFontGenerator.SelectBackend());
        }
#endif
    }

    /// <summary>
    /// Registers an embedded TTF (raw bytes) under a family/style so a theme's bundled fonts
    /// resolve without the consumer copying font files. On XNA-like/raylib this forwards to the
    /// backend's KernSmith creator (both expose the same static <c>RegisterFont</c> surface; this
    /// only hides the type name). On Skia it forwards to <see cref="GumFontMapper.RegisterFont"/>,
    /// which resolves the same family+style vocabulary directly against SkiaSharp's native TTF
    /// loading -- no atlas baking needed (#3671).
    /// </summary>
    public static void RegisterFont(string familyName, byte[] fontData, string? style = null)
    {
#if RAYLIB
        KernSmithRaylibFontCreator.RegisterFont(familyName, fontData, style);
#elif SKIA
        GumFontMapper.RegisterFont(familyName, fontData, style);
#else
        KernSmithFontCreator.RegisterFont(familyName, fontData, style);
#endif
    }
}
