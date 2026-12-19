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
    private static Func<ShaderSource, SKRuntimeEffect?>? _installedResolver;
    private static Func<ShaderSource, SKRuntimeEffect?>? _resolverBeforeInstall;

    /// <summary>
    /// Makes every Skia GumService install ShadowDusk at the start of Initialize and remove it on Uninitialize. Then
    /// <c>SourceShaderFile</c> can point at an <c>.fx</c> or <c>.slang</c> file. A shader ShadowDusk does not read,
    /// including SkSL, keeps loading through whatever resolver was registered before it.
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
    internal static Func<ShaderSource, SKRuntimeEffect?>? InstalledResolver => _installedResolver;

    // Wraps the current resolver unless ShadowDusk's is already the current one, so a second Initialize never wraps
    // ShadowDusk in itself. Internal so tests can install it in a process without the module initializer.
    internal static void Install()
    {
        lock (Gate)
        {
            if (_installedResolver != null && CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver == _installedResolver)
            {
                return;
            }
            _resolverBeforeInstall = CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver;
            _installedResolver = CreateResolver(_resolverBeforeInstall);
            CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = _installedResolver;
        }
    }

    // Puts back the resolver ShadowDusk wrapped (SkiaGum's SkSL loader by default), unless something replaced
    // ShadowDusk's since.
    private static void Uninstall()
    {
        lock (Gate)
        {
            if (_installedResolver != null && CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver == _installedResolver)
            {
                CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver = _resolverBeforeInstall;
            }
            _installedResolver = null;
            _resolverBeforeInstall = null;
        }
    }

    private static Func<ShaderSource, SKRuntimeEffect?> CreateResolver(Func<ShaderSource, SKRuntimeEffect?>? previousResolver)
    {
        // ShadowDusk goes first and decides from the content whether it reads the shader. SkiaGum's default
        // resolver throws for anything it does not recognize, so it can only run after ShadowDusk declines.
        // A source that cannot be read cannot be decided about either, so the previous resolver gets it.
        return source =>
        {
            try
            {
                return ShadowDuskEffectLoader.TryLoad(source) ?? previousResolver?.Invoke(source);
            }
            catch (System.IO.IOException) when (previousResolver != null)
            {
                return previousResolver(source);
            }
        };
    }
}
