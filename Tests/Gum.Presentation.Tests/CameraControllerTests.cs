using Gum.Input;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Moq;
using RenderingLibrary;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// Pins <see cref="CameraController"/>'s pan/zoom/hotkey math after its relocation to
/// Gum.Presentation (ADR-0005, part of #3846) — it previously read/wrote the camera through the
/// XNALIKE-only <c>Renderer.Self</c>/<c>SystemManagers.Default</c> singletons instead of its own
/// injected <see cref="Camera"/>, which is what actually blocked the move.
/// </summary>
public class CameraControllerTests
{
    private static Mock<IHotkeyManager> CreateHotkeyManagerMock()
    {
        // Every combo the class reads must resolve to a non-null KeyCombination distinct from the
        // one under test, since IsPressed() is an extension method that dereferences a null "this"
        // instance rather than short-circuiting.
        var hotkeyManager = new Mock<IHotkeyManager>();
        hotkeyManager.SetupGet(h => h.MoveCameraLeft).Returns(KeyCombination.Pressed(GumKey.Left));
        hotkeyManager.SetupGet(h => h.MoveCameraRight).Returns(KeyCombination.Pressed(GumKey.Right));
        hotkeyManager.SetupGet(h => h.MoveCameraUp).Returns(KeyCombination.Pressed(GumKey.Up));
        hotkeyManager.SetupGet(h => h.MoveCameraDown).Returns(KeyCombination.Pressed(GumKey.Down));
        hotkeyManager.SetupGet(h => h.ZoomCameraIn).Returns(KeyCombination.Pressed(GumKey.Add));
        hotkeyManager.SetupGet(h => h.ZoomCameraInAlternative).Returns(KeyCombination.Pressed(GumKey.F2));
        hotkeyManager.SetupGet(h => h.ZoomCameraOut).Returns(KeyCombination.Pressed(GumKey.Subtract));
        hotkeyManager.SetupGet(h => h.ZoomCameraOutAlternative).Returns(KeyCombination.Pressed(GumKey.F12));
        return hotkeyManager;
    }

    private static (CameraController Controller, Camera Camera, Mock<IHotkeyManager> HotkeyManager, Mock<IZoomController> ZoomController)
        CreateSut()
    {
        var camera = new Camera { ClientWidth = 800, ClientHeight = 600 };
        var hotkeyManager = CreateHotkeyManagerMock();
        var zoomController = new Mock<IZoomController>();

        var controller = new CameraController();
        controller.Initialize(camera, zoomController.Object, hotkeyManager.Object);

        return (controller, camera, hotkeyManager, zoomController);
    }

    [Fact]
    public void Initialize_LeavesTheCameraPositionAlone()
    {
        // The controller is shared by the wireframe canvas and the texture-coordinate canvas, which
        // start their cameras at different positions, so the starting offset is the caller's call.
        Camera camera = new Camera { ClientWidth = 800, ClientHeight = 600, X = 5, Y = 7 };
        CameraController controller = new CameraController();

        controller.Initialize(camera, new Mock<IZoomController>().Object, CreateHotkeyManagerMock().Object);

        camera.X.ShouldBe(5);
        camera.Y.ShouldBe(7);
    }

    [Fact]
    public void HandleKeyPress_MoveCameraLeft_MovesCameraByStepDividedByZoomAndRaisesCameraChanged()
    {
        var (controller, camera, hotkeyManager, _) = CreateSut();
        camera.Zoom = 2f;
        var originalX = camera.X;
        var raised = 0;
        controller.CameraChanged += () => raised++;

        controller.HandleKeyPress(new GumKeyEventArgs { Key = GumKey.Left });

        camera.X.ShouldBe(originalX - 10 / 2f);
        raised.ShouldBe(1);
    }

    [Fact]
    public void HandleKeyPress_ZoomCameraIn_CallsZoomControllerZoomInAndRaisesCameraChanged()
    {
        var (controller, _, _, zoomController) = CreateSut();
        var raised = 0;
        controller.CameraChanged += () => raised++;

        controller.HandleKeyPress(new GumKeyEventArgs { Key = GumKey.Add });

        zoomController.Verify(z => z.ZoomIn(), Times.Once);
        zoomController.Verify(z => z.ZoomOut(), Times.Never);
        raised.ShouldBe(1);
    }

