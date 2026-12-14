using Microsoft.Playwright;
using Xunit;

namespace KniGumInCode.PlaywrightTests;

public class KniGumInCodeBrowserTests : IClassFixture<GumBrowserFixture>
{
    readonly GumBrowserFixture _browser;

    public KniGumInCodeBrowserTests(GumBrowserFixture browser) => _browser = browser;

    [Fact]
    public async Task Find_ReachesNamesInsideAComponent()
    {
        Assert.True(await _browser.Page.GumExistsAsync("OptionsComboBox"));
        // TextInstance exists in many components, so the path goes through the named parent.
        Assert.True(await _browser.Page.GumExistsAsync("OptionsComboBox.TextInstance"));
        Assert.False(await _browser.Page.GumExistsAsync("NoSuchElement"));
    }

    [Fact]
    public async Task Set_ChangesTheVariableAndTheBounds()
    {
        await _browser.Page.GumSetAsync("TitleText", "Text", "Set from Playwright");
        Assert.Equal("Set from Playwright", await _browser.Page.GumGetTextAsync("TitleText", "Text"));

        GumBounds before = await _browser.Page.GumBoundsAsync("ColoredRectangle");
        await _browser.Page.GumSetAsync("ColoredRectangle", "Width", 240);
        GumBounds after = await WaitForAsync(() => _browser.Page.GumBoundsAsync("ColoredRectangle"),
            b => b.Width > before.Width + 1, $"ColoredRectangle wider than {before.Width}");

        // Width is in Gum units; the bounds are CSS pixels, so only the ratio is stable.
        Assert.Equal(240.0 / 120.0, after.Width / before.Width, 2);
    }

    [Fact]
    public async Task ClickAndType_GoThroughTheRealInputPath()
    {
        await ClickAsync("TextBox1");
        await _browser.Page.Keyboard.TypeAsync("hello");

        await WaitForTextAsync("TextBox1.TextInstance", "hello");
    }

    [Fact]
    public async Task Click_OpensTheComboBoxDropDown()
    {
        Assert.False(await _browser.Page.GumVisibleAsync("ListBoxInstance"));

        await ClickAsync("OptionsComboBox");

        await WaitForVisibleAsync("ListBoxInstance", true);
    }

    [Fact]
    public async Task Click_ThenMoveAwayBeforeTheNextFrame_ClicksWhereThePressHappened()
    {
        GumBounds bounds = await _browser.Page.GumBoundsAsync("OptionsComboBox");
        bool wasOpen = await _browser.Page.GumVisibleAsync("ListBoxInstance");

        // Press, release and move away in one task, so no frame runs in between.
        async Task ClickAndMoveAwayAsync() => await _browser.Page.EvaluateAsync(@"([x, y]) => {
            const send = (type, cx, cy, buttons) => document.querySelector('canvas').dispatchEvent(
                new MouseEvent(type, { bubbles: true, clientX: cx, clientY: cy, button: 0, buttons }));
            send('mousemove', x, y, 0);
            send('mousedown', x, y, 1);
            send('mouseup', x, y, 0);
            send('mousemove', x + 400, y + 300, 0);
        }", new[] { bounds.CenterX, bounds.CenterY });

        await ClickAndMoveAwayAsync();
        await WaitForVisibleAsync("ListBoxInstance", !wasOpen);

        // Toggle back so the other tests on this page start from the same state.
        await ClickAndMoveAwayAsync();
        await WaitForVisibleAsync("ListBoxInstance", wasOpen);
    }

