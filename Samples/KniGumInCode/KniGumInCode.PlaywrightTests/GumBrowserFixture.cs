using Microsoft.Playwright;
using Xunit;

namespace KniGumInCode.PlaywrightTests;

/// <summary>
/// Starts the installed Chrome, opens the sample page and waits until the Gum automation bridge
/// (window.gumAutomation) reports the game is running. The sample must already be served; see the README.
/// </summary>
public class GumBrowserFixture : IAsyncLifetime
{
    // Where the published sample is served. Override with the GUM_SAMPLE_URL environment variable.
    public static string Url => Environment.GetEnvironmentVariable("GUM_SAMPLE_URL") ?? "http://localhost:5088/";

    IPlaywright? _playwright;
    IBrowser? _browser;

    public IPage Page { get; private set; } = null!;

    /// <summary>Every console line the pages printed, for diagnosing a failed test.</summary>
    public List<string> ConsoleMessages { get; } = new List<string>();

    public async Task InitializeAsync()
    {
        _playwright = await Playwright.CreateAsync();

        // Channel = "chrome" uses the Chrome that is already installed, so nothing is downloaded
        // (no "playwright install"). SwiftShader gives headless Chrome a software WebGL.
        _browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
        {
            Channel = "chrome",
            Headless = Environment.GetEnvironmentVariable("GUM_HEADED") != "1",
            Args = new[] { "--enable-unsafe-swiftshader" },
        });

        Page = await OpenPageAsync(hasTouch: false);
    }

    /// <summary>
    /// Opens the sample in a new page of its own, in a context that has touch when <paramref name="hasTouch"/>
    /// is true (needed for page.Touchscreen). Dispose the page's context when done.
    /// </summary>
    public async Task<IPage> OpenPageAsync(bool hasTouch)
    {
        IBrowserContext context = await _browser!.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = 1024, Height = 768 },
            HasTouch = hasTouch,
        });
        IPage page = await context.NewPageAsync();
        page.Console += (_, message) => { lock (ConsoleMessages) ConsoleMessages.Add(message.Text); };
        await page.GotoAsync(Url);

        // The Blazor runtime downloads, then the first frame creates the game, then the bridge installs.
        try
        {
            await page.WaitForFunctionAsync(
                "() => { try { return window.gumAutomation && window.gumAutomation.ready(); } catch { return false; } }",
                null,
                new PageWaitForFunctionOptions { Timeout = 120_000 });
        }
        catch (TimeoutException exception)
        {
            string console;
            lock (ConsoleMessages)
            {
                console = string.Join("\n", ConsoleMessages.TakeLast(40));
            }
            throw new TimeoutException($"The game never reported ready. Last console lines:\n{console}", exception);
        }
        return page;
    }

    public async Task DisposeAsync()
    {
        if (_browser != null) await _browser.CloseAsync();
        _playwright?.Dispose();
    }
}
