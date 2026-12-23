using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.ProjectUpgrade;
using Gum.ProjectServices.Upgrading;
using Gum.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>Content > Upgrade Project, its confirmation for a project with nothing to warn about, and one with warnings.</summary>
[Trait("Category", PrScreenshot.Category)]
public class ProjectUpgradeScreenshotTests
{
    [Fact]
    public void Menu() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        LowerVersion(tree);
        // The save lines in the Output tab name the temp folder.
        TestAppBuilder.Services.GetRequiredService<MainOutputViewModel>().ClearOutputCommand.Execute(null);
        tree.Input.Window.Content = null;
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        window.MinHeight = 0;
        window.Width = 900;
        window.Height = 560;
        window.Show();
        foreach (AvaloniaGraphicsDeviceControl canvas in window.GetVisualDescendants().OfType<AvaloniaGraphicsDeviceControl>())
        {
            canvas.IsVisible = false;
        }
        ScreenshotWindow.Pump(window);
        MenuItem content = window.GetVisualDescendants().OfType<Menu>().First().Items.OfType<MenuItem>()
            .Single(item => (item.Header as string)?.TrimStart('_') == "Content");
        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            window.RequestedThemeVariant = theme;
            PrScreenshot.SaveContactSheet(window, $"upgrade-menu-{theme}",
                prepare: _ =>
                {
                    content.IsSubMenuOpen = true;
                    for (int i = 0; i < 5; i++)
                    {
                        ScreenshotWindow.Pump(window);
                        Thread.Sleep(50);
                    }
                },
                cleanup: () =>
                {
                    content.IsSubMenuOpen = false;
                    window.MouseMove(new Point(1, 1));
                    ScreenshotWindow.Pump(window);
                });
        }
    });

    [Fact]
    public void Confirmations() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddScreen("MainScreen");
        LowerVersion(tree);
        SaveDialog(tree, "upgrade-nothing-to-warn-about");

        AddText(tree, "MainScreen", "Title", "Text", "[Wave]Star Hopper[/Wave]");
        AddText(tree, "MainScreen", "Subtitle", "Text", "Press [Shake]any key[/Shake]");
        AddText(tree, "MainScreen", "Score", "Font", "Fonts/Orbitron.ttf");
        SaveDialog(tree, "upgrade-font-and-text-tags");

        for (int i = 1; i <= 100; i++)
        {
            AddText(tree, "MainScreen", $"Line{i}", "Text", "[Wave]Hi[/Wave]");
        }
        SaveDialog(tree, "upgrade-many-texts");
    });

    private static void LowerVersion(ProjectTreeHarness tree)
    {
        // The default font of projects saved at that version.
        tree.Project.Standard("Text").DefaultState!.SetValue("Font", "Arial", "string");
        tree.Project.Project.Version = (int)GumProjectSave.GumxVersions.ColorOperationExpansion;
        tree.SaveAll();
        tree.Project.SaveAndReload();
    }

    private static void AddText(ProjectTreeHarness tree, string screenName, string instanceName, string variable, string value)
    {
        ScreenSave screen = tree.Project.Project.Screens.Single(item => item.Name == screenName);
        tree.Project.AddInstance(screen, instanceName, "Text");
        screen.DefaultState!.Variables.Add(new VariableSave { Name = $"{instanceName}.{variable}", Type = "string", Value = value, SetsValue = true });
    }

    private static void SaveDialog(ProjectTreeHarness tree, string name)
    {
        GumProjectSave project = tree.Project.Project;
        ProjectUpgradeReport report = new ProjectUpgradeChecker().Check(project, GumProjectSave.NativeVersion);
        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            ProjectUpgradeDialogViewModel viewModel = new ProjectUpgradeDialogViewModel("SpaceGame.gumx", project.Version,
                GumProjectSave.NativeVersion, report, TestAppBuilder.Services.GetRequiredService<IFileSystemRevealService>());
            using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, theme);
            PrScreenshot.SaveWindow(window.Window, $"{name}-{theme}-normal-size");
            PrScreenshot.SaveContactSheet(window.Window, $"{name}-{theme}");
        }
    }
}
