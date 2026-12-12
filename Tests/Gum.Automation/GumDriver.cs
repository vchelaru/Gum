using System.Reflection;
using Gum.Forms;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using GumKeys = Gum.Forms.Input.Keys;

namespace Gum.Automation;

/// <summary>
/// Drives Gum Forms in-process: finds elements by name, moves and clicks a <see cref="ScriptedCursor"/>,
/// types through a <see cref="ScriptedKeyboard"/> (or a game's own <see cref="Input"/>), steps frames and
/// reads properties. Nothing here reads or moves the OS mouse or keyboard.
/// </summary>
/// <remarks>
/// Every input call runs the frames it needs through the host's frame callback, so a call returns
/// after Gum has processed it: <see cref="Click(string, MouseButton)"/> is a move frame, a push frame
/// and a release frame. Call <see cref="Install"/> once before driving. A call that aims input at a
/// named element throws <see cref="GumAutomationException"/> without sending input when that element
/// or an ancestor is not visible or it is clipped out of view, and aims at the part a clipping ancestor
/// leaves showing; <see cref="Find"/> and <see cref="Read(string, string)"/> still reach hidden elements. A click, drag
/// or scroll on a named element waits up to 10 frames while something else is the Forms cursor's
/// VisualOver there, then throws naming it without pressing or scrolling.
/// </remarks>
public sealed partial class GumDriver
{
    private readonly Action _runOneFrame;
    private readonly Func<IEnumerable<GraphicalUiElement?>> _roots;
    private readonly IScriptedInput _ownInput;

    /// <summary>Creates a driver over any host.</summary>
    /// <param name="runOneFrame">Runs one frame of the host, which must call Gum's Forms update.</param>
    /// <param name="roots">The roots searched by name, topmost first (modal, popup, main).</param>
    public GumDriver(Action runOneFrame, Func<IEnumerable<GraphicalUiElement?>> roots)
    {
        _runOneFrame = runOneFrame;
        _roots = roots;
        _ownInput = new OwnInput(Cursor, Keyboard);
        System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
        Clock = () => stopwatch.Elapsed;
    }

