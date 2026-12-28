using Microsoft.Playwright;
using Xunit;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace KniGumInCode.PlaywrightTests;

/// <summary>
/// Reads the Gum accessibility tree from the running browser build through
/// window.gumAutomation.ariaSnapshot() and checks it with Playwright's own matcher. Its own class,
/// so it gets a fresh page that the other tests have not typed into.
/// </summary>
public class AriaSnapshotBrowserTests : IClassFixture<GumBrowserFixture>
{
    readonly GumBrowserFixture _browser;
    readonly ITestOutputHelper _output;

    public AriaSnapshotBrowserTests(GumBrowserFixture browser, ITestOutputHelper output)
    {
        _browser = browser;
        _output = output;
    }

    [Fact]
    public async Task AriaSnapshot_FromTheRunningGame_MatchesAsAPlaywrightTemplate()
    {
        string yaml = await _browser.Page.EvaluateAsync<string>("() => window.gumAutomation.ariaSnapshot()");
        _output.WriteLine(yaml);

        // toMatchAriaSnapshot needs a DOM, so the YAML from the game is the template and the subject
        // is the same screen written as HTML, the way a later web ARIA mirror would render it.
        IBrowserContext context = await _browser.Page.Context.Browser!.NewContextAsync();
        IPage page = await context.NewPageAsync();
        await page.SetContentAsync(
            "<div>This is a colored rectangle:</div><div>This is a (line) rectangle:</div>" +
            "<div>This is a sprite:</div><div>This is a NineSlice:</div>" +
            "<div>Hello, I am using a custom font.<br>Pretty cool huh?</div><div>This is a polygon:</div>" +
            "<input type=text placeholder='Text Placeholder'><input type=text placeholder='Text Placeholder'>" +
            "<div role=combobox></div>" +
            "<input type=password placeholder='Text Placeholder'><textarea placeholder='Text Placeholder'></textarea>" +
            // AddOnStatus (#9366), which AddOnBrowserTests checks.
            "<div>" + AddOnBrowserTests.ExpectedStatus + "</div>");
        _output.WriteLine("Playwright ariaSnapshot of the HTML version:");
        _output.WriteLine(await page.Locator("body").AriaSnapshotAsync());

        await Expect(page.Locator("body")).ToMatchAriaSnapshotAsync(yaml, new() { Timeout = 2000 });
        await context.CloseAsync();
    }
}
