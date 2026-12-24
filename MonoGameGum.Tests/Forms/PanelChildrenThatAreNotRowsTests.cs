using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A panel child that is not in Items, such as a rectangle a screen puts between the rows, does not
/// change which row belongs to which entry of Items.
/// </summary>
public class PanelChildrenThatAreNotRowsTests : BaseTestClass
{
    private static ItemsControl Create(string kind) => kind switch
    {
        "ListBox" => new ListBox(),
        "Menu" => new Menu(),
        "TabControl" => new TabControl(),
        "ComboBox" => new ComboBox { IsDropDownOpen = true }.ListBox,
        _ => new ItemsControl()
    };

    private static FrameworkElement CreateRow(string kind) => kind switch
    {
        "ListBox" or "ComboBox" => new ListBoxItem(),
        "Menu" => new MenuItem(),
        "TabControl" => new TabItem(),
        _ => new Button()
    };

    private static List<FrameworkElement> PanelRows(ItemsControl control) => control.InnerPanel.Children
        .Select(child => (child as InteractiveGue)?.FormsControlAsObject).OfType<FrameworkElement>().ToList();

    private static IEnumerable<FrameworkElement> RowsOf(ItemsControl control) => control switch
    {
        ListBox listBox => listBox.ListBoxItems,
        Menu menu => menu.MenuItems,
        TabControl tabControl => tabControl.TabItems,
        _ => PanelRows(control)
    };

    private static void ShouldHold(ItemsControl control, params FrameworkElement[] expected)
    {
        control.Items.Cast<object>().ShouldBe(expected);
        RowsOf(control).ShouldBe(expected);
        PanelRows(control).ShouldBe(expected);
    }

    [Theory]
    [InlineData("ItemsControl")]
    [InlineData("ListBox")]
    [InlineData("Menu")]
    [InlineData("TabControl")]
    [InlineData("ComboBox")]
    public void ItemsEdits_ChangeOnlyTheRowOfTheItem_WhenThePanelHoldsOtherChildren(string kind)
    {
        ItemsControl control = Create(kind);
        ObservableCollection<object> items = (ObservableCollection<object>)control.Items;
        RectangleRuntime top = new RectangleRuntime { Name = "top" };
        RectangleRuntime line = new RectangleRuntime { Name = "line" };
        RectangleRuntime footer = new RectangleRuntime { Name = "footer" };
        FrameworkElement Row(string name)
        {
            FrameworkElement row = CreateRow(kind);
            row.Visual.Name = name;
            return row;
        }
        void ShouldShow(string edit, string panel)
        {
            string.Join(" ", control.InnerPanel.Children.Select(child => child.Name)).ShouldBe(panel, edit);
            string rows = string.Join(" ", panel.Split(' ').Except(new[] { "top", "line", "footer" }));
            string.Join(" ", items.Cast<FrameworkElement>().Select(item => item.Visual.Name)).ShouldBe(rows, edit);
            string.Join(" ", RowsOf(control).Select(row => row.Visual.Name)).ShouldBe(rows, edit);
        }

        control.InnerPanel.Children.Add(top);
        items.Add(Row("a"));
        control.InnerPanel.Children.Add(line);
        items.Add(Row("b"));
        ShouldShow("add", "top a line b");
        control.InnerPanel.Children.Add(footer);

        items[0] = Row("c");
        ShouldShow("replace before another child", "top c line b footer");
        items[1] = Row("d");
        ShouldShow("replace the last row", "top c line d footer");
        items.Insert(1, Row("e"));
        ShouldShow("insert", "top c line e d footer");
        items.Move(0, 2);
        ShouldShow("move down", "top line e d c footer");
        items.Move(2, 0);
        ShouldShow("move up", "top line c e d footer");
        items.RemoveAt(1);
        ShouldShow("remove", "top line c d footer");
        items.Add(Row("f"));
        ShouldShow("add after another child", "top line c d footer f");
    }

