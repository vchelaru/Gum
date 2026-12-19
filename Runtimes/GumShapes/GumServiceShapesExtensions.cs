using System;
using Gum.Renderables;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;

namespace Gum;

/// <summary>
/// Enables the shape runtimes (<c>CircleRuntime</c>, <c>RoundedRectangleRuntime</c>, <c>ArcRuntime</c>,
/// <c>SvgRuntime</c> and so on) of this add-on package. Referencing the package sets it up: the package adds a module
/// initializer to the game project that calls <see cref="Register"/>.
/// </summary>
public static class GumServiceShapesExtensions
{
    private static readonly object Gate = new object();
    private static bool _registered;

    /// <summary>
    /// Makes every GumService register the shape runtime types at the start of Initialize, initialize the shape renderer
    /// once its graphics device is ready, and release it on the last Uninitialize.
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
        GumServiceEvents.AddInitializing(GumAddOnOrder.Shapes, OnInitializing);
        GumServiceEvents.AddGraphicsDeviceReady(GumAddOnOrder.Shapes, OnGraphicsDeviceReady);
        GumServiceEvents.AddUninitializing(GumAddOnOrder.Shapes, OnUninitializing);
    }

    private static void OnInitializing(IGumService service) => Gum.GueDeriving.AposShapeRuntime.RegisterRuntimeTypes();

    private static void OnGraphicsDeviceReady(IGumService service)
    {
        if (service is GumService gumService && !ShapeRenderer.Self.IsInitialized)
        {
            InitializeShapeRenderer(gumService.Renderer.GraphicsDevice!);
        }
    }

    private static void OnUninitializing(IGumService service, bool isLastService)
    {
        if (isLastService)
        {
            Gum.GueDeriving.AposShapeRuntime.UninitializeRuntimeTypes();
        }
    }

    /// <summary>Does nothing. Referencing the package sets shapes up.</summary>
    /// <param name="gumService">Unused.</param>
    /// <returns><paramref name="gumService"/>, so calls chain.</returns>
    // Obsoleted 2026-12-18. Keep until at least 2027-06-18.
    [Obsolete("Referencing the Gum.Shapes package sets it up, so this call does nothing; delete it. " +
        "Obsoleted December 2026, removed no earlier than June 2027.")]
    public static T UseShapes<T>(this T gumService) where T : GumService => gumService;

    internal static void InitializeShapeRenderer(GraphicsDevice graphicsDevice) =>
        InitializeShapeRenderer(graphicsDevice.GraphicsProfile, () => ShapeRenderer.Self.InitializeFor(graphicsDevice));

    // Apos.Shapes draws with 32-bit indices, which the Reach profile refuses on KNI. MonoGame DesktopGL draws them on
    // Reach, so only the failure is translated; there is no up-front profile check. Internal for the tests.
    internal static void InitializeShapeRenderer(GraphicsProfile graphicsProfile, Action initialize)
    {
        try
        {
            initialize();
        }
        catch (NotSupportedException exception) when (graphicsProfile == GraphicsProfile.Reach)
        {
            throw new InvalidOperationException(ReachProfileMessage, exception);
        }
    }

    internal const string ReachProfileMessage =
        "Gum.Shapes needs the HiDef graphics profile. In the Game constructor, after creating the GraphicsDeviceManager, add:\n" +
        "_graphics.GraphicsProfile = GraphicsProfile.HiDef;";
}