    [Fact]
    public void HandleKeyPress_UnrelatedKey_DoesNothing()
    {
        var (controller, camera, _, zoomController) = CreateSut();
        var originalX = camera.X;
        var originalY = camera.Y;
        var raised = 0;
        controller.CameraChanged += () => raised++;

        controller.HandleKeyPress(new GumKeyEventArgs { Key = GumKey.Z });

        camera.X.ShouldBe(originalX);
        camera.Y.ShouldBe(originalY);
        zoomController.Verify(z => z.ZoomIn(), Times.Never);
        zoomController.Verify(z => z.ZoomOut(), Times.Never);
        raised.ShouldBe(0);
    }

    [Fact]
    public void HandleMouseDown_ThenHandleMouseMove_WithMiddleButton_PansCameraOppositeToMouseDeltaAndRaisesCameraChanged()
    {
        var (controller, camera, _, _) = CreateSut();
        camera.Zoom = 2f;
        var originalX = camera.X;
        var originalY = camera.Y;
        var raised = 0;
        controller.CameraChanged += () => raised++;

        controller.HandleMouseDown(new GumMouseEventArgs { X = 100, Y = 100, Button = GumMouseButton.Middle });
        controller.HandleMouseMove(new GumMouseEventArgs { X = 130, Y = 90, Button = GumMouseButton.Middle });

        // Dragging the mouse right/up should move the world (camera position) left/down relative
        // to the drag, scaled by zoom - i.e. content appears to follow the cursor.
        camera.X.ShouldBe(originalX - (130 - 100) / 2f);
        camera.Y.ShouldBe(originalY - (90 - 100) / 2f);
        raised.ShouldBe(1);
    }

    [Fact]
    public void HandleMouseUp_ThenHandleMouseDown_ThenHandleMouseMove_PansByTheNewDragDeltaOnly()
    {
        var (controller, camera, _, _) = CreateSut();
        camera.Zoom = 2f;
        var originalX = camera.X;
        var originalY = camera.Y;

        controller.HandleMouseDown(new GumMouseEventArgs { X = 100, Y = 100, Button = GumMouseButton.Middle });
        controller.HandleMouseMove(new GumMouseEventArgs { X = 130, Y = 90, Button = GumMouseButton.Middle });
        controller.HandleMouseUp(new GumMouseEventArgs { X = 130, Y = 90, Button = GumMouseButton.Middle });

        var xAfterFirstDrag = camera.X;
        var yAfterFirstDrag = camera.Y;
        var raised = 0;
        controller.CameraChanged += () => raised++;

        // A stray move reporting the middle button still held - e.g. a WPF-synchronized
        // MouseMove dispatched without WireframeControl's own MouseDown having run first for
        // this press - must not pan, since HandleMouseUp already ended the drag.
        controller.HandleMouseMove(new GumMouseEventArgs { X = 500, Y = 500, Button = GumMouseButton.Middle });

        camera.X.ShouldBe(xAfterFirstDrag);
        camera.Y.ShouldBe(yAfterFirstDrag);
        raised.ShouldBe(0);

        // The next real press starts a fresh drag baseline at its own position, so only the
        // small delta from here pans the camera - not the distance traveled since the release.
        controller.HandleMouseDown(new GumMouseEventArgs { X = 500, Y = 500, Button = GumMouseButton.Middle });
        controller.HandleMouseMove(new GumMouseEventArgs { X = 510, Y = 495, Button = GumMouseButton.Middle });

        camera.X.ShouldBe(xAfterFirstDrag - (510 - 500) / 2f);
        camera.Y.ShouldBe(yAfterFirstDrag - (495 - 500) / 2f);
        raised.ShouldBe(1);
    }

