using Microsoft.Playwright;
using Xunit;

namespace KniGumInCode.PlaywrightTests;

/// <summary>
/// Ctrl+C, Ctrl+X and Ctrl+V in a TextBox reach the browser's clipboard with no setup in the game (#9978).
/// Each test opens its own page, because .NET looks up each clipboard function once per page.
/// </summary>
public class ClipboardBrowserTests : IClassFixture<GumBrowserFixture>
{
    readonly GumBrowserFixture _browser;
    readonly List<string> _pageErrors = new List<string>();

    public ClipboardBrowserTests(GumBrowserFixture browser) => _browser = browser;

    [Fact]
    public async Task CopyThenPaste_InsertsTheCopiedText()
    {
        IPage page = await OpenPageAsync("clipboard-read", "clipboard-write");
        try
        {
            await TypeAndSelectAllAsync(page, "hello");

            await page.Keyboard.PressAsync("Control+c");

            await WaitForClipboardAsync(page, "hello");
            await ClickAsync(page, "TextBox2");
            await page.Keyboard.PressAsync("Control+v");
            await WaitForTextAsync(page, "TextBox2", "hello");
            Assert.Empty(_pageErrors);
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    [Fact]
    public async Task Cut_RemovesTheTextAndPutsItOnTheClipboard()
    {
        IPage page = await OpenPageAsync("clipboard-read", "clipboard-write");
        try
        {
            await TypeAndSelectAllAsync(page, "hello");

            await page.Keyboard.PressAsync("Control+x");

            await WaitForTextAsync(page, "TextBox1", "");
            await WaitForClipboardAsync(page, "hello");
            Assert.Empty(_pageErrors);
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    [Fact]
    public async Task CopyAndPaste_ClipboardPermissionRefused_KeepsTheGameRunning()
    {
        // Granting no permission refuses all of them.
        IPage page = await OpenPageAsync();
        try
        {
            Assert.Equal("denied", await page.EvaluateAsync<string>(
                "async () => (await navigator.permissions.query({ name: 'clipboard-read' })).state"));

            await AssertCopyAndPasteDoNothingAsync(page);
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    // A page served over plain http from another computer has no navigator.clipboard.
    [Fact]
    public async Task CopyAndPaste_PageHasNoClipboard_KeepsTheGameRunning()
    {
        IPage page = await OpenPageAsync();
        try
        {
            await page.EvaluateAsync("() => Object.defineProperty(navigator, 'clipboard', { value: undefined })");

            await AssertCopyAndPasteDoNothingAsync(page);
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    async Task AssertCopyAndPasteDoNothingAsync(IPage page)
    {
        await TypeAndSelectAllAsync(page, "hello");
        await page.Keyboard.PressAsync("Control+c");
        await ClickAsync(page, "TextBox2");
        await page.Keyboard.TypeAsync("a");
        await WaitForTextAsync(page, "TextBox2", "a");

        // Twice, because a failed read must not break the next one.
        await page.Keyboard.PressAsync("Control+v");
        await Task.Delay(300);
        await page.Keyboard.PressAsync("Control+v");
        await Task.Delay(300);

        await page.Keyboard.TypeAsync("b");
        await WaitForTextAsync(page, "TextBox2", "ab");
        Assert.Empty(_pageErrors);
    }

    async Task<IPage> OpenPageAsync(params string[] permissions)
    {
        IPage page = await _browser.OpenPageAsync(hasTouch: false);
        page.PageError += (_, error) => { lock (_pageErrors) _pageErrors.Add(error); };
        page.Console += (_, message) =>
        {
            // Gum's own warnings are errors in the console on MonoGame web, and have nothing to do with the clipboard.
            if (message.Type == "error" && !message.Text.StartsWith("[Gum]"))
            {
                lock (_pageErrors) _pageErrors.Add(message.Text);
            }
        };
        await page.Context.GrantPermissionsAsync(permissions);
        return page;
    }

    async Task TypeAndSelectAllAsync(IPage page, string text)
    {
        await ClickAsync(page, "TextBox1");
        await page.Keyboard.TypeAsync(text);
        await WaitForTextAsync(page, "TextBox1", text);
        await page.Keyboard.PressAsync("Control+a");
    }

    static async Task ClickAsync(IPage page, string name)
    {
        GumBounds bounds = await page.GumBoundsAsync(name);
        await page.Mouse.ClickAsync((float)bounds.CenterX, (float)bounds.CenterY);
        await page.WaitForFunctionAsync("n => window.gumAutomation.focused() === n", name,
            new PageWaitForFunctionOptions { Timeout = 5000 });
        // The press and release play out one per frame; text typed while the button is held gets selected.
        await Task.Delay(500);
    }

    Task WaitForTextAsync(IPage page, string textBox, string expected) =>
        WaitForAsync(() => page.GumGetTextAsync(textBox + ".TextInstance", "Text"), expected, textBox + " text");

    Task WaitForClipboardAsync(IPage page, string expected) =>
        WaitForAsync(() => page.EvaluateAsync<string?>("() => navigator.clipboard.readText()"), expected, "clipboard");

    // Gum updates on the game's next frame and the clipboard answers later still, so poll.
    async Task WaitForAsync(Func<Task<string?>> read, string expected, string description)
    {
        string? last = null;
        for (int i = 0; i < 50; i++)
        {
            last = await read();
            if ((last ?? "") == expected)
            {
                return;
            }
            await Task.Delay(100);
        }
        string errors;
        lock (_pageErrors)
        {
            errors = string.Join("\n", _pageErrors);
        }
        Assert.Fail($"{description}: expected \"{expected}\", got \"{last}\". Page errors:\n{errors}");
    }
}
