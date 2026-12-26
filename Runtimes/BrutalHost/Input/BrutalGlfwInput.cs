using Brutal.GlfwApi;
using System;
using Gum.Wireframe;
using System.Collections.Generic;
using GumKeys = Gum.Forms.Input.Keys;

namespace Gum.Input;

/// <summary>
/// <see cref="IBrutalInput"/> over a BRUTAL <see cref="GlfwWindow"/>. Not covered by unit tests, which cannot
/// create a GLFW window; the seam above it is.
/// </summary>
internal sealed class BrutalGlfwInput : IBrutalInput
{
    private readonly GlfwWindow _window;
    // Standard cursors are created once per process and shared by every input, so a repeated Initialize
    // does not create (and leak) a new set; GLFW destroys the remaining ones at terminate.
    private static readonly Dictionary<GlfwStandardCursor, GlfwCursor> _cursors = new();
    private Action<double>? _scrolled;
    private Action<uint>? _charTyped;

    public BrutalGlfwInput(GlfwWindow window)
    {
        _window = window ?? throw new ArgumentNullException(nameof(window));
    }

    public double CursorX => _window.CursorPos.X;

    public double CursorY => _window.CursorPos.Y;

    public int WindowWidth => _window.Size.X;

    public int WindowHeight => _window.Size.Y;

    public int FramebufferWidth => _window.FramebufferSize.X;

    public int FramebufferHeight => _window.FramebufferSize.Y;

    public bool IsMouseButtonDown(MouseButton button)
    {
        GlfwMouseButton glfwButton = button switch
        {
            MouseButton.Left => GlfwMouseButton.Left,
            MouseButton.Middle => GlfwMouseButton.Middle,
            _ => GlfwMouseButton.Right,
        };
        return _window.GetMouseButton(glfwButton) == GlfwButtonAction.Press;
    }

    // GetKey reports Press for a held key; Repeat is only delivered to key callbacks.
    public bool IsKeyDown(GumKeys key) =>
        GumToGlfw.TryGetValue(key, out GlfwKey glfwKey) && _window.GetKey(glfwKey) == GlfwKeyAction.Press;

    // The window callbacks are attached only while something listens, so a replaced cursor or keyboard
    // does not keep the old one subscribed.
    public event Action<double>? Scrolled
    {
        add
        {
            if (_scrolled == null)
            {
                _window.OnScroll += HandleScroll;
            }
            _scrolled += value;
        }
        remove
        {
            _scrolled -= value;
            if (_scrolled == null)
            {
                _window.OnScroll -= HandleScroll;
            }
        }
    }

    public event Action<uint>? CharTyped
    {
        add
        {
            if (_charTyped == null)
            {
                _window.OnChar += HandleChar;
            }
            _charTyped += value;
        }
        remove
        {
            _charTyped -= value;
            if (_charTyped == null)
            {
                _window.OnChar -= HandleChar;
            }
        }
    }

    // Glfw.Clipboard has no window argument: BRUTAL passes a null window to GLFW.
    public string? ClipboardText
    {
        get => Glfw.Clipboard;
        set
        {
            if (value != null)
            {
                Glfw.Clipboard = value;
            }
        }
    }

    public void SetCursorShape(Cursors shape)
    {
        GlfwStandardCursor glfwShape = shape switch
        {
            Cursors.SizeNS => GlfwStandardCursor.ResizeNs,
            Cursors.SizeWE => GlfwStandardCursor.ResizeEw,
            Cursors.SizeNWSE => GlfwStandardCursor.ResizeNwse,
            Cursors.SizeNESW => GlfwStandardCursor.ResizeNesw,
            _ => GlfwStandardCursor.Arrow,
        };

        if (!_cursors.TryGetValue(glfwShape, out GlfwCursor cursor))
        {
            cursor = Glfw.CreateCursor(glfwShape);
            _cursors[glfwShape] = cursor;
        }
        _window.SetCursor(cursor);
    }

    public bool TryReadGamepad(int index, out GamePadSnapshot snapshot)
    {
        snapshot = default;
        if (!Glfw.JoystickIsGamepad(index) || !Glfw.GetGamepadState(index, out GlfwGamepadState state))
        {
            return false;
        }

        byte[] buttons = new byte[GamePadDriver.ButtonCount];
        float[] axes = new float[GamePadDriver.AxisCount];
        unsafe
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                buttons[i] = state.Buttons[i];
            }
            for (int i = 0; i < axes.Length; i++)
            {
                axes[i] = state.Axes[i];
            }
        }
        snapshot = GamePadDriver.ToSnapshot(buttons, axes);
        return true;
    }

    /// <summary>
    /// Maps <see cref="GumKeys"/> to <see cref="GlfwKey"/>. Keys GLFW has no equivalent for (media, browser
    /// and IME keys, and so on) are omitted, so querying them returns false.
    /// </summary>
    internal static readonly IReadOnlyDictionary<GumKeys, GlfwKey> GumToGlfw =
        GlfwKeyCodes.CreateTable(code => (GlfwKey)code);

    private void HandleScroll(GlfwWindow window, Brutal.Numerics.double2 offset) => _scrolled?.Invoke(offset.Y);

    private void HandleChar(GlfwWindow window, uint codepoint) => _charTyped?.Invoke(codepoint);
}