    [Fact]
    public void HandleMouseMove_WithNoButtonHeld_WhilePanning_EndsThePan()
    {
        // A release outside the canvas never reaches HandleMouseUp on a head without mouse capture
        // (WPF), so a later move with nothing held is the only signal the drag is over.
        var (controller, _, _, _) = CreateSut();
        controller.HandleMouseDown(new GumMouseEventArgs { X = 100, Y = 100, Button = GumMouseButton.Middle });
        controller.IsPanning.ShouldBeTrue();

        controller.HandleMouseMove(new GumMouseEventArgs { X = 120, Y = 120, Button = GumMouseButton.None });

        controller.IsPanning.ShouldBeFalse();
    }

    [Fact]
    public void HandleMouseMove_WithLeftButton_DoesNotPanCameraOrRaiseCameraChanged()
    {
        var (controller, camera, _, _) = CreateSut();
        var originalX = camera.X;
        var originalY = camera.Y;
        var raised = 0;
        controller.CameraChanged += () => raised++;

        controller.HandleMouseDown(new GumMouseEventArgs { X = 100, Y = 100, Button = GumMouseButton.Left });
        controller.HandleMouseMove(new GumMouseEventArgs { X = 200, Y = 200, Button = GumMouseButton.Left });

        camera.X.ShouldBe(originalX);
        camera.Y.ShouldBe(originalY);
        raised.ShouldBe(0);
    }

    [Fact]
    public void HandleKeyPress_Space_ThenHandleMouseDown_ThenHandleMouseMove_WithLeftButton_PansCameraLikeMiddleButton()
    {
        var (controller, camera, _, _) = CreateSut();
        camera.Zoom = 2f;
        var originalX = camera.X;
        var originalY = camera.Y;
        var raised = 0;
        controller.CameraChanged += () => raised++;

        controller.HandleKeyPress(new GumKeyEventArgs { Key = GumKey.Space });
        controller.HandleMouseDown(new GumMouseEventArgs { X = 100, Y = 100, Button = GumMouseButton.Left });
        controller.HandleMouseMove(new GumMouseEventArgs { X = 130, Y = 90, Button = GumMouseButton.Left });

        camera.X.ShouldBe(originalX - (130 - 100) / 2f);
        camera.Y.ShouldBe(originalY - (90 - 100) / 2f);
        raised.ShouldBe(1);
    }

    [Fact]
    public void IsPanning_TracksSpaceInitiatedDragTheSameAsMiddleButtonDrag()
    {
        var (controller, _, _, _) = CreateSut();

        controller.IsPanning.ShouldBeFalse();

        controller.HandleKeyPress(new GumKeyEventArgs { Key = GumKey.Space });
        controller.HandleMouseDown(new GumMouseEventArgs { X = 100, Y = 100, Button = GumMouseButton.Left });
        controller.IsPanning.ShouldBeTrue();

        controller.HandleMouseUp(new GumMouseEventArgs { X = 100, Y = 100, Button = GumMouseButton.Left });
        controller.IsPanning.ShouldBeFalse();
    }

    [Fact]
    public void HandleKeyUp_Space_WhileSpacePanningInProgress_StopsFurtherPanning()
    {
        var (controller, camera, _, _) = CreateSut();

        controller.HandleKeyPress(new GumKeyEventArgs { Key = GumKey.Space });
        controller.HandleMouseDown(new GumMouseEventArgs { X = 100, Y = 100, Button = GumMouseButton.Left });
        controller.HandleMouseMove(new GumMouseEventArgs { X = 130, Y = 90, Button = GumMouseButton.Left });
        controller.HandleKeyUp(new GumKeyEventArgs { Key = GumKey.Space });

        var xAfterRelease = camera.X;
        var yAfterRelease = camera.Y;
        var raised = 0;
        controller.CameraChanged += () => raised++;

        controller.HandleMouseMove(new GumMouseEventArgs { X = 200, Y = 200, Button = GumMouseButton.Left });

        camera.X.ShouldBe(xAfterRelease);
        camera.Y.ShouldBe(yAfterRelease);
        raised.ShouldBe(0);
    }

