using Gum.Input;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Moq;
using RenderingLibrary;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// The Editor tab's animated wheel zoom: <see cref="CameraController"/> with
/// <see cref="CameraController.EnableWheelZoomAnimation"/>, ticked a frame at a time.
/// </summary>
public class CameraControllerAnimatedZoomTests
{
    private const float FrameSeconds = 1f / 60f;
    // The camera rounds its position to whole screen pixels, so a held world point can be off by one.
    private const double PixelSnap = 1.0;

    private sealed class ManualTimeProvider : TimeProvider
    {
        public long Ticks { get; private set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Ticks;

        public void Advance(TimeSpan time) => Ticks += time.Ticks;
    }

    // Stands in for EditorViewModel: preset levels, and a level change writes the camera.
    private sealed class FakeZoomController : IAnimatedZoomController
    {
        private readonly Camera _camera;
        private readonly float[] _levels;
        private int _index;

        public FakeZoomController(Camera camera, float[] levels, int startIndex)
        {
            _camera = camera;
            _levels = levels;
            _index = startIndex;
            _camera.Zoom = levels[startIndex];
        }

        public float CommittedZoom => _levels[_index];

        public void ApplyCameraZoom(float zoom) => _camera.Zoom = zoom;

        public void ZoomIn() => SetLevel(System.Math.Min(_index + 1, _levels.Length - 1));

        public void ZoomOut() => SetLevel(System.Math.Max(_index - 1, 0));

        public void SetLevel(int index)
        {
            if (index != _index)
            {
                _index = index;
                _camera.Zoom = _levels[index];
            }
        }
    }

    private sealed class Sut
    {
        public Sut(float[] levels, int startIndex)
        {
            Camera = new Camera { ClientWidth = 800, ClientHeight = 600, X = 10, Y = 20 };
            Zoom = new FakeZoomController(Camera, levels, startIndex);
            Time = new ManualTimeProvider();
            Mock<IHotkeyManager> hotkeyManager = new Mock<IHotkeyManager>();
            hotkeyManager.SetupGet(h => h.MoveCameraLeft).Returns(KeyCombination.Pressed(GumKey.Left));
            hotkeyManager.SetupGet(h => h.MoveCameraRight).Returns(KeyCombination.Pressed(GumKey.Right));
            hotkeyManager.SetupGet(h => h.MoveCameraUp).Returns(KeyCombination.Pressed(GumKey.Up));
            hotkeyManager.SetupGet(h => h.MoveCameraDown).Returns(KeyCombination.Pressed(GumKey.Down));
            hotkeyManager.SetupGet(h => h.ZoomCameraIn).Returns(KeyCombination.Pressed(GumKey.Add));
            hotkeyManager.SetupGet(h => h.ZoomCameraInAlternative).Returns(KeyCombination.Pressed(GumKey.F2));
            hotkeyManager.SetupGet(h => h.ZoomCameraOut).Returns(KeyCombination.Pressed(GumKey.Subtract));
            hotkeyManager.SetupGet(h => h.ZoomCameraOutAlternative).Returns(KeyCombination.Pressed(GumKey.F12));
            Controller = new CameraController();
            Controller.Initialize(Camera, Zoom, hotkeyManager.Object);
            Controller.EnableWheelZoomAnimation(Zoom, Time);
        }

        public Camera Camera { get; }
        public FakeZoomController Zoom { get; }
        public ManualTimeProvider Time { get; }
        public CameraController Controller { get; }

        public void Wheel(int x, int y, int delta) =>
            Controller.HandleMouseWheel(new GumMouseEventArgs { X = x, Y = y, Delta = delta });

        public void Frame()
        {
            Time.Advance(TimeSpan.FromSeconds(FrameSeconds));
            Controller.AdvanceZoomAnimation();
        }

        public void FramesUntilSettled()
        {
            for (int i = 0; Controller.IsZoomAnimating; i++)
            {
                i.ShouldBeLessThan(200, "the animation never settled");
                Frame();
            }
        }

        public (float X, float Y) WorldAt(int x, int y)
        {
            Camera.ScreenToWorld(x, y, out float worldX, out float worldY);
            return (worldX, worldY);
        }
    }

