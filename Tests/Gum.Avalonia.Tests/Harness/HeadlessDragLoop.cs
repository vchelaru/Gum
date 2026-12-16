using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Gum.Avalonia.Services;

namespace Gum.Avalonia.Tests.Harness;

/// <summary>
/// Stands in for the platform's drag loop (<see cref="AvaloniaDragSource.Start"/>), which headless
/// Avalonia lacks, for a drag that starts in a headless window. <see cref="Begin"/> presses a control
/// and moves past the drag threshold, so the control starts the drag itself; <see cref="Over"/> and
/// <see cref="Drop"/> deliver the platform's drag events; <see cref="End"/> finishes the loop. As on a
/// desktop, no pointer move reaches the window while the drag is under way, and the drag loop takes
/// the button's release: the pressed control loses the pointer capture instead of seeing the button
/// come up.
/// </summary>
internal sealed class HeadlessDragLoop
{
    private readonly Window _window;
    private readonly Action _throwIfCrashed;
    private TaskCompletionSource<DragDropEffects>? _drag;
    private IDataTransfer? _data;
    private IPointer? _pointer;

    public HeadlessDragLoop(Window window, Action throwIfCrashed)
    {
        _window = window;
        _throwIfCrashed = throwIfCrashed;
    }

    /// <summary>The data on the drag under way.</summary>
    public IDataTransfer Data => _data ?? throw new InvalidOperationException("No drag was started.");

    /// <summary>Presses <paramref name="source"/> and moves past the drag threshold. Returns the data the source put on the drag.</summary>
    public IDataTransfer Begin(Control source)
    {
        Layout();
        Point point = source.TranslatePoint(new Point(source.Bounds.Width / 2, source.Bounds.Height / 2), _window)
            ?? throw new InvalidOperationException($"{source.GetType().Name} is not in the window.");
        AvaloniaDragSource.Start = (_, data, _) =>
        {
            _data = data;
            _drag = new TaskCompletionSource<DragDropEffects>();
            return _drag.Task;
        };
        EventHandler<PointerPressedEventArgs> recordPointer = (_, e) => _pointer = e.Pointer;
        _window.AddHandler(InputElement.PointerPressedEvent, recordPointer, RoutingStrategies.Tunnel, handledEventsToo: true);
        _window.MouseMove(point, RawInputModifiers.None);
        _window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
        _window.RemoveHandler(InputElement.PointerPressedEvent, recordPointer);
        _window.MouseMove(point + new Point(10, 0), RawInputModifiers.LeftMouseButton);
        Layout();
        _throwIfCrashed();
        return _data ?? throw new InvalidOperationException("Moving past the drag threshold started no drag.");
    }

    /// <summary>Carries <paramref name="data"/> over <paramref name="point"/> (window coordinates) without dropping it. Returns the effect the target reported.</summary>
    public DragDropEffects Over(Point point, IDataTransfer data, DragDropEffects allowed) => Deliver(point, data, allowed, drop: false);

    /// <summary>Carries <paramref name="data"/> over <paramref name="point"/> and drops it there. Returns the effect the target reported while over it.</summary>
    public DragDropEffects Drop(Point point, IDataTransfer data, DragDropEffects allowed) => Deliver(point, data, allowed, drop: true);

    /// <summary>Carries <paramref name="data"/> out of the window, as dragging it away or pressing Escape does.</summary>
    public void Leave(IDataTransfer data, DragDropEffects allowed)
    {
        _window.DragDrop(new Point(-10, -10), RawDragEventType.DragLeave, data, allowed);
        Layout();
        _throwIfCrashed();
    }

    /// <summary>
    /// Ends the drag as the platform's loop does once it is dropped (or cancelled, with
    /// <see cref="DragDropEffects.None"/>): the source clears the drag, and the pressed control loses the pointer.
    /// </summary>
    public void End(DragDropEffects effect)
    {
        TaskCompletionSource<DragDropEffects> drag = _drag ?? throw new InvalidOperationException("No drag was started.");
        _drag = null;
        _data = null;
        drag.SetResult(effect);
        Layout();
        _pointer?.Capture(null);
        _pointer = null;
        Layout();
        AvaloniaDragSource.RestorePlatform();
        _throwIfCrashed();
    }

    /// <summary>For a harness's dispose: a test that failed mid-drag must not leave the source waiting on its drag loop.</summary>
    public void Abort()
    {
        _drag?.TrySetResult(DragDropEffects.None);
        _pointer?.Capture(null);
        Dispatcher.UIThread.RunJobs();
        AvaloniaDragSource.RestorePlatform();
    }

    private void Layout()
    {
        Dispatcher.UIThread.RunJobs();
        _window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private DragDropEffects Deliver(Point point, IDataTransfer data, DragDropEffects allowed, bool drop)
    {
        DragDropEffects reported = DragDropEffects.None;
        EventHandler<DragEventArgs> record = (_, e) => reported = e.DragEffects;
        _window.AddHandler(DragDrop.DragOverEvent, record, handledEventsToo: true);
        try
        {
            _window.DragDrop(point, RawDragEventType.DragEnter, data, allowed);
            _window.DragDrop(point, RawDragEventType.DragOver, data, allowed);
            Layout();
            if (drop)
            {
                _window.DragDrop(point, RawDragEventType.Drop, data, allowed);
                Layout();
            }
        }
        finally
        {
            _window.RemoveHandler(DragDrop.DragOverEvent, record);
        }
        _throwIfCrashed();
        return reported;
    }
}
