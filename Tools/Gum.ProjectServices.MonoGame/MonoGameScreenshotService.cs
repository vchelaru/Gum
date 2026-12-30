using Apos.Shapes;
using KernSmith.Gum;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Renderables;
using Gum.ProjectServices.Screenshot;
using Gum.Wireframe;
using GumPreview;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoGameGum;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics.Fonts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Gum.ProjectServices.MonoGame;

/// <summary>
/// Renders a Gum element to a PNG using MonoGame (DesktopGL / OpenGL).
/// </summary>
/// <remarks>
/// Runs a minimal <see cref="Game"/> instance with a 1×1 off-screen window so that MonoGame's
/// SDL2 layer initializes correctly, then initializes <see cref="GumService"/> exactly the same
/// way a real MonoGame game would. This ensures font rendering, texture loading, and layout
/// produce pixel-accurate output matching a live game.
/// </remarks>
public class MonoGameScreenshotService : IScreenshotService
{
    /// <inheritdoc/>
    public ScreenshotResult TakeScreenshot(ScreenshotRequest request)
    {
        using ScreenshotGame game = CreateInBackground(() => new ScreenshotGame(request));
        game.Run();
        try
        {
            GumService.Default.Uninitialize();
        }
        catch
        {
            // best-effort cleanup
        }
        return game.Result;
    }

    // SDL reads its hints when the Game is constructed, so they are set first: the window must not take the
    // user's focus (#5133).
    internal static T CreateInBackground<T>(Func<T> createGame)
    {
        UnattendedWindow.KeepInBackground();
        return createGame();
    }

    // A game compiles every shape feature up front so no shape compiles a shader mid-game. A screenshot has no
    // frame rate to protect, and on a software OpenGL renderer that compile is very slow, so only the default
    // version compiles here and a shape that needs more compiles it when it draws (#9726).
    internal static void InitializeShapes(ShapeRenderer shapeRenderer, Action initialize)
    {
        ShapeFeatures previousWarmupFeatures = shapeRenderer.WarmupFeatures;
        shapeRenderer.WarmupFeatures = ShapeFeatures.None;
        try
        {
            initialize();
        }
        finally
        {
            shapeRenderer.WarmupFeatures = previousWarmupFeatures;
        }
    }

    private static IReadOnlyList<System.Numerics.Vector2>? GetPolygonPoints(GraphicalUiElement element) =>
        element is PolygonRuntime polygon ? Enumerable.Range(0, polygon.PointCount).Select(polygon.GetPointAt).ToList() : null;

    private sealed class ScreenshotGame : Game
    {
        private readonly ScreenshotRequest _request;
        private readonly GraphicsDeviceManager _graphics;

        public ScreenshotResult Result { get; private set; } =
            ScreenshotResult.Failed("Screenshot did not complete.");

        public ScreenshotGame(ScreenshotRequest request)
        {
            _request = request;
            _graphics = new GraphicsDeviceManager(this)
            {
                PreferredBackBufferWidth = 1,
                PreferredBackBufferHeight = 1,
                // Apos.Shapes uses an SM4 effect that the default Reach profile can't load - #4403.
                GraphicsProfile = GraphicsProfile.HiDef,
            };
        }

        protected override void Initialize()
        {
            // Move window off-screen to avoid a visible flash
            Window.Position = new Point(-10000, -10000);

            base.Initialize();

            IInMemoryFontCreator? previousFontCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
            try
            {
                var gumService = GumService.Default;
                var project = gumService.Initialize(this, _request.ProjectPath);

                if (project == null)
                {
                    Result = ScreenshotResult.Failed($"Failed to load project: {_request.ProjectPath}");
                    return;
                }

                _request.LoadAnimations(gumService.CurrentProjectResolution);

                (int width, int height) = _request.ResolveSize(project);

                // Circle/rounded-rectangle rendering is Apos.Shapes-backed. Without this, those
                // shapes silently fall back to the renderable's construction defaults (transparent
                // fill, 1px white stroke) instead of the element's actual state - see #4403.
                // gumcli references Gum.Shapes by project, so no module initializer sets it up.
                if (!ShapeRenderer.Self.IsInitialized)
                {
                    InitializeShapes(ShapeRenderer.Self, () => ShapeRenderer.Self.Initialize(GraphicsDevice, Content));
                }

                (gumService.SystemManagers.Renderer.Camera.Zoom, gumService.CanvasWidth, gumService.CanvasHeight) = _request.ResolveView(project);

                var elementSave = _request.FindElement(project);

                if (elementSave == null)
                {
                    Result = ScreenshotResult.ElementNotFound(_request.ElementName);
                    return;
                }

                var element = elementSave.ToGraphicalUiElement(SystemManagers.Default);
                element.AddToManagers(SystemManagers.Default);
                if (_request.PrepareElement(project, elementSave, element) is { } overrideError)
                {
                    Result = ScreenshotResult.Failed(overrideError);
                    return;
                }

                // Only now, so a font missing from the project is still reported instead of being made here.
                if (_request.NeedsZoomedFonts(project))
                {
                    CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(GraphicsDevice);
                }

                Color clearColor = _request.BackgroundColor is { } background
                    ? new Color(background.R, background.G, background.B, background.A)
                    : Color.Transparent;

                // PreserveContents: an IsRenderTarget container switches the device to its own
                // target mid-draw and back, which would otherwise discard the clear and anything
                // drawn before it.
                using var renderTarget = new RenderTarget2D(
                    GraphicsDevice, width, height, mipMap: false, SurfaceFormat.Color, DepthFormat.None,
                    preferredMultiSampleCount: 0, RenderTargetUsage.PreserveContents);

                Result = ScreenshotFrameWriter.Write(_request, element, width, height, GetPolygonPoints, () =>
                {
                    GraphicsDevice.SetRenderTarget(renderTarget);
                    GraphicsDevice.Clear(clearColor);

                    // Draw with render-target bake blends so translucent content keeps its alpha over a
                    // transparent clear (#7992); the target then holds premultiplied pixels, which are
                    // un-premultiplied for the straight-alpha frame below.
                    SystemManagers.Default.Renderer.IsDrawingToTransparentTarget = true;
                    try
                    {
                        gumService.Draw();
                    }
                    finally
                    {
                        SystemManagers.Default.Renderer.IsDrawingToTransparentTarget = false;
                    }

                    GraphicsDevice.SetRenderTarget(null);

                    Color[] pixels = new Color[width * height];
                    renderTarget.GetData(pixels);
                    Span<byte> bytes = MemoryMarshal.AsBytes(pixels.AsSpan());
                    if (_request.BackgroundColor.HasValue)
                    {
                        // Translucent content blended onto the opaque clear color above does not
                        // itself flatten the render target's own alpha channel back to 255 - force it
                        // so the exported image is genuinely opaque, not just visually opaque against
                        // the background it happened to be rendered with.
                        ScreenshotAlphaFlattener.FlattenToOpaque(bytes);
                    }
                    else
                    {
                        RgbaPixels.Unpremultiply(bytes);
                    }
                    return bytes.ToArray();
                });
                Result.Note = _request.GetZoomedFontNote(project);
            }
            catch (Exception ex)
            {
                Result = ScreenshotResult.Failed(ex.ToString());
            }
            finally
            {
                CustomSetPropertyOnRenderable.InMemoryFontCreator = previousFontCreator;
                Exit();
            }
        }
    }
}
