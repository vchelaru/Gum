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
public static class GumServiceKernSmithExtensions
{
    private static readonly object Gate = new object();
    private static bool _registered;
    private static KernSmithRaylibFontCreator? _automaticCreator;

    /// <summary>
    /// Makes every GumService install a default KernSmith font creator during Initialize, unless a font creator is
    /// already installed, and remove it on the last Uninitialize.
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

    // Undoes Register, so a test process without the module initializer leaves no handlers behind.
    internal static void UnregisterForTests()
    {
        lock (Gate)
        {
            GumServiceEvents.Remove((Action<IGumService>)OnGraphicsDeviceReady);
            GumServiceEvents.Remove((Action<IGumService, bool>)OnUninitializing);
            _registered = false;
        }
    }

    /// <summary>The creator the package installed, or null when it has not installed one. For tests.</summary>
    internal static KernSmithRaylibFontCreator? AutomaticCreator => _automaticCreator;

    private static void OnGraphicsDeviceReady(IGumService service)
    {
        if (service is GumService && CustomSetPropertyOnRenderable.InMemoryFontCreator == null)
        {
            _automaticCreator = new KernSmithRaylibFontCreator(GumFontGenerator.SelectBackend());
            CustomSetPropertyOnRenderable.InMemoryFontCreator = _automaticCreator;
        }
    }

    // A creator the game installed itself (UseKernSmith with a backend) stays, as it did before the package set itself up.
    private static void OnUninitializing(IGumService service, bool isLastService)
    {
        if (isLastService && _automaticCreator != null)
        {
            if (CustomSetPropertyOnRenderable.InMemoryFontCreator == _automaticCreator)
            {
                CustomSetPropertyOnRenderable.InMemoryFontCreator = null;
            }
            _automaticCreator = null;
        }
    }

    /// <summary>Does nothing. Referencing the package sets KernSmith up with the default backend.</summary>
    /// <param name="gumService">Unused.</param>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    // Obsoleted 2026-12-18. Keep until at least 2027-06-18.
    [Obsolete("Referencing the KernSmith package sets it up, so this call does nothing; delete it. To choose a rasterizer " +
        "backend, call the UseKernSmith overload that takes one. Obsoleted December 2026, removed no earlier than June 2027.")]
    public static T UseKernSmith<T>(this T gumService) where T : GumService => gumService;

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
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator(backend ?? GumFontGenerator.SelectBackend());
        return gumService;
    }
}
