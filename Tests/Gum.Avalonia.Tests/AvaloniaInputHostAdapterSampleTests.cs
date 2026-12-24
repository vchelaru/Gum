using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Services;
using Gum.Avalonia.Shell;
using Gum.Input;
using Gum.Managers;
using Gum.Services;
using Gum.Wireframe;
using InputLibrary;
using Moq;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// What a canvas frame gets from <see cref="AvaloniaInputHostAdapter"/>: every press and release since the last
/// frame, in order, and one sample for any number of moves (#9819).
/// </summary>
public class AvaloniaInputHostAdapterSampleTests
{
    [AvaloniaFact]
    public void Moves_WithNoPressOrRelease_AreOneSample() => Run(canvas =>
    {
        canvas.Window.MouseDown(new Point(10, 10), MouseButton.Left);
        canvas.Frame();

        for (int x = 11; x <= 60; x++)
        {
            canvas.Window.MouseMove(new Point(x, 10), RawInputModifiers.LeftMouseButton);
        }

        canvas.Frame().ShouldBe(new[] { "60 down" });
        canvas.Frame().ShouldBe(new[] { "60 down" });
    });

    [AvaloniaFact]
    public void PressMoveRelease_InOneFrame_AreHandledInOrder_WithTheirOwnModifiers() => Run(canvas =>
    {
        canvas.Window.MouseMove(new Point(5, 10));
        canvas.Window.MouseMove(new Point(10, 10));
        canvas.Window.MouseDown(new Point(10, 10), MouseButton.Left, RawInputModifiers.Shift);
        canvas.Window.MouseMove(new Point(30, 10), RawInputModifiers.LeftMouseButton);
        canvas.Window.MouseMove(new Point(40, 10), RawInputModifiers.LeftMouseButton);
        canvas.Window.MouseUp(new Point(40, 10), MouseButton.Left, RawInputModifiers.Alt);
        canvas.Window.MouseMove(new Point(50, 10));

        canvas.Frame().ShouldBe(new[] { "10 up shift", "10 down shift", "40 down alt", "40 up alt", "50 up" });
        canvas.Modifiers.Replayed.ShouldBeNull();
    });

    [AvaloniaFact]
    public void LosingTheCapture_BetweenFrames_ReleasesTheButton() => Run(canvas =>
    {
        IPointer? pointer = null;
        canvas.Control.PointerPressed += (_, e) => pointer = e.Pointer;
        canvas.Window.MouseDown(new Point(10, 10), MouseButton.Left);

        pointer.ShouldNotBeNull().Capture(null);

        canvas.Frame().ShouldBe(new[] { "10 up", "10 down", "10 up" });
        canvas.Window.MouseMove(new Point(20, 10), RawInputModifiers.LeftMouseButton);
        canvas.Frame().ShouldBe(new[] { "20 up" });
    });

    [AvaloniaFact]
    public void PressOutsideTheCanvas_AddsNothing() => Run(canvas =>
    {
        canvas.Window.MouseDown(new Point(350, 250), MouseButton.Left);
        canvas.Window.MouseUp(new Point(350, 250), MouseButton.Left);

        canvas.Frame().ShouldBe(new[] { "-1 up" });
    });

    [AvaloniaFact]
    public void AThrowingSample_DropsTheRest_AndLeavesNoButtonDown() => Run(canvas =>
    {
        canvas.Frame();
        canvas.Window.MouseDown(new Point(10, 10), MouseButton.Left);
        canvas.Window.MouseUp(new Point(10, 10), MouseButton.Left);
        canvas.Window.MouseDown(new Point(10, 10), MouseButton.Left);
        canvas.DuringSample = () => throw new InvalidOperationException("sample");

        Should.Throw<InvalidOperationException>(() => canvas.Frame());
        canvas.DuringSample = null;

        canvas.Frame().ShouldBe(new[] { "10 up" });
        canvas.Window.MouseMove(new Point(20, 10), RawInputModifiers.LeftMouseButton);
        canvas.Frame().ShouldBe(new[] { "20 up" });
        canvas.Modifiers.Replayed.ShouldBeNull();
    });

    // A dialog's message loop draws frames, or deactivates the window, while the sample that opened it is handled.
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASampleThatOpensADialog_DropsTheRest_AndLeavesNoButtonDown(bool drawsAFrame) => Run(canvas =>
    {
        canvas.Frame();
        canvas.Window.MouseDown(new Point(10, 10), MouseButton.Left, RawInputModifiers.Shift);
        canvas.Window.MouseUp(new Point(10, 10), MouseButton.Left);
        canvas.Window.MouseDown(new Point(10, 10), MouseButton.Left);
        bool wasShiftDownInDialog = true;
        canvas.DuringSample = () =>
        {
            canvas.DuringSample = null;
            if (drawsAFrame)
            {
                canvas.Adapter.HandlePointerSamples(() => throw new InvalidOperationException("a sample inside a sample"));
            }
            else
            {
                // A headless window raises Deactivated when hidden.
                canvas.Window.Hide();
                Dispatcher.UIThread.RunJobs();
                canvas.Window.Show();
                Dispatcher.UIThread.RunJobs();
            }
            wasShiftDownInDialog = canvas.Modifiers.IsShiftDown;
        };

        canvas.Frame().Count.ShouldBe(1);

        wasShiftDownInDialog.ShouldBeFalse();
        canvas.Frame().ShouldBe(new[] { "10 up" });
        canvas.Window.MouseMove(new Point(20, 10), RawInputModifiers.LeftMouseButton);
        canvas.Frame().ShouldBe(new[] { "20 up" });
    });

