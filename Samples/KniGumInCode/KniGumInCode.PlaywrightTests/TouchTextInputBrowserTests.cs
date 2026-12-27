using Microsoft.Playwright;
using Xunit;

namespace KniGumInCode.PlaywrightTests;

/// <summary>
/// Typing after a TextBox is tapped by touch. The keys go to an invisible HTML field over the TextBox, which is what
/// makes a phone show its keyboard (#9991).
/// </summary>
public class TouchTextInputBrowserTests : IClassFixture<GumBrowserFixture>
{
    // Gum adds the field to the page's body and removes it when typing ends.
    const string FieldSelector = "body > input, body > textarea";

    readonly GumBrowserFixture _browser;

    public TouchTextInputBrowserTests(GumBrowserFixture browser) => _browser = browser;

    [Fact]
    public Task Typing_ReachesTheTextBox_OnceAndNotThePage() => WithPageAsync(async page =>
    {
        await page.EvaluateAsync(@"() => {
            window.keysSeen = 0;
            for (const type of ['keydown', 'keypress']) window.addEventListener(type, () => window.keysSeen++);
            window.addEventListener('touchend', () => window.focusedInTouchEnd = document.activeElement.tagName);
        }");
        await TapAsync(page, "TextBox1");
        // An iPhone shows its keyboard only if the field gets focus during the tap's own event.
        Assert.Equal("INPUT", await page.EvaluateAsync<string>("() => window.focusedInTouchEnd"));

        await page.Keyboard.TypeAsync("Hello world");
        await page.Keyboard.PressAsync("Backspace");
        await WaitForTextAsync(page, "TextBox1", "Hello worl");

        await page.Keyboard.PressAsync("Home");
        await page.Keyboard.TypeAsync("> ");
        await WaitForTextAsync(page, "TextBox1", "> Hello worl");
        // The engine listens on the window and would type each key a second time.
        Assert.Equal(0, await page.EvaluateAsync<int>("() => window.keysSeen"));
    });

    [Fact]
    public Task AutocorrectAndComposition_ReplaceTheWord() => WithPageAsync(async page =>
    {
        ICDPSession session = await page.Context.NewCDPSessionAsync(page);
        await TapAsync(page, "TextBox1");
        await page.Keyboard.InsertTextAsync("teh");
        await WaitForTextAsync(page, "TextBox1", "teh");

        // Autocorrect replaces the word in one step, with no key events.
        await Field(page).EvaluateAsync("field => field.setSelectionRange(0, 3)");
        await page.Keyboard.InsertTextAsync("the ");
        await WaitForTextAsync(page, "TextBox1", "the ");

        await ComposeAsync(session, "に");
        await WaitForTextAsync(page, "TextBox1", "the に");
        await ComposeAsync(session, "日本");
        await WaitForTextAsync(page, "TextBox1", "the 日本");
        await page.Keyboard.InsertTextAsync("日本");
        await page.Keyboard.TypeAsync("!");
        await WaitForTextAsync(page, "TextBox1", "the 日本!");
    });

    [Fact]
    public Task Composition_EndsWhenTheGameOrMaxLengthChangesTheText() => WithPageAsync(async page =>
    {
        ICDPSession session = await page.Context.NewCDPSessionAsync(page);
        await TapAsync(page, "TextBox1");
        await ComposeAsync(session, "cat");
        await WaitForTextAsync(page, "TextBox1", "cat");
        await page.GumSetAsync("TextBox1.TextInstance", "Text", "");
        await WaitForFieldAsync(page, "");
        await ComposeAsync(session, "d");
        await WaitForTextAsync(page, "TextBox1", "d");
        await WaitForFieldAsync(page, "d");

        await TapAsync(page, "PasswordBox");
        await ComposeAsync(session, "abcdefgh");
        await WaitForFieldAsync(page, "abcdef");
        await page.Keyboard.PressAsync("Backspace");
        await WaitForTextAsync(page, "PasswordBox", "*****");
        await WaitForFieldAsync(page, "abcde");
    });

