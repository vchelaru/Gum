using Gum;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Input;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using RenderingLibrary;
using Shouldly;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum;

/// <summary>
/// EnableZoomToWindow / EnableExpandToWindow on the XNA-like runtimes (MonoGame, KNI, FNA share
/// GumService.XnaLike.cs). The fit follows <see cref="GraphicsDevice.Viewport"/>, the area the renderer
/// draws into, so a viewport adapter that letterboxes or pillarboxes the back buffer (MonoGame.Extended's
/// BoxingViewportAdapter) keeps anchored UI inside the box. Each test starts at the default 800x480 back
/// buffer, which is the zoom reference.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class WindowFitTests : BaseTestClass
{
    public enum FitKind
    {
        ZoomHeightDominant,
        ZoomWidthDominant,
        Expand,
        ExpandDefaultZoom2,
        ExpandDefaultZoom3,
        ExpandDefaultZoom4,
        ExpandDefaultZoom5,
    }

    // Back buffer size, then the viewport the game leaves set (equal to the back buffer when there is no
    // adapter), then the expected camera zoom and canvas size.
    public static TheoryData<FitKind, int, int, int, int, int, int, float, float, float> FitCases => new()
    {
        // No viewport adapter: viewport == back buffer.
        { FitKind.ZoomHeightDominant, 1600, 480, 0, 0, 1600, 480, 1f, 1600f, 480f },
        { FitKind.ZoomHeightDominant, 800, 960, 0, 0, 800, 960, 2f, 400f, 480f },
        { FitKind.ZoomHeightDominant, 1200, 720, 0, 0, 1200, 720, 1.5f, 800f, 480f },
        { FitKind.ZoomWidthDominant, 1600, 480, 0, 0, 1600, 480, 2f, 800f, 240f },
        { FitKind.ZoomWidthDominant, 800, 960, 0, 0, 800, 960, 1f, 800f, 960f },
        { FitKind.ZoomWidthDominant, 1200, 720, 0, 0, 1200, 720, 1.5f, 800f, 480f },
        { FitKind.Expand, 1200, 900, 0, 0, 1200, 900, 1f, 1200f, 900f },
        { FitKind.ExpandDefaultZoom2, 1200, 900, 0, 0, 1200, 900, 2f, 600f, 450f },
        { FitKind.ExpandDefaultZoom3, 1366, 768, 0, 0, 1366, 768, 3f, 455.3333f, 256f },
        { FitKind.ExpandDefaultZoom4, 1920, 1080, 0, 0, 1920, 1080, 4f, 480f, 270f },
        { FitKind.ExpandDefaultZoom5, 3840, 2160, 0, 0, 3840, 2160, 5f, 768f, 432f },

        // Letterbox (window taller than 800x480) and pillarbox (window wider), as a boxing adapter sets them.
        { FitKind.ZoomHeightDominant, 1200, 900, 0, 90, 1200, 720, 1.5f, 800f, 480f },
        { FitKind.ZoomHeightDominant, 1600, 480, 400, 0, 800, 480, 1f, 800f, 480f },
        { FitKind.ZoomWidthDominant, 1200, 900, 0, 90, 1200, 720, 1.5f, 800f, 480f },
        { FitKind.ZoomWidthDominant, 1600, 480, 400, 0, 800, 480, 1f, 800f, 480f },
        { FitKind.Expand, 1200, 900, 0, 90, 1200, 720, 1f, 1200f, 720f },
    };

    [Theory]
    [MemberData(nameof(FitCases))]
    public void Fit_AfterResize_SetsZoomCanvasAndRootsToTheViewport(
        FitKind fit, int backBufferWidth, int backBufferHeight,
        int viewportX, int viewportY, int viewportWidth, int viewportHeight,
        float expectedZoom, float expectedCanvasWidth, float expectedCanvasHeight)
    {
        using FitGame game = new();
        game.RunOneFrame();
        Enable(game.GumService, fit);

        game.Resize(backBufferWidth, backBufferHeight, new Viewport(viewportX, viewportY, viewportWidth, viewportHeight));
        game.Update();

        game.GumService.Renderer.Camera.Zoom.ShouldBe(expectedZoom, 0.0001f);
        GraphicalUiElement.CanvasWidth.ShouldBe(expectedCanvasWidth, 0.01f);
        GraphicalUiElement.CanvasHeight.ShouldBe(expectedCanvasHeight, 0.01f);
        game.GumService.Root.AbsoluteWidth.ShouldBe(expectedCanvasWidth, 0.01f);
        game.GumService.Root.AbsoluteHeight.ShouldBe(expectedCanvasHeight, 0.01f);
        FrameworkElement.PopupRoot.AbsoluteWidth.ShouldBe(expectedCanvasWidth, 0.01f);
        FrameworkElement.PopupRoot.AbsoluteHeight.ShouldBe(expectedCanvasHeight, 0.01f);
        FrameworkElement.ModalRoot.AbsoluteWidth.ShouldBe(expectedCanvasWidth, 0.01f);
        FrameworkElement.ModalRoot.AbsoluteHeight.ShouldBe(expectedCanvasHeight, 0.01f);
    }

    public static TheoryData<FitKind, int, int, int, int, int, int> AnchorCases => new()
    {
        { FitKind.ZoomHeightDominant, 1600, 480, 0, 0, 1600, 480 },
        { FitKind.ZoomHeightDominant, 800, 960, 0, 0, 800, 960 },
        { FitKind.ZoomWidthDominant, 1600, 480, 0, 0, 1600, 480 },
        { FitKind.ZoomWidthDominant, 800, 960, 0, 0, 800, 960 },
        { FitKind.Expand, 1200, 900, 0, 0, 1200, 900 },
        { FitKind.ZoomHeightDominant, 1200, 900, 0, 90, 1200, 720 },
        { FitKind.ZoomHeightDominant, 1600, 480, 400, 0, 800, 480 },
        { FitKind.ZoomWidthDominant, 1200, 900, 0, 90, 1200, 720 },
        { FitKind.ZoomWidthDominant, 1600, 480, 400, 0, 800, 480 },
        { FitKind.Expand, 1200, 900, 0, 90, 1200, 720 },
    };

    [Theory]
    [MemberData(nameof(AnchorCases))]
    public void Fit_AfterResize_DrawsAnchoredAndDockedElementsAgainstTheViewportEdges(
        FitKind fit, int backBufferWidth, int backBufferHeight,
        int viewportX, int viewportY, int viewportWidth, int viewportHeight)
    {
        using FitGame game = new();
        game.RunOneFrame();
        Enable(game.GumService, fit);
        Dictionary<Anchor, ContainerRuntime> anchored = AddAllAnchors(game.GumService, size: 80);
        ContainerRuntime filled = new ContainerRuntime();
        filled.Dock(Dock.Fill);
        game.GumService.Root.AddChild(filled);
        Viewport viewport = new Viewport(viewportX, viewportY, viewportWidth, viewportHeight);

        game.Resize(backBufferWidth, backBufferHeight, viewport);
        game.Update();

        float zoom = game.GumService.Renderer.Camera.Zoom;
        foreach ((Anchor anchor, ContainerRuntime element) in anchored)
        {
            float left = viewport.X + element.AbsoluteLeft * zoom;
            float top = viewport.Y + element.AbsoluteTop * zoom;
            float right = viewport.X + (element.AbsoluteLeft + element.AbsoluteWidth) * zoom;
            float bottom = viewport.Y + (element.AbsoluteTop + element.AbsoluteHeight) * zoom;

            string name = anchor.ToString();
            if (name.EndsWith("Left") || anchor == Anchor.Left)
            {
                left.ShouldBe(viewport.X, 0.5f, $"{anchor} left");
            }
            else if (name.EndsWith("Right") || anchor == Anchor.Right)
            {
                right.ShouldBe(viewport.Bounds.Right, 0.5f, $"{anchor} right");
            }
            else if (anchor != Anchor.CenterVertically)
            {
                ((left + right) / 2).ShouldBe(viewport.X + viewport.Width / 2f, 0.5f, $"{anchor} horizontal center");
            }

            if (name.StartsWith("Top"))
            {
                top.ShouldBe(viewport.Y, 0.5f, $"{anchor} top");
            }
            else if (name.StartsWith("Bottom"))
            {
                bottom.ShouldBe(viewport.Bounds.Bottom, 0.5f, $"{anchor} bottom");
            }
            else if (anchor != Anchor.CenterHorizontally)
            {
                ((top + bottom) / 2).ShouldBe(viewport.Y + viewport.Height / 2f, 0.5f, $"{anchor} vertical center");
            }
        }

        (viewport.X + filled.AbsoluteLeft * zoom).ShouldBe(viewport.X, 0.5f, "Dock.Fill left");
        (viewport.Y + filled.AbsoluteTop * zoom).ShouldBe(viewport.Y, 0.5f, "Dock.Fill top");
        (viewport.X + (filled.AbsoluteLeft + filled.AbsoluteWidth) * zoom)
            .ShouldBe(viewport.Bounds.Right, 0.5f, "Dock.Fill right");
        (viewport.Y + (filled.AbsoluteTop + filled.AbsoluteHeight) * zoom)
            .ShouldBe(viewport.Bounds.Bottom, 0.5f, "Dock.Fill bottom");
    }

    [Fact]
    public void Fit_ViewportChangedWithoutResize_RefitsToTheNewViewport()
    {
        using FitGame game = new();
        game.RunOneFrame();
        game.GumService.EnableZoomToWindow();

        // A split-screen game draws Gum into the left half; the back buffer keeps its size.
        game.GraphicsDevice.Viewport = new Viewport(0, 0, 400, 480);
        game.Update();

        game.GumService.Renderer.Camera.Zoom.ShouldBe(1f);
        GraphicalUiElement.CanvasWidth.ShouldBe(400);
        GraphicalUiElement.CanvasHeight.ShouldBe(480);
    }

    [Fact]
    public void EnableZoomToWindow_WithBoxedViewportAtStartup_UsesTheViewportAsTheReference()
    {
        // A 1280x720 window boxed to 800x480's aspect before EnableZoomToWindow (an adapter's Reset()).
        using FitGame game = new(backBufferWidth: 1280, backBufferHeight: 720);
        game.RunOneFrame();
        game.GraphicsDevice.Viewport = new Viewport(40, 0, 1200, 720);

        game.GumService.EnableZoomToWindow();

        game.GumService.Renderer.Camera.Zoom.ShouldBe(1f);
        GraphicalUiElement.CanvasWidth.ShouldBe(1200);
        GraphicalUiElement.CanvasHeight.ShouldBe(720);
    }

    [Fact]
    public void EnableZoomToWindow_UnchangedSize_KeepsCanvasAndZoomAcrossFrames()
    {
        using FitGame game = new();
        game.RunOneFrame();

        game.GumService.EnableZoomToWindow(WindowZoomMode.HeightDominant, defaultZoom: 2f);
        game.Update();
        game.Update();

        game.GumService.Renderer.Camera.Zoom.ShouldBe(2f);
        GraphicalUiElement.CanvasWidth.ShouldBe(400);
        GraphicalUiElement.CanvasHeight.ShouldBe(240);
    }

    [Fact]
    public void EnableZoomToWindow_AfterResizeBackToReference_RestoresZoomOne()
    {
        using FitGame game = new();
        game.RunOneFrame();
        game.GumService.EnableZoomToWindow();
        game.Resize(1200, 900, new Viewport(0, 90, 1200, 720));
        game.Update();

        game.Resize(800, 480, new Viewport(0, 0, 800, 480));
        game.Update();

        game.GumService.Renderer.Camera.Zoom.ShouldBe(1f);
        GraphicalUiElement.CanvasWidth.ShouldBe(800);
        GraphicalUiElement.CanvasHeight.ShouldBe(480);
    }

    [Fact]
    public void EnableZoomToWindow_UpdateWithCustomRoot_RefitsAfterResize()
    {
        using FitGame game = new();
        game.RunOneFrame();
        game.GumService.EnableZoomToWindow();
        ContainerRuntime customRoot = new ContainerRuntime();

        game.Resize(1200, 720, new Viewport(0, 0, 1200, 720));
        game.UpdateWith(customRoot);

        game.GumService.Renderer.Camera.Zoom.ShouldBe(1.5f, 0.0001f);
        GraphicalUiElement.CanvasWidth.ShouldBe(800f, 0.01f);
        GraphicalUiElement.CanvasHeight.ShouldBe(480f, 0.01f);
    }

    [Fact]
    public void EnableZoomToWindow_UpdateWithRootCollection_RefitsAfterResize()
    {
        using FitGame game = new();
        game.RunOneFrame();
        game.GumService.EnableZoomToWindow();
        List<GraphicalUiElement> roots = new() { new ContainerRuntime(), new ContainerRuntime() };

        game.Resize(1200, 720, new Viewport(0, 0, 1200, 720));
        game.UpdateWith(roots);

        game.GumService.Renderer.Camera.Zoom.ShouldBe(1.5f, 0.0001f);
        GraphicalUiElement.CanvasWidth.ShouldBe(800f, 0.01f);
        GraphicalUiElement.CanvasHeight.ShouldBe(480f, 0.01f);
    }

    [Fact]
    public void Fit_LeavesCameraPositionUnchanged()
    {
        using FitGame game = new();
        game.RunOneFrame();
        Camera camera = game.GumService.Renderer.Camera;
        camera.X = 12;
        camera.Y = 34;
        try
        {
            game.GumService.EnableZoomToWindow();
            game.Resize(1200, 900, new Viewport(0, 90, 1200, 720));
            game.Update();

            camera.X.ShouldBe(12);
            camera.Y.ShouldBe(34);
        }
        finally
        {
            camera.X = 0;
            camera.Y = 0;
        }
    }

    [Fact]
    public void ZoomToWindow_LetterboxedViewport_CursorHitsTheBottomRightElementWhereItIsDrawn()
    {
        using FitGame game = new();
        game.RunOneFrame();
        game.GumService.EnableZoomToWindow();
        Dictionary<Anchor, ContainerRuntime> anchored = AddAllAnchors(game.GumService, size: 80);
        ContainerRuntime bottomRight = anchored[Anchor.BottomRight];
        game.Resize(1200, 900, new Viewport(0, 90, 1200, 720));
        game.Update();
        // Drawing records the viewport offset on the camera, which hit-testing subtracts.
        game.GumService.Draw();
        Cursor cursor = new((GameWindow?)null);

        // Inside the box's bottom-right corner, where the element is drawn.
        cursor.Activity(0, MouseAt(1195, 805), new TouchCollection());
        bool hitInsideBox = bottomRight.HasCursorOver(cursor);
        // In the letterbox bar below the box.
        cursor.Activity(0, MouseAt(1195, 895), new TouchCollection());
        bool hitInBar = bottomRight.HasCursorOver(cursor);

        hitInsideBox.ShouldBeTrue();
        hitInBar.ShouldBeFalse();
        cursor.Activity(0, MouseAt(1195, 805), new TouchCollection());
        cursor.XRespectingGumZoomAndBounds().ShouldBe((1195 - 0) / 1.5f, 0.01f);
        cursor.YRespectingGumZoomAndBounds().ShouldBe((805 - 90) / 1.5f, 0.01f);
    }

    [Fact]
    public void Expand3_Cursor_MapsTheBottomRightPixelIntoTheCanvas()
    {
        using FitGame game = new();
        game.RunOneFrame();
        game.GumService.EnableExpandToWindow(defaultZoom: 3f);
        ContainerRuntime fill = new();
        fill.Dock(Dock.Fill);
        game.GumService.Root.AddChild(fill);
        game.Resize(1366, 768, new Viewport(0, 0, 1366, 768));
        game.Update();
        game.GumService.Draw();
        Cursor cursor = new((GameWindow?)null);

        cursor.Activity(0, MouseAt(1365, 767), new TouchCollection());

        cursor.XRespectingGumZoomAndBounds().ShouldBe(455f, 0.001f);
        cursor.YRespectingGumZoomAndBounds().ShouldBe(255.6667f, 0.001f);
        fill.HasCursorOver(cursor).ShouldBeTrue();
    }

    [Theory]
    [InlineData(3f)]
    [InlineData(4f)]
    public void Expand_WithWholePixelLayoutOnAWindowThatIsNotAMultipleOfTheZoom_FillCoversTheWindow(float zoom)
    {
        const int width = 1366;
        const int height = 770;
        using FitGame game = new();
        game.RunOneFrame();
        game.GumService.EnableExpandToWindow(zoom);
        game.GumService.Root.SnapLayoutToWholePixels = true;
        ColoredRectangleRuntime fill = new() { Color = Color.Red };
        fill.Dock(Dock.Fill);
        game.GumService.Root.AddChild(fill);
        game.Resize(width, height, new Viewport(0, 0, width, height));
        game.Update();

        using RenderTarget2D capture = new(game.GraphicsDevice, width, height);
        game.GraphicsDevice.SetRenderTarget(capture);
        game.GraphicsDevice.Clear(Color.Black);
        game.GumService.Draw();
        game.GraphicsDevice.SetRenderTarget(null);
        Color[] pixels = new Color[width * height];
        capture.GetData(pixels);

        pixels.Count(pixel => pixel != Color.Red).ShouldBe(0);
    }

    private static MouseState MouseAt(int x, int y) =>
        new MouseState(x, y, 0, ButtonState.Released, ButtonState.Released,
            ButtonState.Released, ButtonState.Released, ButtonState.Released);

    private static void Enable(global::Gum.GumService service, FitKind fit)
    {
        switch (fit)
        {
            case FitKind.ZoomHeightDominant:
                service.EnableZoomToWindow(WindowZoomMode.HeightDominant);
                break;
            case FitKind.ZoomWidthDominant:
                service.EnableZoomToWindow(WindowZoomMode.WidthDominant);
                break;
            case FitKind.Expand:
                service.EnableExpandToWindow();
                break;
            case FitKind.ExpandDefaultZoom2:
                service.EnableExpandToWindow(defaultZoom: 2f);
                break;
            case FitKind.ExpandDefaultZoom3:
                service.EnableExpandToWindow(defaultZoom: 3f);
                break;
            case FitKind.ExpandDefaultZoom4:
                service.EnableExpandToWindow(defaultZoom: 4f);
                break;
            case FitKind.ExpandDefaultZoom5:
                service.EnableExpandToWindow(defaultZoom: 5f);
                break;
        }
    }

    private static Dictionary<Anchor, ContainerRuntime> AddAllAnchors(global::Gum.GumService service, float size)
    {
        Dictionary<Anchor, ContainerRuntime> anchored = new();
        foreach (Anchor anchor in Enum.GetValues<Anchor>())
        {
            ContainerRuntime element = new ContainerRuntime
            {
                Width = size,
                Height = size,
                Name = anchor.ToString(),
            };
            element.Anchor(anchor);
            service.Root.AddChild(element);
            anchored[anchor] = element;
        }
        return anchored;
    }

    private sealed class FitGame : SharedGameLease
    {
        private double _seconds;

        public FitGame(int backBufferWidth = SharedGame.DefaultWidth, int backBufferHeight = SharedGame.DefaultHeight)
            : base(backBufferWidth, backBufferHeight)
        {
        }

        public global::Gum.GumService GumService { get; } = new global::Gum.GumService();

        protected override void OnInitialize() => GumService.Initialize(Game, DefaultVisualsVersion.V3);

        protected override void OnDispose()
        {
            if (GumService.IsInitialized)
            {
                GumService.Uninitialize();
            }
        }

        // Resizing the back buffer resets the viewport to it, so the adapter's viewport is set afterwards,
        // as BoxingViewportAdapter does in its ClientSizeChanged handler.
        public void Resize(int backBufferWidth, int backBufferHeight, Viewport viewport)
        {
            SharedGame.CurrentHost.EnsureBackBufferSize(backBufferWidth, backBufferHeight);
            GraphicsDevice.Viewport = viewport;
        }

        public void Update() => GumService.Update(NextGameTime());

        public void UpdateWith(GraphicalUiElement root) => GumService.Update(NextGameTime(), root);

        public void UpdateWith(IEnumerable<GraphicalUiElement> roots) => GumService.Update(NextGameTime(), roots);

        private GameTime NextGameTime()
        {
            _seconds += 1 / 60.0;
            return new GameTime(TimeSpan.FromSeconds(_seconds), TimeSpan.FromSeconds(1 / 60.0));
        }
    }
}