    [Fact]
    public void Wheel_CommitsTheNextLevelAtOnce_ThenTheCameraEasesThereHoldingThePointUnderTheCursor()
    {
        Sut sut = new Sut(new[] { 0.5f, 1f, 2f, 4f }, startIndex: 1);
        (float X, float Y) anchor = sut.WorldAt(300, 200);
        int raised = 0;
        sut.Controller.CameraChanged += () => raised++;

        sut.Wheel(300, 200, 120);

        sut.Zoom.CommittedZoom.ShouldBe(2f, "the toolbar shows where the zoom is going");
        sut.Camera.Zoom.ShouldBe(1f, "nothing moves until the next frame");
        sut.Controller.IsZoomAnimating.ShouldBeTrue();

        float previous = sut.Camera.Zoom;
        int frames = 0;
        while (sut.Controller.IsZoomAnimating)
        {
            sut.Frame();
            frames++;
            sut.Camera.Zoom.ShouldBeGreaterThan(previous);
            sut.Camera.Zoom.ShouldBeLessThanOrEqualTo(2f);
            previous = sut.Camera.Zoom;
            (float X, float Y) underCursor = sut.WorldAt(300, 200);
            underCursor.X.ShouldBe(anchor.X, tolerance: PixelSnap);
            underCursor.Y.ShouldBe(anchor.Y, tolerance: PixelSnap);
            frames.ShouldBeLessThan(200);
        }

        sut.Camera.Zoom.ShouldBe(2f);
        frames.ShouldBeGreaterThan(3);
        raised.ShouldBe(frames, "every frame that moves the camera tells the scroll bars and handles");
    }

    [Fact]
    public void Wheel_EndsOnTheSameCameraAnInstantZoomGives_SoPixelSnappingNeverDriftsTheAnchor()
    {
        // A fractional start makes the camera's whole-pixel rounding bite on every frame.
        Sut animated = new Sut(new[] { 1f, 1.25f }, startIndex: 0);
        animated.Camera.X = 13.37f;
        animated.Camera.Y = 7.77f;
        Camera instant = new Camera { ClientWidth = 800, ClientHeight = 600, X = 13.37f, Y = 7.77f, Zoom = 1f };
        instant.ScreenToWorld(333, 211, out float worldX, out float worldY);
        float expectedX = worldX + (instant.X - worldX) * 1f / 1.25f;
        float expectedY = worldY + (instant.Y - worldY) * 1f / 1.25f;

        animated.Wheel(333, 211, 120);
        animated.FramesUntilSettled();

        animated.Camera.X.ShouldBe(expectedX, tolerance: 0.001);
        animated.Camera.Y.ShouldBe(expectedY, tolerance: 0.001);
    }

    [Fact]
    public void Wheel_RapidNotchesBeforeAnyFrame_AccumulateIntoTheTarget()
    {
        Sut sut = new Sut(new[] { 0.5f, 1f, 2f, 4f }, startIndex: 1);

        sut.Wheel(300, 200, 120);
        sut.Frame();
        sut.Wheel(300, 200, 120);

        sut.Zoom.CommittedZoom.ShouldBe(4f);
        sut.FramesUntilSettled();
        sut.Camera.Zoom.ShouldBe(4f);
    }

    [Fact]
    public void Wheel_PastTheLargestLevelWhileAnimating_StillEndsOnTheLargestLevel()
    {
        Sut sut = new Sut(new[] { 0.5f, 1f, 2f }, startIndex: 1);
        (float X, float Y) anchor = sut.WorldAt(100, 100);

        sut.Wheel(100, 100, 120);
        sut.Frame();
        sut.Wheel(100, 100, 120);
        sut.Wheel(100, 100, 120);

        sut.Zoom.CommittedZoom.ShouldBe(2f);
        sut.Controller.IsZoomAnimating.ShouldBeTrue();
        sut.FramesUntilSettled();
        sut.Camera.Zoom.ShouldBe(2f);
        (float X, float Y) underCursor = sut.WorldAt(100, 100);
        underCursor.X.ShouldBe(anchor.X, tolerance: PixelSnap);
    }

    [Fact]
    public void Wheel_ZoomOut_EasesDownAndEndsOnTheLowerLevel()
    {
        Sut sut = new Sut(new[] { 0.5f, 1f, 2f }, startIndex: 1);

        sut.Wheel(300, 200, -120);
        sut.Frame();
        sut.Camera.Zoom.ShouldBeLessThan(1f);
        sut.Camera.Zoom.ShouldBeGreaterThan(0.5f);
        sut.FramesUntilSettled();

        sut.Camera.Zoom.ShouldBe(0.5f);
    }

    [Fact]
    public void ZoomLevelSetElsewhere_MidAnimation_StopsTheAnimationAndKeepsThatZoom()
    {
        // The toolbar drop-down, zoom to fit, or an element's remembered camera commit a level.
        Sut sut = new Sut(new[] { 0.5f, 1f, 2f, 4f }, startIndex: 1);
        sut.Wheel(300, 200, 120);
        sut.Frame();

        sut.Zoom.SetLevel(0);
        sut.Frame();

        sut.Controller.IsZoomAnimating.ShouldBeFalse();
        sut.Camera.Zoom.ShouldBe(0.5f);
    }

