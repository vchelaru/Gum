using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Plugins.TextureCoordinates;
using InputLibrary;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Shouldly;
using XnaAndWinforms;
using XnaKeys = Microsoft.Xna.Framework.Input.Keys;

namespace Gum.Avalonia.Tests;

/// <summary>
/// The Avalonia canvas host: the shared device comes up without a window, the neutral frame
/// loop draws into its render target and reads it back, and the input adapter maps Avalonia
/// input to the polled contract. Device tests need a display and a GL driver, so they are
/// skipped on a headless machine and on CI runners unless <c>GUM_RUN_CANVAS_DEVICE_TESTS=1</c>
/// opts in (the Linux CI job does, under Xvfb with Mesa's software GL). A GPU-less runner is not
/// merely slow: KNI's device creation fails there and the half-built device's finalizer crashes
/// the whole test host. They never run on macOS (see <see cref="TestEnvironment.CanCreateDeviceInProcess"/>).
/// </summary>
public class CanvasHostTests
{
    private const string SkipReason = "needs a display and a GL driver, and not macOS; set GUM_RUN_CANVAS_DEVICE_TESTS=1 to run on CI";

    private static bool HasDisplay => TestEnvironment.CanCreateDeviceInProcess("GUM_RUN_CANVAS_DEVICE_TESTS");

    private static void OnUiThread(Action action) => DeviceTestThread.Run(action);

    private sealed class ClearingClient : IRenderTargetFrameClient
    {
        private readonly GraphicsDevice _device;
        public byte[]? Pixels;
        public int Width;
        public int Height;
        public string? LastError;

        public ClearingClient(GraphicsDevice device)
        {
            _device = device;
        }

        public void PreDrawUpdate() { }
        public void Draw() => _device.Clear(new Color(200, 30, 10, 255));
        public void Present(RenderTarget2D renderTarget)
        {
            Width = renderTarget.Width;
            Height = renderTarget.Height;
            Pixels = new byte[Width * Height * 4];
            renderTarget.GetData(Pixels);
        }
        public void ShowError(string? message) => LastError = message;
        public void ReportError(Exception exception) => LastError = exception.ToString();
    }

    [Fact]
    public void FrameLoop_DrawsIntoTheSharedDevice_AndReadsBack()
    {
        Assert.SkipUnless(HasDisplay, SkipReason);

        OnUiThread(() =>
        {
            using GameRenderDeviceHost host = new GameRenderDeviceHost();
            RenderTargetFrameLoop loop = new RenderTargetFrameLoop(host, new FrameRateThrottle()) { DesiredFramesPerSecond = 0 };
            ClearingClient client = new ClearingClient(host.GraphicsDevice);

            bool rendered = loop.TryRenderFrame(64, 48, client);

            rendered.ShouldBeTrue(client.LastError);
            client.Width.ShouldBe(64);
            client.Height.ShouldBe(48);
            client.Pixels.ShouldNotBeNull();
            // SurfaceFormat.Color reads back as RGBA.
            client.Pixels[0].ShouldBe((byte)200);
            client.Pixels[1].ShouldBe((byte)30);
            client.Pixels[2].ShouldBe((byte)10);
            client.Pixels[3].ShouldBe((byte)255);
        });
    }

    // Lets every frame through and records the rate each one was checked against.
    private sealed class RecordingThrottle : IFrameRateThrottle
    {
        public List<float> Rates { get; } = new List<float>();

        public bool ShouldRenderFrame(double millisecondsSinceLastFrame, float desiredFramesPerSecond)
        {
            Rates.Add(desiredFramesPerSecond);
            return true;
        }
    }

    private sealed class ThrowingClient : IRenderTargetFrameClient
    {
        public bool IsThrowing = true;
        public void PreDrawUpdate() { }
        public void Draw()
        {
            if (IsThrowing)
            {
                throw new InvalidOperationException("draw failed");
            }
        }
        public void Present(RenderTarget2D renderTarget) { }
        public void ShowError(string? message) { }
        public void ReportError(Exception exception) { }
    }

