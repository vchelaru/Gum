using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Input;
using Gum.Wireframe;
using Moq;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// ListBox.SnapScrollToItems keeps the top of the view on the top edge of a row for every way of
/// scrolling (#8749).
/// </summary>
public class ListBoxSnapScrollToItemsTests : BaseTestClass
{
    private readonly Mock<ICursor> _cursor = new();

    public ListBoxSnapScrollToItemsTests()
    {
        _cursor.SetupProperty(c => c.VisualOver);
        _cursor.SetupProperty(c => c.WindowPushed);
        _cursor.Setup(c => c.LastInputDevice).Returns(InputDevice.Mouse);
        MoveCursor(-1000, -1000);
        FormsUtilities.SetCursor(_cursor.Object);
    }

    private void MoveCursor(float x, float y)
    {
        _cursor.Setup(c => c.X).Returns((int)x);
        _cursor.Setup(c => c.Y).Returns((int)y);
        _cursor.Setup(c => c.XRespectingGumZoomAndBounds()).Returns(x);
        _cursor.Setup(c => c.YRespectingGumZoomAndBounds()).Returns(y);
    }

    private static void Frame() => Gum.GumService.Default.Update(new Microsoft.Xna.Framework.GameTime());

    // Rows alternate between the two heights so the snap points are uneven.
    private static ListBox CreateListBox(float viewHeight, int rows, float evenRowHeight, float oddRowHeight, bool snap = true)
    {
        ListBox listBox = new();
        listBox.Visual.Height = viewHeight;
        listBox.Visual.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        listBox.AddToRoot();
        for (int i = 0; i < rows; i++)
        {
            listBox.Items!.Add("Item " + i);
            GraphicalUiElement row = listBox.ListBoxItems[i].Visual;
            row.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
            row.Height = i % 2 == 0 ? evenRowHeight : oddRowHeight;
        }
        listBox.SnapScrollToItems = snap;
        listBox.Visual.UpdateLayout();
        return listBox;
    }

    private static float RowTopInView(ListBox listBox, int index) =>
        listBox.ListBoxItems[index].Visual.AbsoluteTop - listBox.ClipContainer.AbsoluteTop;

    [Fact]
    public void ScrollBarSmallChange_ShouldMoveOneRow_InEachDirection()
    {
        ListBox listBox = CreateListBox(viewHeight: 200, rows: 20, evenRowHeight: 30, oddRowHeight: 50);
        ScrollBar scrollBar = listBox.VerticalScrollBar!;

        // What the down arrow button does.
        scrollBar.Value += scrollBar.SmallChange;
        RowTopInView(listBox, 1).ShouldBe(0, tolerance: 0.01);

        scrollBar.Value += scrollBar.SmallChange;
        RowTopInView(listBox, 2).ShouldBe(0, tolerance: 0.01);

        // What the up arrow button does.
        scrollBar.Value -= scrollBar.SmallChange;
        RowTopInView(listBox, 1).ShouldBe(0, tolerance: 0.01);
    }

    [Fact]
    public void ScrollBarSmallChange_ShouldMoveBySmallChange_WhenSnapIsOff()
    {
        ListBox listBox = CreateListBox(viewHeight: 200, rows: 20, evenRowHeight: 30, oddRowHeight: 50, snap: false);
        ScrollBar scrollBar = listBox.VerticalScrollBar!;
        scrollBar.SmallChange = 10;

        scrollBar.Value += scrollBar.SmallChange;

        scrollBar.Value.ShouldBe(10);
        RowTopInView(listBox, 0).ShouldBe(-10, tolerance: 0.01);
    }

    [Fact]
    public void MouseWheel_ShouldLandOnRowTop()
    {
        ListBox listBox = CreateListBox(viewHeight: 200, rows: 20, evenRowHeight: 30, oddRowHeight: 50);
        listBox.MouseWheelScrollSpeed = 20;
        MoveCursor(listBox.Visual.AbsoluteLeft + 5, listBox.Visual.AbsoluteTop + 100);

        _cursor.Setup(c => c.ScrollWheelChange).Returns(-1);
        _cursor.Setup(c => c.ZVelocity).Returns(-1);
        Frame();

        RowTopInView(listBox, 1).ShouldBe(0, tolerance: 0.01);
    }

