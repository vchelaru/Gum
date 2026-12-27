using Gum.Forms.Controls;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using Shouldly;
using Xunit;
using Cursor = Gum.Input.Cursor;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A finger that drags and lifts over a list or menu item picks nothing, while a tap does (#9980). The
/// mouse picks on the press, so moving before the release changes nothing.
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
