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
    /// A read that fails, such as one the browser refuses, returns null.
    /// </summary>
    public static string? GetText(Action? callback)
    {
#if IOS
        return string.Empty;
#else
        if ((InjectedClipboard ?? PlatformClipboard) is { } clipboard)
        {
            if (_asyncReadTask == null)
            {
                _asyncReadTask = Task.Run(() => ReadOrNullAsync(clipboard));
                _asyncReadTask.ContinueWith((t) => callback?.Invoke());
            }
            else
            {
                if (_asyncReadTask.IsCompleted)
                {
                    string? result = _asyncReadTask.Result;
                    _asyncReadTask = null;
                    return result;
                }
            }

            return null;
        }

        return ClipboardService.GetText();
#endif
    }

    public static void PushStringToClipboard(string text)
    {
#if IOS
        // todo - do we care to fix this?
#else
        if ((InjectedClipboard ?? PlatformClipboard) is { } clipboard)
        {
            _ = WriteOrIgnoreAsync(clipboard, text);
            return;
        }

        ClipboardService.SetText(text);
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

    private static async Task WriteOrIgnoreAsync(IClipboard clipboard, string text)
    {
        try
        {
            await clipboard.SetTextAsync(text);
        }
        catch (Exception)
        {
            // The text stays off the clipboard.
        }
    }
#endif
}
