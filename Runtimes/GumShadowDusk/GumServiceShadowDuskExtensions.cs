using System;
using Microsoft.Xna.Framework.Graphics;
using ShadowDusk.Core;
using Gum.Wireframe;

namespace Gum;

/// <summary>
/// Adds <c>.fx</c>, <c>.slang</c> and <c>.sksl</c> shader loading to a render-target container's
/// <c>SourceShaderFile</c>.
/// </summary>
public static class GumServiceShadowDuskExtensions
{
    private static readonly object Gate = new object();
    private static bool _registered;
    private static Func<ShaderSource, object?>? _installedResolver;
    private static Func<ShaderSource, object?>? _resolverBeforeInstall;

    /// <summary>
    /// Makes every GumService install ShadowDusk when its graphics device is ready and remove it on the last Uninitialize,
    /// so the game needs no <see cref="UseShadowDusk{T}"/> call. Called by the module initializer this package adds to the
    /// game project; safe to call more than once.
    /// </summary>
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
        // SPIKE: order logging for the autoreg spike.
        Console.Error.WriteLine("[Gum.ShadowDusk] Register()");
        GumServiceEvents.AddGraphicsDeviceReady(GumAddOnOrder.ShadowDusk, service =>
        {
            if (service is GumService gumService)
            {
                Console.Error.WriteLine("[Gum.ShadowDusk] GraphicsDeviceReady: install resolver");
                Install(gumService);
            }
        });
        GumServiceEvents.AddUninitializing(GumAddOnOrder.ShadowDusk, (_, isLastService) =>
        {
            if (isLastService)
            {
                Console.Error.WriteLine("[Gum.ShadowDusk] Uninitializing: restore previous resolver");
                Uninstall();
            }
        });
    }

    /// <summary>
    /// Lets <c>SourceShaderFile</c> point at an <c>.fx</c>, <c>.slang</c> or <c>.sksl</c> file, which ShadowDusk compiles
    /// at runtime into an <see cref="Effect"/> on the service's <see cref="GraphicsDevice"/>, for the graphics
    /// backend that device uses. A shader ShadowDusk does not read keeps loading through whatever resolver
    /// was registered before ShadowDusk. Referencing the package already does this; the call is only needed by a game
    /// that turned the automatic setup off. Calling it again does nothing.
    /// </summary>
    /// <param name="gumService">The service whose graphics device the effects are created on. It does not
    /// need to be initialized yet; the device is read when the first shader loads.</param>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    public static T UseShadowDusk<T>(this T gumService) where T : GumService
    {
        if (gumService == null)
        {
            throw new ArgumentNullException(nameof(gumService));
        }

        Install(gumService);
        return gumService;
    }

    private static void Install(GumService gumService)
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
        // Read when a shader loads, so UseShadowDusk can be called before Initialize.
        return gumService.Renderer.GraphicsDevice
            ?? throw new InvalidOperationException(
                "A shader cannot load before the GumService is initialized, because its Effect needs the GraphicsDevice. Call GumService.Initialize first.");
    }
}
