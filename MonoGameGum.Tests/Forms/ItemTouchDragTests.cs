using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using Shouldly;
using Xunit;
using Cursor = Gum.Input.Cursor;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A finger that drags and lifts over a control that acts on the release does nothing, while a tap does
/// (#9980, #9995). The mouse picks list and menu items on the press, so moving before the release changes nothing.
/// </summary>
public class ItemTouchDragTests : BaseTestClass
{
    // Past Cursor.TouchDragThreshold and Cursor.MouseDragThreshold.
    private const int DragDistance = 40;

    private readonly Cursor _cursor = new Cursor(null);
    private readonly ICursor? _originalCursor = FrameworkElement.MainCursor;
    private double _time;

    public ItemTouchDragTests()
    {
        FrameworkElement.MainCursor = _cursor;
    }

    public override void Dispose()
    {
        FrameworkElement.MainCursor = _originalCursor!;
        base.Dispose();
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(DragDistance, -1)]
    public void ListBoxItem_Touch_ShouldSelectOnlyWhenNotDragged(int distance, int expectedIndex)
    {
        ListBox listBox = CreateListBox();

        TouchAndMove(listBox.Visual, listBox.ListBoxItems[0], distance);

        listBox.SelectedIndex.ShouldBe(expectedIndex);
    }

    [Fact]
    public void ListBoxItem_MousePressThatMoves_ShouldSelectOnThePress()
    {
        ListBox listBox = CreateListBox();
        int selectionChanges = 0;
        listBox.SelectionChanged += (_, _) => selectionChanges++;

        MousePress(listBox.Visual, listBox.ListBoxItems[0]);
        listBox.SelectedIndex.ShouldBe(0);
        MouseMoveAndRelease(listBox.Visual, listBox.ListBoxItems[0]);

        listBox.SelectedIndex.ShouldBe(0);
        selectionChanges.ShouldBe(1);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(DragDistance, 0)]
    public void MenuItem_Touch_ShouldClickOnlyWhenNotDragged(int distance, int expectedClicks)
    {
        MenuItem item = CreateMenuItem();
        int clicks = 0;
        item.Clicked += (_, _) => clicks++;

        TouchAndMove(item.Visual, item, distance);

        clicks.ShouldBe(expectedClicks);
        item.IsSelected.ShouldBe(expectedClicks == 1);
    }