    [Fact]
    public async Task TouchTap_WithinOneFrame_ClicksOnce()
    {
        GumBounds bounds = await _browser.Page.GumBoundsAsync("OptionsComboBox");
        bool wasOpen = await _browser.Page.GumVisibleAsync("ListBoxInstance");

        // touchstart and touchend in one task, so no frame runs in between (#9240).
        async Task TapAsync() => await _browser.Page.EvaluateAsync(@"([x, y]) => {
            const canvas = document.querySelector('canvas');
            const touch = new Touch({ identifier: 1, target: canvas, clientX: x, clientY: y });
            canvas.dispatchEvent(new TouchEvent('touchstart',
                { bubbles: true, touches: [touch], targetTouches: [touch], changedTouches: [touch] }));
            canvas.dispatchEvent(new TouchEvent('touchend',
                { bubbles: true, touches: [], targetTouches: [], changedTouches: [touch] }));
        }", new[] { bounds.CenterX, bounds.CenterY });

        await TapAsync();
        await WaitForVisibleAsync("ListBoxInstance", !wasOpen);
        // A second click would toggle it back.
        await Task.Delay(500);
        Assert.Equal(!wasOpen, await _browser.Page.GumVisibleAsync("ListBoxInstance"));

        // Toggle back so the other tests on this page start from the same state.
        await TapAsync();
        await WaitForVisibleAsync("ListBoxInstance", wasOpen);
    }

    // The browser's own tap: touchstart and touchend in one task, then its compatibility mouse events.
    [Fact]
    public async Task TouchscreenTap_ClicksOnce()
    {
        IPage page = await _browser.OpenPageAsync(hasTouch: true);
        try
        {
            GumBounds bounds = await page.GumBoundsAsync("OptionsComboBox");
            Assert.False(await page.GumVisibleAsync("ListBoxInstance"));

            await page.Touchscreen.TapAsync((float)bounds.CenterX, (float)bounds.CenterY);

            bool isOpen = false;
            for (int i = 0; i < 50 && !isOpen; i++)
            {
                await Task.Delay(100);
                isOpen = await page.GumVisibleAsync("ListBoxInstance");
            }
            Assert.True(isOpen, "The tap did not open the combo box drop-down within 5 seconds.");
            // A second click would close it again.
            await Task.Delay(500);
            Assert.True(await page.GumVisibleAsync("ListBoxInstance"), "The tap clicked twice.");
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    [Fact]
    public async Task DoubleClick_SelectsAllTextInATextBox()
    {
        await ClickAsync("TextBox2");
        await _browser.Page.Keyboard.TypeAsync("hello");
        await WaitForTextAsync("TextBox2.TextInstance", "hello");

        GumBounds bounds = await _browser.Page.GumBoundsAsync("TextBox2");
        await _browser.Page.Mouse.DblClickAsync((float)bounds.CenterX, (float)bounds.CenterY);
        // The four button changes play out one per frame; let them finish before typing.
        await Task.Delay(500);
        await _browser.Page.Keyboard.TypeAsync("x");

        await WaitForTextAsync("TextBox2.TextInstance", "x");
    }

    // Playwright's standard click: the press and release land between two game frames (#9129).
    async Task ClickAsync(string name)
    {
        GumBounds bounds = await _browser.Page.GumBoundsAsync(name);
        await _browser.Page.Mouse.ClickAsync((float)bounds.CenterX, (float)bounds.CenterY);
    }

    // Gum updates on the game's next frame, so poll instead of reading straight after a click or set.
    // The failure names the last value read and the focused element, so a timeout says what the game showed.
    async Task<T> WaitForAsync<T>(Func<Task<T>> read, Func<T, bool> condition, string description)
    {
        T last = await read();
        for (int i = 0; i < 50 && !condition(last); i++)
        {
            await Task.Delay(100);
            last = await read();
        }
        if (!condition(last))
        {
            string? focused = await _browser.Page.EvaluateAsync<string?>("() => window.gumAutomation.focused()");
            Assert.Fail($"{description} was not met within 5 seconds. Last value read: {last?.ToString() ?? "null"}. Focused: {focused ?? "nothing"}");
        }
        return last;
    }

    Task<bool> WaitForVisibleAsync(string name, bool visible) =>
        WaitForAsync(() => _browser.Page.GumVisibleAsync(name), v => v == visible, $"{name} visible == {visible}");

    Task<string?> WaitForTextAsync(string name, string text) =>
        WaitForAsync(() => _browser.Page.GumGetTextAsync(name, "Text"), t => t == text, $"{name}.Text == \"{text}\"");
}