    [Fact]
    public Task CutAndPaste_HappenOnce() => WithPageAsync(async page =>
    {
        await page.Context.GrantPermissionsAsync(new[] { "clipboard-read", "clipboard-write" });
        await TapAsync(page, "TextBox1");
        await page.Keyboard.TypeAsync("hi");
        await page.Keyboard.PressAsync("Control+a");
        await page.Keyboard.PressAsync("Control+x");
        await WaitForTextAsync(page, "TextBox1", "");

        await page.Keyboard.PressAsync("Control+v");
        await page.Keyboard.TypeAsync("!");
        await WaitForTextAsync(page, "TextBox1", "hi!");
        // A paste by the game would arrive a few frames later.
        await Task.Delay(300);
        await WaitForTextAsync(page, "TextBox1", "hi!");
    });

    [Fact]
    public Task Selection_ShowsInTheGame_AndTypingReplacesIt() => WithPageAsync(async page =>
    {
        await TapAsync(page, "TextBox1");
        await page.Keyboard.TypeAsync("abcdef");
        await page.Keyboard.PressAsync("Shift+ArrowLeft");
        await page.Keyboard.PressAsync("Shift+ArrowLeft");
        await page.WaitForFunctionAsync("() => window.gumAutomation.get('TextBox1.SelectionInstance', 'Visible') === true",
            null, new PageWaitForFunctionOptions { Timeout = 5000 });
        await page.Keyboard.TypeAsync("X");
        await WaitForTextAsync(page, "TextBox1", "abcdX");

        // A tap in the text moves the caret of both.
        GumBounds bounds = await page.GumBoundsAsync("TextBox1");
        await page.Touchscreen.TapAsync((float)bounds.Left + 2, (float)bounds.CenterY);
        await page.WaitForFunctionAsync("() => document.activeElement.selectionStart === 0", null,
            new PageWaitForFunctionOptions { Timeout = 5000 });
        await page.Keyboard.TypeAsync("_");
        await WaitForTextAsync(page, "TextBox1", "_abcdX");
    });

    [Fact]
    public Task PasswordBox_StaysMasked_AndMaxLengthCutsWhatTheFieldTyped() => WithPageAsync(async page =>
    {
        await TapAsync(page, "PasswordBox");
        Assert.Equal("password", await Field(page).GetAttributeAsync("type"));

        // The PasswordBox takes 6 characters.
        await page.Keyboard.TypeAsync("s3cret99");
        await WaitForTextAsync(page, "PasswordBox", "******");
        await WaitForFieldAsync(page, "s3cret");
        await page.Keyboard.PressAsync("Backspace");
        await WaitForTextAsync(page, "PasswordBox", "*****");
        await WaitForFieldAsync(page, "s3cre");
    });

    [Fact]
    public Task MultiLineTextBox_TakesLinesAndTabs_AndKeepsTheGamesLineBreaks() => WithPageAsync(async page =>
    {
        await page.GumSetAsync("MultiLineTextBox.TextInstance", "Text", "one\r\ntwo");
        await TapAsync(page, "MultiLineTextBox");
        await page.Keyboard.PressAsync("Control+End");
        await page.Keyboard.PressAsync("Enter");
        await page.Keyboard.TypeAsync("a");
        await page.Keyboard.PressAsync("Tab");
        await page.Keyboard.TypeAsync("b");

        await WaitForTextAsync(page, "MultiLineTextBox", "one\r\ntwo\na\tb");
        Assert.Equal("MultiLineTextBox", await page.EvaluateAsync<string?>("() => window.gumAutomation.focused()"));

        await page.Keyboard.PressAsync("ArrowUp");
        await page.Keyboard.PressAsync("ArrowUp");
        // The game moves the caret between lines, then tells the field.
        await page.WaitForFunctionAsync("() => document.activeElement.selectionStart <= 'one'.length", null,
            new PageWaitForFunctionOptions { Timeout = 5000 });
        await page.Keyboard.PressAsync("Home");
        await page.Keyboard.TypeAsync("!");
        await WaitForTextAsync(page, "MultiLineTextBox", "!one\r\ntwo\na\tb");
    });