    [Fact]
    public void Maximum_ShouldShowLastPageWithRowAtTop()
    {
        // Rows 0-9 alternate 30/50, so 400 tall. The plain maximum is 400 - 200 = 200, which is inside
        // row 5 (190-240); the snapped maximum is the next row top, 240.
        ListBox listBox = CreateListBox(viewHeight: 200, rows: 10, evenRowHeight: 30, oddRowHeight: 50);

        listBox.VerticalScrollBarMaximum.ShouldBe(240, tolerance: 0.01);

        listBox.ScrollToBottom();

        RowTopInView(listBox, 6).ShouldBe(0, tolerance: 0.01);
    }

    [Fact]
    public void SelectingRowBelowView_ShouldShowWholeRowWithRowAtTop()
    {
        ListBox listBox = CreateListBox(viewHeight: 200, rows: 20, evenRowHeight: 30, oddRowHeight: 50);

        listBox.SelectedIndex = 5;

        float rowTop = RowTopInView(listBox, 5);
        rowTop.ShouldBeGreaterThanOrEqualTo(0);
        (rowTop + 50).ShouldBeLessThanOrEqualTo(200);
        listBox.ClipContainer.AbsoluteTop.ShouldBe(
            listBox.ListBoxItems[2].Visual.AbsoluteTop, tolerance: 0.01);
    }

    [Fact]
    public void ScrollIntoViewBottom_ShouldKeepWholeRowVisible_WhenScrollingUp()
    {
        ListBox listBox = CreateListBox(viewHeight: 200, rows: 20, evenRowHeight: 30, oddRowHeight: 50);
        listBox.ScrollToBottom();

        listBox.ScrollIndexIntoView(5, ScrollIntoViewStyle.Bottom);

        // Row 5 spans 190-240, so its bottom at the view bottom puts the view top at 40, inside row 1.
        // Rounding up to row 2 (80) keeps row 5 whole; rounding down would cut its bottom off.
        RowTopInView(listBox, 2).ShouldBe(0, tolerance: 0.01);
    }

    [Fact]
    public void GamepadStick_ShouldAccumulateSmallStepsIntoRowSteps()
    {
        ListBox listBox = CreateListBox(viewHeight: 200, rows: 20, evenRowHeight: 40, oddRowHeight: 40);
        listBox.GamepadStickScrollSpeed = 100;

        // Each step asks for 8 pixels; snapping must neither drop them nor turn each into a whole row.
        // 8 and 16 are nearest row 0, 24 is nearest row 1 (40).
        for (int i = 1; i <= 2; i++)
        {
            listBox.VerticalScrollBarValue.ShouldBe(0);
            ApplyStick(listBox, downSeconds: 0.08);
        }
        ApplyStick(listBox, downSeconds: 0.08);

        listBox.VerticalScrollBarValue.ShouldBe(40, tolerance: 0.01);
    }

    private double _stickTime;

    private void ApplyStick(ListBox listBox, double downSeconds)
    {
        Mock<IAnalogStick> stick = new();
        stick.Setup(s => s.Y).Returns(-1);
        InteractiveGue.CurrentGameTime = _stickTime;
        listBox.ApplyGamepadStickScroll(stick.Object);
        _stickTime += downSeconds;
        InteractiveGue.CurrentGameTime = _stickTime;
        listBox.ApplyGamepadStickScroll(stick.Object);
    }