    // The Space release can land in another control or window (#5540), so focus loss is the only
    // signal that Space is no longer held for this canvas.
    [Fact]
    public void HandleFocusLost_ForgetsSpace_SoItEndsASpacePanAndTheNextLeftPressDoesNotPan()
    {
        (CameraController controller, _, _, _) = CreateSut();
        controller.HandleKeyPress(new GumKeyEventArgs { Key = GumKey.Space });
        controller.HandleMouseDown(new GumMouseEventArgs { X = 100, Y = 100, Button = GumMouseButton.Left });
        controller.IsPanning.ShouldBeTrue();

        controller.HandleFocusLost();

        controller.IsPanning.ShouldBeFalse("focus loss ends a Space pan");
        controller.HandleMouseUp(new GumMouseEventArgs { X = 100, Y = 100, Button = GumMouseButton.Left });
        controller.HandleMouseDown(new GumMouseEventArgs { X = 100, Y = 100, Button = GumMouseButton.Left });
        controller.IsPanning.ShouldBeFalse("Space was released while the canvas lacked focus");
    }

    [Fact]
    public void HandleFocusLost_LeavesAMiddleButtonPanAlone()
    {
        (CameraController controller, _, _, _) = CreateSut();
        controller.HandleMouseDown(new GumMouseEventArgs { X = 100, Y = 100, Button = GumMouseButton.Middle });

        controller.HandleFocusLost();

        controller.IsPanning.ShouldBeTrue();
    }

    [Fact]
    public void HandleMouseWheel_ScrollUp_ZoomsInAndKeepsWorldPointUnderCursorFixed()
    {
        var (controller, camera, _, zoomController) = CreateSut();
        zoomController.Setup(z => z.ZoomIn()).Callback(() => camera.Zoom = 2f);
        var raised = 0;
        controller.CameraChanged += () => raised++;

        var mouseArgs = new GumMouseEventArgs { X = 300, Y = 200, Delta = 120 };
        camera.ScreenToWorld(mouseArgs.X, mouseArgs.Y, out var worldXBefore, out var worldYBefore);

        controller.HandleMouseWheel(mouseArgs);

        zoomController.Verify(z => z.ZoomIn(), Times.Once);
        camera.ScreenToWorld(mouseArgs.X, mouseArgs.Y, out var worldXAfter, out var worldYAfter);
        worldXAfter.ShouldBe(worldXBefore, tolerance: 0.001);
        worldYAfter.ShouldBe(worldYBefore, tolerance: 0.001);
        mouseArgs.Handled.ShouldBeTrue();
        raised.ShouldBe(1);
    }

    [Fact]
    public void HandleMouseWheel_PanScroll_MovesTheContentWithTheFingersAndDoesNotZoom()
    {
        var (controller, camera, _, zoomController) = CreateSut();
        camera.Zoom = 2f;
        camera.X = 100;
        camera.Y = 50;
        var raised = 0;
        controller.CameraChanged += () => raised++;

        // Delta is set too, to show a pan scroll ignores it.
        var mouseArgs = new GumMouseEventArgs { X = 300, Y = 200, Delta = 120, IsPanScroll = true, PanX = 40, PanY = -20 };
        controller.HandleMouseWheel(mouseArgs);

        // Content moving 40 screen pixels right at 2x zoom means the camera moves 20 world units left.
        camera.X.ShouldBe(80);
        camera.Y.ShouldBe(60);
        zoomController.Verify(z => z.ZoomIn(), Times.Never);
        zoomController.Verify(z => z.ZoomOut(), Times.Never);
        mouseArgs.Handled.ShouldBeTrue();
        raised.ShouldBe(1);
    }

    [Fact]
    public void HandleMouseWheel_ScrollDown_CallsZoomOut()
    {
        var (controller, camera, _, zoomController) = CreateSut();

        controller.HandleMouseWheel(new GumMouseEventArgs { X = 300, Y = 200, Delta = -120 });

        zoomController.Verify(z => z.ZoomOut(), Times.Once);
        zoomController.Verify(z => z.ZoomIn(), Times.Never);
    }

