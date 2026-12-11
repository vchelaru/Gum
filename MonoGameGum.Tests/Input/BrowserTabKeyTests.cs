using Gum.Input;
using Shouldly;
using Xunit;
using Keyboard = Gum.Input.Keyboard;

namespace MonoGameGum.Tests.Input;

/// <summary>
/// In a web build, Tab is also the browser's key for moving focus to the next element on the page (#9139).
/// While the game has focus, Gum blocks that default so Tab reaches Gum's own control navigation.
/// </summary>
public class BrowserTabKeyTests
{
    const int TabKeyCode = 9;

    [Theory]
    [InlineData("CANVAS")]
    [InlineData("BODY")]
    [InlineData("HTML")]
    public void ShouldBlockBrowserDefault_TabWhileGameHasFocus_IsTrue(string targetTagName)
    {
        BrowserInputEvents events = new BrowserInputEvents();
        events.Attach(new Keyboard());

        events.ShouldBlockBrowserDefault(TabKeyCode, targetTagName, isCtrlAltOrMetaDown: false).ShouldBeTrue();
    }

    [Theory]
    [InlineData("INPUT")]
    [InlineData("TEXTAREA")]
    [InlineData("SELECT")]
    [InlineData("BUTTON")]
    [InlineData("A")]
    [InlineData(null)]
    public void ShouldBlockBrowserDefault_TabInAnotherPageElement_IsFalse(string? targetTagName)
    {
        BrowserInputEvents events = new BrowserInputEvents();
        events.Attach(new Keyboard());

        events.ShouldBlockBrowserDefault(TabKeyCode, targetTagName, isCtrlAltOrMetaDown: false).ShouldBeFalse();
    }

    [Fact]
    public void ShouldBlockBrowserDefault_KeepTabInGameOff_IsFalse()
    {
        BrowserInputEvents events = new BrowserInputEvents();
        Keyboard keyboard = new Keyboard();
        keyboard.KeepTabInGame = false;
        events.Attach(keyboard);

        events.ShouldBlockBrowserDefault(TabKeyCode, "CANVAS", isCtrlAltOrMetaDown: false).ShouldBeFalse();
    }

    [Fact]
    public void ShouldBlockBrowserDefault_OtherKeyOrNoKeyboard_IsFalse()
    {
        const int enterKeyCode = 13;
        BrowserInputEvents withKeyboard = new BrowserInputEvents();
        withKeyboard.Attach(new Keyboard());
        BrowserInputEvents withoutKeyboard = new BrowserInputEvents();

        withKeyboard.ShouldBlockBrowserDefault(enterKeyCode, "CANVAS", isCtrlAltOrMetaDown: false).ShouldBeFalse();
        withoutKeyboard.ShouldBlockBrowserDefault(TabKeyCode, "CANVAS", isCtrlAltOrMetaDown: false).ShouldBeFalse();
    }

    // Ctrl+Tab, Alt+Tab and Cmd+Tab belong to the browser and the OS (switching tabs and windows).
    [Fact]
    public void ShouldBlockBrowserDefault_TabWithCtrlAltOrMeta_IsFalse()
    {
        BrowserInputEvents events = new BrowserInputEvents();
        events.Attach(new Keyboard());

        events.ShouldBlockBrowserDefault(TabKeyCode, "CANVAS", isCtrlAltOrMetaDown: true).ShouldBeFalse();
    }
}
