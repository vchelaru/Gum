using System;
using Gum.Renderables;

namespace Gum;

/// <summary>
/// Enables the shape runtimes (<c>CircleRuntime</c>, <c>RoundedRectangleRuntime</c>, <c>ArcRuntime</c>,
/// <c>SvgRuntime</c> and so on) of this add-on package.
/// </summary>
public static class GumServiceShapesExtensions
{
    private static readonly object Gate = new object();
    private static bool _registered;

    /// <summary>
    /// Makes every GumService register the shape runtime types at the start of Initialize, initialize the shape renderer
    /// once its graphics device is ready, and release it on the last Uninitialize, so the game needs no
    /// <see cref="UseShapes{T}"/> call. Called by the module initializer this package adds to the game project; safe to
    /// call more than once.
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
        Console.Error.WriteLine("[Gum.Shapes] Register()");
        GumServiceEvents.AddInitializing(GumAddOnOrder.Shapes, _ =>
        {
            Console.Error.WriteLine("[Gum.Shapes] Initializing: RegisterRuntimeTypes");
            Gum.GueDeriving.AposShapeRuntime.RegisterRuntimeTypes();
        });
        GumServiceEvents.AddGraphicsDeviceReady(GumAddOnOrder.Shapes, service =>
        {
            if (service is GumService gumService && !ShapeRenderer.Self.IsInitialized)
            {
                Console.Error.WriteLine("[Gum.Shapes] GraphicsDeviceReady: ShapeRenderer.InitializeFor(device)");
                // GraphicsDeviceReady is raised only once the device exists.
                ShapeRenderer.Self.InitializeFor(gumService.Renderer.GraphicsDevice!);
            }
        });
        GumServiceEvents.AddUninitializing(GumAddOnOrder.Shapes, (_, isLastService) =>
        {
            if (isLastService)
            {
                Console.Error.WriteLine("[Gum.Shapes] Uninitializing: UninitializeRuntimeTypes");
                Gum.GueDeriving.AposShapeRuntime.UninitializeRuntimeTypes();
            }
        });
    }

    /// <summary>
    /// Initializes the shape renderer on this service's graphics device. Call once, after
    /// <c>Initialize</c>. Calling it again, or after <see cref="ShapeRenderer.Initialize()"/>, does nothing.
    /// Replaces <c>ShapeRenderer.Self.Initialize()</c>.
    /// </summary>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    /// <exception cref="InvalidOperationException">The service has not been initialized, so it has no graphics device.</exception>
    public static T UseShapes<T>(this T gumService) where T : GumService
    {
        if (gumService == null)
        {
            throw new ArgumentNullException(nameof(gumService));
        }

        if (!gumService.IsInitialized)
        {
            throw new InvalidOperationException(
                "UseShapes was called before the GumService was initialized, so it has no graphics device. Call Initialize first.");
        }

        if (!ShapeRenderer.Self.IsInitialized)
        {
            ShapeRenderer.Self.InitializeFor(gumService.Renderer.GraphicsDevice);
        }

        return gumService;
    }
}