    [Fact]
    public void HandleMouseWheel_WithManySmallTrackpadDeltas_OnlyZoomsOnceTheyReachAFullNotch()
    {
        // A trackpad's two-finger scroll reports many small-delta wheel events per second rather
        // than one 120-unit notch per event (see WheelZoomAccumulator). Without throttling by
        // magnitude, every one of those events would still fire a full zoom step.
        var (controller, _, _, zoomController) = CreateSut();

        for (int i = 0; i < 9; i++)
        {
            controller.HandleMouseWheel(new GumMouseEventArgs { X = 300, Y = 200, Delta = 12 });
        }
        zoomController.Verify(z => z.ZoomIn(), Times.Never);

        controller.HandleMouseWheel(new GumMouseEventArgs { X = 300, Y = 200, Delta = 12 });
        zoomController.Verify(z => z.ZoomIn(), Times.Once);
    }

    [Fact]
    public void HandleMouseWheel_BeforeReachingAFullNotch_StillMarksTheEventHandledButDoesNotRaiseCameraChanged()
    {
        var (controller, camera, _, zoomController) = CreateSut();
        var originalX = camera.X;
        var originalY = camera.Y;
        var raised = 0;
        controller.CameraChanged += () => raised++;

        var mouseArgs = new GumMouseEventArgs { X = 300, Y = 200, Delta = 12 };
        controller.HandleMouseWheel(mouseArgs);

        zoomController.Verify(z => z.ZoomIn(), Times.Never);
        zoomController.Verify(z => z.ZoomOut(), Times.Never);
        camera.X.ShouldBe(originalX);
        camera.Y.ShouldBe(originalY);
        raised.ShouldBe(0);
        mouseArgs.Handled.ShouldBeTrue();
    }

    [Fact]
    public void HandleMouseWheel_AtTheZoomLimit_LeavesTheCameraWhereItIsAndStillRaisesCameraChanged()
    {
        (CameraController controller, Camera camera, _, Mock<IZoomController> zoomController) = CreateSut();
        camera.Zoom = 16f;
        camera.X = 100;
        camera.Y = 50;
        int raised = 0;
        controller.CameraChanged += () => raised++;

        // ZoomIn at the largest level changes nothing, so the zoom stays put.
        controller.HandleMouseWheel(new GumMouseEventArgs { X = 300, Y = 200, Delta = 120 });

        zoomController.Verify(z => z.ZoomIn(), Times.Once);
        camera.Zoom.ShouldBe(16f);
        camera.X.ShouldBe(100);
        camera.Y.ShouldBe(50);
        raised.ShouldBe(1);
    }

    [Fact]
    public void HandleMouseWheel_ThreeNotchesInOneEvent_StepsOnce_AndTheCarriedNotchesStepOnLaterEvents()
    {
        (CameraController controller, _, _, Mock<IZoomController> zoomController) = CreateSut();

        controller.HandleMouseWheel(new GumMouseEventArgs { X = 300, Y = 200, Delta = 360 });
        zoomController.Verify(z => z.ZoomIn(), Times.Once);

        controller.HandleMouseWheel(new GumMouseEventArgs { X = 300, Y = 200, Delta = 1 });
        zoomController.Verify(z => z.ZoomIn(), Times.Exactly(2));
    }

    [Fact]
    public void HandleMouseWheel_ZoomOut_KeepsWorldPointUnderCursorFixed()
    {
        (CameraController controller, Camera camera, _, Mock<IZoomController> zoomController) = CreateSut();
        camera.Zoom = 2f;
        camera.X = 40;
        camera.Y = 30;
        zoomController.Setup(z => z.ZoomOut()).Callback(() => camera.Zoom = 1.5f);
        GumMouseEventArgs mouseArgs = new GumMouseEventArgs { X = 500, Y = 100, Delta = -120 };
        camera.ScreenToWorld(mouseArgs.X, mouseArgs.Y, out float worldXBefore, out float worldYBefore);

        controller.HandleMouseWheel(mouseArgs);

        camera.ScreenToWorld(mouseArgs.X, mouseArgs.Y, out float worldXAfter, out float worldYAfter);
        worldXAfter.ShouldBe(worldXBefore, tolerance: 0.001);
        worldYAfter.ShouldBe(worldYBefore, tolerance: 0.001);
    }

