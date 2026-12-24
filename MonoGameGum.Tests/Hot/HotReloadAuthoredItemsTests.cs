using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Hot;

/// <summary>
/// Items authored in a Menu, MenuItem, ListBox or TabControl and then added, removed, reordered or retyped by a hot
/// reload leave the control with the items a restart gives it (#9763).
/// </summary>
public class HotReloadAuthoredItemsTests : BaseTestClass
{
    public override void Dispose()
    {
        ElementSaveExtensions.Reset();
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    // "Controls/Host" is the control, shown as Host1 in the screen. The items are its own or the screen's.
    private static GumProjectSave Project(string kind, bool isInScreen, params string[] items)
    {
        (string hostBehavior, string itemBehavior, string container) = kind switch
        {
            "Menu" => (StandardFormsBehaviorNames.MenuBehaviorName, StandardFormsBehaviorNames.MenuItemBehaviorName, "InnerPanelInstance"),
            "MenuItem" => (StandardFormsBehaviorNames.MenuItemBehaviorName, StandardFormsBehaviorNames.MenuItemBehaviorName, "SubItemContainerInstance"),
            "ListBox" => (StandardFormsBehaviorNames.ListBoxBehaviorName, StandardFormsBehaviorNames.ListBoxItemBehaviorName, "InnerPanelInstance"),
            _ => (StandardFormsBehaviorNames.TabControlBehaviorName, StandardFormsBehaviorNames.TabItemBehaviorName, "InnerPanelInstance"),
        };
        GumProjectSave project = HotReloadFormsProjects.Build(HotReloadFormsProjects.First);
        foreach (string itemType in new[] { "Controls/Item", "Controls/OtherItem" })
        {
            ComponentSave item = PreviewAccuracyWorld.NewComponent(itemType);
            item.Behaviors.Add(new ElementBehaviorReference { BehaviorName = itemBehavior });
            PreviewAccuracyWorld.AddInstance(item, "TextInstance", "Text");
            project.Components.Add(item);
        }
        ComponentSave host = PreviewAccuracyWorld.NewComponent("Controls/Host");
        host.Behaviors.Add(new ElementBehaviorReference { BehaviorName = hostBehavior });
        PreviewAccuracyWorld.AddInstance(host, container, "Container");
        project.Components.Add(host);
        ScreenSave screen = project.Screens.Single();
        PreviewAccuracyWorld.AddInstance(screen, "Host1", "Controls/Host");
        ElementSave owner = isInScreen ? screen : host;
        foreach (string item in items)
        {
            string[] nameAndType = item.Split(':');
            PreviewAccuracyWorld.AddInstance(owner, nameAndType[0], nameAndType.Length > 1 ? nameAndType[1] : "Controls/Item");
            PreviewAccuracyWorld.Set(owner, nameAndType[0] + ".Parent", "string", (isInScreen ? "Host1." : "") + container);
        }
        foreach (string name in new[] { hostBehavior, itemBehavior }.Distinct())
        {
            project.Behaviors.Add(new BehaviorSave { Name = name });
        }
        project.Initialize();
        return project;
    }

    private static (GraphicalUiElement Screen, ItemsControl Control) Load(GumProjectSave project)
    {
        GraphicalUiElement screen = HotReloadFormsProjects.Load(project);
        // An open submenu needs managers to close.
        ContainerRuntime root = new ContainerRuntime();
        root.AttachManagersOnly(RenderingLibrary.SystemManagers.Default);
        root.Children.Add(screen);
        Gum.GumService.Default.DeferredQueue.ProcessPending();
        return (screen, HotReloadFormsProjects.Control<ItemsControl>(HotReloadFormsProjects.Child(screen, "Host1")));
    }

    private static void Reload(GraphicalUiElement screen, GumProjectSave project)
    {
        HotReloadFormsProjects.Reload(screen, project);
        Gum.GumService.Default.DeferredQueue.ProcessPending();
    }

    private static string NameOf(object? item) => item switch
    {
        FrameworkElement control => control.Visual.Name + (control.Visual.ElementSave?.Name == "Controls/OtherItem" ? "*" : ""),
        null => "null",
        _ => item.ToString()!
    };

    private static string Describe(ItemsControl control)
    {
        string text = control.GetType().Name + control.Items.Count + " items " + string.Join(",", control.Items.Cast<object>().Select(NameOf));
        if (control is MenuItem menuItem)
        {
            menuItem.TryShowPopup();
            return text + " open " + (menuItem.IsPopupVisible ? string.Join(",", menuItem.OpenSubItems.Select(NameOf)) : "");
        }
        IEnumerable<FrameworkElement> rows = control switch
        {
            Menu menu => menu.MenuItems,
            ListBox listBox => listBox.ListBoxItems,
            TabControl tabs => tabs.TabItems,
            _ => throw new InvalidOperationException()
        };
        return text + " rows " + string.Join(",", rows.Select(NameOf))
            + " panel " + string.Join(",", (control.InnerPanel ?? control.Visual).Children.Select(child => child.Name));
    }

    public static IEnumerable<object[]> Changes()
    {
        string[] sequences = { "A,B|A,B", "A||A", "A,B|A,B,C|A,C", "A,B,C|C,A,B", "A,B|A:Controls/OtherItem,B" };
        foreach (string kind in new[] { "Menu", "MenuItem", "ListBox", "TabControl" })
        {
            foreach (bool isInScreen in new[] { false, true })
            {
                foreach (bool hasCodeItem in new[] { false, true })
                {
                    foreach (string sequence in sequences)
                    {
                        yield return new object[] { kind, isInScreen, hasCodeItem, sequence };
                    }
                }
            }
        }
    }

    private static string[] Split(string items) => items.Split(',', StringSplitOptions.RemoveEmptyEntries);

    [Theory]
    [MemberData(nameof(Changes))]
    public void AuthoredItemsChanged_MatchARestart(string kind, bool isInScreen, bool hasCodeItem, string sequence)
    {
        string[] steps = sequence.Split('|');
        (GraphicalUiElement screen, ItemsControl control) = Load(Project(kind, isInScreen, Split(steps[0])));
        if (hasCodeItem)
        {
            control.Items.Add("code");
        }
        Describe(control);

        foreach (string step in steps.Skip(1))
        {
            Reload(screen, Project(kind, isInScreen, Split(step)));
            string reloaded = Describe(control);

            (GraphicalUiElement _, ItemsControl restarted) = Load(Project(kind, isInScreen, Split(step)));
            if (hasCodeItem)
            {
                restarted.Items.Add("code");
            }
            reloaded.ShouldBe(Describe(restarted));
        }
    }

    [Theory]
    [InlineData("Menu")]
    [InlineData("MenuItem")]
    [InlineData("ListBox")]
    [InlineData("TabControl")]
    public void CodeItemBetweenAuthoredItems_StaysAfterTheOneItFollowed(string kind)
    {
        (GraphicalUiElement screen, ItemsControl control) = Load(Project(kind, false, "A", "B"));
        control.Items.Insert(1, "code");

        Reload(screen, Project(kind, false, "A", "B", "C"));

        control.Items.Cast<object>().Select(NameOf).ShouldBe(new[] { "A", "code", "B", "C" });
    }

    [Theory]
    [InlineData("Menu")]
    [InlineData("MenuItem")]
    [InlineData("ListBox")]
    [InlineData("TabControl")]
    public void ItemsAssignedInCode_AreLeftAlone(string kind)
    {
        (GraphicalUiElement screen, ItemsControl control) = Load(Project(kind, false, "A"));
        List<object> assigned = new() { "x", "y" };
        control.Items = assigned;

        Reload(screen, Project(kind, false, "A", "B"));

        control.Items.ShouldBeSameAs(assigned);
        assigned.ShouldBe(new object[] { "x", "y" });
        if (control.InnerPanel != null)
        {
            control.InnerPanel.Children.Count.ShouldBe(2);
        }
    }

    [Theory]
    [InlineData("Menu")]
    [InlineData("MenuItem")]
    [InlineData("ListBox")]
    [InlineData("TabControl")]
    public void AuthoredItemsUnchanged_ItemsRaisesNothing(string kind)
    {
        (GraphicalUiElement screen, ItemsControl control) = Load(Project(kind, false, "A", "B"));
        int changes = 0;
        ((INotifyCollectionChanged)control.Items).CollectionChanged += (_, _) => changes++;

        Reload(screen, Project(kind, false, "A", "B"));

        changes.ShouldBe(0);
    }

    [Fact]
    public void Menu_WithAChildThatIsNotAMenuItem_TakesAnItemAddedAfterIt()
    {
        (GraphicalUiElement screen, ItemsControl control) = Load(Project("Menu", true, "Line:ColoredRectangle"));

        Reload(screen, Project("Menu", true, "Line:ColoredRectangle", "A"));

        ((Menu)control).MenuItems.Select(NameOf).ShouldBe(new[] { "A" });
    }

    [Fact]
    public void ListBox_SelectedItem_StaysSelectedUntilItIsRemoved()
    {
        (GraphicalUiElement screen, ItemsControl control) = Load(Project("ListBox", false, "A", "B"));
        ListBox listBox = (ListBox)control;
        listBox.SelectedIndex = 1;

        Reload(screen, Project("ListBox", false, "C", "B", "A"));
        (NameOf(listBox.SelectedObject), listBox.SelectedIndex).ShouldBe(("B", 1));

        Reload(screen, Project("ListBox", false, "B", "A"));
        (NameOf(listBox.SelectedObject), listBox.SelectedIndex).ShouldBe(("B", 0));

        Reload(screen, Project("ListBox", false, "A"));
        listBox.SelectedObject.ShouldBeNull();
        listBox.SelectedIndex.ShouldBe(-1);
    }

    [Fact]
    public void TabControl_SelectedTabRemoved_DoesNotKeepIt()
    {
        (GraphicalUiElement screen, ItemsControl control) = Load(Project("TabControl", false, "A", "B"));
        TabControl tabs = (TabControl)control;
        tabs.SelectedIndex = 1;

        Reload(screen, Project("TabControl", false, "A"));

        tabs.SelectedIndex.ShouldBeLessThan(1);
        tabs.TabItems.Select(NameOf).ShouldBe(new[] { "A" });
    }

    [Fact]
    public void MenuItem_OpenWithASelectedSubItem_ShowsTheChangesAndClosesWhenTheLastItemGoes()
    {
        (GraphicalUiElement screen, ItemsControl control) = Load(Project("MenuItem", false, "A", "B"));
        MenuItem menuItem = (MenuItem)control;
        menuItem.IsSelected = true;
        ((MenuItem)menuItem.Items[0]!).IsSelected = true;

        Reload(screen, Project("MenuItem", false, "C", "A"));

        menuItem.IsPopupVisible.ShouldBeTrue();
        menuItem.OpenSubItems.Select(NameOf).ShouldBe(new[] { "C", "A" });
        menuItem.OpenSubItems[1].IsSelected.ShouldBeTrue();

        Reload(screen, Project("MenuItem", false));

        menuItem.IsPopupVisible.ShouldBeFalse();
        menuItem.Items.Count.ShouldBe(0);
    }
}