    [AvaloniaFact]
    public void AKey_ActsAfterTheWaitingPressAndRelease() => Run(canvas =>
    {
        canvas.Frame();
        List<string> atKey = new List<string>();
        canvas.Hotkeys.Setup(h => h.PreviewKeyDownAppWide(It.IsAny<GumKeyEventArgs>(), It.IsAny<bool>(), It.IsAny<Gum.Undo.IUndoTarget?>()))
            .Callback(() => atKey.AddRange(canvas.Handled));

        canvas.Window.MouseDown(new Point(10, 10), MouseButton.Left);
        canvas.Window.MouseUp(new Point(10, 10), MouseButton.Left);
        canvas.Handled.Clear();
        canvas.Window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);

        atKey.ShouldBe(new[] { "10 up", "10 down", "10 up" });
        canvas.Frame().ShouldBe(new[] { "10 up" });
    });

    [AvaloniaTheory]
    [InlineData(0, true)]
    [InlineData(400, false)]
    public void TwoClicksInOneSlowFrame_AreADoubleClickOnlyWhenTheyWereQuick(int millisecondsBetween, bool expected) => Run(canvas =>
    {
        InputLibrary.Cursor cursor = new InputLibrary.Cursor();
        cursor.Initialize(canvas.Adapter, new CanvasDisplayScale());
        canvas.Control.Focus();
        canvas.Window.MouseDown(new Point(10, 10), MouseButton.Left);
        canvas.Window.MouseUp(new Point(10, 10), MouseButton.Left);
        Thread.Sleep(millisecondsBetween);
        canvas.Window.MouseDown(new Point(10, 10), MouseButton.Left);
        canvas.Window.MouseUp(new Point(10, 10), MouseButton.Left);

        int clicks = 0;
        int doubleClicks = 0;
        canvas.Adapter.HandlePointerSamples(() =>
        {
            cursor.Activity(currentTime: 5);
            clicks += cursor.PrimaryClick ? 1 : 0;
            doubleClicks += cursor.PrimaryDoubleClick ? 1 : 0;
        });

        clicks.ShouldBe(2);
        doubleClicks.ShouldBe(expected ? 1 : 0);
    });

    private static void Run(Action<TestCanvas> test)
    {
        TestCanvas canvas = new TestCanvas();
        try
        {
            test(canvas);
        }
        finally
        {
            canvas.Window.Close();
        }
    }

    // A 300x200 canvas in the window's top left corner that writes down each sample it handles.
    private sealed class TestCanvas
    {
        public TestCanvas()
        {
            Handled = new List<string>();
            Modifiers = new AvaloniaModifierKeyState();
            Hotkeys = new Mock<IHotkeyManager>();
            Control = new Border { Width = 300, Height = 200, Focusable = true, Background = global::Avalonia.Media.Brushes.Red };
            Window = new Window { Width = 400, Height = 300, Content = new global::Avalonia.Controls.Canvas { Children = { Control } } };
            AppWideWindowInput.RouteHotkeys(Window, Hotkeys.Object, Modifiers);
            Window.Show();
            Window.UpdateLayout();
            Control.Focus();
            Adapter = new AvaloniaInputHostAdapter(Control, Modifiers);
        }

        public Window Window { get; }

        public Border Control { get; }

        public AvaloniaInputHostAdapter Adapter { get; }

        public AvaloniaModifierKeyState Modifiers { get; }

        public Mock<IHotkeyManager> Hotkeys { get; }

        public List<string> Handled { get; }

        public Action? DuringSample { get; set; }

        /// <summary>Handles one frame's input and returns its samples: the pointer's X, the left button, the modifiers.</summary>
        public List<string> Frame()
        {
            Handled.Clear();
            Adapter.HandlePointerSamples(() =>
            {
                HostPointerState state = Adapter.GetPointerState();
                Handled.Add($"{state.X} {(state.IsLeftDown ? "down" : "up")}{(Modifiers.IsShiftDown ? " shift" : "")}{(Modifiers.IsAltDown ? " alt" : "")}");
                DuringSample?.Invoke();
            });
            return Handled.ToList();
        }
    }
}
