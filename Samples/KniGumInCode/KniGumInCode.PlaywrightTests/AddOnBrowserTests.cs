using Microsoft.Playwright;
using Xunit;

namespace KniGumInCode.PlaywrightTests;

/// <summary>
/// Gum.Shapes, KernSmith and Gum.Expressions set themselves up in the browser with no call in game code (#9366): the sample
/// draws a rounded rectangle, generates its fonts with KernSmith (StbTrueType, picked automatically in the browser) and
/// installs the expression evaluator, and AddOnStatus reports each, including whether its own text got a KernSmith atlas font.
/// </summary>
public class AddOnBrowserTests : IClassFixture<GumBrowserFixture>
{
    // AriaSnapshotBrowserTests puts the same text in its HTML template.
    public const string ExpectedStatus = "shapes=True font=KernSmithFontCreator rasterized=True expressions=True";

    readonly GumBrowserFixture _browser;

    public AddOnBrowserTests(GumBrowserFixture browser) => _browser = browser;

    [Fact]
    public async Task AddOns_SetThemselvesUp_WithNoSetupCall()
    {
        string? status = await _browser.Page.GumGetTextAsync("AddOnStatus", "Text");

        await SaveScreenshotAsync(status);
        Assert.Equal(ExpectedStatus, status);
    }

    // GUM_SCREENSHOT_DIR keeps a labeled screenshot of the page for review.
    async Task SaveScreenshotAsync(string? status)
    {
        string? folder = Environment.GetEnvironmentVariable("GUM_SCREENSHOT_DIR");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }
        string label = (Environment.GetEnvironmentVariable("GUM_SCREENSHOT_LABEL") ?? GumBrowserFixture.Url) + " | " + status;
        await _browser.Page.EvaluateAsync(
            "label => { const d = document.createElement('div'); d.textContent = label; " +
            "d.style.cssText = 'position:fixed;left:0;bottom:0;right:0;padding:6px;background:#000;color:#ff0;font:16px monospace;z-index:99999'; " +
            "document.body.appendChild(d); }",
            label);
        Directory.CreateDirectory(folder);
        string name = (Environment.GetEnvironmentVariable("GUM_SCREENSHOT_LABEL") ?? "browser").Replace(' ', '-') + ".png";
        await _browser.Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(folder, name) });
    }
}
