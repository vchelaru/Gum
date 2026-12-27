using Gum.Forms.Controls;
using RenderingLibrary;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Gum.Clipboard;

/// <summary>
/// MonoGame / KNI / FNA / Raylib / Sokol implementation of <see cref="IGumClipboard"/>.
/// Wraps the existing static <see cref="ClipboardImplementation"/> helper so the
/// platform-agnostic Forms controls in GumCommon can reach clipboard text through
/// the <c>IGumService.Clipboard</c> abstraction. Registered onto
/// <c>GumService.Clipboard</c> during initialization.
/// </summary>
/// <remarks>
/// On iOS the underlying <see cref="ClipboardImplementation"/> stubs out both
/// directions (returns empty / no-op), so iOS callers still go through this path
/// rather than seeing a null clipboard.
/// </remarks>
internal sealed class MonoGameGumClipboard : IReportingClipboard
{
    public string? GetText(Action? callback) => ClipboardImplementation.GetText(callback);

    public void SetText(string text) => ClipboardImplementation.PushStringToClipboard(text);

    public void SetText(string text, Action<bool> onCompleted)
    {
        Task<bool> write = ClipboardImplementation.WriteAsync(text);
        if (write.IsCompleted)
        {
            onCompleted(write.Result);
            return;
        }

        // The write may finish on another thread, so the answer waits for the next Update.
        IGumService? service = IGumService.Default;
        write.ContinueWith(
            finished => service?.DeferredQueue.Enqueue(() => onCompleted(finished.Result)),
            CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }
}