    // #9312: a failed draw retries at the slow rate, and the frame after it draws again returns to
    // the desired rate.
    [Fact]
    public void FrameLoop_RetriesSlowlyWhileADrawFails_ThenReturnsToTheDesiredRate()
    {
        Assert.SkipUnless(HasDisplay, SkipReason);

        OnUiThread(() =>
        {
            using GameRenderDeviceHost host = new GameRenderDeviceHost();
            RecordingThrottle throttle = new RecordingThrottle();
            RenderTargetFrameLoop loop = new RenderTargetFrameLoop(host, throttle) { DesiredFramesPerSecond = 30 };
            ThrowingClient client = new ThrowingClient();

            loop.TryRenderFrame(64, 48, client).ShouldBeFalse();
            loop.TryRenderFrame(64, 48, client).ShouldBeFalse();
            client.IsThrowing = false;
            loop.TryRenderFrame(64, 48, client).ShouldBeTrue();
            loop.TryRenderFrame(64, 48, client).ShouldBeTrue();

            throttle.Rates.ShouldBe(new[] { 30f, 0.5f, 0.5f, 30f });
            loop.DesiredFramesPerSecond.ShouldBe(30f);
        });
    }

    [Fact]
    public void TwoHosts_ShareOneDevice()
    {
        Assert.SkipUnless(HasDisplay, SkipReason);

        OnUiThread(() =>
        {
            using GameRenderDeviceHost first = new GameRenderDeviceHost();
            using GameRenderDeviceHost second = new GameRenderDeviceHost();

            ReferenceEquals(first.GraphicsDevice, second.GraphicsDevice).ShouldBeTrue();
            first.Services.GetService(typeof(IGraphicsDeviceService)).ShouldNotBeNull();
        });
    }

    // #5259: disposing the device runs SDL_Quit and tears down the GL context, which sometimes
    // never returns under Xvfb and Mesa. The device lives for the process, so releasing the last
    // host must leave it for the next one.
    [Fact]
    public void ReleasingTheLastHost_KeepsTheSharedDevice()
    {
        Assert.SkipUnless(HasDisplay, SkipReason);

        OnUiThread(() =>
        {
            // The editor canvas of an earlier canvas scenario keeps its reference for the run, and
            // then this host is not the last one.
            int referencesBefore = GameRenderDeviceHost.ReferenceCount;
            GraphicsDevice device;
            using (GameRenderDeviceHost first = new GameRenderDeviceHost())
            {
                device = first.GraphicsDevice;
            }
            GameRenderDeviceHost.ReferenceCount.ShouldBe(referencesBefore);

            using GameRenderDeviceHost second = new GameRenderDeviceHost();

            second.GraphicsDevice.ShouldBeSameAs(device);
            device.IsDisposed.ShouldBeFalse();
        });
    }

    // Plugin StartUp builds the canvas control long before anything renders, and a machine
    // without GL cannot even attempt device creation safely (see the class remarks), so the
    // control must stay device-free until it first draws or is asked for the device.
    [AvaloniaFact]
    public void Control_DoesNotCreateTheDevice_UntilItIsUsed()
    {
        int referencesBefore = GameRenderDeviceHost.ReferenceCount;

        using AvaloniaGraphicsDeviceControl control = new AvaloniaGraphicsDeviceControl(new CanvasRedrawScheduler(TimeProvider.System));

        GameRenderDeviceHost.ReferenceCount.ShouldBe(referencesBefore);
    }

    // Creating the device pumps the UI dispatcher, so the frame timer can tick while the first
    // device host is still being built. That tick must skip, not build a second one.
    [AvaloniaFact]
    public void Control_FrameTickDuringDeviceCreation_DoesNotCreateASecondDeviceHost()
    {
        int factoryCalls = 0;
        AvaloniaGraphicsDeviceControl? control = null;
        control = new AvaloniaGraphicsDeviceControl(
            new CanvasRedrawScheduler(TimeProvider.System),
            () =>
            {
                factoryCalls++;
                if (factoryCalls == 1)
                {
                    control!.HandleRenderFrame();
                }
                return new FailingDeviceHost();
            },
            isSharedDeviceReady: () => true);

        control.HandleRenderFrame();

        factoryCalls.ShouldBe(1);
        control.Dispose();
    }

