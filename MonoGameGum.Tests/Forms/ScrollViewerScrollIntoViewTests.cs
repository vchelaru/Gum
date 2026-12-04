using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Issue #8871: ScrollViewer.ScrollIntoView scrolls a child into view without changing focus.
/// </summary>
public class ScrollViewerScrollIntoViewTests : BaseTestClass
{
    private static (ScrollViewer viewer, List<Button> buttons) CreateLaidOutViewer(int count = 20)
    {
        ScrollViewer viewer = new();
        viewer.AddToRoot();
        viewer.Visual.Width = 200;
        viewer.Visual.Height = 110;
        List<Button> buttons = new();
        for (int i = 0; i < count; i++)
        {
            Button button = new();
            viewer.AddChild(button);
            buttons.Add(button);
        }
        viewer.Visual.UpdateLayout();
        if (count > 0)
        {
            viewer.VerticalScrollBarMaximum.ShouldBeGreaterThan(0, "the test needs scrollable content");
        }
        return (viewer, buttons);
    }

    private static float Top(GraphicalUiElement element) => element.AbsoluteTop;
    private static float Bottom(GraphicalUiElement element) => element.AbsoluteBottom;
    private static float Center(GraphicalUiElement element) => element.AbsoluteTop + element.AbsoluteHeight / 2;

    [Fact]
    public void ScrollIntoView_BringIntoView_ShouldAlignBottomOfChildBelowView()
    {
        (ScrollViewer viewer, List<Button> buttons) = CreateLaidOutViewer();

        viewer.ScrollIntoView(buttons[15]);

        Bottom(buttons[15].Visual).ShouldBe(Bottom(viewer.ClipContainer), tolerance: 1);
    }

    [Fact]
    public void ScrollIntoView_BringIntoView_ShouldNotScroll_WhenChildAlreadyInView()
    {
        (ScrollViewer viewer, List<Button> buttons) = CreateLaidOutViewer();

        viewer.ScrollIntoView(buttons[0]);

        viewer.VerticalScrollBarValue.ShouldBe(0);
    }

    [Fact]
    public void ScrollIntoView_Top_ShouldAlignChildWithTopOfView()
    {
        (ScrollViewer viewer, List<Button> buttons) = CreateLaidOutViewer();

        viewer.ScrollIntoView(buttons[10].Visual, ScrollIntoViewStyle.Top);

        Top(buttons[10].Visual).ShouldBe(Top(viewer.ClipContainer), tolerance: 1);
    }

    [Fact]
    public void ScrollIntoView_Center_ShouldCenterNestedChildInView()
    {
        (ScrollViewer viewer, List<Button> buttons) = CreateLaidOutViewer(count: 0);
        StackPanel nested = new();
        viewer.AddChild(nested);
        for (int i = 0; i < 20; i++)
        {
            Button button = new();
            nested.AddChild(button);
            buttons.Add(button);
        }
        viewer.Visual.UpdateLayout();

        viewer.ScrollIntoView(buttons[10], ScrollIntoViewStyle.Center);

        Center(buttons[10].Visual).ShouldBe(Center(viewer.ClipContainer), tolerance: 1);
    }

    [Fact]
    public void ScrollIntoView_Bottom_ShouldAlignChildWithBottomOfView()
    {
        (ScrollViewer viewer, List<Button> buttons) = CreateLaidOutViewer();
        viewer.ScrollIntoView(buttons[19], ScrollIntoViewStyle.Top);

        viewer.ScrollIntoView(buttons[10], ScrollIntoViewStyle.Bottom);

        Bottom(buttons[10].Visual).ShouldBe(Bottom(viewer.ClipContainer), tolerance: 1);
    }

    [Fact]
    public void ScrollIntoView_RightAfterAddingChildrenWithoutExplicitLayout_ShouldCenterChild()
    {
        ScrollViewer viewer = new();
        viewer.AddToRoot();
        viewer.Height = 200;
        Button middle = null!;
        for (int i = 0; i < 20; i++)
        {
            Button button = new();
            viewer.AddChild(button);
            if (i == 10)
            {
                middle = button;
            }
        }

        viewer.ScrollIntoView(middle, ScrollIntoViewStyle.Center);

        Center(middle.Visual).ShouldBe(Center(viewer.ClipContainer), tolerance: 1);
    }

