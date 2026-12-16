using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Plugins.States;
using Gum.Avalonia.Plugins.TreeView;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Plugins.InternalPlugins.StatePlugin.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The drop line mid-drag in the real main window: a state dragged within its category in the States
/// tab, and an instance dragged within its component in the Project tab, for comparing the two.
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class StateDragReorderScreenshotTests
{
    [Fact]
    public void DropLines() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");
        tree.Project.AddInstance(button, "Background", "Rectangle");
        tree.Project.AddInstance(button, "Icon", "Sprite");
        tree.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory looks = tree.Project.AddCategory(button, "Looks");
        foreach (string name in new[] { "Normal", "Hover", "Pressed", "Disabled" })
        {
            tree.Project.AddState(button, looks, name);
        }
        tree.Project.AddState(button, tree.Project.AddCategory(button, "Size"), "Big");
        tree.TreeManager.RefreshUi();
        tree.NodeFor(button).IsExpanded = true;
        tree.Click(tree.NodeFor(button));

        tree.Input.Window.Content = null;
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        window.MinHeight = 0;
        window.Width = 1000;
        window.Height = 1000;
        window.Show();
        foreach (AvaloniaGraphicsDeviceControl canvas in window.GetVisualDescendants().OfType<AvaloniaGraphicsDeviceControl>())
        {
            canvas.IsVisible = false;
        }
        Dispatcher.UIThread.RunJobs();

        AvaloniaStateTreeView statesTab = window.GetVisualDescendants().OfType<AvaloniaStateTreeView>().Single();
        StateViewModel State(string name) => ((StateTreeViewModel)statesTab.DataContext!).Categories
            .SelectMany(category => category.States).Single(state => state.Data.Name == name);
        Control StateTitle(string name) => statesTab.GetVisualDescendants().OfType<TreeViewItem>()
            .Single(item => item.DataContext == State(name))
            .GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == name);
        foreach (CategoryViewModel category in ((StateTreeViewModel)statesTab.DataContext!).Categories)
        {
            category.IsExpanded = true;
        }

        AvaloniaGumTreeView projectTree = window.GetVisualDescendants().OfType<AvaloniaGumTreeView>().Single();
        Control InstanceRow(string name) => projectTree.GetVisualDescendants().OfType<TreeRowView>()
            .Single(row => row.Row?.Node.Text == name);

        HeadlessDragLoop drag = new HeadlessDragLoop(window, tree.ThrowIfCrashed);
        Point Above(Control row)
        {
            Point topLeft = row.TranslatePoint(new Point(0, 0), window)!.Value;
            return new Point(topLeft.X + row.Bounds.Width / 2, topLeft.Y + row.Bounds.Height * 0.2);
        }

        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            window.RequestedThemeVariant = theme;
            Dispatcher.UIThread.RunJobs();
            string themeName = theme.Key.ToString()!.ToLowerInvariant();
            PrScreenshot.SaveContactSheet(window, $"state-drag-states-{themeName}",
                prepare: _ =>
                {
                    IDataTransfer data = drag.Begin(StateTitle("Disabled"));
                    drag.Over(Above(StateTitle("Hover").FindAncestorOfType<TreeViewItem>()!), data, DragDropEffects.Move);
                },
                cleanup: () => { drag.Leave(drag.Data, DragDropEffects.Move); drag.End(DragDropEffects.None); });
            PrScreenshot.SaveContactSheet(window, $"state-drag-project-{themeName}",
                prepare: _ =>
                {
                    IDataTransfer data = drag.Begin(InstanceRow("Label"));
                    drag.Over(Above(InstanceRow("Icon")), data, DragDropEffects.Move | DragDropEffects.Copy);
                },
                cleanup: () => { drag.Leave(drag.Data, DragDropEffects.Move | DragDropEffects.Copy); drag.End(DragDropEffects.None); });
        }
    });
}
