using System;
using Gum.Input;
using RenderingLibrary;
using Gum.Managers;

namespace Gum.Plugins.InternalPlugins.EditorTab.Services;

/// <summary>
/// Camera pan and zoom from mouse and hotkey input, shared by the wireframe canvas and the
/// texture-coordinate canvas: middle-drag, Space+left-drag or a pan scroll (macOS trackpad) pans,
/// the wheel zooms toward the cursor, and the camera hotkeys step position and zoom. Framework-neutral - each canvas
/// translates its own input into <see cref="GumMouseEventArgs"/>/<see cref="GumKeyEventArgs"/>
/// and forwards them here.
/// </summary>
public class CameraController
{
    // Set by Initialize, which each canvas calls right after construction.
    Camera Camera
    {
        get;
        set;
    } = null!;

    IZoomController _zoomController = null!;
    readonly WheelZoomAccumulator _wheelZoomAccumulator = new();
    IAnimatedZoomController? _animatedZoomController;
    IZoomAnimator? _zoomAnimator;
    (float X, float Y, float Zoom) _animatedCamera;
    (float X, float Y) _zoomAnchor;

    int _lastMouseX;
    int _lastMouseY;
    bool _isPanning;
    bool _isSpaceDown;
    bool _isSpacePanning;

    public event Action? CameraChanged;

    /// <summary>
    /// Raised before anything here can move or zoom the camera, and before a pan starts or ends. A click still
    /// waiting for a frame was made on the canvas as it looks now, and is ignored while <see cref="IsPanning"/>,
    /// so a canvas handles it here. The press that starts a Space pan is part of the pan, so that start does not
    /// raise this.
    /// </summary>
    public event Action? CameraChanging;

    IHotkeyManager _hotkeyManager = null!;

    /// <summary>Whether a middle-button or Space+left-button drag is currently panning the camera.</summary>
    public bool IsPanning => _isPanning;

    /// <summary>Binds the controller to the camera it moves and the zoom steps it drives.</summary>
    public void Initialize(Camera camera, IZoomController zoomController, IHotkeyManager hotkeyManager)
    {
        _hotkeyManager = hotkeyManager;
        _zoomController = zoomController;
        Camera = camera;
    }

    /// <summary>Whether a wheel zoom is still easing toward its committed level.</summary>
    public bool IsZoomAnimating => _zoomAnimator?.IsAnimating == true;

    /// <summary>
    /// Makes wheel zoom ease toward each committed level over a few frames instead of jumping to it.
    /// The canvas then calls <see cref="AdvanceZoomAnimation"/> once per frame. Without this call the
    /// wheel snaps, as the texture-coordinate canvas still does.
    /// </summary>
    public void EnableWheelZoomAnimation(IAnimatedZoomController zoomController, TimeProvider timeProvider)
    {
        _zoomController = zoomController;
        _animatedZoomController = zoomController;
        _zoomAnimator = new ZoomAnimator(() => Camera.Zoom, ApplyAnimatedZoom, timeProvider);
    }

    /// <summary>
    /// Moves a wheel zoom one frame closer to its committed level. The canvas calls this once per
    /// frame, before reading input, so selection and drags see this frame's camera. A camera moved or
    /// zoomed by anything else since the last frame ends the animation on the committed zoom.
    /// </summary>
    public void AdvanceZoomAnimation()
    {
        if (!IsZoomAnimating)
        {
            return;
        }
        CameraChanging?.Invoke();
        if (StopZoomAnimationIfCameraMovedElsewhere())
        {
            return;
        }
        _zoomAnimator?.Tick();
    }

    /// <summary>Jumps an animating wheel zoom straight to its committed level, holding the point under the cursor.</summary>
    public void FinishZoomAnimation()
    {
        if (IsZoomAnimating)
        {
            CameraChanging?.Invoke();
            _zoomAnimator?.Finish();
        }
    }