    [Fact]
    public void ListBox_SelectedIndex_IsTheItemsIndex_WhenAnotherChildComesFirst()
    {
        ListBox listBox = new ListBox();
        listBox.Items.Add("A");
        listBox.Items.Add("B");
        listBox.InnerPanel.Children.Insert(0, new RectangleRuntime());

        listBox.SelectedIndex = 1;

        (listBox.SelectedObject, listBox.SelectedIndex).ShouldBe(("B", 1));
        listBox.ListBoxItems[1].IsSelected.ShouldBeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ListBox_RowsPutInThePanelAroundOtherChildren_BecomeItemsInPanelOrder(bool isPlainListAssigned)
    {
        ListBox listBox = new ListBox();
        if (isPlainListAssigned)
        {
            // Raises no change events.
            listBox.Items = new List<object>();
        }
        ListBoxItem a = new ListBoxItem();
        ListBoxItem b = new ListBoxItem();
        ListBoxItem c = new ListBoxItem();

        listBox.InnerPanel.Children.Add(new RectangleRuntime());
        listBox.InnerPanel.Children.Add(b.Visual);
        listBox.InnerPanel.Children.Add(new RectangleRuntime());
        listBox.InnerPanel.Children.Add(c.Visual);
        listBox.InnerPanel.Children.Insert(1, a.Visual);

        ShouldHold(listBox, a, b, c);
        listBox.SelectedIndex = 2;
        listBox.SelectedObject.ShouldBe(c);

        listBox.InnerPanel.Children.Move(4, 0);
        ShouldHold(listBox, c, a, b);
        listBox.SelectedIndex.ShouldBe(0);
    }

    [Fact]
    public void ListBox_VisualWithARowAfterAnotherChild_SelectsByItemsIndex()
    {
        Gum.Forms.DefaultVisuals.V3.ListBoxVisual visual = new(tryCreateFormsObject: false);
        ListBoxItem authored = new ListBoxItem();
        visual.InnerPanelInstance.Children.Add(new RectangleRuntime());
        visual.InnerPanelInstance.Children.Add(authored.Visual);
        ListBox listBox = new ListBox();
        listBox.Items.Add("code");

        listBox.Visual = visual;

        listBox.Items.Cast<object>().ShouldBe(new object[] { authored, "code" });
        listBox.SelectedIndex = 1;
        (listBox.SelectedObject, listBox.SelectedIndex).ShouldBe(("code", 1));
        listBox.SelectedIndex = 0;
        (listBox.SelectedObject, listBox.SelectedIndex).ShouldBe((authored, 0));
    }

    [Fact]
    public void ListBox_RowTakenOutOfThePanelAndPutBack_IsStillItsItem()
    {
        ListBox listBox = new ListBox();
        ListBoxItem a = new ListBoxItem();
        ListBoxItem b = new ListBoxItem();
        listBox.InnerPanel.Children.Add(new RectangleRuntime());
        listBox.Items.Add(a);
        listBox.Items.Add(b);

        listBox.InnerPanel.Children.Remove(b.Visual);
        listBox.InnerPanel.Children.Add(b.Visual);
        listBox.SelectedIndex = 1;

        ShouldHold(listBox, a, b);
        listBox.SelectedIndex.ShouldBe(1);
        b.IsSelected.ShouldBeTrue();
    }

    [Fact]
    public void ListBox_ReplacingARowInThePanel_KeepsItsItem()
    {
        ListBox listBox = new ListBox();
        listBox.InnerPanel.Children.Add(new RectangleRuntime());
        listBox.Items.Add("A");
        listBox.Items.Add("B");
        GraphicalUiElement first = listBox.InnerPanel.Children[1];

        listBox.InnerPanel.Children[2] = new ListBoxItem().Visual;
        listBox.Items.RemoveAt(1);

        listBox.InnerPanel.Children.Count.ShouldBe(2);
        listBox.InnerPanel.Children[1].ShouldBe(first);
    }

    [Fact]
    public void Menu_ReplacingAPanelChildThatIsNotARow_ChangesNoRow()
    {
        Menu menu = new Menu();
        MenuItem item = new MenuItem();
        menu.Items.Add(item);
        menu.InnerPanel.Children.Add(new RectangleRuntime());

        menu.InnerPanel.Children[1] = new RectangleRuntime();

        ShouldHold(menu, item);
    }

    [Fact]
    public void ComboBox_OpenedWithTheGamepad_FocusesTheSelectedRow_WhenItemsHoldsOtherControls()
    {
        ComboBox comboBox = ComboBoxListBoxGamepadTests.CreateComboBox(itemCount: 1);
        comboBox.Items.Add(new Button());
        comboBox.Items.Add("B");
        comboBox.SelectedIndex = 2;
        comboBox.IsFocused = true;

        new PadHarness().Tap(Microsoft.Xna.Framework.Input.Buttons.A);

        comboBox.ListBox.ListBoxItems[1].IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void ComboBox_RowsPutInTheListAroundOtherChildren_BecomeItemsInPanelOrder()
    {
        ComboBox comboBox = new ComboBox();
        comboBox.IsDropDownOpen = true;
        ListBox listBox = comboBox.ListBox;
        ListBoxItem a = new ListBoxItem();
        ListBoxItem b = new ListBoxItem();

        listBox.InnerPanel.Children.Add(new RectangleRuntime());
        listBox.InnerPanel.Children.Add(a.Visual);
        listBox.InnerPanel.Children.Add(new RectangleRuntime());
        listBox.InnerPanel.Children.Add(b.Visual);
        comboBox.SelectedIndex = 1;

        ShouldHold(listBox, a, b);
        comboBox.Items.Cast<object>().ShouldBe(new object[] { a, b });
        comboBox.SelectedObject.ShouldBe(b);
    }
}
