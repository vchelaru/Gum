using System;

namespace Gum.Forms.Controls
{
    /// <summary>
    /// An <see cref="IGumClipboard"/> whose writes can fail or finish later, such as a browser's, and which
    /// reports that, so a cut can keep the text the clipboard refused.
    /// </summary>
    internal interface IReportingClipboard : IGumClipboard
    {
        /// <summary>
        /// Writes text to the clipboard. <paramref name="onCompleted"/> is called with true if the text was
        /// written: during this call when the write finishes at once, otherwise later on the game loop.
        /// </summary>
        void SetText(string text, Action<bool> onCompleted);
    }
}
