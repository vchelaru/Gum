using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.Forms.Controls.Games;
using Gum.GueDeriving;
using Gum.Input;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using Moq;
using Shouldly;
using System;
using System.Collections.Generic;
using Xunit;
using Cursor = Gum.Input.Cursor;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A finger that drags and lifts over a control that acts on the release does nothing, while a tap does
/// (#9980, #9995), and scrolling a ScrollViewer clicks nothing under the finger (#10001). The mouse picks list and menu items on the press, so moving before the release changes nothing.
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
    [InlineData(nameof(Button))]
    [InlineData(nameof(CheckBox))]
    [InlineData(nameof(RadioButton))]
    [InlineData(nameof(ToggleButton))]
    [InlineData(nameof(DialogBox))]
    [InlineData(nameof(Expander))]
    public void ControlInScrollViewer_ShouldActOnATap_ButNotOnAScroll(string kind)
    {
        int actions = 0;
        FrameworkElement control = CreateReleaseControl(kind, () => actions++);
        ScrollViewer viewer = CreateScrollViewer(control, canScroll: true);

        TouchAndMoveVertically(viewer.Visual, control, -DragDistance);

        viewer.VerticalScrollBarValue.ShouldBeGreaterThan(0);
        actions.ShouldBe(0);

        TouchAndMoveVertically(viewer.Visual, control, 0);

        actions.ShouldBe(1);
    }

    [Theory]
    [InlineData(nameof(Button))]
    [InlineData(nameof(CheckBox))]
    [InlineData(nameof(RadioButton))]
    [InlineData(nameof(ToggleButton))]
    [InlineData(nameof(DialogBox))]
    [InlineData(nameof(Expander))]
    public void ControlWhoseScrollViewerFits_ShouldActWhenTheFingerSlidesWithinIt(string kind)
    {
        int actions = 0;
        FrameworkElement control = CreateReleaseControl(kind, () => actions++);
        ScrollViewer viewer = CreateScrollViewer(control, canScroll: false);

        TouchAndMove(viewer.Visual, control, DragDistance);

        actions.ShouldBe(1);
    }

    [Theory]
    [InlineData(nameof(Button))]
    [InlineData(nameof(CheckBox))]
    [InlineData(nameof(RadioButton))]
    [InlineData(nameof(ToggleButton))]
    [InlineData(nameof(DialogBox))]
    [InlineData(nameof(Expander))]
    public void ControlInScrollViewer_MousePressThatMoves_ShouldActOnTheRelease(string kind)
    {
        int actions = 0;
        FrameworkElement control = CreateReleaseControl(kind, () => actions++);
        ScrollViewer viewer = CreateScrollViewer(control, canScroll: true);

        MousePress(viewer.Visual, control);
        actions.ShouldBe(0);
        MouseMoveAndRelease(viewer.Visual, control);

        actions.ShouldBe(1);
    }

    [Fact]
    public void ButtonInScrollViewer_ShouldNotClick_WhenOnlySidewaysScrollingIsPossible()
    {
        int clicks = 0;
        Button button = new Button();
        button.Click += (_, _) => clicks++;
        ScrollViewer viewer = CreateScrollViewer(button, canScroll: false);
        viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Visible;
        viewer.HorizontalSizeMode = SizeMode.Fixed;
        viewer.InnerPanel.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        viewer.InnerPanel.Width = 0;
        viewer.AddChild(new ContainerRuntime { Width = 1000, Height = 10 });
        viewer.Visual.UpdateLayout();
        viewer.VerticalScrollBarMaximum.ShouldBe(0);
        viewer.HorizontalScrollBarMaximum.ShouldBeGreaterThan(0);

        TouchAndMoveSideways(viewer.Visual, button, -DragDistance);

        clicks.ShouldBe(0);
    }

    [Theory]
    [InlineData(nameof(ScrollViewer))]
    [InlineData(nameof(TabControl))]
    [InlineData(nameof(ListBox))]
    public void DragInAViewerWhoseContentFits_ShouldScrollTheOuterViewer_AndNotAct(string kind)
    {
        int actions = 0;
        ScrollViewer inner;
        FrameworkElement pressed;
        if (kind == nameof(TabControl))
        {
            TabControl tabs = CreateTabControl();
            tabs.SelectionChanged += (_, _) => actions++;
            inner = tabs;
            pressed = tabs.TabItems[1];
        }
        else if (kind == nameof(ListBox))
        {
            ListBox listBox = CreateListBox();
            listBox.SelectionChanged += (_, _) => actions++;
            inner = listBox;
            pressed = listBox.ListBoxItems[0];
        }
        else
        {
            Button button = new Button();
            button.Click += (_, _) => actions++;
            inner = new ScrollViewer { Width = 250, Height = 150 };
            inner.AddChild(button);
            pressed = button;
        }
        ScrollViewer outer = CreateScrollViewer(inner, canScroll: true);
        inner.VerticalScrollBarMaximum.ShouldBe(0);

        (int x, int y) = TouchAndDragUp(outer.Visual, pressed);
        outer.VerticalScrollBarValue.ShouldBe(DragDistance);
        ShouldBeOver(pressed);
        Frame(outer.Visual, x, y - DragDistance, isTouch: true, isDown: false);

        actions.ShouldBe(0);
    }

    [Fact]
    public void ReorderingListBoxWhoseContentFits_ShouldSwapItems_AndNotScrollTheOuterViewer()
    {
        ListBox listBox = CreateListBox();
        listBox.Items!.Add("Two");
        listBox.DragDropReorderMode = DragDropReorderMode.Immediate;
        ScrollViewer outer = CreateScrollViewer(listBox, canScroll: true);
        listBox.VerticalScrollBarMaximum.ShouldBe(0);

        // Far enough to be over the first item, and still inside the ListBox.
        TouchAndDragUp(outer.Visual, listBox.ListBoxItems[1], 25);

        outer.VerticalScrollBarValue.ShouldBe(0);
        listBox.Items.ShouldBe(new object[] { "Two", "One" });
    }

    [Fact]
    public void SliderInAViewerWhoseContentFits_ShouldKeepTheDrag_AndNotScrollTheOuterViewer()
    {
        Slider slider = new Slider();
        ScrollViewer inner = new ScrollViewer { Width = 250, Height = 150 };
        inner.AddChild(new ContainerRuntime { Width = 10, Height = 60 });
        inner.AddChild(slider);
        ScrollViewer outer = CreateScrollViewer(inner, canScroll: true);
        inner.VerticalScrollBarMaximum.ShouldBe(0);

        TouchAndDragUp(outer.Visual, slider);

        outer.VerticalScrollBarValue.ShouldBe(0);
    }

    [Fact]
    public void ButtonInScrollViewer_ShouldClick_WhenTheFingerMovesLessThanTheDragThreshold()
    {
        int clicks = 0;
        Button button = new Button();
        button.Click += (_, _) => clicks++;
        ScrollViewer viewer = CreateScrollViewer(button, canScroll: true);

        TouchAndMoveVertically(viewer.Visual, button, -6);

        clicks.ShouldBe(1);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(DragDistance, 0)]
    public void SecondTapInScrollViewer_ShouldDoubleClickOnlyWhenNotDragged(int distance, int expected)
    {
        int doubleClicks = 0;
        Button button = new Button();
        button.Visual.DoubleClick += (_, _) => doubleClicks++;
        ScrollViewer viewer = CreateScrollViewer(button, canScroll: true);

        TouchAndMove(viewer.Visual, button, 0);
        TouchAndMove(viewer.Visual, button, distance);

        doubleClicks.ShouldBe(expected);
    }

    [Fact]
    public void ScrollOverAButton_ShouldRaiseLosePush_AndNoClickEvents()
    {
        Button button = new Button();
        ScrollViewer viewer = CreateScrollViewer(button, canScroll: true);
        List<string> events = new List<string>();
        button.Visual.Click += (_, _) => events.Add("Click");
        button.Visual.DoubleClick += (_, _) => events.Add("DoubleClick");
        button.Visual.LosePush += (_, _) => events.Add("LosePush");
        viewer.Visual.ClickBubbling += (_, _) => events.Add("ClickBubbling");

        // Sideways, so the finger never leaves the button, which would raise LosePush too.
        TouchAndMove(viewer.Visual, button, DragDistance);

        events.ShouldBe(new[] { "LosePush" });
    }

    [Theory]
    [InlineData(nameof(Button), "ButtonCategory")]
    [InlineData(nameof(ComboBox), "ComboBoxCategory")]
    public void PushedControl_ShouldLookNormalAgain_WhenAScrollEnds(string kind, string category)
    {
        FrameworkElement control = kind == nameof(Button) ? new Button() : CreateComboBox();
        ScrollViewer viewer = CreateScrollViewer(control, canScroll: true);
        string? shown = null;
        foreach (StateSave state in control.Visual.Categories[category].States)
        {
            Action? apply = state.Apply;
            state.Apply = () =>
            {
                apply?.Invoke();
                shown = state.Name;
            };
        }

        (int x, int y) = GetStart(control);
        Frame(viewer.Visual, x, y, isTouch: true, isDown: true);
        shown.ShouldBe("Pushed");
        Frame(viewer.Visual, x, y - DragDistance, isTouch: true, isDown: true);
        Frame(viewer.Visual, x, y - DragDistance, isTouch: true, isDown: false);

        shown.ShouldBe("Enabled");
    }

    [Fact]
    public void ListBox_ItemClicked_ShouldBeRaisedByATap_ButNotByAScroll()
    {
        ListBox listBox = CreateListBox();
        for (int i = 0; i < 40; i++)
        {
            listBox.Items!.Add("Item " + i);
        }
        int clicks = 0;
        listBox.ItemClicked += (_, _) => clicks++;

        TouchAndMoveVertically(listBox.Visual, listBox.ListBoxItems[2], -DragDistance);
        listBox.VerticalScrollBarValue.ShouldBeGreaterThan(0);
        clicks.ShouldBe(0);
        TouchAndMoveVertically(listBox.Visual, listBox.ListBoxItems[4], 0);

        clicks.ShouldBe(1);
    }

    [Fact]
    public void ClosedComboBoxInScrollViewer_ShouldOpenWhenATapEnds_ButNotFromAScroll()
    {
        ComboBox comboBox = CreateComboBox();
        ScrollViewer viewer = CreateScrollViewer(comboBox, canScroll: true);

        TouchAndMoveVertically(viewer.Visual, comboBox, -DragDistance);
        comboBox.IsDropDownOpen.ShouldBeFalse();

        (int x, int y) = GetStart(comboBox);
        Frame(viewer.Visual, x, y, isTouch: true, isDown: true);
        comboBox.IsDropDownOpen.ShouldBeFalse();
        Frame(viewer.Visual, x, y, isTouch: true, isDown: false);
        comboBox.IsDropDownOpen.ShouldBeTrue();

        // The tap that closes it must not open it again on its release.
        Frame(viewer.Visual, x, y, isTouch: true, isDown: true);
        comboBox.IsDropDownOpen.ShouldBeFalse();
        Frame(viewer.Visual, x, y, isTouch: true, isDown: false);
        comboBox.IsDropDownOpen.ShouldBeFalse();
    }

    [Fact]
    public void TabInScrollViewer_ShouldBeSelectedWhenATapEnds_ButNotFromAScroll()
    {
        TabControl tabs = CreateTabControl();
        ScrollViewer viewer = CreateScrollViewer(tabs, canScroll: true);
        TabItem second = tabs.TabItems[1];
        (int x, int y) = GetStart(second);

        Frame(viewer.Visual, x, y, isTouch: true, isDown: true);
        Frame(viewer.Visual, x + DragDistance / 2 + 1, y, isTouch: true, isDown: true);
        Frame(viewer.Visual, x + DragDistance / 2 + 1, y, isTouch: true, isDown: false);
        _cursor.PrimaryClickNoSlide.ShouldBeFalse();
        _cursor.VisualOver.ShouldBe(second.Visual);
        tabs.SelectedIndex.ShouldBe(0);

        Frame(viewer.Visual, x, y, isTouch: true, isDown: true);
        tabs.SelectedIndex.ShouldBe(0);
        Frame(viewer.Visual, x, y, isTouch: true, isDown: false);
        tabs.SelectedIndex.ShouldBe(1);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ClosedComboBoxAndTab_ShouldActOnThePress_ForAMouseOrWhenNothingScrolls(bool canScroll, bool isTouch)
    {
        ComboBox comboBox = CreateComboBox();
        ScrollViewer comboBoxViewer = CreateScrollViewer(comboBox, canScroll);
        (int x, int y) = GetStart(comboBox);
        Frame(comboBoxViewer.Visual, x, y, isTouch, isDown: false);
        Frame(comboBoxViewer.Visual, x, y, isTouch, isDown: true);
        comboBox.IsDropDownOpen.ShouldBeTrue();
        Frame(comboBoxViewer.Visual, x, y, isTouch, isDown: false);
        comboBox.IsDropDownOpen.ShouldBeTrue();
        comboBoxViewer.RemoveFromRoot();

        TabControl tabs = CreateTabControl();
        tabs.SelectedTabTogglesOff = true;
        ScrollViewer tabsViewer = CreateScrollViewer(tabs, canScroll);
        (x, y) = GetStart(tabs.TabItems[1]);
        Frame(tabsViewer.Visual, x, y, isTouch, isDown: false);
        Frame(tabsViewer.Visual, x, y, isTouch, isDown: true);
        tabs.SelectedIndex.ShouldBe(1);
        // Acting again on the release would turn the tab off.
        Frame(tabsViewer.Visual, x, y, isTouch, isDown: false);
        tabs.SelectedIndex.ShouldBe(1);
    }

    [Fact]
    public void EventsRaisedFromCode_ShouldActOnThePushOnly_AfterAScrollOverAComboBoxAndATab()
    {
        ComboBox comboBox = CreateComboBox();
        ScrollViewer viewer = CreateScrollViewer(comboBox, canScroll: true);
        TabControl tabs = CreateTabControl();
        viewer.AddChild(tabs);
        (int x, int y) = GetStart(tabs.TabItems[1]);
        Frame(viewer.Visual, x, y, isTouch: true, isDown: true);
        Frame(viewer.Visual, x + DragDistance / 2 + 1, y, isTouch: true, isDown: true);
        Frame(viewer.Visual, x + DragDistance / 2 + 1, y, isTouch: true, isDown: false);
        TouchAndMoveVertically(viewer.Visual, comboBox, -DragDistance);

        comboBox.Visual.CallClick();
        tabs.TabItems[1].Visual.CallClick();
        comboBox.IsDropDownOpen.ShouldBeFalse();
        tabs.SelectedIndex.ShouldBe(0);

        // No click follows a push raised from code, so there is nothing to wait for.
        comboBox.Visual.TryCallPush();
        tabs.TabItems[1].Visual.TryCallPush();

        comboBox.IsDropDownOpen.ShouldBeTrue();
        tabs.SelectedIndex.ShouldBe(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void KeyboardAndGamepad_ShouldActAtOnce_AfterAScroll(bool isGamepad)
    {
        int clicks = 0;
        Button button = new Button();
        button.Click += (_, _) => clicks++;
        ScrollViewer viewer = CreateScrollViewer(button, canScroll: true);
        ComboBox comboBox = CreateComboBox();
        viewer.AddChild(comboBox);
        TouchAndMoveVertically(viewer.Visual, button, -DragDistance);
        clicks = 0;
        if (isGamepad)
        {
            Gum.Input.GamePad gamepad = new Gum.Input.GamePad();
            gamepad.SetButtonState(Gum.Input.GamepadButton.A, true);
            gamepad.Activity(1);
            FrameworkElement.GamePadsForUiControl.Add(gamepad);
        }
        else
        {
            Mock<IInputReceiverKeyboardMonoGame> keyboard = new Mock<IInputReceiverKeyboardMonoGame>();
            keyboard.As<IInputReceiverKeyboard>().Setup(k => k.KeyPushed(Gum.Forms.Input.Keys.Enter)).Returns(true);
            keyboard.As<IInputReceiverKeyboard>().Setup(k => k.KeysTyped).Returns(new List<Gum.Forms.Input.Keys>());
            FrameworkElement.KeyboardsForUiControl.Add(keyboard.Object);
        }

        button.IsFocused = true;
        button.OnFocusUpdate();
        comboBox.IsFocused = true;
        comboBox.OnFocusUpdate();

        clicks.ShouldBe(1);
        comboBox.IsDropDownOpen.ShouldBeTrue();
    }

    private static FrameworkElement CreateReleaseControl(string kind, Action onAction)
    {
        switch (kind)
        {
            case nameof(Button):
                Button button = new Button();
                button.Click += (_, _) => onAction();
                return button;
            case nameof(DialogBox):
                DialogBox dialogBox = new DialogBox { LettersPerSecond = null };
                dialogBox.Show(new[] { "one", "two", "three" });
                dialogBox.PageAdvanced += (_, _) => onAction();
                return dialogBox;
            case nameof(Expander):
                ContainerRuntime visual = new ContainerRuntime { Width = 200, Height = 40 };
                visual.AddChild(new ContainerRuntime { Name = "HeaderContainer", Width = 200, Height = 40 });
                Expander expander = new Expander(visual);
                expander.Expanded += (_, _) => onAction();
                return expander;
            default:
                ToggleButton toggle = kind == nameof(CheckBox) ? new CheckBox()
                    : kind == nameof(RadioButton) ? new RadioButton()
                    : new ToggleButton();
                toggle.Checked += (_, _) => onAction();
                return toggle;
        }
    }

    private static ComboBox CreateComboBox()
    {
        ComboBox comboBox = new ComboBox();
        comboBox.Width = 200;
        comboBox.Items.Add("One");
        return comboBox;
    }

    private static TabControl CreateTabControl()
    {
        TabControl tabs = new TabControl { Width = 250, Height = 100 };
        tabs.AddTab("First tab", new Label());
        tabs.AddTab("Second tab", new Label());
        tabs.SelectedIndex = 0;
        return tabs;
    }

    // The control sits 60 pixels down, so it stays in view when the content moves up by DragDistance.
    private static ScrollViewer CreateScrollViewer(FrameworkElement control, bool canScroll)
    {
        ScrollViewer viewer = new ScrollViewer { Width = 300, Height = 300 };
        viewer.AddToRoot();
        viewer.AddChild(new ContainerRuntime { Width = 10, Height = 60 });
        viewer.AddChild(control);
        if (canScroll)
        {
            viewer.AddChild(new ContainerRuntime { Width = 10, Height = 1000 });
        }
        (viewer.VerticalScrollBarMaximum > 0).ShouldBe(canScroll);
        return viewer;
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
        ShouldBeOver(item);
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
        // The content moved with the finger, so it lifts over the same item.
        ShouldBeOver(item);
    }

    // In steps, so the finger is still over what it pressed when it starts to move. It stays down.
    private (int X, int Y) TouchAndDragUp(InteractiveGue root, FrameworkElement item, int distance = DragDistance)
    {
        (int x, int y) = GetStart(item);
        for (int moved = 0; moved <= distance; moved += 5)
        {
            Frame(root, x, y - moved, isTouch: true, isDown: true);
        }
        return (x, y);
    }

    private void TouchAndMoveSideways(InteractiveGue root, FrameworkElement item, int distance)
    {
        (int x, int y) = GetStart(item);
        x += DragDistance;
        Frame(root, x, y, isTouch: true, isDown: true);
        Frame(root, x + distance, y, isTouch: true, isDown: true);
        Frame(root, x + distance, y, isTouch: true, isDown: false);
        _cursor.PrimaryClick.ShouldBeTrue();
        ShouldBeOver(item);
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
        ShouldBeOver(item);
    }

    // An Expander's header is a child of its Visual.
    private void ShouldBeOver(FrameworkElement item) =>
        (_cursor.VisualOver == item.Visual || _cursor.VisualOver?.IsInParentChain(item.Visual) == true).ShouldBeTrue();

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
