using Microsoft.Playwright;
using Xunit;

namespace KniGumInCode.PlaywrightTests;

/// <summary>
/// Playwright's standard key press, whose down and up land between two game frames (#9134). Its own
/// class, so it gets a fresh page with the combo box closed.
/// </summary>
public class KeyboardBrowserTests : IClassFixture<GumBrowserFixture>
{
    readonly GumBrowserFixture _browser;

    public KeyboardBrowserTests(GumBrowserFixture browser) => _browser = browser;

    [Fact]
    public async Task PressEscape_ClosesTheComboBoxDropDown()
    {
        GumBounds comboBox = await _browser.Page.GumBoundsAsync("OptionsComboBox");
        // A press that happens to straddle a frame registers even without the fix, so repeat it.
        for (int i = 0; i < 3; i++)
        {
            await _browser.Page.Mouse.ClickAsync((float)comboBox.CenterX, (float)comboBox.CenterY);
            await WaitForVisibleAsync("ListBoxInstance", true);

            await _browser.Page.Keyboard.PressAsync("Escape");

            await WaitForVisibleAsync("ListBoxInstance", false);
        }
    }

    // Gum updates on the game's next frame, so poll instead of reading straight after input.
    Task WaitForVisibleAsync(string name, bool visible) =>
        _browser.Page.WaitForFunctionAsync(
            // A closed drop-down leaves the tree, and find throws for a missing element.
            "([n, v]) => { try { return window.gumAutomation.find(n).visible === v; } catch { return v === false; } }",
            new object[] { name, visible },
            new PageWaitForFunctionOptions { Timeout = 5000 });
}
