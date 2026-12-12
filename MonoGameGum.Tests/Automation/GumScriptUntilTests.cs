using Gum.Automation;
using Gum.Forms.Controls;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Automation;

/// <summary>
/// The <c>until</c> script command: runs frames until an element shows, goes or reaches a property
/// value, failing when the real-time limit passes. The clock is fake, so nothing sleeps.
/// </summary>
public class GumScriptUntilTests : BaseTestClass
{
    private readonly StackPanel _panel = new StackPanel();
    private readonly GumDriver _driver;
    private Action<int>? _onFrame;

    public GumScriptUntilTests()
    {
        _panel.AddToRoot();
        int frame = 0;
        _driver = new GumDriver(
            () => _onFrame?.Invoke(++frame),
            () => GumDriver.RootsOf(Gum.GumService.Default));
        // Each frame takes a tenth of a second of "real" time.
        _driver.Clock = () => TimeSpan.FromSeconds(_driver.FrameCount / 10.0);
    }

    [Fact]
    public void Run_UntilVisible_WaitsThroughMissingAndHiddenUntilShown()
    {
        Button late = new Button { Name = "MainMenu", IsVisible = false };
        _onFrame = frame =>
        {
            if (frame == 3) { _panel.AddChild(late); }
            if (frame == 5) { late.IsVisible = true; }
        };

        GumScriptResult result = GumScriptRunner.Run(_driver,
            """{"cmd":"until","target":"MainMenu","visible":true,"within":10}""");

        result.Passed.ShouldBeTrue(result.ToString());
        _driver.FrameCount.ShouldBe(5);
    }

    [Fact]
    public void Run_UntilVisible_HiddenParent_TimesOutWithLastState()
    {
        StackPanel hiddenParent = new StackPanel { IsVisible = false };
        _panel.AddChild(hiddenParent);
        hiddenParent.AddChild(new Button { Name = "MainMenu" });

        GumScriptResult result = GumScriptRunner.Run(_driver,
            """{"cmd":"until","target":"MainMenu","visible":true,"within":1}""");

        result.FirstFailure.ShouldNotBeNull().Error.ShouldBe("'MainMenu' not visible after 1 s (found, hidden).");
        _driver.FrameCount.ShouldBe(10);
    }

    [Fact]
    public void Run_UntilNotVisible_PassesWhenElementIsRemoved()
    {
        Button button = new Button { Name = "Splash" };
        _panel.AddChild(button);
        _onFrame = frame =>
        {
            if (frame == 2) { _panel.RemoveChild(button); }
        };

        GumScriptResult result = GumScriptRunner.Run(_driver,
            """{"cmd":"until","target":"Splash","visible":false,"within":5}""");

        result.Passed.ShouldBeTrue(result.ToString());
        _driver.FrameCount.ShouldBe(2);
    }

    [Fact]
    public void Run_UntilPropertyEquals_PassesWhenReachedAndReportsLastValueOnTimeout()
    {
        CheckBox checkBox = new CheckBox { Name = "AgreeBox" };
        _panel.AddChild(checkBox);
        _onFrame = frame =>
        {
            if (frame == 3) { checkBox.IsChecked = true; }
        };

        GumScriptResult reached = GumScriptRunner.Run(_driver,
            """{"cmd":"until","target":"AgreeBox","property":"IsChecked","equals":true,"within":5}""");
        reached.Passed.ShouldBeTrue(reached.ToString());
        _driver.FrameCount.ShouldBe(3);

        GumScriptResult timedOut = GumScriptRunner.Run(_driver,
            """{"cmd":"until","target":"AgreeBox","property":"IsChecked","equals":false,"within":0.5}""");
        timedOut.FirstFailure.ShouldNotBeNull().Error
            .ShouldBe("'AgreeBox'.IsChecked not false after 0.5 s (was True).");
    }

