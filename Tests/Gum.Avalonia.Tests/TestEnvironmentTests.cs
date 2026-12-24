using Shouldly;

namespace Gum.Avalonia.Tests;

public class TestEnvironmentTests
{
    private const string UnsetVariable = "GUM_TEST_OPT_IN_THAT_IS_NEVER_SET";

    [Fact]
    public void AskingForADisplay_WithoutTheMark_Fails()
    {
        Should.Throw<InvalidOperationException>(() => TestEnvironment.CanUseDisplay(UnsetVariable))
            .Message.ShouldContain("[NeedsDisplay]");
        Should.Throw<InvalidOperationException>(() => TestEnvironment.CanCreateDeviceInProcess(UnsetVariable))
            .Message.ShouldContain("[NeedsDisplay]");
    }

    [Fact]
    public void AskingForADisplay_WithoutTheMark_FailsOnTheUiThreadToo() => DeviceTestThread.Run(() =>
        Should.Throw<InvalidOperationException>(() => TestEnvironment.CanUseDisplay(UnsetVariable))
            .Message.ShouldContain(nameof(AskingForADisplay_WithoutTheMark_FailsOnTheUiThreadToo)));

    [Fact]
    [NeedsDisplay]
    public void AskingForADisplay_WithTheMark_IsAllowed() =>
        Should.NotThrow(() => TestEnvironment.CanCreateDeviceInProcess(UnsetVariable));
}