    // A caller other than the frame tick that asks for the device mid-creation cannot wait, and
    // must not get a second device either. No such caller runs at startup today (traced on a launch).
    [AvaloniaFact]
    public void Control_DeviceRequestDuringDeviceCreation_Throws_WithoutCreatingASecondDeviceHost()
    {
        int factoryCalls = 0;
        InvalidOperationException? nested = null;
        AvaloniaGraphicsDeviceControl? control = null;
        control = new AvaloniaGraphicsDeviceControl(
            new CanvasRedrawScheduler(TimeProvider.System),
            () =>
            {
                factoryCalls++;
                if (factoryCalls == 1)
                {
                    nested = Should.Throw<InvalidOperationException>(() => control!.RenderDeviceHost);
                }
                return new FailingDeviceHost();
            },
            isSharedDeviceReady: () => true);

        IRenderDeviceHost host = control.RenderDeviceHost;

        host.ShouldBeOfType<FailingDeviceHost>();
        nested.ShouldNotBeNull();
        factoryCalls.ShouldBe(1);
        control.Dispose();
    }

    // The head creates the shared device after the startup project loads, in steps that let the
    // UI run in between (and the creation itself pumps the dispatcher). A frame tick before it
    // exists, or while it is being created, must not create it in one blocking go.
    [AvaloniaFact]
    public void Control_FrameTick_TakesTheDevice_OnlyOnceTheSharedDeviceExists()
    {
        int factoryCalls = 0;
        bool isSharedDeviceReady = false;
        using AvaloniaGraphicsDeviceControl control = new AvaloniaGraphicsDeviceControl(
            new CanvasRedrawScheduler(TimeProvider.System),
            () =>
            {
                factoryCalls++;
                return new FailingDeviceHost();
            },
            () => isSharedDeviceReady);

        control.HandleRenderFrame();
        factoryCalls.ShouldBe(0);

        isSharedDeviceReady = true;
        control.HandleRenderFrame();
        factoryCalls.ShouldBe(1);
    }

    // A device host whose surface never comes up, so a frame stops before touching a device.
    private sealed class FailingDeviceHost : ISharedRenderDeviceHost
    {
        public GraphicsDevice GraphicsDevice => throw new NotSupportedException();
        public IServiceProvider Services => throw new NotSupportedException();
        public RenderTarget2D? RenderTarget => null;
        public event Action<int, int>? RenderTargetRecreated { add { } remove { } }
        public void EnsureSurfaceSize(int surfaceWidth, int surfaceHeight, RenderingError error) => error.Message = "no surface";
        public void Dispose() { }
    }

    // The bitmap needs the Avalonia platform, which the UI thread session provides.
    [AvaloniaFact]
    public void RenderSurface_CopiesRgbaIntoTheBitmap()
    {
        using AvaloniaRenderSurface surface = new AvaloniaRenderSurface();
        surface.Resize(2, 1);
        surface.RawImageBuffer[0] = 1;
        surface.RawImageBuffer[1] = 2;
        surface.RawImageBuffer[2] = 3;
        surface.RawImageBuffer[3] = 4;

        surface.Push(SurfaceFormat.Color);

        surface.Bitmap.ShouldNotBeNull();
        surface.Bitmap.PixelSize.Width.ShouldBe(2);
        Should.Throw<NotSupportedException>(() => surface.Push(SurfaceFormat.Bgra32));
    }

    // Gum draws with non-premultiplied blending, which leaves alpha below 255 wherever translucent
    // content lands on the canvas's opaque background. Shown as-is, the window behind the canvas
    // bleeds through those pixels, so an opaque frame must push alpha 255 with the color unchanged.
    [AvaloniaTheory]
    [InlineData(true, 255)]
    [InlineData(false, 200)]
    public void RenderSurface_Push_ForcesAlphaOpaque_OnlyWhenAsked(bool forceOpaque, int expectedAlpha)
    {
        using AvaloniaRenderSurface surface = new AvaloniaRenderSurface();
        surface.Resize(1, 1);
        surface.RawImageBuffer[0] = 51;
        surface.RawImageBuffer[1] = 52;
        surface.RawImageBuffer[2] = 53;
        surface.RawImageBuffer[3] = 200;

        surface.Push(SurfaceFormat.Color, forceOpaque);

        surface.Bitmap.ShouldNotBeNull();
        using global::Avalonia.Platform.ILockedFramebuffer framebuffer = surface.Bitmap.Lock();
        byte[] pixel = new byte[4];
        System.Runtime.InteropServices.Marshal.Copy(framebuffer.Address, pixel, 0, 4);
        pixel.ShouldBe(new byte[] { 51, 52, 53, (byte)expectedAlpha });
    }

