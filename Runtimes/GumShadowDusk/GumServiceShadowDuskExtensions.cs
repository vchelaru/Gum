using System;
using Microsoft.Xna.Framework.Graphics;
using ShadowDusk.Core;
using Gum.Wireframe;
using RenderingLibrary;

namespace Gum;

/// <summary>
/// Adds <c>.fx</c>, <c>.slang</c> and <c>.sksl</c> shader loading to a render-target container's
/// <c>SourceShaderFile</c>. Referencing the package sets it up: the package adds a module initializer to the game
/// project that calls <see cref="Register"/>.
/// </summary>
public static class GumServiceShadowDuskExtensions
{
    private static readonly object Gate = new object();
    private static bool _registered;
    private static Func<ShaderSource, object?>? _installedResolver;
    private static Func<ShaderSource, object?>? _resolverBeforeInstall;

    /// <summary>
    /// Makes every GumService install ShadowDusk when its graphics device is ready and remove it on the last
    /// Uninitialize. Then <c>SourceShaderFile</c> can point at an <c>.fx</c>, <c>.slang</c> or <c>.sksl</c> file, which
    /// ShadowDusk compiles at runtime into an <see cref="Effect"/> for the graphics backend the device uses. A shader
    /// ShadowDusk does not read keeps loading through whatever resolver was registered before it.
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

    private static void OnGraphicsDeviceReady(IGumService service)
    {
        if (service is GumService gumService)
        {
            Install(gumService);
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

    // Wraps the current resolver unless ShadowDusk's is already the current one, so a second service never wraps
    // ShadowDusk in itself. Internal so the integration tests can install it in a process without the module initializer.
    internal static void Install(GumService gumService)
    {
        lock (Gate)
        {
            if (_installedResolver != null && CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver == _installedResolver)
            {
                return;
            }
            _resolverBeforeInstall = CustomSetPropertyOnRenderable.RenderTargetEffectSourceResolver;
            _installedResolver = CreateResolver(gumService, _resolverBeforeInstall);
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

    private static Func<ShaderSource, object?> CreateResolver(GumService gumService, Func<ShaderSource, object?>? previousResolver)
    {
        PlatformTarget? target = null;
        CapabilityProfile? profile = null;

        // ShadowDusk goes first and decides from the content whether it reads the shader; an input it does not
        // read (for example a .glsl file) falls through to the resolver registered before it.
        return source =>
        {
            // ShadowDusk cannot decide about bytes it cannot read; the previous resolver gets the source.
            string text;
            try
            {
                text = source.ReadAllText();
            }
            catch (System.IO.IOException) when (previousResolver != null)
            {
                return previousResolver(source);
            }

            if (!ShadowDuskEffectLoader.CanLoad(text, source.Name))
            {
                return previousResolver?.Invoke(source);
            }

            GraphicsDevice graphicsDevice = GetGraphicsDevice(gumService);
            if (target == null)
            {
                target = ShadowDuskTargetDetector.Detect(graphicsDevice);
                profile = ShadowDuskTargetDetector.RecommendProfile(graphicsDevice, target.Value);
            }
            return ShadowDuskEffectLoader.TryLoad(graphicsDevice, source.Name, text, target.Value, profile)
                ?? previousResolver?.Invoke(source);
        };
    }

    private static GraphicsDevice GetGraphicsDevice(GumService gumService)
    {
        // Read when a shader loads, not when the resolver is installed.
        return gumService.Renderer.GraphicsDevice
            ?? throw new InvalidOperationException(
                "A shader cannot load before the GumService is initialized, because its Effect needs the GraphicsDevice. Call GumService.Initialize first.");
    }
}