    [Fact]
    public void HandleKeyPress_ZoomCameraOut_CallsZoomOutWithoutMovingTheCamera()
    {
        // Hotkey zoom has no cursor to hold still: it changes the zoom about the camera's own origin.
        (CameraController controller, Camera camera, _, Mock<IZoomController> zoomController) = CreateSut();
        zoomController.Setup(z => z.ZoomOut()).Callback(() => camera.Zoom = 0.5f);
        camera.X = 100;
        camera.Y = 50;
        int raised = 0;
        controller.CameraChanged += () => raised++;

        controller.HandleKeyPress(new GumKeyEventArgs { Key = GumKey.Subtract });

        zoomController.Verify(z => z.ZoomOut(), Times.Once);
        zoomController.Verify(z => z.ZoomIn(), Times.Never);
        camera.X.ShouldBe(100);
        camera.Y.ShouldBe(50);
        raised.ShouldBe(1);
    }

    [Fact]
    public void HandleMouseWheel_DuringAMiddleButtonPan_ZoomsAndThePanContinuesFromTheZoomedCamera()
    {
        (CameraController controller, Camera camera, _, Mock<IZoomController> zoomController) = CreateSut();
        zoomController.Setup(z => z.ZoomIn()).Callback(() => camera.Zoom = 2f);
        controller.HandleMouseDown(new GumMouseEventArgs { X = 100, Y = 100, Button = GumMouseButton.Middle });

        controller.HandleMouseWheel(new GumMouseEventArgs { X = 100, Y = 100, Delta = 120 });
        float zoomedX = camera.X;
        controller.HandleMouseMove(new GumMouseEventArgs { X = 140, Y = 100, Button = GumMouseButton.Middle });

        controller.IsPanning.ShouldBeTrue();
        camera.X.ShouldBe(zoomedX - 40 / 2f);
    }

    /// <summary>A click still waiting for a frame is handled against the camera it was made with.</summary>
    [Theory]
    [InlineData("wheel")]
    [InlineData("pan scroll")]
    [InlineData("middle drag")]
    [InlineData("hotkey")]
    public void CameraChanging_IsRaisedBeforeTheCameraMoves(string input)
    {
        (CameraController controller, Camera camera, _, Mock<IZoomController> zoomController) = CreateSut();
        zoomController.Setup(z => z.ZoomIn()).Callback(() => camera.Zoom *= 2);
        controller.HandleMouseDown(new GumMouseEventArgs { X = 100, Y = 100, Button = GumMouseButton.Middle });
        (float X, float Y, float Zoom) before = (camera.X, camera.Y, camera.Zoom);
        List<(float X, float Y, float Zoom)> raisedAt = new List<(float X, float Y, float Zoom)>();
        controller.CameraChanging += () => raisedAt.Add((camera.X, camera.Y, camera.Zoom));

        switch (input)
        {
            case "wheel":
                controller.HandleMouseWheel(new GumMouseEventArgs { X = 100, Y = 100, Delta = 120 });
                break;
            case "pan scroll":
                controller.HandleMouseWheel(new GumMouseEventArgs { X = 100, Y = 100, IsPanScroll = true, PanX = 30, PanY = 10 });
                break;
            case "middle drag":
                controller.HandleMouseMove(new GumMouseEventArgs { X = 130, Y = 90, Button = GumMouseButton.Middle });
                break;
            case "hotkey":
                controller.HandleKeyPress(new GumKeyEventArgs { Key = GumKey.Left });
                break;
        }

        (camera.X, camera.Y, camera.Zoom).ShouldNotBe(before);
        raisedAt.ShouldBe(new[] { before });
    }

    [Fact]
    public void CameraChanging_ThatThrowsAtTheRelease_StillEndsThePan()
    {
        (CameraController controller, _, _, _) = CreateSut();
        controller.HandleMouseDown(new GumMouseEventArgs { X = 100, Y = 100, Button = GumMouseButton.Middle });
        controller.CameraChanging += () => throw new InvalidOperationException("a click failed");

        Should.Throw<InvalidOperationException>(() =>
            controller.HandleMouseUp(new GumMouseEventArgs { X = 100, Y = 100, Button = GumMouseButton.Middle }));

        controller.IsPanning.ShouldBeFalse();
    }
}
