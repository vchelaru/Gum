using System.Text;
using GumKeys = Gum.Forms.Input.Keys;

namespace Gum.Automation;

/// <summary>A mouse button the driver can press.</summary>
public enum MouseButton
{
    /// <summary>The left button.</summary>
    Primary,
    /// <summary>The right button.</summary>
    Secondary,
    /// <summary>The wheel button.</summary>
    Middle,
}

/// <summary>
/// Where <see cref="GumDriver"/> sends its input. Set <see cref="GumDriver.Input"/> to a game's own
/// implementation when the game feeds Gum through its own <c>Cursor</c> and <c>Keyboard</c>, so gameplay
/// input sees the scripted input too. Each call sets the state read on the next frame the driver runs.
/// </summary>
/// <remarks>
/// Positions are screen pixels in the window's client area, the same space as the mouse state Gum's
/// <c>Cursor</c> reads: <see cref="GumDriver.CenterOf"/> maps an element's world center through the
/// default renderer's camera and viewport offset into that space.
/// </remarks>
public interface IScriptedInput
{
    /// <summary>Sets the cursor position, in screen pixels.</summary>
    void MoveTo(int x, int y);

    /// <summary>Sets whether <paramref name="button"/> is held.</summary>
    void SetButton(MouseButton button, bool held);

    /// <summary>Turns the wheel by <paramref name="detents"/>; negative scrolls down.</summary>
    void Scroll(int detents);

    /// <summary>Sets whether <paramref name="key"/> is held.</summary>
    void SetKey(GumKeys key, bool held);

    /// <summary>Queues text delivered to the focused control.</summary>
    void QueueText(string text);
}

/// <summary>
/// Gum's real <c>Cursor</c> whose input source is scripted state instead of the OS mouse. This half
/// holds the state and is the same on every runtime; the runtime's adapter file derives from that
/// runtime's <c>Cursor</c> and overrides only its <c>GetMouseState</c>, so Gum's unmodified Activity
/// does push, click, double-click, drag and roll-over. Positions are screen pixels.
/// </summary>
public sealed partial class ScriptedCursor
{
    private int _x;
    private int _y;
    private int _wheel;

    /// <summary>Whether the primary button is held on the next frame.</summary>
    public bool PrimaryHeld { get; set; }

    /// <summary>Whether the secondary button is held on the next frame.</summary>
    public bool SecondaryHeld { get; set; }

    /// <summary>Whether the middle button is held on the next frame.</summary>
    public bool MiddleHeld { get; set; }

    /// <summary>Sets the position read on the next frame, in screen pixels.</summary>
    public void MoveTo(int x, int y)
    {
        _x = x;
        _y = y;
    }

    /// <summary>Sets the position and whether the primary button is held on the next frame.</summary>
    public void Place(int x, int y, bool leftDown)
    {
        MoveTo(x, y);
        PrimaryHeld = leftDown;
    }

    /// <summary>Sets whether <paramref name="button"/> is held on the next frame.</summary>
    public void SetButton(MouseButton button, bool held)
    {
        switch (button)
        {
            case MouseButton.Primary: PrimaryHeld = held; break;
            case MouseButton.Secondary: SecondaryHeld = held; break;
            default: MiddleHeld = held; break;
        }
    }

    /// <summary>Turns the wheel; negative scrolls down. One detent is 120 wheel units.</summary>
    public void Scroll(int detents) => _wheel += detents * 120;
}

/// <summary>
/// Gum's real <c>Keyboard</c> whose input source is scripted. This half holds the held keys and the
/// queued text and is the same on every runtime; the runtime's adapter file derives from that
/// runtime's <c>Keyboard</c> and feeds it this state. Key repeat and typed-key logic stay Gum's own.
/// </summary>
public sealed partial class ScriptedKeyboard
{
    private readonly HashSet<GumKeys> _held = new();
    private HashSet<GumKeys> _heldThisFrame = new();
    private HashSet<GumKeys> _heldLastFrame = new();
    private readonly StringBuilder _pendingText = new();

    /// <summary>Sets whether <paramref name="key"/> is held on the next frame.</summary>
    public void SetKey(GumKeys key, bool held)
    {
        if (held) { _held.Add(key); } else { _held.Remove(key); }
    }

    /// <summary>Queues text delivered to the focused control on the next frame.</summary>
    public void QueueText(string text)
    {
        _pendingText.Append(text);
        OnTextQueued();
    }

    /// <summary>
    /// Starts a frame: the keys held now are this frame's keys and the previous frame's become last
    /// frame's, so a runtime that asks per key for presses and releases (raylib) can tell them apart.
    /// <see cref="GumDriver"/> calls it before every frame it runs.
    /// </summary>
    public void BeginFrame()
    {
        (_heldLastFrame, _heldThisFrame) = (_heldThisFrame, _heldLastFrame);
        _heldThisFrame.Clear();
        _heldThisFrame.UnionWith(_held);
    }

    private bool IsHeld(GumKeys key) => _heldThisFrame.Contains(key);

    private bool WasHeld(GumKeys key) => _heldLastFrame.Contains(key);

    // Hands the queued text over once; the next frame's text starts empty.
    private string TakePendingText()
    {
        string text = _pendingText.ToString();
        _pendingText.Clear();
        return text;
    }

    // A runtime whose keyboard is handed text (rather than asking for it) implements this.
    partial void OnTextQueued();
}
