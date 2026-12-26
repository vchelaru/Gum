// SDL3 + SDL_Renderer GumService, as a subclass of GumServiceSkiaInteractiveBase. The app owns the SDL window,
// renderer and event loop: it calls Initialize(window, renderer), forwards every polled event to HandleEvent,
// then calls Update and Draw each frame between its own SDL_RenderClear and SDL_RenderPresent. Draw owns a
// SkiaGameRendering SDL_Texture target (Sdl3RendererTarget, through SkiaTargetHolder), recreates it when the
// renderer's output size changes, and draws it with SDL_RenderTexture, so the game never touches a Skia type.
//
// SDL_Renderer-specific: this file and Sdl3RendererTarget.cs. The cursor and keyboard (Input/) only read SDL
// events and would serve an SDL_GPU or SDL+OpenGL host unchanged.
#if SDL3
#nullable enable

using Gum.DataTypes;
using Gum.Forms;
using Gum.Input;
using Gum.Managers;
using RenderingLibrary;
using SDL3;
using SkiaGameRendering;
using SkiaGum.Helpers;
using SkiaSharp;
using System;

namespace Gum;

public partial class GumService : GumServiceSkiaInteractiveBase, IGumService
{
    private IntPtr _window;
    private IntPtr _renderer;
    private SkiaSdlRendererContext? _skiaContext;
    private SkiaTargetHolder<ISdl3RendererTarget>? _targetHolder;
    private Cursor? _sdlCursor;
    private Keyboard? _sdlKeyboard;

    /// <summary>
    /// Initializes Gum for an SDL3 window drawn with SDL_Renderer, optionally loading a Gum project. SDL text
    /// input runs on the window while a TextBox or PasswordBox has focus.
    /// </summary>
    /// <param name="window">The SDL_Window*.</param>
    /// <param name="renderer">The SDL_Renderer* for that window. Supported drivers: direct3d11 and opengl.</param>
    /// <param name="gumProjectFile">An optional .gumx project file to load.</param>
    /// <exception cref="NotSupportedException">The renderer's driver is not supported.</exception>
    public GumProjectSave? Initialize(IntPtr window, IntPtr renderer, string? gumProjectFile = null) =>
        Initialize(window, renderer, DefaultVisualsVersion.Newest, gumProjectFile);

    /// <summary>
    /// Initializes Gum for an SDL3 window drawn with SDL_Renderer with the given default Forms visuals. See
    /// <see cref="Initialize(IntPtr, IntPtr, string?)"/>.
    /// </summary>
    public GumProjectSave? Initialize(IntPtr window, IntPtr renderer, DefaultVisualsVersion visualsVersion, string? gumProjectFile = null)
    {
        if (window == IntPtr.Zero) throw new ArgumentNullException(nameof(window));
        if (renderer == IntPtr.Zero) throw new ArgumentNullException(nameof(renderer));

        ResolveVisualsVersion(visualsVersion);
        ReleaseRendererResources();

        if (!SDL.GetRenderOutputSize(renderer, out int width, out int height))
        {
            throw new InvalidOperationException($"SDL_GetRenderOutputSize failed: {SDL.GetError()}");
        }

        // Throws NotSupportedException naming the driver when SkiaGameRendering cannot draw on it.
        SkiaSdlRendererContext skiaContext = new SkiaSdlRendererContext(renderer);

        InitializeWithDevices(null, width, height, gumProjectFile, () =>
        {
            _window = window;
            _renderer = renderer;
            _skiaContext = skiaContext;
            Clipboard = new DelegateClipboard(() => SDL.GetClipboardText(), text => SDL.SetClipboardText(text));
        }, visualsVersion);

        return string.IsNullOrEmpty(gumProjectFile) ? null : ObjectFinder.Self.GumProjectSave;
    }

    /// <summary>
    /// Initializes Gum over a canvas with no SDL window or renderer. For unit tests: input comes only through
    /// <see cref="HandleEvent"/>, and Draw draws into the canvas.
    /// </summary>
    internal void InitializeWithoutRenderer(SKCanvas canvas, int width, int height, string? gumProjectFile = null) =>
        InitializeWithDevices(canvas, width, height, gumProjectFile, () =>
        {
            ReleaseRendererResources();
        });

