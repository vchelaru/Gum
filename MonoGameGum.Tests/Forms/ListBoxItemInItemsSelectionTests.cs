using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Wireframe;
using Moq;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A ListBoxItem that code adds to Items is the item, so it is what the selection members report.
/// </summary>
public class ListBoxItemInItemsSelectionTests : BaseTestClass
{
    private class ViewModel : Gum.Mvvm.ViewModel
    {
        public object? Selected
        {
            get => Get<object?>();
            set => Set(value);
        }
    }

    private static ListBoxItem Row(string text)
    {
        ListBoxItem row = new ListBoxItem();
        row.UpdateToObject(text);
        return row;
    }

    [Theory]
    [InlineData("SelectedIndex")]
    [InlineData("SelectedObject")]
    [InlineData("SelectedItems")]
    [InlineData("IsSelected")]
    public void ListBox_SelectingAnAddedRow_ReportsTheRow(string how)
    {
        ListBox listBox = new ListBox();
        ListBoxItem first = Row("first");
        ListBoxItem second = Row("second");
        listBox.Items.Add(first);
        listBox.Items.Add("text");
        listBox.Items.Add(second);
        List<object?> added = new List<object?>();
        listBox.SelectionChanged += (_, args) => added.AddRange(args.AddedItems.Cast<object?>());

        switch (how)
        {
            case "SelectedIndex": listBox.SelectedIndex = 2; break;
            case "SelectedObject": listBox.SelectedObject = second; break;
            case "SelectedItems": listBox.SelectedItems.Add(second); break;
            default: second.IsSelected = true; break;
        }

        listBox.SelectedObject.ShouldBe(second);
        listBox.SelectedIndex.ShouldBe(2);
        listBox.SelectedItems.ShouldBe(new object[] { second });
        second.IsSelected.ShouldBeTrue();
        first.IsSelected.ShouldBeFalse();
        added.ShouldBe(new object?[] { second });

        listBox.SelectedObject = "text";
        (listBox.SelectedObject, listBox.SelectedIndex).ShouldBe(("text", 1));
    }

    [Fact]
    public void ListBox_SeveralAddedRowsSelected_ReportsEach()
    {
        ListBox listBox = new ListBox { SelectionMode = SelectionMode.Multiple };
        ListBoxItem first = Row("first");
        ListBoxItem second = Row("second");
        listBox.Items.Add(first);
        listBox.Items.Add(second);

        first.IsSelected = true;
        second.IsSelected = true;

        listBox.SelectedItems.ShouldBe(new object[] { first, second });
    }

    [Fact]
    public void ListBox_AddedRowSelectedThenRemoved_ReportsTheRowAsRemoved()
    {
        ListBox listBox = new ListBox();
        ListBoxItem row = Row("row");
        listBox.Items.Add(row);
        listBox.SelectedIndex = 0;
        List<object?> removed = new List<object?>();
        listBox.SelectionChanged += (_, args) => removed.AddRange(args.RemovedItems.Cast<object?>());

        listBox.Items.Remove(row);

        removed.ShouldBe(new object?[] { row });
        listBox.SelectedObject.ShouldBeNull();
    }

    [Fact]
    public void ListBox_DraggingAnAddedRow_ReordersItems()
    {
        ListBox listBox = new ListBox { DragDropReorderMode = DragDropReorderMode.Immediate };
        listBox.AddToRoot();
        ListBoxItem first = Row("first");
        ListBoxItem second = Row("second");
        listBox.Items.Add(first);
        listBox.Items.Add(second);
        Mock<ICursor> cursor = new Mock<ICursor>();
        cursor.Setup(c => c.LastInputDevice).Returns(InputDevice.Mouse);
        cursor.Setup(c => c.X).Returns((int)(second.Visual.AbsoluteX + second.Visual.AbsoluteWidth / 2));
        cursor.Setup(c => c.Y).Returns((int)(second.Visual.AbsoluteY + second.Visual.AbsoluteHeight / 2));
        FrameworkElement.MainCursor = cursor.Object;

        first.Visual.TryCallDragging();

        listBox.Items.Cast<object>().ShouldBe(new object[] { second, first });
        listBox.ListBoxItems.ShouldBe(new[] { second, first });
    }

    [Fact]
    public void ListBox_SelectingAnAddedRowVisual_ReportsTheVisual()
    {
        ListBox listBox = new ListBox();
        GraphicalUiElement visual = Row("row").Visual;
        listBox.Items.Add(visual);

        listBox.SelectedIndex = 0;

        listBox.SelectedObject.ShouldBe(visual);
    }

    [Fact]
    public void ListBox_RowMadeForDataInAnotherList_IsTheItemAfterItIsAdded()
    {
        ListBox source = new ListBox();
        source.Items.Add("data");
        ListBoxItem row = source.ListBoxItems[0];
        source.Items.Clear();
        ListBox listBox = new ListBox();
        listBox.Items.Add(row);

        listBox.SelectedIndex = 0;

        listBox.SelectedObject.ShouldBe(row);
    }

    [Fact]
    public void ListBox_AddedRowWithAVisualTemplate_IsStillTheItem()
    {
        ListBox listBox = new ListBox();
        listBox.VisualTemplate = new VisualTemplate(() => new ListBoxItem().Visual);
        ListBoxItem row = Row("row");
        listBox.Items.Add("text");
        listBox.Items.Add(row);

        listBox.SelectedIndex = 0;
        listBox.SelectedObject.ShouldBe("text");
        listBox.SelectedIndex = 1;
        listBox.SelectedObject.ShouldBe(row);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ComboBox_SelectingAnAddedRow_ReportsTheRowAndShowsItsText(bool isDropDownBuilt)
    {
        ComboBox comboBox = new ComboBox();
        comboBox.Items.Add(Row("first"));
        ListBoxItem second = Row("second");
        comboBox.Items.Add(second);
        if (isDropDownBuilt)
        {
            _ = comboBox.ListBox;
        }

        comboBox.SelectedIndex = 1;
        comboBox.SelectedObject.ShouldBe(second);
        comboBox.Text.ShouldBe("second");

        // Opening builds the drop-down when nothing did before.
        comboBox.AddToRoot();
        comboBox.IsDropDownOpen = true;
        comboBox.SelectedObject.ShouldBe(second);
        comboBox.SelectedIndex = 0;
        comboBox.Text.ShouldBe("first");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BoundSelectedObject_FollowsAnAddedRowBothWays(bool isComboBox)
    {
        ViewModel viewModel = new ViewModel();
        ListBoxItem first = Row("first");
        ListBoxItem second = Row("second");
        FrameworkElement control = isComboBox ? new ComboBox() : new ListBox();
        ListBox listBox = control as ListBox ?? ((ComboBox)control).ListBox;
        listBox.Items.Add(first);
        listBox.Items.Add(second);
        control.SetBinding(nameof(ListBox.SelectedObject), nameof(ViewModel.Selected));
        control.BindingContext = viewModel;
        control.AddToRoot();

        listBox.SelectedIndex = 1;
        viewModel.Selected.ShouldBe(second);

        viewModel.Selected = first;
        listBox.SelectedIndex.ShouldBe(0);
        first.IsSelected.ShouldBeTrue();
    }
}
