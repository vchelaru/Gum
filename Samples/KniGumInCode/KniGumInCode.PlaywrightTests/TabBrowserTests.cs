using Microsoft.Playwright;
using Xunit;

namespace KniGumInCode.PlaywrightTests;

/// <summary>
/// Tab in a web build (#9139). While the game has focus, Tab moves between Gum controls instead of moving the
/// browser's focus to the next element on the page; Keyboard.KeepTabInGame = false gives Tab back to the page.
/// Each test adds an HTML input and button to the page, standing in for a page that embeds the game.
/// MonoGame's web host makes its canvas focusable and its SDL key handler blocks Tab across the whole page, so the tests that need Tab to reach the page are skipped there.
/// </summary>
public class TabBrowserTests : IClassFixture<GumBrowserFixture>
{
    readonly GumBrowserFixture _browser;

    public TabBrowserTests(GumBrowserFixture browser) => _browser = browser;

    IPage Page => _browser.Page;

    const string MonoGameTakesTab =
        "MonoGame's SDL host calls preventDefault on every Tab in the page, so Tab cannot reach the page. Gum itself ignores keys typed outside the game since #9147.";

    [Fact]
    public async Task Tab_KeepTabInGame_MovesFocusBetweenGumControlsAndKeepsTheGameFocused()
    {
        await PrepareAsync(keepTabInGame: true);
        await FocusGumControlAsync("TextBox1");
        // KNI's canvas is not focusable, so the game has focus while the body does; MonoGame's canvas takes focus on click.
        string gameElement = await IsMonoGameAsync() ? "CANVAS" : "BODY";
        Assert.Equal(gameElement, await ActiveElementTagAsync());

        await Page.Keyboard.PressAsync("Tab");
        await WaitForGumFocusAsync("TextBox2");
        Assert.Equal(gameElement, await ActiveElementTagAsync());
        Assert.True(await Page.EvaluateAsync<bool>("() => document.hasFocus()"));

        await Page.Keyboard.PressAsync("Shift+Tab");
        await WaitForGumFocusAsync("TextBox1");
        Assert.Equal(gameElement, await ActiveElementTagAsync());
    }

    [SkippableFact]
    public async Task Tab_KeepTabInGameOff_MovesBrowserFocusToThePage()
    {
        Skip.If(await IsMonoGameAsync(), MonoGameTakesTab);
        await PrepareAsync(keepTabInGame: false);
        await FocusGumControlAsync("TextBox1");

        await Page.Keyboard.PressAsync("Tab");

        Assert.Equal("pageInput", await ActiveElementIdAsync());
    }

    [SkippableFact]
    public async Task Tab_InAnHtmlInput_KeepsItsBrowserDefault()
    {
        Skip.If(await IsMonoGameAsync(), MonoGameTakesTab);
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

    // MonoGame's web build is a plain Emscripten page whose Module owns the canvas; KNI's is a Blazor page.
    Task<bool> IsMonoGameAsync() =>
        Page.EvaluateAsync<bool>("() => typeof Module !== 'undefined' && !!Module.canvas");

    Task<string> ActiveElementTagAsync() => Page.EvaluateAsync<string>("() => document.activeElement.tagName");

    Task<string> ActiveElementIdAsync() => Page.EvaluateAsync<string>("() => document.activeElement.id");
}