    [Theory]
    [InlineData("""{"cmd":"until","target":"AgreeBox","visible":true}""", "within")]
    [InlineData("""{"cmd":"until","target":"AgreeBox","visible":true,"within":0}""", "within")]
    [InlineData("""{"cmd":"until","target":"AgreeBox","within":1}""", "visible")]
    [InlineData("""{"cmd":"until","target":"AgreeBox","visible":true,"property":"IsChecked","equals":true,"within":1}""", "not both")]
    [InlineData("""{"cmd":"until","target":"AgreeBox","property":"IsChecked","within":1}""", "equals")]
    [InlineData("""{"cmd":"until","target":"AgreeBox","equals":true,"within":1}""", "Missing 'property'")]
    [InlineData("""{"cmd":"until","visible":true,"within":1}""", "target")]
    [InlineData("""{"cmd":"until","target":"AgreeBox","property":"NoSuchProperty","equals":1,"within":1}""", "NoSuchProperty")]
    public void Run_UntilInvalidLine_FailsWithoutRunningFrames(string line, string expectedInError)
    {
        _panel.AddChild(new CheckBox { Name = "AgreeBox" });

        GumScriptResult result = GumScriptRunner.Run(_driver, line);

        result.FirstFailure.ShouldNotBeNull().Error.ShouldNotBeNull().ShouldContain(expectedInError);
        _driver.FrameCount.ShouldBe(0);
    }

    [Fact]
    public void Run_UntilPropertyWithThrowingGetter_FailsWithoutRunningFrames()
    {
        _panel.Visual.AddChild(new ThrowingVisual { Name = "Broken" });

        GumScriptResult result = GumScriptRunner.Run(_driver,
            """{"cmd":"until","target":"Broken","property":"Explodes","equals":true,"within":5}""");

        result.FirstFailure.ShouldNotBeNull().Error.ShouldNotBeNull().ShouldContain("TargetInvocationException");
        _driver.FrameCount.ShouldBe(0);
    }

    [Fact]
    public void Run_UntilProperty_WaitsThroughMissingElementUntilAdded()
    {
        CheckBox late = new CheckBox { Name = "LateBox", IsChecked = true };
        _onFrame = frame =>
        {
            if (frame == 4) { _panel.AddChild(late); }
        };

        GumScriptResult result = GumScriptRunner.Run(_driver,
            """{"cmd":"until","target":"LateBox","property":"IsChecked","equals":true,"within":5}""");

        result.Passed.ShouldBeTrue(result.ToString());
        _driver.FrameCount.ShouldBe(4);
    }

    [Fact]
    public void Run_UntilVisibleByText_WaitsUntilTextAppears()
    {
        _onFrame = frame =>
        {
            if (frame == 3) { _panel.AddChild(new Button { Text = "New Game" }); }
        };

        GumScriptResult result = GumScriptRunner.Run(_driver,
            """{"cmd":"until","text":"new game","visible":true,"within":5}""");

        result.Passed.ShouldBeTrue(result.ToString());
        _driver.FrameCount.ShouldBe(3);
    }

    [Fact]
    public void Run_UntilByText_TimesOutNamingTheText()
    {
        GumScriptResult result = GumScriptRunner.Run(_driver,
            """{"cmd":"until","text":"New Game","visible":true,"within":1}""");

        result.FirstFailure.ShouldNotBeNull().Error.ShouldBe("text 'New Game' not visible after 1 s (not found).");
    }

    [Fact]
    public void Run_UntilWithTargetAndText_FailsWithoutRunningFrames()
    {
        GumScriptResult result = GumScriptRunner.Run(_driver,
            """{"cmd":"until","target":"AgreeBox","text":"Agree","visible":true,"within":1}""");

        result.FirstFailure.ShouldNotBeNull().Error.ShouldNotBeNull().ShouldContain("not both");
        _driver.FrameCount.ShouldBe(0);
    }

    private sealed class ThrowingVisual : Gum.Wireframe.GraphicalUiElement
    {
        public bool Explodes => throw new InvalidOperationException("getter failed");
    }
}