    /// <summary>The name of the SDL renderer driver Gum draws through (for example direct3d11 or opengl), or null before Initialize.</summary>
    public string? RendererName => _skiaContext?.RendererName;

    /// <summary>
    /// Passes one SDL event to Gum's cursor and keyboard. Call it for every event from your SDL_PollEvent loop;
    /// events Gum does not use are ignored. Mouse positions are converted to the renderer's output pixels first.
    /// </summary>
    public void HandleEvent(in SDL.Event sdlEvent)
    {
        SDL.Event converted = sdlEvent;
        if (_renderer != IntPtr.Zero && IsMouseEvent(converted))
        {
            SDL.ConvertEventToRenderCoordinates(_renderer, ref converted);
        }

        _sdlCursor?.HandleSdlEvent(converted);
        _sdlKeyboard?.HandleSdlEvent(converted);
    }

    private static bool IsMouseEvent(in SDL.Event sdlEvent) => (SDL.EventType)sdlEvent.Type
        is SDL.EventType.MouseMotion or SDL.EventType.MouseButtonDown or SDL.EventType.MouseButtonUp
        or SDL.EventType.MouseWheel;

    /// <inheritdoc/>
    protected override (int width, int height) GetWindowSize()
    {
        if (_renderer != IntPtr.Zero && SDL.GetRenderOutputSize(_renderer, out int width, out int height))
        {
            return (width, height);
        }
        return base.GetWindowSize();
    }

    /// <summary>
    /// Draws Gum: renders into the service's SDL_Texture (recreated when the renderer's output size changed) and
    /// draws it over the whole render target with SDL_RenderTexture. Call between your SDL_RenderClear and
    /// SDL_RenderPresent.
    /// </summary>
    public override void Draw()
    {
        if (_skiaContext == null)
        {
            base.Draw();
            return;
        }

        (int width, int height) = GetWindowSize();
        _targetHolder ??= new SkiaTargetHolder<ISdl3RendererTarget>(
            (w, h) => new Sdl3RendererTarget(_skiaContext, w, h),
            canvas => SystemManagers.Default.Canvas = canvas,
            HandleResize);

        if (_targetHolder.BeginFrame(width, height) == null)
        {
            return;
        }

        ISdl3RendererTarget target = _targetHolder.Target!;
        try
        {
            base.Draw();
        }
        finally
        {
            target.End();
        }

        SDL.RenderTexture(_renderer, target.Texture, IntPtr.Zero, IntPtr.Zero);
    }

    /// <inheritdoc/>
    public override void Uninitialize()
    {
        base.Uninitialize();
        ReleaseRendererResources();
        // The base disposed them; later events must not reach them.
        _sdlCursor = null;
        _sdlKeyboard = null;
    }

    // Targets go before the context, and both before the app destroys its renderer.
    private void ReleaseRendererResources()
    {
        _targetHolder?.Dispose();
        _targetHolder = null;
        _skiaContext?.Dispose();
        _skiaContext = null;
        _window = IntPtr.Zero;
        _renderer = IntPtr.Zero;
    }

    private partial Cursor CreateHostCursor()
    {
        _sdlCursor = new Cursor { UsesSdlSystemCursors = _window != IntPtr.Zero };
        return _sdlCursor;
    }

    private partial Keyboard? CreateHostKeyboard()
    {
        _sdlKeyboard = new Keyboard();
        IntPtr window = _window;
        if (window != IntPtr.Zero)
        {
            _sdlKeyboard.StartableTextInput = new SharedTextInput(
                () => SDL.StartTextInput(window), () => SDL.StopTextInput(window), () => SDL.TextInputActive(window));
        }
        return _sdlKeyboard;
    }

    /// <inheritdoc/>
    void IGumService.ApplyGamePadState(Gum.Input.GamePad gamepad, int index, double time)
    {
        // Gamepads are not wired on SDL3 yet.
        gamepad.SetConnected(false);
        gamepad.Activity(time);
    }
}
#endif