    [Fact]
    public void MenuItem_MousePressThatMoves_ShouldClickOnThePress()
    {
        MenuItem item = CreateMenuItem();
        int clicks = 0;
        item.Clicked += (_, _) => clicks++;

        MousePress(item.Visual, item);
        clicks.ShouldBe(1);
        MouseMoveAndRelease(item.Visual, item);

        clicks.ShouldBe(1);
        item.IsSelected.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    // Inside Cursor.TouchDragThreshold.
    [InlineData(-10)]
    public void ComboBoxRow_Tap_ShouldSelectAndClose(int distance)
    {
        ComboBox comboBox = CreateOpenComboBox();
        ListBoxItem row = comboBox.ListBox.ListBoxItems[2];

        TouchAndMoveVertically(PopupRoot, row, distance);

        comboBox.SelectedIndex.ShouldBe(2);
        comboBox.IsDropDownOpen.ShouldBeFalse();
    }

    [Fact]
    public void ComboBoxRow_TouchDrag_ShouldScrollAndStayOpen_UntilARowIsTapped()
    {
        ComboBox comboBox = CreateOpenComboBox();
        ListBoxItem row = comboBox.ListBox.ListBoxItems[2];

        TouchAndMoveVertically(PopupRoot, row, -DragDistance);

        comboBox.ListBox.VerticalScrollBarValue.ShouldBeGreaterThan(0);
        comboBox.IsDropDownOpen.ShouldBeTrue();
        comboBox.SelectedIndex.ShouldBe(-1);

        TouchAndMoveVertically(PopupRoot, comboBox.ListBox.ListBoxItems[4], 0);

        comboBox.SelectedIndex.ShouldBe(4);
        comboBox.IsDropDownOpen.ShouldBeFalse();
    }

    [Fact]
    public void ComboBoxRow_TouchDragOffTheList_ShouldStayOpen_UntilATapOutside()
    {
        ComboBox comboBox = CreateOpenComboBox();
        (int x, int y) = GetStart(comboBox.ListBox.ListBoxItems[2]);
        int outsideX = (int)comboBox.ListBox.Visual.AbsoluteRight + DragDistance;

        Frame(PopupRoot, x, y, isTouch: true, isDown: true);
        Frame(PopupRoot, outsideX, y, isTouch: true, isDown: true);
        Frame(PopupRoot, outsideX, y, isTouch: true, isDown: false);

        _cursor.PrimaryClick.ShouldBeTrue();
        comboBox.IsDropDownOpen.ShouldBeTrue();
        comboBox.SelectedIndex.ShouldBe(-1);

        Frame(PopupRoot, outsideX, y, isTouch: true, isDown: true);

        comboBox.IsDropDownOpen.ShouldBeFalse();
    }

    [Fact]
    public void ComboBoxRow_MousePressThatMoves_ShouldSelectOnThePressAndCloseOnTheRelease()
    {
        ComboBox comboBox = CreateOpenComboBox();
        ListBoxItem row = comboBox.ListBox.ListBoxItems[2];

        MousePress(PopupRoot, row);
        comboBox.SelectedIndex.ShouldBe(2);
        comboBox.IsDropDownOpen.ShouldBeTrue();
        MouseMoveAndRelease(PopupRoot, row);

        comboBox.SelectedIndex.ShouldBe(2);
        comboBox.IsDropDownOpen.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(DragDistance, false)]
    public void ExpanderHeader_Touch_ShouldToggleOnlyWhenNotDragged(int distance, bool expected)
    {
        Expander expander = CreateExpander();

        (int x, int y) = GetStart(expander);
        Frame(expander.Visual, x, y, isTouch: true, isDown: true);
        Frame(expander.Visual, x + distance, y, isTouch: true, isDown: true);
        Frame(expander.Visual, x + distance, y, isTouch: true, isDown: false);

        _cursor.PrimaryClick.ShouldBeTrue();
        expander.IsExpanded.ShouldBe(expected);
    }

    [Fact]
    public void ExpanderHeader_MousePressThatMoves_ShouldToggleOnTheRelease()
    {
        Expander expander = CreateExpander();

        (int x, int y) = GetStart(expander);
        Frame(expander.Visual, x, y, isTouch: false, isDown: false);
        Frame(expander.Visual, x, y, isTouch: false, isDown: true);
        Frame(expander.Visual, x + DragDistance, y, isTouch: false, isDown: true);
        expander.IsExpanded.ShouldBeFalse();
        Frame(expander.Visual, x + DragDistance, y, isTouch: false, isDown: false);

        expander.IsExpanded.ShouldBeTrue();
    }

    private static Expander CreateExpander()
    {
        ContainerRuntime visual = new ContainerRuntime { Width = 200, Height = 40 };
        visual.AddChild(new ContainerRuntime { Name = "HeaderContainer", Width = 200, Height = 40 });
        Expander expander = new Expander(visual);
        expander.AddToRoot();
        return expander;
    }

    private static InteractiveGue PopupRoot => Gum.GumService.Default.PopupRoot;

    private static ComboBox CreateOpenComboBox()
    {
        ComboBox comboBox = new ComboBox();
        comboBox.Width = 200;
        comboBox.AddToRoot();
        for (int i = 0; i < 40; i++)
        {
            comboBox.Items.Add("Item " + i);
        }
        comboBox.IsDropDownOpen = true;
        return comboBox;
    }

    private static ListBox CreateListBox()
    {
        ListBox listBox = new ListBox();
        listBox.Width = 200;
        listBox.Height = 200;
        listBox.AddToRoot();
        listBox.Items!.Add("One");
        return listBox;
    }

    private static MenuItem CreateMenuItem()
    {
        MenuItem item = new MenuItem();
        item.Visual.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        item.Width = 200;
        item.AddToRoot();
        return item;
    }

    private void TouchAndMove(InteractiveGue root, FrameworkElement item, int distance)
    {
        (int x, int y) = GetStart(item);
        Frame(root, x, y, isTouch: true, isDown: true);
        Frame(root, x + distance, y, isTouch: true, isDown: true);
        // The finger lifts over the same item.
        _cursor.VisualOver.ShouldBe(item.Visual);
        Frame(root, x + distance, y, isTouch: true, isDown: false);
        _cursor.PrimaryClick.ShouldBeTrue();
    }

    private void TouchAndMoveVertically(InteractiveGue root, FrameworkElement item, int distance)
    {
        (int x, int y) = GetStart(item);
        Frame(root, x, y, isTouch: true, isDown: true);
        Frame(root, x, y + distance, isTouch: true, isDown: true);
        Frame(root, x, y + distance, isTouch: true, isDown: false);
        _cursor.PrimaryClick.ShouldBeTrue();
        // The list moved with the finger, so it lifts over the same item.
        _cursor.VisualOver.ShouldBe(item.Visual);
    }

    private void MousePress(InteractiveGue root, FrameworkElement item)
    {
        (int x, int y) = GetStart(item);
        Frame(root, x, y, isTouch: false, isDown: false);
        Frame(root, x, y, isTouch: false, isDown: true);
    }

    private void MouseMoveAndRelease(InteractiveGue root, FrameworkElement item)
    {
        (int x, int y) = GetStart(item);
        Frame(root, x + DragDistance, y, isTouch: false, isDown: true);
        Frame(root, x + DragDistance, y, isTouch: false, isDown: false);
        _cursor.PrimaryClick.ShouldBeTrue();
        _cursor.VisualOver.ShouldBe(item.Visual);
    }

    private static (int X, int Y) GetStart(FrameworkElement item) =>
        ((int)item.Visual.AbsoluteLeft + 20, (int)(item.Visual.AbsoluteTop + item.Visual.AbsoluteHeight / 2));

    private void Frame(InteractiveGue root, int x, int y, bool isTouch, bool isDown)
    {
        _time += 1 / 60.0;
        if (isTouch)
        {
            TouchCollection touches = isDown
                ? new TouchCollection(new[] { new TouchLocation(1, TouchLocationState.Pressed, new Vector2(x, y)) })
                : new TouchCollection();
            _cursor.Activity(_time, null, touches, isMobile: true);
        }
        else
        {
            MouseState mouse = new MouseState(x, y, 0, isDown ? ButtonState.Pressed : ButtonState.Released,
                ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
            _cursor.Activity(_time, mouse, new TouchCollection());
        }
        GueInteractiveExtensionMethods.DoUiActivityRecursively(root, _cursor, null!, _time);
    }
}
