using System;
using RaylibGum.Renderables;
using KernSmith;
using KernSmith.Gum;
using RenderingLibrary;

namespace Gum;

/// <summary>
/// KernSmith in-memory font generation for a raylib Gum game. Referencing the package sets it up: the package adds a
/// module initializer to the game project that calls <see cref="Register"/>, and every Initialize then installs a
/// <see cref="KernSmithRaylibFontCreator"/> with the default backend (FreeType, or StbTrueType in the browser) unless a
/// font creator is already installed.
/// </summary>
public static partial class GumServiceKernSmithExtensions
{
    // Undoes Register and forgets the font growth to put back, so a test process without the module initializer leaves no handlers behind.
    internal static void UnregisterForTests()
    {
        lock (Gate)
        {
            GumServiceEvents.Remove((Action<IGumService>)OnGraphicsDeviceReady);
            GumServiceEvents.Remove((Action<IGumService, bool>)OnUninitializing);
            _registered = false;
            _fontGrowthBeforeFallbackFonts = null;
        }
    }

    private static void OnGraphicsDeviceReady(IGumService service)
    {
        if (service is GumService && CustomSetPropertyOnRenderable.InMemoryFontCreator == null)
        {
            _automaticCreator = new KernSmithRaylibFontCreator(GumFontGenerator.SelectBackend());
            Install(_automaticCreator);
        }
    }

    private static void ThrowIfNotInitialized(GumService gumService, string caller)
    {
        ArgumentNullException.ThrowIfNull(gumService);
        if (!gumService.IsInitialized)
        {
            throw new InvalidOperationException($"{caller} was called before the GumService was initialized. Call Initialize first.");
        }
    }

    /// <summary>
    /// Replaces the font creator the package installed with one that rasterizes through <paramref name="backend"/>.
    /// Only needed to choose a backend other than the default (FreeType, or StbTrueType in the browser). Call after
    /// <c>Initialize</c>.
    /// </summary>
    /// <param name="gumService">The service to set the backend for.</param>
    /// <param name="backend">The rasterizer backend; a backend other than FreeType or StbTrueType needs its
    /// <c>KernSmith.Rasterizers.*</c> package. Null keeps the creator the package installed, or installs one on the
    /// default backend when there is none.</param>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    public static T UseKernSmith<T>(this T gumService, RasterizerBackend? backend = null) where T : GumService
    {
        if (gumService == null)
        {
            throw new ArgumentNullException(nameof(gumService));
        }

        if (backend == null && _automaticCreator != null && CustomSetPropertyOnRenderable.InMemoryFontCreator == _automaticCreator)
        {
            return gumService;
        }
        Install(new KernSmithRaylibFontCreator(backend ?? GumFontGenerator.SelectBackend()));
        return gumService;
    }
}