    // The Texture Coordinates canvas draws a texture over its opaque background, so its frames must
    // be shown opaque or the window bleeds through translucent texels (#5171). With no texture it
    // draws nothing, and forcing that transparent frame opaque would show black.
    [Fact]
    public void ImageRegionCanvas_DrawsOpaqueFrames_OnlyWhileShowingATexture()
    {
        Assert.SkipUnless(HasDisplay, SkipReason);

        OnUiThread(() =>
        {
            using ImageRegionCanvasControl control = new ImageRegionCanvasControl(new CanvasRedrawScheduler(TimeProvider.System));
            control.Core.DrawsOpaqueFrames.ShouldBeFalse();

            using Texture2D texture = new Texture2D(control.Core.SystemManagers.Renderer.GraphicsDevice!, 2, 2);
            control.Core.CurrentTexture = texture;
            control.Core.DrawsOpaqueFrames.ShouldBeTrue();

            control.Core.CurrentTexture = null;
            control.Core.DrawsOpaqueFrames.ShouldBeFalse();
        });
    }

    // #4811 (Avalonia parity with the WPF fix in #4681/#4682): the bitmap must always stay at 96
    // DPI regardless of display scale - Avalonia's compositor double-scales a Stretch.None-displayed
    // bitmap stamped at a non-96 DPI (github.com/AvaloniaUI/Avalonia/issues/17235), so the surface
    // must not vary its DPI stamp; physical-to-DIU scaling is instead the host control's job via
    // Stretch.Fill and explicit Width/Height (see AvaloniaGraphicsDeviceControl).
    [AvaloniaFact]
    public void RenderSurface_AlwaysStamps96Dpi_RegardlessOfSize()
    {
        using AvaloniaRenderSurface surface = new AvaloniaRenderSurface();

        surface.Resize(4, 3);

        surface.Bitmap.ShouldNotBeNull();
        surface.Bitmap.Dpi.X.ShouldBe(96);
        surface.Bitmap.Dpi.Y.ShouldBe(96);
    }

    [Theory]
    [InlineData(Key.A, XnaKeys.A)]
    [InlineData(Key.D1, XnaKeys.D1)]
    [InlineData(Key.Return, XnaKeys.Enter)]
    [InlineData(Key.LeftCtrl, XnaKeys.LeftControl)]
    [InlineData(Key.LeftShift, XnaKeys.LeftShift)]
    [InlineData(Key.Escape, XnaKeys.Escape)]
    [InlineData(Key.Delete, XnaKeys.Delete)]
    [InlineData(Key.OemPlus, XnaKeys.OemPlus)]
    [InlineData(Key.F5, XnaKeys.F5)]
    // Cmd on macOS; the texture-coordinate nudge reads it to stand aside for Cmd+Arrow (#5540).
    [InlineData(Key.LWin, XnaKeys.LeftWindows)]
    [InlineData(Key.RWin, XnaKeys.RightWindows)]
    public void InputAdapter_MapsAvaloniaKeysToXnaKeys(Key avaloniaKey, XnaKeys expected)
    {
        AvaloniaInputHostAdapter.ToXnaKey(avaloniaKey).ShouldBe(expected);
    }