    [Fact]
    public Task FocusMoves_TakeTheFieldAlong_AndLosingFocusRemovesIt() => WithPageAsync(async page =>
    {
        await TapAsync(page, "TextBox1");
        await page.Keyboard.TypeAsync("one");
        await TapAsync(page, "TextBox2");
        await page.Keyboard.TypeAsync("two");
        await WaitForTextAsync(page, "TextBox2", "two");
        await WaitForTextAsync(page, "TextBox1", "one");

        await page.Keyboard.PressAsync("Shift+Tab");
        await WaitForFieldAsync(page, "one");
        await page.Keyboard.PressAsync("End");
        await page.Keyboard.TypeAsync("!");
        await WaitForTextAsync(page, "TextBox1", "one!");
        Assert.Equal(1, await page.Locator(FieldSelector).CountAsync());

        await page.GumSetAsync("TextBox1", "Visible", false);
        await WaitForNoFieldAsync(page);
        await page.Keyboard.TypeAsync("?");
        await Task.Delay(300);
        Assert.Equal("one!", await page.GumGetTextAsync("TextBox1.TextInstance", "Text"));
    });

    [Fact]
    public Task DraggingAFingerAcrossTheTextBox_OpensNothing() => WithPageAsync(async page =>
    {
        GumBounds bounds = await page.GumBoundsAsync("TextBox1");
        ICDPSession session = await page.Context.NewCDPSessionAsync(page);
        await SendTouchAsync(session, "touchStart", bounds.CenterX - 50, bounds.CenterY);
        for (int offset = -40; offset <= 50; offset += 10)
        {
            await SendTouchAsync(session, "touchMove", bounds.CenterX + offset, bounds.CenterY);
            await Task.Delay(30);
        }
        await SendTouchAsync(session, "touchEnd");

        await Task.Delay(500);
        Assert.Equal(0, await page.Locator(FieldSelector).CountAsync());

        await TapAsync(page, "TextBox1");
    });

    [Fact]
    public Task TappingTheSameTextBoxAgain_BringsTheKeyboardBack() => WithPageAsync(async page =>
    {
        // Android's Back button hides the keyboard and leaves the field focused. Only a new field shows it again.
        await TapAsync(page, "TextBox1");
        await page.Keyboard.TypeAsync("a");
        await WaitForTextAsync(page, "TextBox1", "a");
        await Field(page).EvaluateAsync("field => { window.firstField = field; }");
        await TapAsync(page, "TextBox1");
        Assert.True(await Field(page).EvaluateAsync<bool>("field => field !== window.firstField"));

        // An iPhone's Done button takes focus from the field instead.
        await Field(page).EvaluateAsync("field => field.blur()");
        await WaitForNoFieldAsync(page);
        await TapAsync(page, "TextBox1");
        await page.Keyboard.PressAsync("End");
        await page.Keyboard.TypeAsync("b");
        await WaitForTextAsync(page, "TextBox1", "ab");
    });

    [Fact]
    public Task TextBoxInTheLowerHalf_ScrollsIntoTheVisiblePartOfThePage() => WithPageAsync(async page =>
    {
        GumBounds bounds = await page.GumBoundsAsync("MultiLineTextBox");
        await TapAsync(page, "MultiLineTextBox");
        // Leaves only the top left part of the page visible, as a keyboard leaves the upper part.
        ICDPSession session = await page.Context.NewCDPSessionAsync(page);
        await session.SendAsync("Emulation.setPageScaleFactor", new Dictionary<string, object> { ["pageScaleFactor"] = 3 });
        Assert.True(await page.EvaluateAsync<double>("() => visualViewport.offsetTop + visualViewport.height") < bounds.Top,
            "the TextBox should start outside the visible part");

        await page.Keyboard.TypeAsync("down here");

        await page.WaitForFunctionAsync(
            "y => visualViewport.offsetTop <= y && y <= visualViewport.offsetTop + visualViewport.height",
            bounds.Top + 10, new PageWaitForFunctionOptions { Timeout = 5000 });
        await WaitForTextAsync(page, "MultiLineTextBox", "down here");
    });

