using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Plugins.States;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Plugins.InternalPlugins.StatePlugin.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The "ButtonCategory Variables" list in the real main window (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt;</c>):
/// variable lists such as Background.VariableReferences sort in with the plain variables.
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class CategoryVariableListSortScreenshotTests
{
    [Fact]
    public void CategoryVariablesWithVariableLists() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");
        tree.Project.AddInstance(button, "Background", "NineSlice");
        tree.Project.AddInstance(button, "TextInstance", "Text");
        StateSaveCategory category = tree.Project.AddCategory(button, "ButtonCategory");
        foreach (string stateName in new[] { "Enabled", "Highlighted", "Pushed" })
        {
            StateSave state = tree.Project.AddState(button, category, stateName);
            state.SetValue("Background.Blue", 10, "int");
            state.SetValue("Background.Green", 20, "int");
            state.SetValue("TextInstance.Blue", 30, "int");
            state.SetValue("TextInstance.Red", 40, "int");
            state.VariableLists.Add(new VariableListSave<string> { Name = "Background.VariableReferences", Type = "string", ValueAsIList = new List<string> { "Red = TextInstance.Red" } });
            state.VariableLists.Add(new VariableListSave<string> { Name = "TextInstance.VariableReferences", Type = "string", ValueAsIList = new List<string> { "Green = Background.Green" } });
        }
        tree.SaveAll();

        tree.Input.Window.Content = null;
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        window.MinHeight = 0;
        window.Width = 1500;
        window.Height = 900;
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
        StateTreeViewModel statesVm = (StateTreeViewModel)window.GetVisualDescendants().OfType<AvaloniaStateTreeView>().Single().DataContext!;
        statesVm.Categories.Single(c => c.Title == "ButtonCategory").IsSelected = true;
        window.RequestedThemeVariant = ThemeVariant.Dark;
        ScreenshotWindow.Pump(window);

        PrScreenshot.SaveWindow(window, "catsort-category-variables");
    });
}
