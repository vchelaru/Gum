using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Gum.Avalonia.Canvas;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// Which presses on the canvas take keyboard focus (#9106): left and right clicks do, so keys reach
/// the canvas after a click; a middle-button pan or a side button leaves focus on the field that
/// had it, so the field keeps its canvas guides while the user pans.
/// </summary>
public class CanvasPressFocusTests
{
    private static readonly Point OverCanvas = new Point(150, 250);

    [AvaloniaTheory]
    [InlineData(MouseButton.Middle)]
    [InlineData(MouseButton.XButton1)]
    [InlineData(MouseButton.XButton2)]
    public void PressOnCanvas_OtherThanLeftOrRight_LeavesFocusOnTheField(MouseButton button)
    {
        RunWithCanvasAndField((window, canvas, field) =>
        {
            field.Focus();
            field.IsFocused.ShouldBeTrue();

            window.MouseDown(OverCanvas, button);
            window.MouseUp(OverCanvas, button);

            field.IsFocused.ShouldBeTrue($"a {button} press on the canvas must not take focus");
            canvas.IsFocused.ShouldBeFalse();
        });
    }

    [AvaloniaTheory]
    [InlineData(MouseButton.Left)]
    [InlineData(MouseButton.Right)]
    public void PressOnCanvas_LeftOrRight_MovesFocusToTheCanvas(MouseButton button)
    {
        RunWithCanvasAndField((window, canvas, field) =>
        {
            field.Focus();

            window.MouseDown(OverCanvas, button);
            window.MouseUp(OverCanvas, button);

            canvas.IsFocused.ShouldBeTrue($"a {button} press on the canvas takes focus");
            field.IsFocused.ShouldBeFalse();
        });
    }

    private static void RunWithCanvasAndField(Action<Window, AvaloniaGraphicsDeviceControl, TextBox> test)
    {
        // No shared device: the control never draws, so the test needs no GL.
        using AvaloniaGraphicsDeviceControl canvas = new AvaloniaGraphicsDeviceControl(
            new CanvasRedrawScheduler(TimeProvider.System),
            () => throw new InvalidOperationException("The test canvas never draws."),
            isSharedDeviceReady: () => false)
        {
            Width = 300,
            Height = 200,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        TextBox field = new TextBox { Width = 200, Height = 30, HorizontalAlignment = HorizontalAlignment.Left };
        StackPanel panel = new StackPanel();
        panel.Children.Add(field);
        panel.Children.Add(new Border { Height = 120 });
        panel.Children.Add(canvas);
        Window window = new Window { Width = 400, Height = 400, Content = panel };
        window.Show();
        window.UpdateLayout();
        try
        {
            Point? onCanvas = window.TranslatePoint(OverCanvas, canvas);
            new Rect(canvas.Bounds.Size).Contains(onCanvas!.Value).ShouldBeTrue("the press point is on the canvas");
            test(window, canvas, field);
        }
        finally
        {
            window.Close();
        }
    }
}
