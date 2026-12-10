using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.Harness;
using Gum.Services;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// What the main window's title row does with the mouse. Empty title space is left to the system
/// caption (window move, double-click to maximize); the project name stays client area so its
/// right-click menu and tooltip keep working, and routes its own left drag and double-click to the window.
/// </summary>
public class MainTitleRowTests
{
    [AvaloniaFact]
    public void EmptyTitleSpace_IsLeftToTheSystemCaption()
    {
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        Grid titleRow = TitleRow(window);

        // No background, so the row's empty space hit-tests nothing and Avalonia's drawn decorations
        // report it as caption (move, double-click maximize, the system menu).
        titleRow.Background.ShouldBeNull();
        WindowDecorationProperties.GetElementRole(titleRow).ShouldBe(WindowDecorationsElementRole.None);
    }

    [AvaloniaFact]
    public void ProjectName_StaysClientArea_SoItsRightClickMenuAndTooltipWork()
    {
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();

        // A TitleBar role would make Windows treat the name as caption, so a right-click would show
        // the system menu instead of the name's own menu.
        WindowDecorationProperties.GetElementRole(ProjectName(window)).ShouldBe(WindowDecorationsElementRole.None);
    }

    [AvaloniaFact]
    public void ProjectName_RightClickMenu_RevealsAndCopiesTheProjectPath()
    {
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        ShellViewModel shell = (ShellViewModel)window.DataContext!;
        RecordingClipboardService clipboard = (RecordingClipboardService)TestAppBuilder.Services.GetRequiredService<IClipboardService>();
        RecordingFileSystemRevealService reveal = (RecordingFileSystemRevealService)TestAppBuilder.Services.GetRequiredService<IFileSystemRevealService>();
        string folder = Path.Combine(Path.GetTempPath(), "GumTitleRow_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string projectPath = Path.Combine(folder, "TitleProject.gumx");
        File.WriteAllText(projectPath, "");
        string? originalPath = shell.ProjectFilePath;
        int revealCountBefore = reveal.Requests.Count;
        try
        {
            shell.ProjectFilePath = projectPath;
            TextBlock name = ProjectName(window);
            name.Text.ShouldBe("TitleProject");
            ToolTip.GetTip(name).ShouldBe(projectPath);

            ContextMenu menu = name.ContextMenu.ShouldNotBeNull();
            name.RaiseEvent(new ContextRequestedEventArgs());
            Dispatcher.UIThread.RunJobs();
            MenuItem[] items = menu.Items.OfType<MenuItem>().ToArray();
            items.Select(item => item.Header).ShouldBe(new object[] { "View in explorer", "Copy full path" });
            items.ShouldAllBe(item => item.IsEnabled);

            items[1].RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            clipboard.LastText.ShouldBe(projectPath);
            items[0].RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            reveal.Requests.Skip(revealCountBefore).ShouldBe(new[] { "Reveal: " + projectPath });
        }
        finally
        {
            CloseNameMenu(window);
            shell.ProjectFilePath = originalPath;
            Directory.Delete(folder, recursive: true);
        }
    }

    [AvaloniaFact]
    public void ProjectName_LeftPress_MovesTheWindow_RightPressDoesNot()
    {
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        Action<PointerPressedEventArgs> originalMove = window.BeginWindowMove;
        bool originalDraws = window.DrawsInTitleBar;
        List<PointerPressedEventArgs> moves = new List<PointerPressedEventArgs>();
        window.BeginWindowMove = moves.Add;
        try
        {
            window.DrawsInTitleBar = true;
            TextBlock name = ProjectName(window);

            name.RaiseEvent(Press(name, window, PointerUpdateKind.RightButtonPressed, clickCount: 1));
            moves.ShouldBeEmpty();

            PointerPressedEventArgs leftPress = Press(name, window, PointerUpdateKind.LeftButtonPressed, clickCount: 1);
            name.RaiseEvent(leftPress);
            moves.ShouldBe(new[] { leftPress });
        }
        finally
        {
            window.BeginWindowMove = originalMove;
            window.DrawsInTitleBar = originalDraws;
        }
    }

    [AvaloniaFact]
    public void ProjectName_UnderASystemTitleBar_NeitherMovesNorMaximizes()
    {
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        Action<PointerPressedEventArgs> originalMove = window.BeginWindowMove;
        bool originalDraws = window.DrawsInTitleBar;
        WindowState originalState = window.WindowState;
        List<PointerPressedEventArgs> moves = new List<PointerPressedEventArgs>();
        window.BeginWindowMove = moves.Add;
        try
        {
            // Linux keeps the system title bar and the row sits under it, as on main.
            window.DrawsInTitleBar = false;
            window.WindowState = WindowState.Normal;
            TextBlock name = ProjectName(window);

            name.RaiseEvent(Press(name, window, PointerUpdateKind.LeftButtonPressed, clickCount: 1));
            name.RaiseEvent(Press(name, window, PointerUpdateKind.LeftButtonPressed, clickCount: 2));

            moves.ShouldBeEmpty();
            window.WindowState.ShouldBe(WindowState.Normal);
        }
        finally
        {
            window.BeginWindowMove = originalMove;
            window.DrawsInTitleBar = originalDraws;
            window.WindowState = originalState;
        }
    }

    [AvaloniaFact]
    public void ProjectName_DoubleClick_MaximizesAndRestores_WithoutStartingAMove()
    {
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        Action<PointerPressedEventArgs> originalMove = window.BeginWindowMove;
        WindowState originalState = window.WindowState;
        bool originalDraws = window.DrawsInTitleBar;
        List<PointerPressedEventArgs> moves = new List<PointerPressedEventArgs>();
        window.BeginWindowMove = moves.Add;
        try
        {
            window.DrawsInTitleBar = true;
            window.WindowState = WindowState.Normal;
            TextBlock name = ProjectName(window);

            name.RaiseEvent(Press(name, window, PointerUpdateKind.LeftButtonPressed, clickCount: 2));
            window.WindowState.ShouldBe(WindowState.Maximized);

            name.RaiseEvent(Press(name, window, PointerUpdateKind.LeftButtonPressed, clickCount: 2));
            window.WindowState.ShouldBe(WindowState.Normal);
            moves.ShouldBeEmpty();
        }
        finally
        {
            window.BeginWindowMove = originalMove;
            window.DrawsInTitleBar = originalDraws;
            window.WindowState = originalState;
        }
    }

    [AvaloniaFact]
    public void DrawsInTitleBar_Changing_ReappliesThePanelsResizeBorderMargin()
    {
        // The flag decides the inner resize border (#4694), so flipping it while the window state
        // stays the same must not leave the panel's margin from the old value.
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        bool originalDraws = window.DrawsInTitleBar;
        WindowState originalState = window.WindowState;
        DockPanel content = ((Panel)window.Content!).Children.OfType<DockPanel>().Single();
        MainPanelView panel = content.Children.OfType<MainPanelView>().Single();
        try
        {
            window.WindowState = WindowState.Normal;

            window.DrawsInTitleBar = !originalDraws;
            panel.Margin.Right.ShouldBe(originalDraws ? 0 : 8);

            window.DrawsInTitleBar = originalDraws;
            panel.Margin.Right.ShouldBe(originalDraws ? 8 : 0);
        }
        finally
        {
            window.DrawsInTitleBar = originalDraws;
            window.WindowState = originalState;
        }
    }

    private static PointerPressedEventArgs Press(Control source, MainWindow window, PointerUpdateKind kind, int clickCount) =>
        new PointerPressedEventArgs(
            source,
            new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true),
            window,
            new Point(0, 0),
            timestamp: 0,
            new PointerPointProperties(RawInputModifiers.None, kind),
            KeyModifiers.None,
            clickCount);

    private static void CloseNameMenu(MainWindow window) => ProjectName(window).ContextMenu?.Close();

    private static Grid TitleRow(MainWindow window)
    {
        DockPanel content = ((Panel)window.Content!).Children.OfType<DockPanel>().Single();
        return (Grid)content.Children.Single(child => DockPanel.GetDock(child) == Dock.Top);
    }

    private static TextBlock ProjectName(MainWindow window) =>
        TitleRow(window).Children.OfType<TextBlock>().Single();
}