    /// <summary>
    /// A driver whose frames call <paramref name="service"/>'s Update with a fixed 1/60 s step, for
    /// headless tests. Game time is deterministic.
    /// </summary>
    public static GumDriver ForGumService(GumService service)
    {
        TimeSpan step = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);
        TimeSpan total = TimeSpan.Zero;
        return new GumDriver(
            () =>
            {
                total += step;
                UpdateService(service, total, step);
            },
            () => RootsOf(service));
    }

    /// <summary>The modal, popup and main roots of <paramref name="service"/>, topmost first.</summary>
    public static IEnumerable<GraphicalUiElement?> RootsOf(GumService service) =>
        GumElementLookup.RootsOf(service);

    // Runtime adapter: one Gum update at total game time total, step since the last one.
    private static partial void UpdateService(GumService service, TimeSpan total, TimeSpan step);

    // Runtime adapter: the screen pixel where the renderer's viewport starts.
    private static partial (int Left, int Top) ViewportOffset(Renderer renderer);

    /// <summary>The cursor Forms reads once <see cref="Install"/> has run, unless <see cref="Input"/> is set.</summary>
    public ScriptedCursor Cursor { get; } = new ScriptedCursor();

    /// <summary>The keyboard Forms reads once <see cref="Install"/> has run, unless <see cref="Input"/> is set.</summary>
    public ScriptedKeyboard Keyboard { get; } = new ScriptedKeyboard();

    /// <summary>
    /// The sink every input call goes to, or null (the default) for <see cref="Cursor"/> and
    /// <see cref="Keyboard"/>. Set it before <see cref="Install"/>; with a sink set,
    /// <see cref="Install"/> leaves Forms' cursor and keyboard alone and the game routes the input itself.
    /// </summary>
    public IScriptedInput? Input { get; set; }

    /// <summary>Frames run through this driver so far.</summary>
    public int FrameCount { get; private set; }

    /// <summary>
    /// Writes the current frame to a PNG path. Null until the host sets it; a headless host has none.
    /// </summary>
    public Action<string>? ScreenshotWriter { get; set; }

    /// <summary>
    /// Real elapsed time, read by the Until calls for their time limit. Defaults to a stopwatch started
    /// with the driver; tests replace it so they never sleep.
    /// </summary>
    public Func<TimeSpan> Clock { get; set; }

    private IScriptedInput Sink => Input ?? _ownInput;

    /// <summary>
    /// Makes Forms read <see cref="Cursor"/> and <see cref="Keyboard"/>. Does nothing when
    /// <see cref="Input"/> is set.
    /// </summary>
    public void Install()
    {
        if (Input != null)
        {
            return;
        }
        FormsUtilities.SetCursor(Cursor);
        FormsUtilities.SetKeyboard(Keyboard);
    }

    /// <summary>Runs <paramref name="frames"/> frames.</summary>
    public void Step(int frames = 1)
    {
        for (int i = 0; i < frames; i++)
        {
            Keyboard.BeginFrame();
            _runOneFrame();
            FrameCount++;
        }
    }

    /// <summary>
    /// The element named <paramref name="name"/>, or at a dotted path such as "Parent.Child", searching
    /// the roots topmost first. See <see cref="GumElementLookup.Find(IEnumerable{GraphicalUiElement}, string)"/>.
    /// </summary>
    /// <exception cref="GumAutomationException">No element has that name.</exception>
    public GraphicalUiElement Find(string name) =>
        GumElementLookup.Find(_roots(), name)
        ?? throw new GumAutomationException($"No element named '{name}' under any root.");

    /// <summary>
    /// The Text element whose text equals <paramref name="text"/>, ignoring case, searching the roots
    /// topmost first. Pass it to the element overloads (<see cref="Click(GraphicalUiElement, MouseButton)"/>
    /// and the rest); clicking a Text lands on the control it sits in. See
    /// <see cref="GumElementLookup.FindByText(IEnumerable{GraphicalUiElement}, string)"/>.
    /// </summary>
    /// <exception cref="GumAutomationException">No Text shows it, or several in the same root do.</exception>
    public GraphicalUiElement FindByText(string text) =>
        GumElementLookup.FindByText(_roots(), text)
        ?? throw new GumAutomationException($"No Text element shows '{text}' under any root.");

    /// <summary>
    /// The screen pixel at the center of <paramref name="name"/>: its world center mapped through the
    /// default renderer's camera zoom and position and the viewport offset, the inverse of how the
    /// cursor maps screen to world.
    /// </summary>
    public (int X, int Y) CenterOf(string name) => CenterOf(Find(name));

    /// <summary>The screen pixel at the center of <paramref name="element"/>; see <see cref="CenterOf(string)"/>.</summary>
    public (int X, int Y) CenterOf(GraphicalUiElement element)
    {
        float worldX = element.AbsoluteLeft + element.AbsoluteWidth / 2;
        float worldY = element.AbsoluteTop + element.AbsoluteHeight / 2;
        Renderer? renderer = SystemManagers.Default?.Renderer;
        if (renderer == null)
        {
            return ((int)worldX, (int)worldY);
        }
        Camera camera = renderer.Camera;
        (int left, int top) = ViewportOffset(renderer);
        return ((int)((worldX - camera.X) * camera.Zoom + left),
            (int)((worldY - camera.Y) * camera.Zoom + top));
    }

    // The center of the part of an input target that is drawn. Input aimed at a hidden or clipped-off
    // element would land on whatever is drawn there, so the call fails instead.
    // label names the target in errors: "'OkButton'" or "text 'New Game'".
    private (int X, int Y) VisibleCenterOf(GraphicalUiElement element, string label)
    {
        if (!element.AbsoluteVisible)
        {
            throw new GumAutomationException($"{label} is not visible.");
        }
        (int x, int y) = CenterOf(element);
        Camera? camera = SystemManagers.Default?.Renderer?.Camera;
        if (camera == null)
        {
            return (x, y);
        }

        List<GraphicalUiElement> rootFirst = new List<GraphicalUiElement>();
        for (GraphicalUiElement? item = element; item != null; item = item.Parent as GraphicalUiElement)
        {
            rootFirst.Insert(0, item);
        }

        // The rules the cursor walk hits with and the renderers draw with: the walk enters a clipper's children
        // only where the cursor is over the clipper, so a Scissor clipper cuts them at its edges; inside a
        // Bounds clipper, a child crossing the edge is not drawn or hit. The walk uses the root's layer.
        Layer? layer = rootFirst[0].Layer;
        System.Drawing.Rectangle own = camera.GetScissorRectangleFor(layer, element);
        System.Drawing.Rectangle visible = own;
        System.Drawing.Rectangle? boundsClip = null;
        foreach (GraphicalUiElement item in rootFirst)
        {
            if (boundsClip.HasValue && CameraScissorExtensions.GetBoundsClipResult(
                camera.GetScissorRectangleFor(layer, item), boundsClip.Value) == BoundsClipResult.Skip)
            {
                throw new GumAutomationException($"{label} is clipped out of view.");
            }
            if (item == element || !item.ClipsChildren)
            {
                continue;
            }
            System.Drawing.Rectangle rect = camera.GetScissorRectangleFor(layer, item);
            visible = System.Drawing.Rectangle.Intersect(visible, rect);
            boundsClip = !CameraScissorExtensions.ClipsByBounds(item) ? null
                : boundsClip.HasValue ? System.Drawing.Rectangle.Intersect(rect, boundsClip.Value) : rect;
        }
        if (visible.Width <= 0 || visible.Height <= 0)
        {
            throw new GumAutomationException($"{label} is clipped out of view.");
        }
        // The rectangles are in scissor pixels, the same scale as the input space, so the offset carries over.
        return (x + visible.Left + visible.Width / 2 - (own.Left + own.Width / 2),
            y + visible.Top + visible.Height / 2 - (own.Top + own.Height / 2));
    }

    private static string Quoted(string? name) => $"'{name}'";

    /// <summary>Moves the cursor and runs one frame.</summary>
    public void MoveTo(int x, int y)
    {
        Sink.MoveTo(x, y);
        Step();
    }

    /// <summary>Moves the cursor to the center of <paramref name="name"/> and runs one frame.</summary>
    public void MoveTo(string name) => MoveTo(Find(name), Quoted(name));

    /// <summary>Moves the cursor to the center of <paramref name="element"/> and runs one frame.</summary>
    public void MoveTo(GraphicalUiElement element) => MoveTo(element, Quoted(element.Name));

    internal void MoveTo(GraphicalUiElement element, string label)
    {
        (int x, int y) = VisibleCenterOf(element, label);
        MoveTo(x, y);
    }

    /// <summary>Presses or releases <paramref name="button"/> where the cursor is, and runs one frame.</summary>
    public void SetButton(MouseButton button, bool held)
    {
        Sink.SetButton(button, held);
        Step();
    }

    /// <summary>Moves to (<paramref name="x"/>, <paramref name="y"/>), pushes and releases: three frames.</summary>
    public void Click(int x, int y, MouseButton button = MouseButton.Primary)
    {
        MoveTo(x, y);
        SetButton(button, held: true);
        SetButton(button, held: false);
    }

    /// <summary>Clicks the center of <paramref name="name"/>, once nothing covers it.</summary>
    public void Click(string name, MouseButton button = MouseButton.Primary) => Click(Find(name), button, Quoted(name));

    /// <summary>Clicks the center of <paramref name="element"/>, once nothing covers it.</summary>
    public void Click(GraphicalUiElement element, MouseButton button = MouseButton.Primary) =>
        Click(element, button, Quoted(element.Name));

    internal void Click(GraphicalUiElement element, MouseButton button, string label)
    {
        (int x, int y) = VisibleCenterOf(element, label);
        MoveTo(x, y);
        WaitUntilUncovered(element, label);
        SetButton(button, held: true);
        SetButton(button, held: false);
    }

    // Frames a covered input target is given to come clear before the call fails.
    private const int CoveredWaitFrames = 10;

    // Called with the cursor on the target. Input lands on the cursor's VisualOver, so when that is
    // something other than the target, inside it or one of its ancestors, the target is covered: wait
    // for the cover to go, then fail without sending the button or wheel. A null VisualOver is fine only
    // when neither the target nor an ancestor below the roots has events, so nothing would take the
    // input anyway; otherwise the input is going nowhere, for example blocked by a modal. Ancestors
    // count because a target without events, such as a button's Text, passes the click to its button.
    private void WaitUntilUncovered(GraphicalUiElement target, string label)
    {
        bool hasReceiver = HasReceiver(target);
        for (int waited = 0; ; waited++)
        {
            InteractiveGue? over = FormsUtilities.Cursor?.VisualOver;
            if (over == null ? !hasReceiver : IsAncestorOrSelf(over, target) || IsAncestorOrSelf(target, over))
            {
                return;
            }
            if (waited == CoveredWaitFrames)
            {
                throw new GumAutomationException(over == null
                    ? $"{label} is not receiving the cursor (blocked, for example by a modal)."
                    : $"{label} is covered by '{over.Name}'.");
            }
            Step();
        }
    }

    // Whether target or an ancestor would take a click on it. The modal, popup and main roots are never
    // walked by the Forms cursor themselves, only their children, so they do not count.
    private bool HasReceiver(GraphicalUiElement target)
    {
        HashSet<GraphicalUiElement> roots = _roots().OfType<GraphicalUiElement>().ToHashSet();
        for (GraphicalUiElement? item = target; item != null && !roots.Contains(item); item = item.Parent as GraphicalUiElement)
        {
            if ((item as InteractiveGue)?.HasEvents == true)
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsAncestorOrSelf(GraphicalUiElement ancestor, GraphicalUiElement element)
    {
        for (GraphicalUiElement? item = element; item != null; item = item.Parent as GraphicalUiElement)
        {
            if (item == ancestor)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Pushes on the center of <paramref name="name"/>, moves to (<paramref name="toX"/>,
    /// <paramref name="toY"/>) in <paramref name="moveFrames"/> even steps, and releases there.
    /// </summary>
    public void Drag(string name, int toX, int toY, int moveFrames = 4) =>
        Drag(Find(name), toX, toY, moveFrames, Quoted(name));

    /// <summary>Drags from the center of <paramref name="element"/>; see <see cref="Drag(string, int, int, int)"/>.</summary>
    public void Drag(GraphicalUiElement element, int toX, int toY, int moveFrames = 4) =>
        Drag(element, toX, toY, moveFrames, Quoted(element.Name));

    internal void Drag(GraphicalUiElement element, int toX, int toY, int moveFrames, string label)
    {
        (int fromX, int fromY) = VisibleCenterOf(element, label);
        MoveTo(fromX, fromY);
        WaitUntilUncovered(element, label);
        SetButton(MouseButton.Primary, held: true);
        moveFrames = Math.Max(1, moveFrames);
        for (int i = 1; i <= moveFrames; i++)
        {
            MoveTo(fromX + (toX - fromX) * i / moveFrames, fromY + (toY - fromY) * i / moveFrames);
        }
        SetButton(MouseButton.Primary, held: false);
    }

    /// <summary>
    /// Moves over <paramref name="name"/> and turns the wheel by <paramref name="detents"/>
    /// (negative scrolls down): two frames.
    /// </summary>
    public void Scroll(string name, int detents) => Scroll(Find(name), detents, Quoted(name));

    /// <summary>Moves over <paramref name="element"/> and turns the wheel; see <see cref="Scroll(string, int)"/>.</summary>
    public void Scroll(GraphicalUiElement element, int detents) => Scroll(element, detents, Quoted(element.Name));

    internal void Scroll(GraphicalUiElement element, int detents, string label)
    {
        MoveTo(element, label);
        WaitUntilUncovered(element, label);
        Sink.Scroll(detents);
        Step();
    }

    /// <summary>Delivers <paramref name="text"/> to the focused control on the next frame.</summary>
    public void Type(string text)
    {
        Sink.QueueText(text);
        Step();
    }

    /// <summary>Holds or releases <paramref name="key"/> and runs one frame.</summary>
    public void SetKey(GumKeys key, bool held)
    {
        Sink.SetKey(key, held);
        Step();
    }

    /// <summary>One keystroke: down for a frame, then up for a frame.</summary>
    public void PressKey(GumKeys key)
    {
        SetKey(key, held: true);
        SetKey(key, held: false);
    }

    /// <summary>
    /// Reads <paramref name="property"/> from the Forms control of <paramref name="name"/> when it has
    /// one with that property, otherwise from the visual.
    /// </summary>
    /// <exception cref="GumAutomationException">Neither has a readable public property of that name.</exception>
    public object? Read(string name, string property) => Read(Find(name), property, Quoted(name));

    /// <summary>Reads <paramref name="property"/> from <paramref name="element"/>; see <see cref="Read(string, string)"/>.</summary>
    public object? Read(GraphicalUiElement element, string property) => Read(element, property, Quoted(element.Name));

    /// <summary>
    /// Runs frames until <paramref name="name"/> is effectively visible (it and every ancestor), or, with
    /// <paramref name="visible"/> false, until it is hidden or gone. A missing element is not an error
    /// while waiting.
    /// </summary>
    /// <param name="name">Element name or dotted path.</param>
    /// <param name="visible">True waits for visible, false for hidden or gone.</param>
    /// <param name="within">Real time, not game time, so background loading gets the time it needs.</param>
    /// <exception cref="GumAutomationException">The condition did not hold within the limit.</exception>
    public void UntilVisible(string name, bool visible, TimeSpan within) =>
        UntilVisible(() => TryFind(name), Quoted(name), visible, within);

    /// <summary>
    /// Runs frames until <paramref name="property"/> of <paramref name="name"/>, read as
    /// <see cref="Read(string, string)"/> does, satisfies <paramref name="matches"/>.
    /// </summary>
    /// <param name="name">Element name or dotted path.</param>
    /// <param name="property">Property read from the Forms control, else the visual.</param>
    /// <param name="matches">Returns true when the read value is the one waited for.</param>
    /// <param name="expected">How the expected value reads in the timeout message.</param>
    /// <param name="within">Real time, not game time.</param>
    /// <exception cref="GumAutomationException">The condition did not hold within the limit, or the
    /// element has no such property.</exception>
    public void UntilProperty(string name, string property, Func<object?, bool> matches, string expected, TimeSpan within) =>
        UntilProperty(() => TryFind(name), Quoted(name), property, matches, expected, within);

    // Find and FindByText returning null instead of throwing when nothing matches; for waits that look
    // the element up every frame.
    internal GraphicalUiElement? TryFind(string name) => GumElementLookup.Find(_roots(), name);

    internal GraphicalUiElement? TryFindByText(string text) => GumElementLookup.FindByText(_roots(), text);

    // find looks the element up again each frame, since it may not exist yet; label names it in errors.
    internal void UntilVisible(Func<GraphicalUiElement?> find, string label, bool visible, TimeSpan within) =>
        Until($"{label} {(visible ? "not visible" : "still visible")}", within, () =>
        {
            GraphicalUiElement? element = find();
            bool isVisible = element?.AbsoluteVisible == true;
            string state = element == null ? "not found" : isVisible ? "found, visible" : "found, hidden";
            return (isVisible == visible, state);
        });

    internal void UntilProperty(Func<GraphicalUiElement?> find, string label, string property,
        Func<object?, bool> matches, string expected, TimeSpan within) =>
        Until($"{label}.{property} not {expected}", within, () =>
        {
            GraphicalUiElement? element = find();
            if (element == null)
            {
                return (false, "not found");
            }
            object? value = Read(element, property, label);
            return (matches(value), "was " + Describe(value));
        });

    /// <summary>How a read value appears in a failure message.</summary>
    internal static string Describe(object? value) =>
        value == null ? "null" : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "null";

    private void Until(string unmet, TimeSpan within, Func<(bool Met, string State)> check)
    {
        if (within <= TimeSpan.Zero)
        {
            throw new GumAutomationException("'within' must be positive.");
        }
        TimeSpan start = Clock();
        while (true)
        {
            (bool met, string state) = check();
            if (met)
            {
                return;
            }
            if (Clock() - start >= within)
            {
                string seconds = within.TotalSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                throw new GumAutomationException($"{unmet} after {seconds} s ({state}).");
            }
            Step();
        }
    }

    internal object? Read(GraphicalUiElement element, string property, string label)
    {
        object? formsControl = (element as InteractiveGue)?.FormsControlAsObject;
        foreach (object? target in new[] { formsControl, element })
        {
            PropertyInfo? info = target?.GetType().GetProperty(property, BindingFlags.Public | BindingFlags.Instance);
            if (info?.GetMethod != null && info.GetIndexParameters().Length == 0)
            {
                return info.GetValue(target);
            }
        }
        throw new GumAutomationException(
            $"{label} ({formsControl?.GetType().Name ?? element.GetType().Name}) has no readable property '{property}'.");
    }

    /// <summary>Writes the current frame to <paramref name="path"/> through <see cref="ScreenshotWriter"/>.</summary>
    /// <exception cref="GumAutomationException">The host set no screenshot writer.</exception>
    public void Screenshot(string path)
    {
        if (ScreenshotWriter == null)
        {
            throw new GumAutomationException("This host has no screenshot writer; set GumDriver.ScreenshotWriter.");
        }
        ScreenshotWriter(path);
    }

    private sealed class OwnInput : IScriptedInput
    {
        private readonly ScriptedCursor _cursor;
        private readonly ScriptedKeyboard _keyboard;

        public OwnInput(ScriptedCursor cursor, ScriptedKeyboard keyboard)
        {
            _cursor = cursor;
            _keyboard = keyboard;
        }

        public void MoveTo(int x, int y) => _cursor.MoveTo(x, y);

        public void SetButton(MouseButton button, bool held) => _cursor.SetButton(button, held);

        public void Scroll(int detents) => _cursor.Scroll(detents);

        public void SetKey(GumKeys key, bool held) => _keyboard.SetKey(key, held);

        public void QueueText(string text) => _keyboard.QueueText(text);
    }
}
