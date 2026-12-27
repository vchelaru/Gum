#if !IOS
using System;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using TextCopy;

namespace Gum.Clipboard;

/// <summary>
/// The browser's clipboard (<c>navigator.clipboard</c>) in web builds (KNI and MonoGame, #9978). A read or
/// write fails when the browser refuses it, or when the page has no clipboard (plain http from another computer).
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed partial class BrowserClipboard : IClipboard
{
    public Task<string?> GetTextAsync(CancellationToken cancellation = default)
    {
        ThrowIfNoClipboard();
        return ReadText();
    }

    public Task SetTextAsync(string text, CancellationToken cancellation = default)
    {
        ThrowIfNoClipboard();
        return WriteText(text);
    }

    public string? GetText() => throw new NotSupportedException("A browser's clipboard can only be read asynchronously.");

    public void SetText(string text) => throw new NotSupportedException("A browser's clipboard can only be written asynchronously.");

    // Calling the imports on a page with no navigator.clipboard makes Blazor show its error bar, even when
    // the exception is caught.
    private static void ThrowIfNoClipboard()
    {
        // Not disposed: other code may hold the same proxies, see SharedProxyNote in BrowserInputEvents.
        JSObject? navigator = JSHost.GlobalThis.GetPropertyAsJSObject("navigator");
        if (navigator?.GetPropertyAsJSObject("clipboard") == null)
        {
            throw new InvalidOperationException("This page has no navigator.clipboard.");
        }
    }

    [JSImport("globalThis.navigator.clipboard.readText")]
    private static partial Task<string?> ReadText();

    [JSImport("globalThis.navigator.clipboard.writeText")]
    private static partial Task WriteText(string text);
}
#endif
