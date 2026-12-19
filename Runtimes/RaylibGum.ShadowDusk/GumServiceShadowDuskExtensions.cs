using System;
using RaylibGum.Renderables;
using RenderingLibrary;

namespace Gum;

/// <summary>
/// Adds <c>.fx</c> and <c>.slang</c> shader loading to a render-target container's <c>SourceShaderFile</c>. Referencing the
/// package sets it up: the package adds a module initializer to the game project that calls <see cref="Register"/>.
/// </summary>
public static class GumServiceShadowDuskExtensions
{
    private static readonly object Gate = new object();
    private static bool _registered;
    private static Func<ShaderSource, object?>? _installedResolver;
    private static Func<ShaderSource, object?>? _resolverBeforeInstall;

    /// <summary>
    /// Makes every GumService install ShadowDusk during Initialize and remove it on the last Uninitialize. Then
    /// <c>SourceShaderFile</c> can point at an <c>.fx</c> or <c>.slang</c> file, which ShadowDusk converts to a GLSL fragment
    /// shader at runtime. The defaults the shader declares (<c>float Thickness = 1.0;</c>) are registered too, so a container
    /// that does not set a parameter draws with its declared default. A shader ShadowDusk does not read keeps loading
    /// through whatever resolver was registered before it.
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
        GumServiceEvents.AddGraphicsDeviceReady(GumAddOnOrder.ShadowDusk, OnGraphicsDeviceReady);
        GumServiceEvents.AddUninitializing(GumAddOnOrder.ShadowDusk, OnUninitializing);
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

    private static void OnGraphicsDeviceReady(IGumService service)
    {
        if (service is GumService)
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
    public static T UseShadowDusk<T>(this T gumService) where T : GumService => gumService;

    /// <summary>The resolver ShadowDusk installed, or null when it is not installed. For tests.</summary>
    internal static Func<ShaderSource, object?>? InstalledResolver => _installedResolver;

    // Wraps the current resolver unless ShadowDusk's is already the current one, so Install never wraps ShadowDusk in
    // itself. Internal so tests can install it in a process without the module initializer.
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

    // Puts back the resolver ShadowDusk wrapped, unless something replaced ShadowDusk's since.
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

    private static Func<ShaderSource, object?> CreateResolver(Func<ShaderSource, object?>? previousResolver)
    {
        ShadowDuskShaderLoader loader = new ShadowDuskShaderLoader();

        // ShadowDusk goes first and decides from the content whether it reads the shader; an input it does not
        // read falls through to the resolver registered before it. A Shader is a struct, so the loader's result is
        // boxed into the resolver's object? return.
        return source =>
        {
            Raylib_cs.Shader? shader;
            try
            {
                shader = loader.TryLoad(source);
            }
            catch (System.IO.IOException) when (previousResolver != null)
            {
                return previousResolver(source);
            }

            return shader.HasValue ? (object)shader.Value : previousResolver?.Invoke(source);
        };
    }
}