    [Fact]
    public void ScrollIntoView_ShouldNotChangeFocus()
    {
        TextBox textBox = new();
        textBox.AddToRoot();
        (ScrollViewer viewer, List<Button> buttons) = CreateLaidOutViewer();
        textBox.IsFocused = true;

        viewer.ScrollIntoView(buttons[15]);

        textBox.IsFocused.ShouldBeTrue();
        buttons[15].IsFocused.ShouldBeFalse();
        viewer.VerticalScrollBarValue.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void ScrollIntoView_ShouldNotScroll_WhenElementIsNotInsideViewer()
    {
        (ScrollViewer viewer, _) = CreateLaidOutViewer();
        Button outside = new();
        outside.AddToRoot();
        outside.Y = 1000;

        viewer.ScrollIntoView(outside, ScrollIntoViewStyle.Top);

        viewer.VerticalScrollBarValue.ShouldBe(0);
    }

    [Fact]
    public void ScrollIntoView_WhileHidden_ShouldApplyLatestRequestWhenShown()
    {
        ContainerRuntime parent = new();
        parent.AddToRoot();
        parent.Visible = false;
        ScrollViewer viewer = new();
        parent.Children.Add(viewer.Visual);
        viewer.Visual.Width = 200;
        viewer.Visual.Height = 110;
        List<Button> buttons = new();
        for (int i = 0; i < 20; i++)
        {
            Button button = new();
            viewer.AddChild(button);
            buttons.Add(button);
        }

        viewer.ScrollIntoView(buttons[19]);
        viewer.ScrollIntoView(buttons[10], ScrollIntoViewStyle.Top);
        viewer.VerticalScrollBarValue.ShouldBe(0, "a hidden viewer has no layout to scroll against");
        parent.Visible = true;
        parent.UpdateLayout();

        Top(buttons[10].Visual).ShouldBe(Top(viewer.ClipContainer), tolerance: 1);
    }

    #region ListBox overload resolution

    private static (ListBox listBox, List<ListBoxItem> rows) CreateListBoxOfListBoxItems()
    {
        ListBox listBox = new();
        listBox.AddToRoot();
        listBox.Visual.Height = 120;
        List<ListBoxItem> rows = new();
        for (int i = 0; i < 30; i++)
        {
            ListBoxItem row = new();
            row.UpdateToObject("Row " + i);
            listBox.Items!.Add(row);
            rows.Add(row);
        }
        listBox.Visual.UpdateLayout();
        return (listBox, rows);
    }

    [Fact]
    public void ListBoxScrollIntoView_ListBoxItemInItems_ShouldAlignRowWithTop()
    {
        (ListBox listBox, List<ListBoxItem> rows) = CreateListBoxOfListBoxItems();

        listBox.ScrollIntoView(rows[20], ScrollIntoViewStyle.Top);

        Top(rows[20].Visual).ShouldBe(Top(listBox.ClipContainer), tolerance: 1);
    }

    [Fact]
    public void ListBoxScrollIntoView_VisualInsideRowButNotInItems_ShouldLookUpItemsAndNotScroll()
    {
        // A visual nested in a row is inside the viewer but is not in Items. ListBox's object overload
        // looks the argument up in Items and finds nothing; the base overload scrolls to it.
        (ListBox listBox, List<ListBoxItem> rows) = CreateListBoxOfListBoxItems();
        ContainerRuntime nested = new();
        rows[20].Visual.Children.Add(nested);
        listBox.Visual.UpdateLayout();

        listBox.ScrollIntoView(nested, ScrollIntoViewStyle.Top);
        listBox.VerticalScrollBarValue.ShouldBe(0);

        ScrollViewer asViewer = listBox;
        asViewer.ScrollIntoView(nested, ScrollIntoViewStyle.Top);
        listBox.VerticalScrollBarValue.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void ListBoxScrollIntoView_CalledThroughScrollViewerReference_ShouldAlignRowWithTop()
    {
        (ListBox listBox, List<ListBoxItem> rows) = CreateListBoxOfListBoxItems();
        ScrollViewer asViewer = listBox;

        asViewer.ScrollIntoView(rows[20], ScrollIntoViewStyle.Top);

        Top(rows[20].Visual).ShouldBe(Top(listBox.ClipContainer), tolerance: 1);
    }

    #endregion

    #region BringIntoView matches the shipped ListBox behavior

    private static ListBox CreateHorizontallyScrolledListBox()
    {
        ListBox listBox = new(new Gum.Forms.DefaultVisuals.V3.ScrollViewerVisual(tryCreateFormsObject: false));
        listBox.AddToRoot();
        listBox.Visual.Width = 200;
        listBox.Visual.Height = 120;
        listBox.HorizontalScrollBarVisibility = ScrollBarVisibility.Visible;
        listBox.HorizontalSizeMode = SizeMode.Fixed;
        listBox.InnerPanel.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        listBox.InnerPanel.Width = 0;
        for (int i = 0; i < 30; i++)
        {
            listBox.Items!.Add("Row " + i);
        }
        foreach (ListBoxItem row in listBox.ListBoxItems)
        {
            row.Visual.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
            row.Visual.Width = 600;
        }
        listBox.Visual.UpdateLayout();
        listBox.HorizontalScrollBarMaximum.ShouldBeGreaterThan(0, "the test needs horizontal scroll range");
        listBox.HorizontalScrollBarValue = 100;
        return listBox;
    }

    [Fact]
    public void ListBoxScrollIndexIntoView_ShouldKeepHorizontalScroll()
    {
        ListBox listBox = CreateHorizontallyScrolledListBox();

        listBox.ScrollIndexIntoView(25);

        listBox.VerticalScrollBarValue.ShouldBeGreaterThan(0);
        listBox.HorizontalScrollBarValue.ShouldBe(100);
    }

    [Fact]
    public void ListBoxSelectedIndex_ShouldKeepHorizontalScroll()
    {
        ListBox listBox = CreateHorizontallyScrolledListBox();

        listBox.SelectedIndex = 25;

        listBox.HorizontalScrollBarValue.ShouldBe(100);
    }

    [Fact]
    public void ListBoxScrollIndexIntoView_RowTallerThanViewBelowIt_ShouldAlignRowBottom()
    {
        (ListBox listBox, List<ListBoxItem> rows) = CreateListBoxOfListBoxItems();
        GraphicalUiElement tall = rows[10].Visual;
        tall.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        tall.Height = 300;
        listBox.Visual.UpdateLayout();

        listBox.ScrollIndexIntoView(10);

        Bottom(tall).ShouldBe(Bottom(listBox.ClipContainer), tolerance: 1);
    }

    [Fact]
    public void ScrollIntoView_ChildTallerThanViewBelowIt_ShouldAlignChildBottom()
    {
        (ScrollViewer viewer, List<Button> buttons) = CreateLaidOutViewer();
        buttons[10].Visual.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        buttons[10].Visual.Height = 300;
        viewer.Visual.UpdateLayout();

        viewer.ScrollIntoView(buttons[10]);

        Bottom(buttons[10].Visual).ShouldBe(Bottom(viewer.ClipContainer), tolerance: 1);
    }

    #endregion
}
