using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Gum.Avalonia.Shell;
using Moq;

namespace Gum.Avalonia.Tests;

/// <summary>A host told to stop closes the app, on the UI thread, until the app has already exited.</summary>
public class HostStopShutdownTests
{
    [AvaloniaFact]
    public async Task HostStopping_OnAnotherThread_ShutsTheAppDownOnTheUiThread()
    {
        Mock<IControlledApplicationLifetime> lifetime = new Mock<IControlledApplicationLifetime>();
        bool wasOnUiThread = false;
        lifetime.Setup(x => x.Shutdown(It.IsAny<int>())).Callback(() => wasOnUiThread = Dispatcher.UIThread.CheckAccess());
        using CancellationTokenSource hostStopping = new CancellationTokenSource();
        using IDisposable hook = HostStopShutdown.Install(hostStopping.Token, lifetime.Object);

        await Task.Run(hostStopping.Cancel, TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();

        lifetime.Verify(x => x.Shutdown(1), Times.Once);
        Assert.True(wasOnUiThread);
    }

    [AvaloniaFact]
    public void HostStopping_AfterDispose_DoesNothing()
    {
        Mock<IControlledApplicationLifetime> lifetime = new Mock<IControlledApplicationLifetime>();
        using CancellationTokenSource hostStopping = new CancellationTokenSource();
        HostStopShutdown.Install(hostStopping.Token, lifetime.Object).Dispose();

        hostStopping.Cancel();
        Dispatcher.UIThread.RunJobs();

        lifetime.Verify(x => x.Shutdown(It.IsAny<int>()), Times.Never);
    }
}