    [AvaloniaFact]
    public void InputAdapter_ForgetsThePointerPosition_WhenThePointerLeavesTheControl()
    {
        // The canvas polls the position to decide whether the cursor is over it. A last in-bounds
        // position lingering after the pointer left read as "still over the canvas" and cleared the
        // tree's hover highlight every frame (#4694).
        global::Avalonia.Controls.Border control = new global::Avalonia.Controls.Border { Width = 100, Height = 80, Background = global::Avalonia.Media.Brushes.Red };
        global::Avalonia.Controls.Window window = new global::Avalonia.Controls.Window
        {
            Width = 300,
            Height = 300,
            Content = new global::Avalonia.Controls.Canvas { Children = { control } },
        };
        window.Show();
        window.UpdateLayout();
        AvaloniaInputHostAdapter adapter = new AvaloniaInputHostAdapter(control);

        window.MouseMove(new global::Avalonia.Point(10, 10));
        adapter.GetPointerState().X.ShouldBe(10);

        window.MouseMove(new global::Avalonia.Point(200, 200));
        adapter.GetPointerState().X.ShouldBe(-1);
        adapter.GetPointerState().Y.ShouldBe(-1);
        window.Close();
    }

    [AvaloniaFact]
    public void InputAdapter_TracksPointerPosition_DuringNativeDragOver()
    {
        // A native OS drag-and-drop (dragging a tree item or a file from Explorer onto the
        // canvas) does not raise PointerMoved on the control it's hovering. Without tracking
        // DragOver too, the position stays wherever the pointer was before the drag started,
        // so a dropped instance lands there instead of at the drop point (#4704).
        global::Avalonia.Controls.Border control = new global::Avalonia.Controls.Border { Width = 100, Height = 80, Background = global::Avalonia.Media.Brushes.Red };
        global::Avalonia.Controls.Window window = new global::Avalonia.Controls.Window
        {
            Width = 300,
            Height = 300,
            Content = new global::Avalonia.Controls.Canvas { Children = { control } },
        };
        DragDrop.SetAllowDrop(control, true);
        window.Show();
        window.UpdateLayout();
        AvaloniaInputHostAdapter adapter = new AvaloniaInputHostAdapter(control);
        DataTransfer data = new DataTransfer();

        window.DragDrop(new global::Avalonia.Point(40, 25), RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        window.DragDrop(new global::Avalonia.Point(40, 25), RawDragEventType.DragOver, data, DragDropEffects.Copy);

        adapter.GetPointerState().X.ShouldBe(40);
        adapter.GetPointerState().Y.ShouldBe(25);
        window.Close();
    }

    // The release of a button goes elsewhere once the canvas lost the pointer (Alt+Tab mid-drag).
    [AvaloniaFact]
    public void InputAdapter_ForgetsHeldButtons_WhenThePointerCaptureIsLost()
    {
        global::Avalonia.Controls.Border control = new global::Avalonia.Controls.Border { Width = 100, Height = 80, Background = global::Avalonia.Media.Brushes.Red };
        global::Avalonia.Controls.Window window = new global::Avalonia.Controls.Window { Width = 100, Height = 80, Content = control };
        window.Show();
        window.UpdateLayout();
        AvaloniaInputHostAdapter adapter = new AvaloniaInputHostAdapter(control);
        IPointer? pointer = null;
        control.PointerPressed += (_, e) => pointer = e.Pointer;

        window.MouseDown(new global::Avalonia.Point(40, 25), MouseButton.Left);
        adapter.GetPointerState().IsLeftDown.ShouldBeTrue();
        pointer!.Captured.ShouldBe(control);
        pointer.Capture(null);

        adapter.GetPointerState().IsLeftDown.ShouldBeFalse();
        window.Close();
    }

    // A key released while the canvas lacks focus, or while another app is active, never reaches
    // it, so held keys (Space for panning, Cmd for the arrow keys) are forgotten then (#5540).
    [AvaloniaFact]
    public void InputAdapter_ForgetsHeldKeys_WhenTheControlLosesFocusOrTheWindowDeactivates()
    {
        global::Avalonia.Controls.Border control = new global::Avalonia.Controls.Border { Width = 100, Height = 80, Focusable = true };
        global::Avalonia.Controls.Button other = new global::Avalonia.Controls.Button { Content = "other" };
        global::Avalonia.Controls.Window window = new global::Avalonia.Controls.Window
        {
            Width = 300,
            Height = 300,
            Content = new global::Avalonia.Controls.StackPanel { Children = { control, other } },
        };
        // Created before the control is in a window, as the canvases create theirs.
        AvaloniaInputHostAdapter adapter = new AvaloniaInputHostAdapter(control);
        int lostCount = 0;
        adapter.KeyboardInputLost += () => lostCount++;
        window.Show();
        window.UpdateLayout();

        control.Focus();
        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
        adapter.GetKeyboardState().IsKeyDown(XnaKeys.Space).ShouldBeTrue();
        other.Focus();

        adapter.GetKeyboardState().GetPressedKeys().ShouldBeEmpty();
        lostCount.ShouldBe(1);

        // The control no longer has focus, so only the window's deactivation (which a headless
        // window raises when hidden) can count here.
        window.Activate();
        global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        window.Hide();
        global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        lostCount.ShouldBe(2, "the window was deactivated");
        window.Close();
    }

    [AvaloniaFact]
    public void InputAdapter_ReportsPointerAndCursorOnTheControl()
    {
        global::Avalonia.Controls.Border control = new global::Avalonia.Controls.Border { Width = 100, Height = 80 };
        AvaloniaInputHostAdapter adapter = new AvaloniaInputHostAdapter(control);

        adapter.GetPointerState().X.ShouldBe(-1);
        adapter.GetKeyboardState().GetPressedKeys().ShouldBeEmpty();

        adapter.Cursor = CursorKind.SizeNS;

        adapter.Cursor.ShouldBe(CursorKind.SizeNS);
        control.Cursor.ShouldNotBeNull();
    }

    // #4811: the render target/surface are sized in physical pixels (DIU * RenderScaling); this
    // pins the pure conversion math. The live per-monitor scale can't be driven from a headless
    // test (Avalonia.Headless has no scaling knob), so the end-to-end wiring is a manual check.
    [Theory]
    [InlineData(800.0, 1.0, 800)]
    [InlineData(800.0, 2.0, 1600)]
    [InlineData(801.4, 1.0, 801)]
    [InlineData(0.0, 2.0, 1)]
    [InlineData(-5.0, 2.0, 1)]
    public void ToPhysicalPixelSize_ConvertsDiuSizeByDpiScale(double diuSize, double dpiScale, int expected)
    {
        AvaloniaGraphicsDeviceControl.ToPhysicalPixelSize(diuSize, dpiScale).ShouldBe(expected);
    }

    // #4852: a minimized window keeps IsVisible/IsEffectivelyVisible true, so without this check
    // the 60 Hz frame timer keeps rendering (and re-sizing the render target) while minimized.
    [Theory]
    [InlineData(true, WindowState.Normal, true)]
    [InlineData(true, WindowState.Maximized, true)]
    [InlineData(true, WindowState.FullScreen, true)]
    [InlineData(true, null, true)]
    [InlineData(true, WindowState.Minimized, false)]
    [InlineData(false, WindowState.Normal, false)]
    public void ShouldRenderFrame_SkipsHiddenAndMinimized(bool isEffectivelyVisible, WindowState? hostWindowState, bool expected)
    {
        AvaloniaGraphicsDeviceControl.ShouldRenderFrame(isEffectivelyVisible, hostWindowState).ShouldBe(expected);
    }

    // #4811: IInputHostControl.Width/Height and pointer positions must also convert from Avalonia's
    // DIU to physical pixels, or hit-testing/dragging desyncs from the (now correctly-sized)
    // rendered content by the display's scale factor - same defect as the WPF fix's second half
    // (#4681's "dragging moving objects at 2x the cursor's speed" symptom).
    [Theory]
    [InlineData(320.0, 1.0, 320)]
    [InlineData(320.0, 2.0, 640)]
    [InlineData(160.6, 1.0, 161)]
    [InlineData(0.0, 2.0, 0)]
    [InlineData(-50.0, 2.0, -100)]
    public void ToPhysicalPixels_ConvertsDiuValueByDpiScale(double diuValue, double dpiScale, int expected)
    {
        AvaloniaInputHostAdapter.ToPhysicalPixels(diuValue, dpiScale).ShouldBe(expected);
    }
}
