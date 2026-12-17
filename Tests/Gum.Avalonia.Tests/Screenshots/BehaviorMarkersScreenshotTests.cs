using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.Behaviors;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The real main window after selecting a behavior on the Behaviors tab and then switching to the
/// Variables tab (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt;</c>): the States tab should show no puzzle markers.
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class BehaviorMarkersScreenshotTests
{
    [Fact]
    public void AfterSwitchingFromBehaviorsToVariables() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        BehaviorSave clickable = new BehaviorSave { Name = "Clickable" };
        StateSaveCategory looks = new StateSaveCategory { Name = "Looks" };
        looks.States.Add(new StateSave { Name = "Pressed" });
        clickable.Categories.Add(looks);
        tree.Project.Project.Behaviors.Add(clickable);
        ComponentSave button = tree.Project.AddComponent("Button");
        StateSaveCategory buttonLooks = tree.Project.AddCategory(button, "Looks");
        tree.Project.AddState(button, buttonLooks, "Pressed");
        StateSaveCategory size = tree.Project.AddCategory(button, "Size");
        tree.Project.AddState(button, size, "Big");
        button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Clickable" });
        tree.SaveAll();

        tree.Input.Window.Content = null;
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        window.MinHeight = 0;
        window.Width = 1300;
        window.Height = 800;
        window.Show();
        foreach (AvaloniaGraphicsDeviceControl canvas in window.GetVisualDescendants().OfType<AvaloniaGraphicsDeviceControl>())
        {
            canvas.IsVisible = false;
        }
        Dispatcher.UIThread.RunJobs();
        tree.SelectedState.SelectedElement = null;
        ScreenshotWindow.Pump(window);
        tree.SelectedState.SelectedElement = button;
        ScreenshotWindow.Pump(window);

        AvaloniaTabManager tabs = (AvaloniaTabManager)TestAppBuilder.Services.GetRequiredService<ITabManager>();
        AvaloniaPluginTab behaviorsTab = tabs.AllTabs.Single(tab => tab.Title == "Behaviors");
        tabs.Select(behaviorsTab);
        ScreenshotWindow.Pump(window);
        BehaviorsViewModel behaviors = (BehaviorsViewModel)((Control)behaviorsTab.Content).DataContext!;
        behaviors.SelectedBehavior = behaviors.AddedBehaviors.Single();
        ScreenshotWindow.Pump(window);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        ScreenshotWindow.Pump(window);
        PrScreenshot.SaveWindow(window, "behaviors-tab");

        tabs.Select(tabs.AllTabs.Single(tab => tab.Title == "Variables"));
        ScreenshotWindow.Pump(window);
        PrScreenshot.SaveWindow(window, "variables-tab");
    });
}
