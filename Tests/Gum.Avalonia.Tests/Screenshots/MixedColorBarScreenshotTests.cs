using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The stroke color row of two selected rectangles with different colors, in the real main window, both themes at
/// every zoom level (<c>Tools/pr-screenshots.ps1 -Filter MixedColorBarScreenshotTests</c>, #9875).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class MixedColorBarScreenshotTests
{
    [Fact]
    public void MixedColorBar() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave first = tree.Project.AddInstance(card, "First", "Rectangle");
        InstanceSave second = tree.Project.AddInstance(card, "Second", "Rectangle");
        StateSave state = card.DefaultState!;
        state.SetValue("First.StrokeRed", 220, "int");
        state.SetValue("First.StrokeGreen", 60, "int");
        state.SetValue("Second.StrokeRed", 40, "int");
        state.SetValue("Second.StrokeGreen", 180, "int");
        tree.Click(tree.NodeFor(card));
        tree.Grid.Select(first, second);

        // The real main window, so the panel and theme are the tool's own.
        tree.Input.Window.Content = null;
        tree.Grid.Input.Window.Content = null;
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        window.MinHeight = 0;
        window.Width = 1000;
        window.Height = 1100;
        window.Show();
        HiddenCanvases.HideUntilDetached(window);
        Dispatcher.UIThread.RunJobs();
        ScreenshotWindow.Pump(window);

        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            window.RequestedThemeVariant = theme;
            Dispatcher.UIThread.RunJobs();
            window.GetVisualDescendants().OfType<ColorDisplay>()
                .First(display => display.InstanceMember?.DisplayName.Contains("Stroke") == true).BringIntoView();
            PrScreenshot.SaveWindowAtZoomLevels(window, $"mixed-color-bar-{theme.Key.ToString()!.ToLowerInvariant()}");
        }
    });
}
