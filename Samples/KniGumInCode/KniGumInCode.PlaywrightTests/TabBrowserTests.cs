using Microsoft.Playwright;
using Xunit;

namespace KniGumInCode.PlaywrightTests;

/// <summary>
/// Tab in a web build (#9139). While the game has focus, Tab moves between Gum controls instead of moving the
/// browser's focus to the next element on the page; Keyboard.KeepTabInGame = false gives Tab back to the page.
/// Each test adds an HTML input and button to the page, standing in for a page that embeds the game.
/// </summary>
public class TabBrowserTests : IClassFixture<GumBrowserFixture>
{
    readonly GumBrowserFixture _browser;

    public TabBrowserTests(GumBrowserFixture browser) => _browser = browser;

    IPage Page => _browser.Page;

    [Fact]
    public async Task Tab_KeepTabInGame_MovesFocusBetweenGumControlsAndKeepsTheGameFocused()
    {
        await PrepareAsync(keepTabInGame: true);
        await FocusGumControlAsync("TextBox1");

        await Page.Keyboard.PressAsync("Tab");
        await WaitForGumFocusAsync("TextBox2");
        Assert.Equal("BODY", await ActiveElementTagAsync());
        Assert.True(await Page.EvaluateAsync<bool>("() => document.hasFocus()"));

        await Page.Keyboard.PressAsync("Shift+Tab");
        await WaitForGumFocusAsync("TextBox1");
        Assert.Equal("BODY", await ActiveElementTagAsync());
    }

    [Fact]
    public async Task Tab_KeepTabInGameOff_MovesBrowserFocusToThePage()
    {
        await PrepareAsync(keepTabInGame: false);
        await FocusGumControlAsync("TextBox1");

        await Page.Keyboard.PressAsync("Tab");

        Assert.Equal("pageInput", await ActiveElementIdAsync());
    }

    [Fact]
    public async Task Tab_InAnHtmlInput_KeepsItsBrowserDefault()
    {
        await PrepareAsync(keepTabInGame: true);
        await Page.FocusAsync("#pageInput");

        await Page.Keyboard.PressAsync("Tab");

        Assert.Equal("pageButton", await ActiveElementIdAsync());
    }

    // Sets the option and adds the page's own focusable elements once, then clears any browser focus.
    async Task PrepareAsync(bool keepTabInGame)
    {
        await Page.EvaluateAsync("v => window.gumAutomation.setKeepTabInGame(v)", keepTabInGame);
        await Page.EvaluateAsync(@"() => {
            if (!document.getElementById('pageInput')) {
                const input = document.createElement('input');
                input.id = 'pageInput';
                const button = document.createElement('button');
                button.id = 'pageButton';
                button.textContent = 'After the game';
                document.body.append(input, button);
            }
            if (document.activeElement) document.activeElement.blur();
        }");
    }

    async Task FocusGumControlAsync(string name)
    {
        GumBounds bounds = await Page.GumBoundsAsync(name);
        await Page.Mouse.ClickAsync((float)bounds.CenterX, (float)bounds.CenterY);
        await WaitForGumFocusAsync(name);
    }

    // Gum updates on the game's next frame, so poll instead of reading straight after input.
    Task WaitForGumFocusAsync(string name) =>
        Page.WaitForFunctionAsync(
            "n => window.gumAutomation.focused() === n",
            name,
            new PageWaitForFunctionOptions { Timeout = 5000 });

    Task<string> ActiveElementTagAsync() => Page.EvaluateAsync<string>("() => document.activeElement.tagName");

    Task<string> ActiveElementIdAsync() => Page.EvaluateAsync<string>("() => document.activeElement.id");
}
