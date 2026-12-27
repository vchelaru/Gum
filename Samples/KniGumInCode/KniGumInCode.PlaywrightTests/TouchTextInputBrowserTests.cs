using Microsoft.Playwright;
using Xunit;

namespace KniGumInCode.PlaywrightTests;

/// <summary>The HTML text box Gum opens over the game when a TextBox is tapped by touch (#9980).</summary>
public class TouchTextInputBrowserTests : IClassFixture<GumBrowserFixture>
{
    readonly GumBrowserFixture _browser;

    public TouchTextInputBrowserTests(GumBrowserFixture browser) => _browser = browser;

    [Fact]
    public async Task Tap_OpensATextBox_ThatKeepsInputFromTheGameUntilItCloses()
    {
        IPage page = await _browser.OpenPageAsync(hasTouch: true);
        try
        {
            ILocator field = page.Locator("dialog input");
            await TapAsync(page, "TextBox1");
            await field.WaitForAsync();

            // The page blocks the space key's default for the game, which must not happen in the field.
            await field.TapAsync();
            await page.Keyboard.TypeAsync("a <b>");
            Assert.Equal("a <b>", await field.InputValueAsync());
            // The engines listen on the window or the canvas, so a tap beside the text box must reach neither.
            await page.EvaluateAsync(
                "() => { window.touchesSeen = 0; window.addEventListener('touchstart', () => window.touchesSeen++); }");
            await page.Touchscreen.TapAsync(1000, 740);
            Assert.Equal(0, await page.EvaluateAsync<int>("() => window.touchesSeen"));
            Assert.NotEqual("a <b>", await page.GumGetTextAsync("TextBox1.TextInstance", "Text"));

            await page.Locator("dialog button", new PageLocatorOptions { HasText = "OK" }).TapAsync();
            await WaitForTextAsync(page, "a <b>");
            Assert.Equal(0, await page.Locator("dialog").CountAsync());

            await TapAsync(page, "TextBox1");
            await field.FillAsync("cancelled");
            await page.Keyboard.PressAsync("Escape");
            await page.Locator("dialog").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Detached });

            // The game has the keyboard again, and Escape left the text alone.
            await page.Keyboard.TypeAsync("!");
            await WaitForTextAsync(page, "a <b>!");
        }
        finally
        {
            await page.Context.DisposeAsync();
        }
    }

    [Fact]
    public async Task MouseClick_OpensNoTextBox_WhenThePageHasTouch()
    {
        IPage page = await _browser.OpenPageAsync(hasTouch: true);
        try
        {
            GumBounds bounds = await page.GumBoundsAsync("TextBox1");
            await page.Mouse.ClickAsync((float)bounds.CenterX, (float)bounds.CenterY);
            await page.Keyboard.TypeAsync("mouse");

            await WaitForTextAsync(page, "mouse");
            Assert.Equal(0, await page.Locator("dialog").CountAsync());
        }
        finally
        {
            await page.Context.DisposeAsync();
        }
    }

    static async Task TapAsync(IPage page, string name)
    {
        GumBounds bounds = await page.GumBoundsAsync(name);
        await page.Touchscreen.TapAsync((float)bounds.CenterX, (float)bounds.CenterY);
    }

    // Gum updates on the game's next frame, so poll instead of reading straight after input.
    static Task WaitForTextAsync(IPage page, string text) =>
        page.WaitForFunctionAsync(
            "text => window.gumAutomation.get('TextBox1.TextInstance', 'Text') === text",
            text, new PageWaitForFunctionOptions { Timeout = 5000 });
}
