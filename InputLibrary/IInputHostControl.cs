using System;
using Microsoft.Xna.Framework.Input;

namespace InputLibrary
{
    /// <summary>
    /// The subset of a rendering host's control surface that <see cref="Cursor"/> and
    /// <see cref="Keyboard"/> need in order to poll pointer and key state in window-relative
    /// coordinates and focus. Lets those classes be initialized against any host - a live WPF
    /// element, an Avalonia control, or a test double - rather than one concrete UI-framework
    /// control type. Each host samples its own framework's input and reports it in the host's
    /// client space, so the polling classes never touch a platform input API themselves.
    /// </summary>
    public interface IInputHostControl
    {
        /// <summary>
        /// Whether the host control currently has input focus.
        /// </summary>
        bool Focused { get; }

        /// <summary>
        /// The host control's width, in physical pixels. WPF and Avalonia report their own units in
        /// device-independent units (DIU), so their adapters convert by the display's render scale.
        /// </summary>
        int Width { get; }

        /// <summary>
        /// The host control's height, in the same units as <see cref="Width"/>.
        /// </summary>
        int Height { get; }

        /// <summary>
        /// The cursor icon currently displayed over the host control.
        /// </summary>
        CursorKind Cursor { get; set; }

        /// <summary>
        /// Samples the pointer: its position relative to the host's top-left corner, in the same
        /// units as <see cref="Width"/>, and the buttons held. Inside
        /// <see cref="HandlePointerSamples"/> this is the sample being handled, otherwise the current state.
        /// </summary>
        HostPointerState GetPointerState();

        /// <summary>
        /// Calls <paramref name="handleSample"/> once for each press and release since the last call, in
        /// order, and at least once. A canvas calls this every frame, so a click shorter than a frame is
        /// still a press and a release. A host that keeps only the current state calls it once.
        /// </summary>
        void HandlePointerSamples(Action handleSample) => handleSample();

        /// <summary>
        /// Handles the presses and releases that wait for the next frame now, because something is about
        /// to happen that the user did after them. Does nothing when none are waiting.
        /// </summary>
        void HandleWaitingPointerSamples()
        {
        }

        /// <summary>
        /// Samples the keys currently held, as the host sees them.
        /// </summary>
        KeyboardState GetKeyboardState();
    }
}