    [Fact]
    public void GamepadStick_ShouldRaiseVerticalScrollBarValueChanged_WhenSnapIsOff()
    {
        ListBox listBox = CreateListBox(viewHeight: 200, rows: 20, evenRowHeight: 40, oddRowHeight: 40, snap: false);
        System.Collections.Generic.List<string?> names = new();
        listBox.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        Mock<IAnalogStick> stick = new();
        stick.Setup(s => s.Y).Returns(-1);

        InteractiveGue.CurrentGameTime = 0;
        listBox.ApplyGamepadStickScroll(stick.Object);
        InteractiveGue.CurrentGameTime = 0.1;
        listBox.ApplyGamepadStickScroll(stick.Object);

        // Default GamepadStickScrollSpeed is 600, so 0.1 seconds moves 60.
        listBox.VerticalScrollBarValue.ShouldBe(60, tolerance: 0.0001);
        names.ShouldContain(nameof(ListBox.VerticalScrollBarValue));
    }

    // One frame of a touch drag over the list box, moving by yChange.
    private static void TouchDrag(ListBox listBox, int yChange)
    {
        Mock<ICursor> cursor = new();
        cursor.SetupProperty(x => x.VisualOver);
        cursor.SetupProperty(x => x.WindowPushed);
        cursor.Setup(x => x.LastInputDevice).Returns(InputDevice.TouchScreen);
        cursor.Setup(x => x.PrimaryDown).Returns(true);
        cursor.Setup(x => x.PrimaryPush).Returns(false);
        cursor.Setup(x => x.X).Returns((int)listBox.Visual.AbsoluteLeft + 20);
        cursor.Setup(x => x.Y).Returns((int)listBox.Visual.AbsoluteTop + 100);
        cursor.Setup(x => x.XChange).Returns(0);
        cursor.Setup(x => x.YChange).Returns(yChange);
        FrameworkElement.MainCursor = cursor.Object;
        GueInteractiveExtensionMethods.DoUiActivityRecursively(listBox.Visual, cursor.Object,
            new Mock<IInputReceiverKeyboardMonoGame>().Object, 0);
    }

    [Fact]
    public void TouchDrag_ShouldMoveExactly_WhenSnapIsOff()
    {
        ListBox listBox = CreateListBox(viewHeight: 200, rows: 20, evenRowHeight: 40, oddRowHeight: 40, snap: false);

        TouchDrag(listBox, -7);
        TouchDrag(listBox, -7);

        listBox.VerticalScrollBarValue.ShouldBe(14, tolerance: 0.0001);
    }

    [Fact]
    public void TouchDrag_ShouldAccumulateAndRoundToNearestRow_WhenSnapIsOn()
    {
        ListBox listBox = CreateListBox(viewHeight: 200, rows: 20, evenRowHeight: 40, oddRowHeight: 40);

        TouchDrag(listBox, -8);
        listBox.VerticalScrollBarValue.ShouldBe(0);
        TouchDrag(listBox, -8);
        listBox.VerticalScrollBarValue.ShouldBe(0);
        TouchDrag(listBox, -8);
        listBox.VerticalScrollBarValue.ShouldBe(40, tolerance: 0.01);
        // Dragging back up past halfway returns to row 0.
        TouchDrag(listBox, 10);
        listBox.VerticalScrollBarValue.ShouldBe(0, tolerance: 0.01);
    }

    [Fact]
    public void ThumbDrag_ShouldSnapToNearestRow_WithoutJumpingAhead()
    {
        ListBox listBox = CreateListBox(viewHeight: 200, rows: 20, evenRowHeight: 40, oddRowHeight: 40);
        ScrollBar scrollBar = listBox.VerticalScrollBar!;
        InteractiveGue thumb = (InteractiveGue)scrollBar.Visual.GetGraphicalUiElementByName("ThumbInstance")!;
        _cursor.Object.WindowPushed = thumb;

        // A drag computes an absolute value from the cursor; 5 is nearest the top of row 0.
        scrollBar.Value = 5;

        scrollBar.Value.ShouldBe(0);
        RowTopInView(listBox, 0).ShouldBe(0, tolerance: 0.01);
    }
}
