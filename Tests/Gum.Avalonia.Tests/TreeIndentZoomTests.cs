using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Themes;
using Gum.DataTypes;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// The tool zooms its chrome by changing the base font size, so a tree's per-level indent and its
/// expander column grow with the text beside them instead of staying the same number of pixels.
/// </summary>
public class TreeIndentZoomTests
{
    private static readonly double[] FontSizes = { 9, 12, 16, 24 };

    [AvaloniaFact]
    public void StatesTree_IndentAndExpanderColumn_ScaleWithTheBaseFontSize()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");
        tree.Project.AddState(button, tree.Project.AddCategory(button, "Look"), "Big");
        tree.Click(tree.NodeFor(button));

        AssertScales(() =>
        {
            TreeViewItem category = tree.States.RowItemFor(tree.States.ItemFor("Look"));
            TreeViewItem state = tree.States.RowItemFor(tree.States.ItemFor("Look", "Big"));
            return (HeaderX(state, tree.States.Tree) - HeaderX(category, tree.States.Tree), ExpanderColumn(category));
        }, expectedIndentAtDefault: 16, expectedExpanderAtDefault: 18);
    }

    [AvaloniaFact]
    public void PlainTreeView_IndentAndExpanderColumn_ScaleWithTheBaseFontSize()
    {
        // The Import from .gumx and New Project dialogs use an unclassed TreeView.
        TreeViewItem child = new TreeViewItem { Header = "Child" };
        TreeViewItem parent = new TreeViewItem { Header = "Parent", IsExpanded = true, Items = { child } };
        TreeView treeView = new TreeView { Items = { parent } };
        Window window = new Window { Content = treeView, Width = 300, Height = 200 };
        window.Show();
        try
        {
            AssertScales(() =>
            {
                window.UpdateLayout();
                return (HeaderX(child, treeView) - HeaderX(parent, treeView), ExpanderColumn(parent));
            }, expectedIndentAtDefault: 16, expectedExpanderAtDefault: 36);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ProjectTree_IndentAndExpanderColumn_ScaleWithTheBaseFontSize()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");
        InstanceSave background = tree.Project.AddInstance(button, "Background", "Rectangle");

        AssertScales(() =>
        {
            Plugins.TreeView.TreeRowView component = tree.RowViewFor(tree.NodeFor(button));
            Plugins.TreeView.TreeRowView instance = tree.RowViewFor(tree.NodeFor(background));
            Control view = tree.View.Tree;
            double indent = instance.Highlight.TranslatePoint(new Point(0, 0), view)!.Value.X
                - component.Highlight.TranslatePoint(new Point(0, 0), view)!.Value.X;
            return (indent, component.Expander.Bounds.Width);
        }, expectedIndentAtDefault: 16, expectedExpanderAtDefault: 14);
    }

    private static void AssertScales(Func<(double Indent, double Expander)> measure, double expectedIndentAtDefault, double expectedExpanderAtDefault)
    {
        IResourceDictionary resources = Application.Current!.Resources;
        try
        {
            FrbThemeResources.SetBaseFontSize(resources, FrbThemeResources.DefaultBaseFontSize);
            (double indentAtDefault, double expanderAtDefault) = measure();
            indentAtDefault.ShouldBe(expectedIndentAtDefault, 0.5, "the indent at the default zoom is unchanged");
            expanderAtDefault.ShouldBe(expectedExpanderAtDefault, 0.5, "the expander column at the default zoom is unchanged");
            foreach (double size in FontSizes)
            {
                FrbThemeResources.SetBaseFontSize(resources, size);
                (double indent, double expander) = measure();
                double scale = size / FrbThemeResources.DefaultBaseFontSize;
                indent.ShouldBe(indentAtDefault * scale, 0.5, $"indent at font size {size}");
                expander.ShouldBe(expanderAtDefault * scale, 0.5, $"expander column at font size {size}");
            }
        }
        finally
        {
            FrbThemeResources.SetBaseFontSize(resources, FrbThemeResources.DefaultBaseFontSize);
        }
    }

    private static Control Part(TreeViewItem item, string name) =>
        item.GetVisualDescendants().OfType<Control>().First(control => control.Name == name && control.TemplatedParent == item);

    private static double HeaderX(TreeViewItem item, Visual relativeTo) =>
        Part(item, "PART_Header").TranslatePoint(new Point(0, 0), relativeTo)!.Value.X;

    // From the start of the row's indented line to where its header content (icon, title) begins.
    private static double ExpanderColumn(TreeViewItem item) =>
        Part(item, "PART_HeaderPresenter").TranslatePoint(new Point(0, 0), Part(item, "PART_Header"))!.Value.X;
}
