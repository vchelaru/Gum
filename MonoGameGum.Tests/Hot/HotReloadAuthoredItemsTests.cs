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

    // "Controls/Host" is the control, shown as Host1 in the screen. The items are its own or the screen's, and one
    // that starts with ^ is always the screen's.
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
        foreach (string item in items)
        {
            bool isScreens = isInScreen || item.StartsWith('^');
            ElementSave owner = isScreens ? screen : host;
            string[] nameAndType = item.TrimStart('^').Split(':');
            PreviewAccuracyWorld.AddInstance(owner, nameAndType[0], nameAndType.Length > 1 ? nameAndType[1] : "Controls/Item");
            PreviewAccuracyWorld.Set(owner, nameAndType[0] + ".Parent", "string", (isScreens ? "Host1." : "") + container);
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

    // Every order of every non-empty set of A, B and C.
    private static List<string[]> AuthoredOrders()
    {
        string[] names = { "A", "B", "C" };
        List<string[]> orders = names.Select(name => new[] { name }).ToList();
        for (int i = 0; i < orders.Count; i++)
        {
            string[] order = orders[i];
            orders.AddRange(names.Where(name => !order.Contains(name)).Select(name => order.Append(name).ToArray()).ToList());
        }
        return orders;
    }

    private static object CodeItem(string kind, bool isControl) => !isControl ? "code" : kind switch
    {
        "ListBox" => new ListBoxItem(),
        "TabControl" => new TabItem(),
        _ => new MenuItem()
    };

    // The authored items by name, and the one added in code as "code".
    private static string[] Order(IEnumerable<object> itemsOrRows) => itemsOrRows.Select(item =>
        item is FrameworkElement { Visual.Tag: InstanceSave instance } ? instance.Name : "code").ToArray();

    [Theory]
    [InlineData("Menu", false)]
    [InlineData("Menu", true)]
    [InlineData("MenuItem", false)]
    [InlineData("MenuItem", true)]
    [InlineData("ListBox", false)]
    [InlineData("ListBox", true)]
    [InlineData("TabControl", false)]
    [InlineData("TabControl", true)]
    public void CodeItemAtAnyPlace_ItemsRowsPanelAndSelectionAgreeAfterEveryNewOrder(string kind, bool isCodeItemControl)
    {
        // Only a ListBox and a MenuItem take the rows a screen puts in them as items.
        bool[] owners = kind is "ListBox" or "MenuItem" ? new[] { false, true } : new[] { false };
        List<string> failures = new List<string>();
        foreach (bool isInScreen in owners)
        {
            foreach (string[] before in new[] { new[] { "A" }, new[] { "A", "B" }, new[] { "A", "B", "C" } })
            {
                foreach (string[] after in AuthoredOrders())
                {
                    for (int place = 0; place <= before.Length; place++)
                    {
                        string? failure = ReloadThereAndBack(kind, isInScreen, isCodeItemControl, before, after, place);
                        if (failure != null)
                        {
                            failures.Add($"in screen {isInScreen}, {string.Join(",", before)} -> {string.Join(",", after)}, code at {place}: {failure}");
                        }
                    }
                }
            }
        }

        failures.Count.ShouldBe(0, string.Join("\n", failures.Take(20)));
    }

    // Null when everything agrees after both reloads.
    private static string? ReloadThereAndBack(string kind, bool isInScreen, bool isCodeItemControl, string[] before, string[] after, int place)
    {
        (GraphicalUiElement screen, ItemsControl control) = Load(Project(kind, isInScreen, before));
        object codeItem = CodeItem(kind, isCodeItemControl);
        control.Items.Insert(place, codeItem);
        if (control is ListBox selectingList)
        {
            selectingList.SelectedIndex = place;
        }
        else if (control is TabControl selectingTabs)
        {
            selectingTabs.SelectedIndex = place;
        }

        foreach (string[] authored in new[] { after, before })
        {
            try
            {
                Reload(screen, Project(kind, isInScreen, authored));
            }
            catch (Exception exception)
            {
                return "threw " + exception.Message;
            }

            string[] items = Order(control.Items.Cast<object>());
            string shown = string.Join(",", items);
            if (!items.Where(name => name != "code").SequenceEqual(authored) || items.Length != authored.Length + 1)
            {
                return "Items " + shown;
            }
            if (authored == after && before.OrderBy(name => name).SequenceEqual(after.OrderBy(name => name)) && items[place] != "code")
            {
                return "the code item moved: " + shown;
            }

            (control as MenuItem)?.TryShowPopup();
            string[] rows = Order(control switch
            {
                Menu menu => menu.MenuItems,
                ListBox listBox => listBox.ListBoxItems,
                TabControl tabControl => tabControl.TabItems,
                _ => ((MenuItem)control).OpenSubItems
            });
            string[] panel = control.InnerPanel == null ? rows : Order(control.InnerPanel.Children
                .Select(child => ((InteractiveGue)child).FormsControlAsObject!));
            if (!rows.SequenceEqual(items) || !panel.SequenceEqual(items))
            {
                return $"Items {shown}, rows {string.Join(",", rows)}, panel {string.Join(",", panel)}";
            }

            int? selectedIndex = (control as ListBox)?.SelectedIndex ?? (control as TabControl)?.SelectedIndex;
            if (selectedIndex != null && selectedIndex != control.Items.IndexOf(codeItem))
            {
                return $"SelectedIndex {selectedIndex}, Items {shown}";
            }
        }
        return null;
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

    private static string[] RowNames(ItemsControl control)
    {
        (control as MenuItem)?.TryShowPopup();
        return Order(control switch
        {
            Menu menu => menu.MenuItems,
            ListBox listBox => listBox.ListBoxItems,
            TabControl tabControl => tabControl.TabItems,
            _ => ((MenuItem)control).OpenSubItems
        });
    }

    [Theory]
    [InlineData("Menu", false)]
    [InlineData("Menu", true)]
    [InlineData("MenuItem", false)]
    [InlineData("MenuItem", true)]
    [InlineData("ListBox", false)]
    [InlineData("ListBox", true)]
    [InlineData("TabControl", false)]
    [InlineData("TabControl", true)]
    public void ChildThatIsNotARow_AtAnyPlace_LoadsWithItemsAndRowsInTheSameOrder(string kind, bool isInScreen)
    {
        const string Line = "Line:ColoredRectangle";
        // A Menu and a TabControl show the rows a screen puts in them without making them items.
        bool areRowsItems = !isInScreen || kind is "ListBox" or "MenuItem";
        foreach (string[] authored in new[] { new[] { Line, "A", "B" }, new[] { "A", Line, "B" }, new[] { "A", "B", Line } })
        {
            string place = string.Join(",", authored);
            (GraphicalUiElement _, ItemsControl control) = Load(Project(kind, isInScreen, authored));
            Order(control.Items.Cast<object>()).ShouldBe(areRowsItems ? new[] { "A", "B" } : new string[0], place);
            RowNames(control).ShouldBe(new[] { "A", "B" }, place);

            control.Items.Add("code");

            Order(control.Items.Cast<object>()).ShouldBe(areRowsItems ? new[] { "A", "B", "code" } : new[] { "code" }, place);
            RowNames(control).ShouldBe(new[] { "A", "B", "code" }, place);
            if (control is ListBox listBox)
            {
                listBox.SelectedIndex = 2;
                (listBox.SelectedObject, listBox.SelectedIndex).ShouldBe(("code", 2), place);
            }
            else if (control is TabControl tabControl)
            {
                tabControl.SelectedIndex = 2;
                (tabControl.SelectedObject, tabControl.SelectedIndex).ShouldBe(("code", 2), place);
            }
        }
    }

    // The panel is of another type, so a reload replaces it.
    private static GumProjectSave WithAnotherPanel(GumProjectSave project)
    {
        project.Components.Single(component => component.Name == "Controls/Host").Instances
            .Single(instance => instance.Name is "InnerPanelInstance" or "SubItemContainerInstance").BaseType = "ColoredRectangle";
        return project;
    }

    [Theory]
    [InlineData("Menu", "^S")]
    [InlineData("Menu", "A,^S")]
    [InlineData("MenuItem", "^S")]
    [InlineData("MenuItem", "A,^S")]
    [InlineData("ListBox", "^S")]
    [InlineData("ListBox", "A,^S")]
    [InlineData("TabControl", "^S")]
    [InlineData("TabControl", "A,^S")]
    public void PanelReplacedByAReload_KeepsTheRowsOfTheScreen(string kind, string authored)
    {
        (GraphicalUiElement screen, ItemsControl control) = Load(Project(kind, false, authored.Split(',')));
        string[] rows = authored.Replace("^", "").Split(',');
        RowNames(control).ShouldBe(rows);

        Reload(screen, WithAnotherPanel(Project(kind, false, authored.Split(','))));

        RowNames(control).ShouldBe(rows);
        control.Items.Add("code");
        RowNames(control).ShouldBe(rows.Append("code"));
    }

    [Fact]
    public void ListBox_PanelReplacedByAReload_SelectsByItemsIndexPastOtherChildren()
    {
        (GraphicalUiElement screen, ItemsControl control) = Load(Project("ListBox", false, "A"));
        ListBox listBox = (ListBox)control;
        listBox.Items.Add("code");
        GraphicalUiElement oldPanel = listBox.InnerPanel;

        Reload(screen, WithAnotherPanel(Project("ListBox", false, "Line:ColoredRectangle", "A")));
        listBox.SelectedIndex = 1;

        listBox.InnerPanel.ShouldNotBe(oldPanel);
        Order(listBox.Items.Cast<object>()).ShouldBe(new[] { "A", "code" });
        (listBox.SelectedObject, listBox.SelectedIndex).ShouldBe(("code", 1));
    }

    [Theory]
    [InlineData("Menu")]
    [InlineData("TabControl")]
    public void CodeItems_GoAfterTheRowsAScreenPutsInTheControl(string kind)
    {
        (GraphicalUiElement _, ItemsControl control) = Load(Project(kind, true, "A", "B"));

        control.Items.Add("code");

        RowNames(control).ShouldBe(new[] { "A", "B", "code" });
    }

    [Theory]
    [InlineData("Menu")]
    [InlineData("ListBox")]
    [InlineData("TabControl")]
    public void FirstRowOfTheScreen_GoesBetweenTheControlsOwnRowsAndCodeItems(string kind)
    {
        (GraphicalUiElement screen, ItemsControl control) = Load(Project(kind, false, "Own"));
        control.Items.Add("code");

        Reload(screen, Project(kind, false, "Own", "^A"));

        RowNames(control).ShouldBe(new[] { "Own", "A", "code" });
    }

    [Theory]
    [InlineData("Menu")]
    [InlineData("MenuItem")]
    [InlineData("ListBox")]
    [InlineData("TabControl")]
    public void ChildThatIsNotARow_MovedPastACodeItem_LeavesItemsAndRowsInTheSameOrder(string kind)
    {
        (GraphicalUiElement screen, ItemsControl control) = Load(Project(kind, false, "A", "B", "Line:ColoredRectangle"));
        control.Items.Insert(1, "code");

        Reload(screen, Project(kind, false, "Line:ColoredRectangle", "A", "B"));

        string[] rows = RowNames(control);
        rows.Where(name => name != "code").ShouldBe(new[] { "A", "B" });
        Order(control.Items.Cast<object>()).ShouldBe(rows);
    }

    [Fact]
    public void ListBox_WithAChildThatIsNotARow_TakesARowAddedAfterIt()
    {
        (GraphicalUiElement screen, ItemsControl control) = Load(Project("ListBox", true, "Line:ColoredRectangle"));

        Reload(screen, Project("ListBox", true, "Line:ColoredRectangle", "A"));

        control.Items.Cast<object>().Select(NameOf).ShouldBe(new[] { "A" });
        ((ListBox)control).ListBoxItems.Select(NameOf).ShouldBe(new[] { "A" });
    }

    [Fact]
    public void ListBox_RowAScreenAddedInAReload_StaysWhenTheVisualIsReplaced()
    {
        (GraphicalUiElement screen, ItemsControl control) = Load(Project("ListBox", true, "A"));
        Reload(screen, Project("ListBox", true, "A", "B"));

        control.Visual = new Gum.Forms.DefaultVisuals.V3.ListBoxVisual(tryCreateFormsObject: false);

        control.Items.Cast<object>().Select(NameOf).ShouldBe(new[] { "A", "B" });
    }

    [Fact]
    public void ListBox_RowCodeAddsToThePanelDuringAReload_BecomesAnItem()
    {
        ListBox listBox = new ListBox();
        ListBoxItem row = new ListBoxItem();
        GraphicalUiElement.IsReapplyingStyles = true;
        try
        {
            listBox.InnerPanel.Children.Add(row.Visual);
        }
        finally
        {
            GraphicalUiElement.IsReapplyingStyles = false;
        }

        listBox.Items.Cast<object>().ShouldBe(new object[] { row });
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
