#nullable enable

using Godot;
using Gum.DataTypes;
using Gum.Forms;
using Gum.Input;
using Gum.Managers;
using Gum.Wireframe;
using RenderingLibrary;
using SkiaGameRendering;
using SkiaGum.Helpers;
using SkiaSharp;
using System;
using System.Collections.Generic;

namespace Gum;

/// <summary>
/// Gum for Godot 4.7+ (.NET) on desktop. Call <see cref="Initialize(Node, string?)"/> from a node's
/// <c>_Ready</c>, then <see cref="Update(double)"/> and <see cref="Draw"/> from its <c>_Process</c>.
/// </summary>
/// <remarks>
/// Why drawing from <c>_Process</c> is safe: SkiaGameRendering draws with Godot's own graphics device, so its
/// calls must run on Godot's rendering thread. With Godot's default thread model that is the main thread, so
/// Update, layout and Draw run one after another on it, and Godot renders the frame, reading the finished
/// texture, only after every <c>_Process</c> returned. With the thread model "Separate" Godot renders on
/// another thread while the main thread changes the UI, so Initialize refuses it.
/// </remarks>
public partial class GumService : GumServiceSkiaInteractiveBase, IGumService
{
    private GumNode? _node;
    private SkiaTargetHolder<GodotRenderTarget>? _targetHolder;
    private Cursor? _hitTestCursor;
    private (int Width, int Height) _canvasSize;
    private double _totalSeconds;
    private bool _ownsSkiaRenderer;
    private GodotProjectFiles? _projectFiles;
    private bool _isImeActive;
    private bool _hasBeenInitialized;
    private IReadOnlyList<int> _joypads = Array.Empty<int>();

    internal Cursor? HostCursor { get; private set; }

    internal Keyboard? HostKeyboard { get; private set; }

    /// <summary>
    /// The layer Gum is drawn on, over the game. Set its <c>Layer</c> to draw Gum below or above other canvas
    /// layers. Null before Initialize.
    /// </summary>
    public CanvasLayer? CanvasLayer { get; private set; }

    /// <summary>
    /// Initializes Gum in the viewport <paramref name="host"/> is in, optionally loading a Gum project. Gum adds its
    /// own canvas layer as a child of <paramref name="host"/>, so it goes away with that node.
    /// </summary>
    /// <param name="host">A node in the scene tree, usually the one calling this from <c>_Ready</c>.</param>
    /// <param name="gumProjectFile">
    /// An optional .gumx or .gumpkg project file to load, as a <c>res://</c> path or relative to the project's folder.
    /// </param>
    /// <exception cref="NotSupportedException">
    /// The project uses the rendering thread model "Separate", or a rendering driver SkiaGameRendering cannot draw on.
    /// </exception>
    public GumProjectSave? Initialize(Node host, string? gumProjectFile = null) =>
        Initialize(host, DefaultVisualsVersion.Newest, gumProjectFile);

    /// <summary>
    /// Initializes Gum with the given default Forms visuals. See <see cref="Initialize(Node, string?)"/>.
    /// </summary>
    public GumProjectSave? Initialize(Node host, DefaultVisualsVersion visualsVersion, string? gumProjectFile = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (!host.IsInsideTree())
        {
            throw new ArgumentException("The node must be in the scene tree. Call Initialize from its _Ready.", nameof(host));
        }
        if (!RenderingServer.IsOnRenderThread())
        {
            throw new NotSupportedException(
                "Gum draws on Godot's rendering thread, which must be the main thread. Set the project setting " +
                "rendering/driver/threads/thread_model to Safe, and call Initialize from the main thread.");
        }

        ResolveVisualsVersion(visualsVersion);

        ReleaseNode();
        if (!SkiaRenderer.IsInitialized)
        {
            // Throws NotSupportedException naming the driver when SkiaGameRendering cannot draw on it.
            SkiaRenderer.Initialize();
            _ownsSkiaRenderer = true;
        }

        CanvasLayer = new CanvasLayer { Name = "Gum" };
        _node = new GumNode(this) { Name = "GumNode", Material = SkiaRenderTarget2D.CreatePremultipliedAlphaMaterial() };
        CanvasLayer.AddChild(_node);
        host.AddChild(CanvasLayer);

        // Loading a project moves Gum's folder to the project's, so a second Initialize starts over from res://.
        _projectFiles?.Dispose();
        _projectFiles = new GodotProjectFiles();
        _canvasSize = GetWindowSize();
        InitializeWithDevices(null, _canvasSize.Width, _canvasSize.Height, GodotProjectFiles.ToGumPath(gumProjectFile), () =>
            Clipboard = new DelegateClipboard(() => DisplayServer.ClipboardGet(), text => DisplayServer.ClipboardSet(text)),
            visualsVersion);
        _hasBeenInitialized = true;

        return string.IsNullOrEmpty(gumProjectFile) ? null : ObjectFinder.Self.GumProjectSave;
    }