    public void HandleMouseWheel(GumMouseEventArgs e)
    {
        e.Handled = true;
        CameraChanging?.Invoke();

        if (e.IsPanScroll)
        {
            Camera.X -= e.PanX / Camera.Zoom;
            Camera.Y -= e.PanY / Camera.Zoom;
            RaiseCameraChanged();
            return;
        }

        int step = _wheelZoomAccumulator.Consume(e.Delta);
        if (step == 0)
        {
            return;
        }

        if (_zoomAnimator != null && _animatedZoomController != null)
        {
            StopZoomAnimationIfCameraMovedElsewhere();
            float shownZoom = Camera.Zoom;
            StepZoom(step);
            // The step committed a level and showed it; put back what is shown and ease there.
            _animatedZoomController.ApplyCameraZoom(shownZoom);
            float target = _animatedZoomController.CommittedZoom;
            if (target != shownZoom)
            {
                if (_zoomAnimator.IsAnimating)
                {
                    MoveZoomPivot(e.X, e.Y);
                }
                else
                {
                    Camera.ScreenToWorld(e.X, e.Y, out float anchorX, out float anchorY);
                    _zoomAnchor = (anchorX, anchorY);
                    _animatedCamera = (Camera.X, Camera.Y, Camera.Zoom);
                }
                _zoomAnimator.Retarget(target, e.X, e.Y);
                return;
            }
            RaiseCameraChanged();
            return;
        }

        ZoomAbout(e.X, e.Y, () => StepZoom(step));
    }

    private void StepZoom(int step)
    {
        if (step < 0)
        {
            _zoomController.ZoomOut();
        }
        else
        {
            _zoomController.ZoomIn();
        }
    }

    // Holds the anchor world point at the pivot. The anchor is tracked exactly rather than read back
    // from the screen each frame: the camera rounds its position to whole pixels, so reading it back
    // would let the held point drift a pixel at a time.
    private void ApplyAnimatedZoom(float pivotX, float pivotY, float zoom)
    {
        float oldZoom = Camera.Zoom;
        _animatedZoomController!.ApplyCameraZoom(zoom);
        Camera.X = _zoomAnchor.X + (Camera.X - _zoomAnchor.X) * oldZoom / zoom;
        Camera.Y = _zoomAnchor.Y + (Camera.Y - _zoomAnchor.Y) * oldZoom / zoom;
        _animatedCamera = (Camera.X, Camera.Y, Camera.Zoom);
        CameraChanged?.Invoke();
    }

    // The world point under the pivot moves by the pivot's screen move at the shown zoom.
    private void MoveZoomPivot(float pivotX, float pivotY)
    {
        if (_zoomAnimator?.IsAnimating == true)
        {
            _zoomAnchor = (_zoomAnchor.X + (pivotX - _zoomAnimator.PivotX) / Camera.Zoom,
                _zoomAnchor.Y + (pivotY - _zoomAnimator.PivotY) / Camera.Zoom);
            _zoomAnimator.MovePivot(pivotX, pivotY);
        }
    }

    // Changes the zoom while keeping the world point under the screen point where it is.
    private void ZoomAbout(float screenX, float screenY, Action changeZoom)
    {
        Camera.ScreenToWorld(screenX, screenY, out float worldX, out float worldY);
        float differenceX = Camera.X - worldX;
        float differenceY = Camera.Y - worldY;
        float oldZoom = Camera.Zoom;

        changeZoom();

        Camera.X = worldX + differenceX * oldZoom / Camera.Zoom;
        Camera.Y = worldY + differenceY * oldZoom / Camera.Zoom;

        RaiseCameraChanged();
    }

    // Raised for every other camera change this controller makes. It records the camera, so the next
    // animation frame can tell a change made elsewhere from its own, and moves the zoom anchor with a
    // pan, which shifts the world under the pivot by exactly the camera's move.
    private void RaiseCameraChanged()
    {
        _zoomAnchor = (_zoomAnchor.X + Camera.X - _animatedCamera.X, _zoomAnchor.Y + Camera.Y - _animatedCamera.Y);
        _animatedCamera = (Camera.X, Camera.Y, Camera.Zoom);
        CameraChanged?.Invoke();
    }

    private bool StopZoomAnimationIfCameraMovedElsewhere()
    {
        if (_zoomAnimator?.IsAnimating != true || (Camera.X, Camera.Y, Camera.Zoom) == _animatedCamera)
        {
            return false;
        }

        _zoomAnimator.Cancel();
        // A committed level change already shows its zoom; a position change alone (an element's
        // remembered camera, a scroll bar) still shows the in-between zoom, so show the committed one.
        if (Camera.Zoom == _animatedCamera.Zoom)
        {
            _animatedZoomController!.ApplyCameraZoom(_zoomAnimator.Target);
            RaiseCameraChanged();
        }
        return true;
    }

    public void HandleMouseDown(GumMouseEventArgs e)
    {
        if (e.Button == GumMouseButton.Middle || (e.Button == GumMouseButton.Left && _isSpaceDown))
        {
            if (e.Button == GumMouseButton.Middle)
            {
                CameraChanging?.Invoke();
            }
            _isPanning = true;
            _isSpacePanning = e.Button == GumMouseButton.Left;
            _lastMouseX = e.X;
            _lastMouseY = e.Y;
        }
    }