    [Fact]
    public Task MouseClick_OpensNoField_WhenThePageHasTouch() => WithPageAsync(async page =>
    {
        GumBounds bounds = await page.GumBoundsAsync("TextBox1");
        await page.Mouse.ClickAsync((float)bounds.CenterX, (float)bounds.CenterY);
        await page.Keyboard.TypeAsync("mouse");

        await WaitForTextAsync(page, "TextBox1", "mouse");
        Assert.Equal(0, await page.Locator(FieldSelector).CountAsync());
    });

    async Task WithPageAsync(Func<IPage, Task> test)
    {
        IPage page = await _browser.OpenPageAsync(hasTouch: true);
        try
        {
            await WaitForPageSizeAsync(page);
            await test(page);
        }
        finally
        {
            await page.Context.DisposeAsync();
        }
    }

    // The MonoGame build fits its canvas to the page a few frames after it is ready, which moves everything.
    static async Task WaitForPageSizeAsync(IPage page)
    {
        double previousLeft;
        double left = double.NaN;
        do
        {
            previousLeft = left;
            await Task.Delay(300);
            left = (await page.GumBoundsAsync("PasswordBox")).Left;
        }
        while (left != previousLeft);
    }

    static ILocator Field(IPage page) => page.Locator(FieldSelector);

    // The field must be there and focused when the tap's events are over, before the game's next frame.
    static async Task TapAsync(IPage page, string name)
    {
        GumBounds bounds = await page.GumBoundsAsync(name);
        await page.Touchscreen.TapAsync((float)bounds.CenterX, (float)bounds.CenterY);
        Assert.True(await page.EvaluateAsync<bool>("selector => document.activeElement.matches(selector)", FieldSelector),
            $"tapping {name} should focus a field");
        await page.WaitForFunctionAsync("name => window.gumAutomation.focused() === name", name,
            new PageWaitForFunctionOptions { Timeout = 5000 });
    }

    static Task ComposeAsync(ICDPSession session, string text) =>
        session.SendAsync("Input.imeSetComposition", new Dictionary<string, object>
        {
            ["text"] = text, ["selectionStart"] = text.Length, ["selectionEnd"] = text.Length,
        });

    // Playwright's Touchscreen can only tap. No position means every finger is up.
    static Task SendTouchAsync(ICDPSession session, string type, double? x = null, double y = 0)
    {
        object[] touches = x is { } touchX ? new object[] { new { x = touchX, y } } : Array.Empty<object>();
        return session.SendAsync("Input.dispatchTouchEvent",
            new Dictionary<string, object> { ["type"] = type, ["touchPoints"] = touches });
    }

    // Gum updates on the game's next frame, so poll instead of reading straight after input.
    static async Task WaitForTextAsync(IPage page, string name, string text)
    {
        try
        {
            await page.WaitForFunctionAsync(
                "([name, text]) => window.gumAutomation.get(name + '.TextInstance', 'Text') === text",
                new object[] { name, text }, new PageWaitForFunctionOptions { Timeout = 5000 });
        }
        catch (TimeoutException)
        {
            Assert.Equal(text, await page.GumGetTextAsync(name + ".TextInstance", "Text"));
        }
    }

    static Task WaitForFieldAsync(IPage page, string text) =>
        page.WaitForFunctionAsync(
            "([selector, text]) => document.activeElement.matches(selector) && document.activeElement.value === text",
            new object[] { FieldSelector, text }, new PageWaitForFunctionOptions { Timeout = 5000 });

    static Task WaitForNoFieldAsync(IPage page) =>
        page.WaitForFunctionAsync("selector => document.querySelector(selector) === null", FieldSelector,
            new PageWaitForFunctionOptions { Timeout = 5000 });
}