    /// <summary>
    /// Initializes Gum over a canvas with no Godot node. For unit tests, which run without the engine.
    /// </summary>
    internal void InitializeWithoutNode(SKCanvas canvas, int width, int height, string? gumProjectFile = null)
    {
        InitializeWithDevices(canvas, width, height, gumProjectFile, () => { });
        _hasBeenInitialized = true;
    }

    // The base's Update takes the total time, as every IGumService does. Godot's _Process is given the time since
    // the last frame, so these take that: passing it to the base would break double clicks and key repeat.

    /// <summary>
    /// Runs Gum's input, animation and layout for one frame. Call it from <c>_Process</c>, before <see cref="Draw"/>.
    /// </summary>
    /// <param name="delta">The seconds since the last frame, as Godot passes to <c>_Process</c>.</param>
    public new void Update(double delta)
    {
        BeginUpdate(_totalSeconds + delta);
        base.Update(_totalSeconds);
        EndUpdate();
    }

    /// <summary>Runs one frame for one root instead of <c>Root</c>. See <see cref="Update(double)"/>.</summary>
    /// <param name="delta">The seconds since the last frame, as Godot passes to <c>_Process</c>.</param>
    /// <param name="root">The root to animate and pump Forms input for.</param>
    public new void Update(double delta, GraphicalUiElement root)
    {
        BeginUpdate(_totalSeconds + delta);
        base.Update(_totalSeconds, root);
        EndUpdate();
    }

    /// <summary>Runs one frame for the given roots instead of <c>Root</c>. See <see cref="Update(double)"/>.</summary>
    /// <param name="delta">The seconds since the last frame, as Godot passes to <c>_Process</c>.</param>
    /// <param name="roots">The roots to animate and pump Forms input for.</param>
    public new void Update(double delta, IEnumerable<GraphicalUiElement> roots)
    {
        BeginUpdate(_totalSeconds + delta);
        base.Update(_totalSeconds, roots);
        EndUpdate();
    }

    // Code that knows only IGumService passes the total time, as on every other runtime.
    void IGumService.Update(double totalSeconds)
    {
        BeginUpdate(totalSeconds);
        base.Update(_totalSeconds);
        EndUpdate();
    }

    private void BeginUpdate(double totalSeconds)
    {
        _totalSeconds = totalSeconds;
        if (_node != null)
        {
            _joypads = Godot.Input.GetConnectedJoypads();
        }
    }

    private void EndUpdate()
    {
        // The shared update takes a position off the UI for one outside the window, where a press closes no popup.
        // One on a Godot control in front of Gum is a press elsewhere in the window.
        if (Cursor is { IsCovered: true } cursor)
        {
            InteractiveGue.DoNextClickAndPushActions(cursor, isInWindow: true);
        }
        _node?.SyncFocus();
    }

    /// <summary>
    /// Draws Gum into its texture, which Godot shows on <see cref="CanvasLayer"/> this frame. Call it from
    /// <c>_Process</c>, after <see cref="Update(double)"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">Gum has not been initialized.</exception>
    public override void Draw()
    {
        if (!_hasBeenInitialized)
        {
            throw new InvalidOperationException("GumService has not been initialized. Call GumService.Default.Initialize(this) first.");
        }
        if (_node == null)
        {
            // Without a node there is a canvas only in unit tests. Freeing the node or Uninitialize releases it.
            if (SystemManagers.Default?.CanvasOrNull != null)
            {
                base.Draw();
            }
            return;
        }
        if (!_node.IsInsideTree())
        {
            // A scene change from a Gum event takes the node out of the tree before the frame ends.
            return;
        }

        (int width, int height) = GetWindowSize();
        if ((width, height) != _canvasSize)
        {
            _canvasSize = (width, height);
            HandleResize(width, height);
        }

        // The project's stretch settings can show the viewport larger than its own size. Drawing at the size
        // on screen keeps text sharp.
        Vector2 scale = _node.GetViewport().GetStretchTransform().Scale;
        int pixelWidth = Mathf.RoundToInt(width * scale.X);
        int pixelHeight = Mathf.RoundToInt(height * scale.Y);

        _targetHolder ??= new SkiaTargetHolder<GodotRenderTarget>(
            (w, h) => new GodotRenderTarget(w, h),
            canvas => SystemManagers.Default.Canvas = canvas,
            (_, _) => { });

        SKCanvas? canvas = _targetHolder.BeginFrame(pixelWidth, pixelHeight);
        if (canvas == null)
        {
            return;
        }

        GodotRenderTarget target = _targetHolder.Target!;
        canvas.Save();
        try
        {
            canvas.Scale((float)pixelWidth / width, (float)pixelHeight / height);
            base.Draw();
        }
        finally
        {
            canvas.Restore();
            target.EndWithoutDrawing();
        }
        _node.Texture = target.Texture;
    }

