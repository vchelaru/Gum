using System;
using RenderingLibrary;
using SkiaGum;
using SkiaSharp;

namespace Gum;

/// <summary>
/// Adds <c>.fx</c> and <c>.slang</c> shader loading to a SkiaGum render-target container's <c>SourceShaderFile</c>.
/// Referencing the package sets it up: the package adds a module initializer to the game project that calls
/// <see cref="Register"/>.
/// </summary>
public static class GumServiceShadowDuskExtensions
{
    private static readonly object Gate = new object();
    private static bool _registered;
    private static Func<ShaderSource, Func<ShaderSource, SKRuntimeEffect?>?, SKRuntimeEffect?>? _installedResolver;

    /// <summary>
    /// Makes every Skia GumService install ShadowDusk at the start of Initialize and remove it on Uninitialize. Then
    /// <c>SourceShaderFile</c> can point at an <c>.fx</c> or <c>.slang</c> file. A shader ShadowDusk does not read,
    /// including SkSL, keeps loading through the game's own resolver, whether it was assigned before or after Initialize.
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
        // SKRuntimeEffect compiles on the CPU, so ShadowDusk needs no device and can install as Initialize starts.
        GumServiceEvents.AddInitializing(GumAddOnOrder.ShadowDusk, OnInitializing);
        GumServiceEvents.AddUninitializing(GumAddOnOrder.ShadowDusk, OnUninitializing);
    }

    // Undoes Register, so a test process without the module initializer leaves no handlers behind.
    internal static void UnregisterForTests()
    {
        lock (Gate)
        {
            GumServiceEvents.Remove((Action<IGumService>)OnInitializing);
            GumServiceEvents.Remove((Action<IGumService, bool>)OnUninitializing);
            _registered = false;
        }
    }

    private static void OnInitializing(IGumService service)
    {
        if (service is GumServiceSkiaBase)
        {
            Install();
        }
    }

    private static void OnUninitializing(IGumService service, bool isLastService)
    {
        if (isLastService)
        {
            Uninstall();
        }
    }

    /// <summary>Does nothing. Referencing the package sets ShadowDusk up.</summary>
    /// <param name="gumService">Unused.</param>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    // Obsoleted 2026-12-18. Keep until at least 2027-06-18.
    [Obsolete("Referencing the ShadowDusk package sets it up, so this call does nothing; delete it. " +
        "Obsoleted December 2026, removed no earlier than June 2027.")]
    public static T UseShadowDusk<T>(this T gumService) where T : GumServiceSkiaBase => gumService;

    /// <summary>The resolver ShadowDusk installed, or null when it is not installed. For tests.</summary>
    internal static Func<ShaderSource, Func<ShaderSource, SKRuntimeEffect?>?, SKRuntimeEffect?>? InstalledResolver => _installedResolver;

    // ShadowDusk sits in its own resolver slot, consulted before the game's resolver, so the game can assign its resolver
    // before or after Initialize. A second service shares the installed resolver. Internal so tests can install it in a
    // process without the module initializer.
    internal static void Install()
    {
        lock (Gate)
        {
            if (_installedResolver != null && CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver == _installedResolver)
            {
                return;
            }
            _installedResolver = CreateResolver();
            CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver = _installedResolver;
        }
    }

    // Removes ShadowDusk's resolver and leaves the game's. Internal so tests that call Install can undo it.
    internal static void Uninstall()
    {
        lock (Gate)
        {
            if (_installedResolver != null && CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver == _installedResolver)
            {
                CustomSetPropertyOnRenderable.RenderTargetEffectAddOnResolver = null;
            }
            _installedResolver = null;
        }
    }

    private static Func<ShaderSource, Func<ShaderSource, SKRuntimeEffect?>?, SKRuntimeEffect?> CreateResolver()
    {
        // ShadowDusk goes first and decides from the content whether it reads the shader. SkiaGum's default
        // resolver throws for anything it does not recognize, so it can only run after ShadowDusk declines.
        // A source that cannot be read cannot be decided about either, so the game's resolver gets it.
        return (source, gameResolver) =>
        {
            try
            {
                return ShadowDuskEffectLoader.TryLoad(source) ?? gameResolver?.Invoke(source);
            }
            catch (System.IO.IOException) when (gameResolver != null)
            {
                return gameResolver(source);
            }
        };
    }
}