    public void HandleMouseUp(GumMouseEventArgs e)
    {
        if (e.Button == GumMouseButton.Middle || (e.Button == GumMouseButton.Left && _isSpacePanning))
        {
            EndPan();
        }
    }

    /// <summary>Ends a pan in progress when the canvas loses the mouse capture, as releasing the button does.</summary>
    public void HandleMouseCaptureLost() => EndPan();

    private void EndPan()
    {
        try
        {
            if (_isPanning)
            {
                CameraChanging?.Invoke();
            }
        }
        finally
        {
            // A click that fails to be handled must not leave the camera following the pointer.
            _isPanning = false;
            _isSpacePanning = false;
        }
    }

    public void HandleMouseMove(GumMouseEventArgs e)
    {
        MoveZoomPivot(e.X, e.Y);

        // _isPanning (set/cleared only by HandleMouseDown/HandleMouseUp) is the source of truth for
        // whether a drag is in progress, rather than e.Button alone: a move event can report the
        // middle button as currently held without HandleMouseDown having run first for this press
        // (e.g. a stray/synchronized move), in which case _lastMouseX/Y would still be the position
        // from the end of a previous, already-released drag, and the whole idle-period distance
        // would get applied as one jump.
        bool isPanningButtonHeld = e.Button == GumMouseButton.Middle || (e.Button == GumMouseButton.Left && _isSpacePanning);
        if (_isPanning && isPanningButtonHeld)
        {
            CameraChanging?.Invoke();
            int xChange = e.X - _lastMouseX;
            int yChange = e.Y - _lastMouseY;

            Camera.Position.X -= xChange / Camera.Zoom;
            Camera.Position.Y -= yChange / Camera.Zoom;

            if (xChange != 0 || yChange != 0)
            {
                RaiseCameraChanged();
            }

            _lastMouseX = e.X;
            _lastMouseY = e.Y;
        }
        else if (_isPanning && e.Button == GumMouseButton.None)
        {
            // The release happened off the canvas and never reached HandleMouseUp (no mouse
            // capture on WPF), so a move with nothing held is the only signal the drag is over.
            EndPan();
        }
    }

    /// <summary>Tracks Space release so a left-button pan that Space started stops, mid-drag if needed.</summary>
    public void HandleKeyUp(GumKeyEventArgs e)
    {
        if (e.Key == GumKey.Space)
        {
            _isSpaceDown = false;
            if (_isSpacePanning)
            {
                EndPan();
            }
        }
    }

    /// <summary>
    /// Forgets Space when the canvas loses keyboard focus or its window deactivates: the release
    /// lands elsewhere and never reaches <see cref="HandleKeyUp"/>. Ends a Space pan in progress.
    /// </summary>
    public void HandleFocusLost()
    {
        _isSpaceDown = false;
        if (_isSpacePanning)
        {
            EndPan();
        }
    }

    /// <summary>Tracks Space for panning, and moves or zooms the camera for its hotkeys.</summary>
    public void HandleKeyPress(GumKeyEventArgs e)
    {
        CameraChanging?.Invoke();
        if (e.Key == GumKey.Space)
        {
            _isSpaceDown = true;
        }

        if (_hotkeyManager.MoveCameraLeft.IsPressed(e))
        {
            Camera.X -= 10 / Camera.Zoom;
            RaiseCameraChanged();
        }
        if (_hotkeyManager.MoveCameraRight.IsPressed(e))
        {
            Camera.X += 10 / Camera.Zoom;
            RaiseCameraChanged();
        }
        if (_hotkeyManager.MoveCameraUp.IsPressed(e))
        {
            Camera.Y -= 10 / Camera.Zoom;
            RaiseCameraChanged();
        }
        if (_hotkeyManager.MoveCameraDown.IsPressed(e))
        {
            Camera.Y += 10 / Camera.Zoom;
            RaiseCameraChanged();
        }

        if (_hotkeyManager.ZoomCameraIn.IsPressed(e) || _hotkeyManager.ZoomCameraInAlternative.IsPressed(e))
        {
            _zoomAnimator?.Cancel();
            _zoomController.ZoomIn();
            RaiseCameraChanged();
        }

        if (_hotkeyManager.ZoomCameraOut.IsPressed(e) || _hotkeyManager.ZoomCameraOutAlternative.IsPressed(e))
        {
            _zoomAnimator?.Cancel();
            _zoomController.ZoomOut();
            RaiseCameraChanged();
        }
    }
}
