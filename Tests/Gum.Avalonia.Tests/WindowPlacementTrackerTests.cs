using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Messaging;
using Gum.Avalonia.Shell;
using Gum.Settings;
using Moq;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// The main window's size is saved in the units of its position: points on macOS, whatever the
/// display's render scale, and pixels on Windows and Linux (#9788).
/// </summary>
public class WindowPlacementTrackerTests : IDisposable
{
    private readonly LayoutSettings _settings;
    private readonly IWritableOptions<LayoutSettings> _layoutSettings;

    public WindowPlacementTrackerTests()
    {
        _settings = new LayoutSettings();
        _layoutSettings = Mock.Of<IWritableOptions<LayoutSettings>>(options => options.CurrentValue == _settings);
    }

    public void Dispose() => TestAppBuilder.HeadlessOptions.UseLogicalDesktopCoordinates = false;

    [AvaloniaFact]
    public void MoveToADisplayWithAnotherScale_WhenPositionsArePixels_SavesTheNewPixelSize()
    {
        ShellViewModel shell = CreateShell();
        using TestWindow window = OpenTrackedWindow(shell);
        window.SetRenderScaling(1.5);
        window.Width = 1000;
        window.Height = 600;
        Dispatcher.UIThread.RunJobs();
        shell.Width.ShouldBe(1500);

        // The size in device-independent units stays the same, so no size change is raised.
        window.SetRenderScaling(1);
        Dispatcher.UIThread.RunJobs();

        shell.Width.ShouldBe(1000);
        shell.Height.ShouldBe(600);
    }

    [AvaloniaFact]
    public void Restore_WhenMovingTheWindowChangesItsScale_KeepsTheSavedSize()
    {
        _settings.MainWindow = new WindowSettings(900, 650, Top: 50, Left: 100);
        ShellViewModel shell = CreateShell();
        using TestWindow window = new TestWindow { Width = 800, Height = 500 };
        // The saved position is on another display, so moving there changes the window's scale at once.
        window.PositionChanged += (_, _) => window.SetRenderScaling(2);

        Track(window, shell);

        window.Width.ShouldBe(900);
        window.Height.ShouldBe(650);
    }

    [AvaloniaFact]
    public void RetinaWindow_ReopensAtTheSameSize()
    {
        TestAppBuilder.HeadlessOptions.UseLogicalDesktopCoordinates = true;
        ShellViewModel firstLaunch = CreateShell();
        using TestWindow window = OpenTrackedWindow(firstLaunch);
        window.SetRenderScaling(2);
        window.Position = new PixelPoint(100, 50);
        window.Width = 900;
        window.Height = 650;
        Dispatcher.UIThread.RunJobs();

        _settings.MainWindow = firstLaunch.ToWindowSettings();
        _settings.MainWindow.ShouldBe(new WindowSettings(900, 650, Top: 50, Left: 100));
        using TestWindow reopened = OpenTrackedWindow(CreateShell());

        reopened.ClientSize.ShouldBe(new Size(900, 650));
    }

    private ShellViewModel CreateShell() => new ShellViewModel(new WeakReferenceMessenger(), _layoutSettings);

    private TestWindow OpenTrackedWindow(ShellViewModel shell)
    {
        TestWindow window = new TestWindow();
        Track(window, shell);
        return window;
    }

    private void Track(Window window, ShellViewModel shell)
    {
        _ = new WindowPlacementTracker(window, shell, _layoutSettings, isSuspended: () => false);
        window.Show();
        Dispatcher.UIThread.RunJobs();
    }

    // Closes at the end of the test, passed or failed.
    private sealed class TestWindow : Window, IDisposable
    {
        public void Dispose() => Close();
    }
}
