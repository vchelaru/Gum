using System.Collections.Generic;
using System.Linq;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A VisualTemplate whose visual has no Forms control (a code-only or generated visual made with
/// tryCreateFormsObject: false) gets wrapped in a ListBoxItem by the ListBox, so its rows are
/// selectable like any other (issue #9032).
/// </summary>
public class ListBoxVisualTemplateWithoutFormsControlTests : BaseTestClass
{
    private class WeaponListBoxItem : ListBoxItem
    {
        public WeaponListBoxItem(InteractiveGue visual) : base(visual) { }
    }

    private static VisualTemplate TemplateWithoutFormsControl(List<ListBoxItemVisual> created) =>
        new VisualTemplate(() =>
        {
            ListBoxItemVisual visual = new(tryCreateFormsObject: false);
            created.Add(visual);
            return visual;
        });

    [Fact]
    public void ListBox_VisualWithoutFormsControl_BecomesSelectableListBoxItemRow()
    {
        List<ListBoxItemVisual> created = new();
        ListBox listBox = new();
        listBox.VisualTemplate = TemplateWithoutFormsControl(created);

        listBox.Items!.Add("a");
        listBox.Items.Add("b");

        listBox.ListBoxItems.Count.ShouldBe(2);
        listBox.ListBoxItems.Select(item => item.Visual).ShouldBe(created);
        listBox.ListBoxItems.Select(item => item.DataObject).ShouldBe(new object[] { "a", "b" });
        listBox.ListBoxItems.Select(item => item.BindingContext).ShouldBe(new object[] { "a", "b" });
        created.Select(visual => visual.TextInstance.Text).ShouldBe(new[] { "a", "b" });

        listBox.ListBoxItems[1].IsSelected = true;

        listBox.SelectedObject.ShouldBe("b");
        listBox.SelectedIndex.ShouldBe(1);

        listBox.SelectedObject = "a";

        listBox.ListBoxItems[0].IsSelected.ShouldBeTrue();
        listBox.ListBoxItems[1].IsSelected.ShouldBeFalse();
    }

    [Fact]
    public void ListBox_VisualWithoutFormsControl_UsesListBoxItemFormsType()
    {
        ListBox listBox = new();
        listBox.VisualTemplate = new VisualTemplate(() => new ListBoxItemVisual(tryCreateFormsObject: false));
        listBox.ListBoxItemFormsType = typeof(WeaponListBoxItem);

        listBox.Items!.Add("a");

        listBox.ListBoxItems[0].ShouldBeOfType<WeaponListBoxItem>();
    }

    [Fact]
    public void ListBox_VisualCreatingItsOwnListBoxItem_KeepsThatListBoxItem()
    {
        List<ListBoxItemVisual> created = new();
        ListBox listBox = new();
        listBox.VisualTemplate = new VisualTemplate(() =>
        {
            ListBoxItemVisual visual = new();
            created.Add(visual);
            return visual;
        });

        listBox.Items!.Add("a");

        listBox.ListBoxItems.Count.ShouldBe(1);
        listBox.ListBoxItems[0].ShouldBeSameAs(created[0].FormsControlAsObject);
        listBox.ListBoxItems[0].DataObject.ShouldBe("a");
    }

    [Fact]
    public void ListBox_ItemsRemovedAndReplaced_KeepsListBoxItemsInSync()
    {
        ListBox listBox = new();
        listBox.VisualTemplate = new VisualTemplate(() => new ListBoxItemVisual(tryCreateFormsObject: false));
        listBox.Items!.Add("a");
        listBox.Items.Add("b");
        listBox.Items.Add("c");

        listBox.Items.RemoveAt(0);
        listBox.Items[1] = "z";

        listBox.ListBoxItems.Select(item => item.DataObject).ShouldBe(new object[] { "b", "z" });
        ((ListBoxItemVisual)listBox.ListBoxItems[1].Visual).TextInstance.Text.ShouldBe("z");

        listBox.ListBoxItems[1].IsSelected = true;

        listBox.SelectedObject.ShouldBe("z");
    }

    [Fact]
    public void ComboBox_VisualWithoutFormsControl_RowSelectsItem()
    {
        ComboBox comboBox = new();
        comboBox.VisualTemplate = new VisualTemplate(() => new ListBoxItemVisual(tryCreateFormsObject: false));
        comboBox.Items!.Add("a");
        comboBox.Items.Add("b");

        comboBox.ListBox.ListBoxItems.Count.ShouldBe(2);

        comboBox.ListBox.ListBoxItems[1].IsSelected = true;

        comboBox.SelectedObject.ShouldBe("b");
    }

    [Fact]
    public void ItemsControl_VisualWithoutFormsControl_StaysWithoutFormsControl()
    {
        List<ListBoxItemVisual> created = new();
        ItemsControl itemsControl = new();
        itemsControl.VisualTemplate = TemplateWithoutFormsControl(created);

        itemsControl.Items!.Add("a");

        created.Count.ShouldBe(1);
        created[0].FormsControlAsObject.ShouldBeNull();
        created[0].BindingContext.ShouldBe("a");
    }
}
