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
/// write fails when the browser refuses it.
/// </summary>
[SupportedOSPlatform("browser")]
internal sealed partial class BrowserClipboard : IClipboard
{
    public Task<string?> GetTextAsync(CancellationToken cancellation = default) =>
        HasClipboard() ? ReadText() : Task.FromResult<string?>(null);

    public Task SetTextAsync(string text, CancellationToken cancellation = default) =>
        HasClipboard() ? WriteText(text) : Task.CompletedTask;

    public string? GetText() => throw new NotSupportedException("A browser's clipboard can only be read asynchronously.");

    public void SetText(string text) => throw new NotSupportedException("A browser's clipboard can only be written asynchronously.");

    // A page served over plain http from another computer has no navigator.clipboard. Calling the imports
    // there makes Blazor show its error bar, even though the exception is caught.
    private static bool HasClipboard()
    {
        // Not disposed: other code may hold the same proxies, see SharedProxyNote in BrowserInputEvents.
        JSObject? navigator = JSHost.GlobalThis.GetPropertyAsJSObject("navigator");
        return navigator?.GetPropertyAsJSObject("clipboard") != null;
    }

    [JSImport("globalThis.navigator.clipboard.readText")]
    private static partial Task<string?> ReadText();

    [JSImport("globalThis.navigator.clipboard.writeText")]
    private static partial Task WriteText(string text);
}
#endif
