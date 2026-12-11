using Gum.Automation;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace GumAutomationTests;

/// <summary>
/// The shared NDJSON script runner and driver played through a runtime's automation adapter
/// (GumAutomation.&lt;Runtime&gt;.cs): the same script lines a MonoGame game runs, against that runtime's
/// Cursor and Keyboard. Linked into each runtime's test project, which names its test base class
/// <c>AutomationTestBase</c> with a global using alias.
/// </summary>
public class GumAutomationDriverTests : AutomationTestBase
{
    private readonly ICursor? _originalCursor = FormsUtilities.Cursor;
    private readonly IInputReceiverKeyboard? _originalKeyboard = FormsUtilities.Keyboard;
    private readonly GumDriver _driver;

    public GumAutomationDriverTests()
    {
        _driver = GumDriver.ForGumService(Gum.GumService.Default);
        _driver.Install();
    }

    public override void Dispose()
    {
        if (_originalCursor != null)
        {
            FormsUtilities.SetCursor(_originalCursor);
        }
        if (_originalKeyboard != null)
        {
            FormsUtilities.SetKeyboard(_originalKeyboard);
        }
        base.Dispose();
    }

    [Fact]
    public void Run_ClickAndAssert_RaisesClickAndPasses()
    {
        Button button = new Button { Name = "OkButton" };
        button.AddToRoot();
        int clicks = 0;
        button.Click += (_, _) => clicks++;

        GumScriptResult result = GumScriptRunner.Run(_driver, """
            {"cmd":"click","target":"OkButton"}
            {"cmd":"assert","target":"OkButton","property":"Name","equals":"OkButton"}
            """);

        result.Passed.ShouldBeTrue(result.ToString());
        clicks.ShouldBe(1);
    }

    [Fact]
    public void Run_TypeThenBackspace_EditsTheFocusedTextBox()
    {
        TextBox textBox = new TextBox { Name = "NameBox" };
        textBox.AddToRoot();

        GumScriptResult result = GumScriptRunner.Run(_driver, """
            {"cmd":"click","target":"NameBox"}
            {"cmd":"type","text":"abc"}
            {"cmd":"key","key":"Back"}
            {"cmd":"assert","target":"NameBox","property":"Text","equals":"ab"}
            """);

        result.Passed.ShouldBeTrue(result.ToString());
    }

    [Fact]
    public void Run_Scroll_MovesTheScrollViewer()
    {
        ScrollViewer scrollViewer = new ScrollViewer { Name = "Scroller", Width = 200, Height = 100 };
        scrollViewer.AddToRoot();
        for (int i = 0; i < 20; i++)
        {
            scrollViewer.AddChild(new Button { Text = i.ToString() });
        }
        Gum.GumService.Default.Root.UpdateLayout();

        GumScriptResult result = GumScriptRunner.Run(_driver, """
            {"cmd":"scroll","target":"Scroller","detents":-2}
            """);

        result.Passed.ShouldBeTrue(result.ToString());
        scrollViewer.VerticalScrollBarValue.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void SetKey_HeldForTwoFramesThenReleased_IsPushedOnTheFirstAndReleasedOnTheLast()
    {
        _driver.SetKey(Gum.Forms.Input.Keys.A, held: true);
        bool pushedFirst = _driver.Keyboard.KeyPushed(Gum.Forms.Input.Keys.A);
        _driver.Step();
        bool pushedSecond = _driver.Keyboard.KeyPushed(Gum.Forms.Input.Keys.A);
        bool down = _driver.Keyboard.KeyDown(Gum.Forms.Input.Keys.A);
        _driver.SetKey(Gum.Forms.Input.Keys.A, held: false);
        bool released = _driver.Keyboard.KeyReleased(Gum.Forms.Input.Keys.A);

        pushedFirst.ShouldBeTrue();
        pushedSecond.ShouldBeFalse();
        down.ShouldBeTrue();
        released.ShouldBeTrue();
    }
}