    [Fact]
    public void CameraMovedElsewhereAtTheSameLevel_MidAnimation_ShowsTheCommittedZoomAtThatPosition()
    {
        // An element's remembered camera, or a scroll bar, sets the position and keeps the level.
        Sut sut = new Sut(new[] { 0.5f, 1f, 2f }, startIndex: 1);
        sut.Wheel(300, 200, 120);
        sut.Frame();
        int raised = 0;
        sut.Controller.CameraChanged += () => raised++;

        sut.Camera.X = 500;
        sut.Camera.Y = 600;
        sut.Frame();

        sut.Controller.IsZoomAnimating.ShouldBeFalse();
        sut.Camera.Zoom.ShouldBe(2f);
        sut.Camera.X.ShouldBe(500);
        sut.Camera.Y.ShouldBe(600);
        raised.ShouldBe(1);
    }

    [Fact]
    public void MiddleButtonPan_MidAnimation_PansAndTheZoomKeepsEasingToItsTarget()
    {
        Sut sut = new Sut(new[] { 0.5f, 1f, 2f }, startIndex: 1);
        sut.Wheel(300, 200, 120);
        sut.Frame();

        sut.Controller.HandleMouseDown(new GumMouseEventArgs { X = 300, Y = 200, Button = GumMouseButton.Middle });
        (float X, float Y) grabbed = sut.WorldAt(300, 200);
        sut.Controller.HandleMouseMove(new GumMouseEventArgs { X = 340, Y = 210, Button = GumMouseButton.Middle });
        (float X, float Y) underPointer = sut.WorldAt(340, 210);
        underPointer.X.ShouldBe(grabbed.X, tolerance: PixelSnap, "the pan drags the content with the pointer");

        sut.Controller.IsZoomAnimating.ShouldBeTrue();
        sut.FramesUntilSettled();
        sut.Camera.Zoom.ShouldBe(2f);
        (float X, float Y) stillUnderPointer = sut.WorldAt(340, 210);
        stillUnderPointer.X.ShouldBe(grabbed.X, tolerance: PixelSnap, "the zoom holds the point under the moved pointer");
        stillUnderPointer.Y.ShouldBe(grabbed.Y, tolerance: PixelSnap);
    }

    [Fact]
    public void CursorMove_MidAnimation_ZoomsAboutTheCursorsNewPosition()
    {
        // A drag of a selected object reads cursor pixels per frame, so holding the point under
        // the cursor keeps the grabbed point there.
        Sut sut = new Sut(new[] { 0.5f, 1f, 2f }, startIndex: 1);
        sut.Wheel(300, 200, 120);
        sut.Frame();

        sut.Controller.HandleMouseMove(new GumMouseEventArgs { X = 100, Y = 50, Button = GumMouseButton.Left });
        (float X, float Y) underCursor = sut.WorldAt(100, 50);
        sut.FramesUntilSettled();

        (float X, float Y) after = sut.WorldAt(100, 50);
        after.X.ShouldBe(underCursor.X, tolerance: PixelSnap);
        after.Y.ShouldBe(underCursor.Y, tolerance: PixelSnap);
    }

    [Fact]
    public void HotkeyZoom_MidAnimation_StepsFromTheCommittedLevelAndSnaps()
    {
        Sut sut = new Sut(new[] { 0.5f, 1f, 2f, 4f }, startIndex: 1);
        sut.Wheel(300, 200, 120);
        sut.Frame();

        sut.Controller.HandleKeyPress(new GumKeyEventArgs { Key = GumKey.Add });

        sut.Controller.IsZoomAnimating.ShouldBeFalse();
        sut.Zoom.CommittedZoom.ShouldBe(4f);
        sut.Camera.Zoom.ShouldBe(4f);
        sut.Frame();
        sut.Camera.Zoom.ShouldBe(4f);
    }

    [Fact]
    public void FinishZoomAnimation_JumpsToTheTargetHoldingThePointUnderTheCursor()
    {
        Sut sut = new Sut(new[] { 0.5f, 1f, 2f }, startIndex: 1);
        (float X, float Y) anchor = sut.WorldAt(300, 200);
        sut.Wheel(300, 200, 120);
        sut.Frame();

        sut.Controller.FinishZoomAnimation();

        sut.Controller.IsZoomAnimating.ShouldBeFalse();
        sut.Camera.Zoom.ShouldBe(2f);
        (float X, float Y) underCursor = sut.WorldAt(300, 200);
        underCursor.X.ShouldBe(anchor.X, tolerance: PixelSnap);
        underCursor.Y.ShouldBe(anchor.Y, tolerance: PixelSnap);
    }

    [Fact]
    public void Wheel_AtTheLimitWithNoAnimation_DoesNotAnimateOrMoveTheCamera()
    {
        Sut sut = new Sut(new[] { 0.5f, 1f }, startIndex: 1);

        sut.Wheel(300, 200, 120);

        sut.Controller.IsZoomAnimating.ShouldBeFalse();
        sut.Camera.Zoom.ShouldBe(1f);
        sut.Camera.X.ShouldBe(10);
        sut.Camera.Y.ShouldBe(20);
    }
}
