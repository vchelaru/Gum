using System;
using System.Threading.Tasks;
#if !IOS
using TextCopy;
#endif

namespace Gum.Clipboard;

public class ClipboardImplementation
{
#if !IOS
    public static IClipboard? InjectedClipboard { get; set; }

    // The browser's clipboard in a web build, null elsewhere. A game's InjectedClipboard goes first.
    internal static IClipboard? PlatformClipboard { get; set; } = CreatePlatformClipboard();
    private static Task<string?>? _asyncReadTask;

    private static IClipboard? CreatePlatformClipboard()
    {
#if XNALIKE
        if (OperatingSystem.IsBrowser())
        {
            return new BrowserClipboard();
        }
#endif
        return null;
    }
#endif

    /// <summary>
    /// Returns the clipboard text, or null while an asynchronous read (an injected clipboard's or a
    /// browser's) is still pending. <paramref name="callback"/> is invoked when that read completes.
    /// A read that fails, such as one the browser refuses, returns null. A call with a callback replaces a
    /// read that is still pending, which may never finish; the replaced read's callback is not invoked.
    /// </summary>
    public static string? GetText(Action? callback)
    {
#if IOS
        return string.Empty;
#else
        if ((InjectedClipboard ?? PlatformClipboard) is { } clipboard)
        {
            if (_asyncReadTask?.IsCompleted == true)
            {
                string? result = _asyncReadTask.Result;
                _asyncReadTask = null;
                return result;
            }

            if (_asyncReadTask == null || callback != null)
            {
                Task<string?> read = Task.Run(() => ReadOrNullAsync(clipboard));
                _asyncReadTask = read;
                read.ContinueWith(_ =>
                {
                    if (_asyncReadTask == read)
                    {
                        callback?.Invoke();
                    }
                });
            }

            return null;
        }

        return ClipboardService.GetText();
#endif
    }

    public static void PushStringToClipboard(string text) => _ = WriteAsync(text);

    // Whether the text reached the clipboard. Already completed when the clipboard answers at once.
    internal static Task<bool> WriteAsync(string text)
    {
#if IOS
        // todo - do we care to fix this?
        return Task.FromResult(false);
#else
        if ((InjectedClipboard ?? PlatformClipboard) is { } clipboard)
        {
            return TryWriteAsync(clipboard, text);
        }

        ClipboardService.SetText(text);
        return Task.FromResult(true);
#endif
    }

#if !IOS
    // A browser may refuse the clipboard at any time, and that must never reach the game loop.
    private static async Task<string?> ReadOrNullAsync(IClipboard clipboard)
    {
        try
        {
            return await clipboard.GetTextAsync();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static async Task<bool> TryWriteAsync(IClipboard clipboard, string text)
    {
        try
        {
            await clipboard.SetTextAsync(text).ConfigureAwait(false);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
#endif
}