    /// <inheritdoc/>
    public override void Uninitialize()
    {
        base.Uninitialize();
        _projectFiles?.Dispose();
        _projectFiles = null;
        ReleaseNode();
        HostCursor = null;
        HostKeyboard = null;
        _hitTestCursor = null;
        _totalSeconds = 0;
    }

    /// <inheritdoc/>
    protected override (int width, int height) GetWindowSize()
    {
        if (_node == null || !_node.IsInsideTree())
        {
            return base.GetWindowSize();
        }
        Vector2 size = _node.GetViewport().GetVisibleRect().Size;
        return (Mathf.RoundToInt(size.X), Mathf.RoundToInt(size.Y));
    }

    /// <summary>
    /// Whether the mouse would be over a Gum element at a position on Gum's canvas, by the hit test Gum's own
    /// input uses on the roots of the last <see cref="Update(double)"/>.
    /// </summary>
    internal bool IsGumAt(int x, int y)
    {
        if (HostCursor == null)
        {
            return false;
        }

        _hitTestCursor ??= new Cursor();
        _hitTestCursor.PositionMapper = HostCursor.PositionMapper;
        _hitTestCursor.TransformMatrix = HostCursor.TransformMatrix;
        _hitTestCursor.HandleMove(x, y, isCovered: false);
        _hitTestCursor.Activity(0);
        return FormsUtilities.FindVisualOver(_hitTestCursor) != null;
    }

    /// <summary>Whether a control is the current one, not one a second Initialize replaced.</summary>
    internal bool IsShownBy(GumNode node) => node == _node;

    /// <summary>Drops the node when Godot frees it, with its host or at exit.</summary>
    internal void HandleNodeFreed()
    {
        _node = null;
        CanvasLayer = null;
        ReleaseGraphics();
    }

    /// <summary>Turns Godot's IME on or off. Tests, which run without the engine, replace it.</summary>
    internal Action<bool> SetImeActive { get; set; } = isActive => DisplayServer.WindowSetImeActive(isActive);

    // Godot has no way to read whether its IME is on.
    internal SharedTextInput CreateTextInput() => new SharedTextInput(
        () => SetImeActive(_isImeActive = true),
        () => SetImeActive(_isImeActive = false),
        () => _isImeActive);

    /// <summary>
    /// Turns the IME back on for a focused Gum text box. A Godot text box that had the focus turns it off when it
    /// loses it, which is after Gum turned it on.
    /// </summary>
    internal void RestoreIme()
    {
        if (_isImeActive)
        {
            SetImeActive(true);
        }
    }

    private void ReleaseNode()
    {
        // A focused control of the UI a second Initialize replaces.
        InteractiveGue.CurrentInputReceiver = null;
        CanvasLayer?.QueueFree();
        CanvasLayer = null;
        _node = null;
        ReleaseGraphics();
    }

    private void ReleaseGraphics()
    {
        if (SystemManagers.Default != null)
        {
            SystemManagers.Default.CanvasOrNull = null;
        }
        _targetHolder?.Dispose();
        _targetHolder = null;
        // A game that set up SkiaGameRendering itself, for its own drawing, also disposes it.
        if (_ownsSkiaRenderer)
        {
            SkiaRenderer.Dispose();
            _ownsSkiaRenderer = false;
        }
    }

    private partial Cursor CreateHostCursor()
    {
        HostCursor = new Cursor();
        HostCursor.SetCursorShape = shape =>
        {
            if (_node != null)
            {
                _node.MouseDefaultCursorShape = shape;
            }
        };
        return HostCursor;
    }

    private partial Keyboard? CreateHostKeyboard()
    {
        HostKeyboard = new Keyboard();
        if (_node != null)
        {
            HostKeyboard.StartableTextInput = CreateTextInput();
        }
        return HostKeyboard;
    }

    /// <inheritdoc/>
    void IGumService.ApplyGamePadState(GamePad gamepad, int index, double time)
    {
        if (_node != null && index < _joypads.Count)
        {
            GamePadDriver.Apply(gamepad, _joypads[index], Godot.Input.IsJoyButtonPressed, Godot.Input.GetJoyAxis, time);
        }
        else
        {
            gamepad.SetConnected(false);
            gamepad.Activity(time);
        }
    }
}
