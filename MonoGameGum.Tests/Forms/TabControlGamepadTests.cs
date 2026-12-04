using System;
using System.Collections.Generic;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Forms.Input;
using Gum.Input;
using Gum.Wireframe;
using Moq;
using MonoGameGum.TestsCommon;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// TabControl gamepad and keyboard behavior (#8757, #8751): child-first routing of the tab buttons, the strip
/// as a navigation stop (Left/Right switch tabs, Down/A enter the page, Up from the page returns), page mode,
/// wrapping, and the focused state on the selected tab.
/// </summary>
public class TabControlGamepadTests : BaseTestClass
{
    #region Helpers

    private GamePad? _gamepad;
    private double _time;

    private static readonly GamepadButton[] AllButtons =
    {
        GamepadButton.DPadUp, GamepadButton.DPadDown, GamepadButton.DPadLeft, GamepadButton.DPadRight,
        GamepadButton.LeftShoulder, GamepadButton.RightShoulder, GamepadButton.A, GamepadButton.RightTrigger,
    };

    // Releases every button for a frame, then holds the given ones, so each is pushed this frame.
    private void Press(params GamepadButton[] buttons)
    {
        if (_gamepad == null)
        {
            _gamepad = new GamePad();
            FrameworkElement.GamePadsForUiControl.Add(_gamepad);
        }
        foreach (GamepadButton button in AllButtons)
        {
            _gamepad.SetButtonState(button, false);
        }
        _time += 1;
        InteractiveGue.CurrentGameTime = _time;
        _gamepad.Activity(_time);
        foreach (GamepadButton button in buttons)
        {
            _gamepad.SetButtonState(button, true);
        }
        _time += 1;
        InteractiveGue.CurrentGameTime = _time;
        _gamepad.Activity(_time);
    }

    // One input frame: the routing pass, then the focused control's own update.
    private void RunFrame(FrameworkElement anyControl)
    {
        Mock<ICursor> cursor = new Mock<ICursor>();
        Mock<IInputReceiverKeyboard> keyboard = new Mock<IInputReceiverKeyboard>();
        anyControl.Visual.DoUiActivityRecursively(cursor.Object, keyboard.Object, _time);
    }

    private static Mock<IInputReceiverKeyboard> AddKeyboard(bool ctrl, bool shift, Keys typed)
    {
        Mock<IInputReceiverKeyboard> keyboard = new Mock<IInputReceiverKeyboard>();
        keyboard.Setup(k => k.IsCtrlDown).Returns(ctrl);
        keyboard.Setup(k => k.IsShiftDown).Returns(shift);
        keyboard.Setup(k => k.KeyTyped(typed)).Returns(true);
        keyboard.Setup(k => k.KeyPushed(typed)).Returns(true);
        keyboard.Setup(k => k.KeyDown(Keys.LeftControl)).Returns(ctrl);
        keyboard.Setup(k => k.KeyDown(Keys.LeftShift)).Returns(shift);
        keyboard.Setup(k => k.KeysTyped).Returns(new List<Keys> { typed });
        FrameworkElement.KeyboardsForUiControl.Add(keyboard.Object);
        return keyboard;
    }

    private sealed class Layout
    {
        public Panel Zone = null!;
        public TabControl Tabs = null!;
        public Button PageTop = null!;
        public Button PageBottom = null!;
        public Button PageTwoButton = null!;
        public Button Below = null!;
        public Button Beside = null!;
    }

    // The layout from #8751: a TabControl whose first page holds two buttons, a button below it and one
    // beside it. Page two holds one button, page three nothing focusable.
    private static Layout CreateLayout(GamepadNavigationMode mode)
    {
        Layout layout = new Layout();
        layout.Zone = new Panel();
        layout.Zone.Visual.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        layout.Zone.Visual.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        layout.Zone.Width = 800;
        layout.Zone.Height = 600;
        layout.Zone.AddToRoot();
        layout.Zone.GamepadNavigationMode = mode;

        layout.Tabs = new TabControl();
        layout.Tabs.X = 8;
        layout.Tabs.Y = 8;
        layout.Tabs.Width = 200;
        layout.Tabs.Height = 160;
        layout.Zone.AddChild(layout.Tabs);

        StackPanel page1 = new StackPanel { Spacing = 4 };
        layout.PageTop = new Button { Text = "Page top", Width = 120 };
        layout.PageBottom = new Button { Text = "Page bottom", Width = 120 };
        page1.AddChild(layout.PageTop);
        page1.AddChild(layout.PageBottom);
        layout.Tabs.AddTab("One", page1);
        layout.PageTwoButton = new Button { Text = "Two" };
        layout.Tabs.AddTab("Two", layout.PageTwoButton);
        layout.Tabs.AddTab("Three", new Label { Text = "Page three" });
        layout.Tabs.SelectedIndex = 0;

        layout.Below = new Button { Text = "Below", X = 8, Y = 200, Width = 200 };
        layout.Zone.AddChild(layout.Below);
        layout.Beside = new Button { Text = "Beside", X = 240, Y = 8, Width = 96 };
        layout.Zone.AddChild(layout.Beside);
        return layout;
    }

    private sealed class ShoulderConsumingButton : Button, IGamepadButtonReceiver
    {
        public int Count;

        public void OnGamepadButtonPushed(GamepadButtonRoutedEventArgs args)
        {
            if (args.Button == GamepadButton.RightShoulder)
            {
                Count++;
                args.Handled = true;
            }
        }
    }

    #endregion

    #region Tab buttons (routing)

    [Fact]
    public void RightShoulder_FromControlInPage_ShouldSelectNextTabAndFocusItsFirstControl()
    {
        Layout layout = CreateLayout(GamepadNavigationMode.TabOrder);
        layout.PageBottom.IsFocused = true;

        Press(GamepadButton.RightShoulder);
        RunFrame(layout.Zone);

        layout.Tabs.SelectedIndex.ShouldBe(1);
        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.PageTwoButton);
        layout.PageBottom.IsFocused.ShouldBeFalse();
    }

    [Fact]
    public void LeftShoulder_FromControlInPage_ShouldSelectPreviousTabAndFocusItsFirstControl()
    {
        Layout layout = CreateLayout(GamepadNavigationMode.TabOrder);
        layout.Tabs.SelectedIndex = 1;
        layout.PageTwoButton.IsFocused = true;

        Press(GamepadButton.LeftShoulder);
        RunFrame(layout.Zone);

        layout.Tabs.SelectedIndex.ShouldBe(0);
        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.PageTop);
    }

    [Fact]
    public void RightShoulder_OntoPageWithNothingFocusable_ShouldFocusTheStrip()
    {
        Layout layout = CreateLayout(GamepadNavigationMode.TabOrder);
        layout.Tabs.SelectedIndex = 1;
        layout.PageTwoButton.IsFocused = true;

        Press(GamepadButton.RightShoulder);
        RunFrame(layout.Zone);

        layout.Tabs.SelectedIndex.ShouldBe(2);
        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.Tabs);
    }

    [Fact]
    public void RightShoulder_WhileStripFocused_ShouldSelectNextTabAndKeepFocusOnStrip()
    {
        Layout layout = CreateLayout(GamepadNavigationMode.TabOrder);
        layout.Tabs.IsFocused = true;

        Press(GamepadButton.RightShoulder);
        RunFrame(layout.Zone);

        layout.Tabs.SelectedIndex.ShouldBe(1);
        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.Tabs);
    }

    [Fact]
    public void RightShoulder_ShouldStayWithFocusedControl_WhenItHandlesIt()
    {
        TabControl tabControl = new TabControl();
        ShoulderConsumingButton consumer = new ShoulderConsumingButton();
        tabControl.AddTab("A", consumer);
        tabControl.AddTab("B", new Button());
        tabControl.AddToRoot();
        tabControl.SelectedIndex = 0;
        consumer.IsFocused = true;

        Press(GamepadButton.RightShoulder);
        RunFrame(tabControl);

        consumer.Count.ShouldBe(1);
        tabControl.SelectedIndex.ShouldBe(0);
        InteractiveGue.CurrentInputReceiver.ShouldBe(consumer);
    }

    [Fact]
    public void TabButtons_ShouldBeSettable_AndNullTurnsThemOff()
    {
        Layout layout = CreateLayout(GamepadNavigationMode.TabOrder);
        layout.Tabs.NextTabGamepadButton = null;
        layout.Tabs.PreviousTabGamepadButton = GamepadButton.RightTrigger;
        layout.Tabs.SelectedIndex = 1;
        layout.PageTwoButton.IsFocused = true;

        Press(GamepadButton.RightShoulder, GamepadButton.RightTrigger);
        RunFrame(layout.Zone);

        layout.Tabs.SelectedIndex.ShouldBe(0);
    }

    [Fact]
    public void CtrlTab_FromControlInPage_ShouldSelectNextTab_AndCtrlShiftTabThePrevious()
    {
        Layout layout = CreateLayout(GamepadNavigationMode.TabOrder);
        layout.PageTop.IsFocused = true;

        AddKeyboard(ctrl: true, shift: false, Keys.Tab);
        RunFrame(layout.Zone);

        layout.Tabs.SelectedIndex.ShouldBe(1);
        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.PageTwoButton);

        FrameworkElement.KeyboardsForUiControl.Clear();
        AddKeyboard(ctrl: true, shift: true, Keys.Tab);
        RunFrame(layout.Zone);

        layout.Tabs.SelectedIndex.ShouldBe(0);
        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.PageTop);
    }

    [Fact]
    public void CtrlShiftTab_WhileStripFocused_ShouldKeepFocusOnStrip()
    {
        Layout layout = CreateLayout(GamepadNavigationMode.TabOrder);
        layout.Tabs.SelectedIndex = 1;
        layout.Tabs.IsFocused = true;

        // Shift+Tab alone moves focus back; with Ctrl it is the tab switch only.
        AddKeyboard(ctrl: true, shift: true, Keys.Tab);
        RunFrame(layout.Zone);

        layout.Tabs.SelectedIndex.ShouldBe(0);
        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.Tabs);
    }

    [Fact]
    public void DPadRight_OnSliderInPage_ShouldChangeValueAndNotTab()
    {
        TabControl tabControl = new TabControl();
        Slider slider = new Slider { Minimum = 0, Maximum = 10, Value = 5, SmallChange = 1 };
        tabControl.AddTab("A", slider);
        tabControl.AddTab("B", new Button());
        tabControl.AddToRoot();
        tabControl.SelectedIndex = 0;
        slider.IsFocused = true;

        Press(GamepadButton.DPadRight);
        RunFrame(tabControl);

        slider.Value.ShouldBe(6);
        tabControl.SelectedIndex.ShouldBe(0);
        InteractiveGue.CurrentInputReceiver.ShouldBe(slider);
    }

    [Fact]
    public void Route_ShouldNotAllocate()
    {
        TabControl tabControl = new TabControl();
        ShoulderConsumingButton consumer = new ShoulderConsumingButton();
        tabControl.AddTab("A", consumer);
        tabControl.AddTab("B", new Button());
        tabControl.AddToRoot();
        tabControl.SelectedIndex = 0;
        consumer.IsFocused = true;
        Press(GamepadButton.LeftShoulder, GamepadButton.RightShoulder);
        tabControl.PreviousTabGamepadButton = null;
        AllocationResult result = AllocationMeasurer.Measure(
            () => RoutedInput.Route(FrameworkElement.GamePadsForUiControl),
            warmupIterations: 1,
            measuredIterations: 1000);

        result.TotalBytes.ShouldBe(0);
        consumer.Count.ShouldBe(1001);
    }

    #endregion

    #region Strip and page navigation (#8751)

    [Theory]
    [InlineData(GamepadNavigationMode.TabOrder)]
    [InlineData(GamepadNavigationMode.Spatial)]
    public void DPadRight_OnStrip_ShouldSelectNextTabAndKeepFocus(GamepadNavigationMode mode)
    {
        Layout layout = CreateLayout(mode);
        layout.Tabs.IsFocused = true;

        Press(GamepadButton.DPadRight);
        RunFrame(layout.Zone);

        layout.Tabs.SelectedIndex.ShouldBe(1);
        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.Tabs);
    }

    [Theory]
    [InlineData(GamepadNavigationMode.TabOrder, GamepadButton.DPadDown)]
    [InlineData(GamepadNavigationMode.Spatial, GamepadButton.DPadDown)]
    [InlineData(GamepadNavigationMode.TabOrder, GamepadButton.A)]
    [InlineData(GamepadNavigationMode.Spatial, GamepadButton.A)]
    public void DownOrA_OnStrip_ShouldFocusPageTop(GamepadNavigationMode mode, GamepadButton button)
    {
        Layout layout = CreateLayout(mode);
        layout.Tabs.IsFocused = true;

        Press(button);
        RunFrame(layout.Zone);

        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.PageTop);
        layout.Tabs.IsFocused.ShouldBeFalse();
        layout.Tabs.SelectedIndex.ShouldBe(0);
    }

    [Theory]
    [InlineData(GamepadNavigationMode.TabOrder)]
    [InlineData(GamepadNavigationMode.Spatial)]
    public void DPadUp_FromPageTop_ShouldFocusStrip(GamepadNavigationMode mode)
    {
        Layout layout = CreateLayout(mode);
        layout.PageTop.IsFocused = true;

        Press(GamepadButton.DPadUp);
        RunFrame(layout.Zone);

        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.Tabs);
        layout.PageTop.IsFocused.ShouldBeFalse();
    }

    [Theory]
    [InlineData(GamepadNavigationMode.TabOrder)]
    [InlineData(GamepadNavigationMode.Spatial)]
    public void DPadUp_FromBelow_ShouldFocusPageBottom(GamepadNavigationMode mode)
    {
        Layout layout = CreateLayout(mode);
        layout.Below.IsFocused = true;

        Press(GamepadButton.DPadUp);
        RunFrame(layout.Zone);

        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.PageBottom);
    }

    [Theory]
    [InlineData(GamepadNavigationMode.TabOrder)]
    [InlineData(GamepadNavigationMode.Spatial)]
    public void DPadDown_FromPageBottom_ShouldFocusBelow(GamepadNavigationMode mode)
    {
        Layout layout = CreateLayout(mode);
        layout.PageBottom.IsFocused = true;

        Press(GamepadButton.DPadDown);
        RunFrame(layout.Zone);

        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.Below);
    }

    [Fact]
    public void TabKey_OnStrip_ShouldFocusPageTop()
    {
        Layout layout = CreateLayout(GamepadNavigationMode.TabOrder);
        layout.Tabs.IsFocused = true;

        AddKeyboard(ctrl: false, shift: false, Keys.Tab);
        RunFrame(layout.Zone);

        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.PageTop);
    }

    [Fact]
    public void ExplicitSpatialRightOverride_OnStrip_ShouldStillMoveFocus()
    {
        Layout layout = CreateLayout(GamepadNavigationMode.Spatial);
        layout.Tabs.SpatialNavigationRight = layout.Beside;
        layout.Tabs.IsFocused = true;

        Press(GamepadButton.DPadRight);
        RunFrame(layout.Zone);

        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.Beside);
        layout.Tabs.SelectedIndex.ShouldBe(0);
    }

    #endregion

    #region Page mode

    [Theory]
    [InlineData(GamepadNavigationMode.TabOrder)]
    [InlineData(GamepadNavigationMode.Spatial)]
    public void PageMode_DPadUp_FromPageTop_ShouldNotFocusStrip(GamepadNavigationMode mode)
    {
        Layout layout = CreateLayout(mode);
        layout.Tabs.IsTabStripFocusable = false;
        layout.PageTop.IsFocused = true;

        Press(GamepadButton.DPadUp);
        RunFrame(layout.Zone);

        layout.Tabs.IsFocused.ShouldBeFalse();
    }

    [Theory]
    [InlineData(GamepadNavigationMode.TabOrder)]
    [InlineData(GamepadNavigationMode.Spatial)]
    public void PageMode_DPadUp_FromBelow_ShouldFocusPageBottom(GamepadNavigationMode mode)
    {
        Layout layout = CreateLayout(mode);
        layout.Tabs.IsTabStripFocusable = false;
        layout.Below.IsFocused = true;

        Press(GamepadButton.DPadUp);
        RunFrame(layout.Zone);

        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.PageBottom);
    }

    [Fact]
    public void PageMode_RightShoulder_OntoEmptyPage_ShouldKeepTabButtonsWorking()
    {
        Layout layout = CreateLayout(GamepadNavigationMode.TabOrder);
        layout.Tabs.IsTabStripFocusable = false;
        layout.Tabs.SelectedIndex = 1;
        layout.PageTwoButton.IsFocused = true;

        Press(GamepadButton.RightShoulder);
        RunFrame(layout.Zone);

        layout.Tabs.SelectedIndex.ShouldBe(2);

        Press(GamepadButton.LeftShoulder);
        RunFrame(layout.Zone);

        layout.Tabs.SelectedIndex.ShouldBe(1);
        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.PageTwoButton);
    }

    #endregion

    #region Wrap

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 0)]
    public void DPadRight_OnLastTab_ShouldWrapOnlyWhenWrapsSelection(bool wraps, int expected)
    {
        Layout layout = CreateLayout(GamepadNavigationMode.TabOrder);
        layout.Tabs.WrapsSelection = wraps;
        layout.Tabs.SelectedIndex = 2;
        layout.Tabs.IsFocused = true;

        Press(GamepadButton.DPadRight);
        RunFrame(layout.Zone);

        layout.Tabs.SelectedIndex.ShouldBe(expected);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 2)]
    public void LeftShoulder_OnFirstTab_ShouldWrapOnlyWhenWrapsSelection(bool wraps, int expected)
    {
        Layout layout = CreateLayout(GamepadNavigationMode.TabOrder);
        layout.Tabs.WrapsSelection = wraps;
        layout.Tabs.IsFocused = true;

        Press(GamepadButton.LeftShoulder);
        RunFrame(layout.Zone);

        layout.Tabs.SelectedIndex.ShouldBe(expected);
    }

    #endregion

    #region Tab strip only (#8760)

    [Theory]
    [InlineData(GamepadNavigationMode.TabOrder)]
    [InlineData(GamepadNavigationMode.Spatial)]
    public void TabStripOnly_DPadDownOnStrip_ShouldSkipThePagesToBelow(GamepadNavigationMode mode)
    {
        Layout layout = CreateLayout(mode);
        layout.Tabs.IsTabStripOnly = true;
        layout.Tabs.IsFocused = true;

        Press(GamepadButton.DPadDown);
        RunFrame(layout.Zone);

        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.Below);
    }

    [Fact]
    public void TabStripOnly_AOnStrip_ShouldKeepFocusOnStrip()
    {
        Layout layout = CreateLayout(GamepadNavigationMode.TabOrder);
        layout.Tabs.IsTabStripOnly = true;
        layout.Tabs.IsFocused = true;

        Press(GamepadButton.A);
        RunFrame(layout.Zone);

        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.Tabs);
        layout.Tabs.SelectedIndex.ShouldBe(0);
    }

    [Fact]
    public void TabStripOnly_TabKeyOnStrip_ShouldSkipThePagesToTheNextControl()
    {
        Layout layout = CreateLayout(GamepadNavigationMode.TabOrder);
        layout.Tabs.IsTabStripOnly = true;
        layout.Tabs.IsFocused = true;

        AddKeyboard(ctrl: false, shift: false, Keys.Tab);
        RunFrame(layout.Zone);

        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.Below);
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 0)]
    public void TabStripOnly_DPadRightOnLastTab_ShouldStepAndWrapOnlyWhenWrapsSelection(bool wraps, int expected)
    {
        Layout layout = CreateLayout(GamepadNavigationMode.Spatial);
        layout.Tabs.IsTabStripOnly = true;
        layout.Tabs.WrapsSelection = wraps;
        layout.Tabs.SelectedIndex = 2;
        layout.Tabs.IsFocused = true;

        Press(GamepadButton.DPadRight);
        RunFrame(layout.Zone);

        layout.Tabs.SelectedIndex.ShouldBe(expected);
        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.Tabs);
    }

    [Fact]
    public void TabStripOnly_RightShoulderOnStrip_ShouldSelectNextTabAndKeepFocusOnStrip()
    {
        Layout layout = CreateLayout(GamepadNavigationMode.TabOrder);
        layout.Tabs.IsTabStripOnly = true;
        layout.Tabs.IsFocused = true;

        Press(GamepadButton.RightShoulder);
        RunFrame(layout.Zone);

        layout.Tabs.SelectedIndex.ShouldBe(1);
        InteractiveGue.CurrentInputReceiver.ShouldBe(layout.Tabs);
    }

    #endregion

    #region Focus state on the selected tab

    // Records the name of each TabItemCategory state the tab's visual applies.
    private static List<string> RecordStates(TabItem tab)
    {
        List<string> applied = new List<string>();
        foreach (Gum.DataTypes.Variables.StateSave state in tab.Visual.Categories["TabItemCategory"].States)
        {
            Action? original = state.Apply;
            string name = state.Name;
            state.Apply = () =>
            {
                original?.Invoke();
                applied.Add(name);
            };
        }
        return applied;
    }

    [Fact]
    public void SelectedTab_ShouldShowFocusedState_OnlyWhileStripHasFocus()
    {
        Layout layout = CreateLayout(GamepadNavigationMode.TabOrder);
        List<string> first = RecordStates(layout.Tabs.TabItems[0]);
        List<string> second = RecordStates(layout.Tabs.TabItems[1]);

        layout.Tabs.IsFocused = true;
        first[^1].ShouldBe("FocusedOn");

        layout.Tabs.SelectedIndex = 1;
        first[^1].ShouldBe("EnabledOff");
        second[^1].ShouldBe("FocusedOn");

        layout.PageTwoButton.IsFocused = true;
        second[^1].ShouldBe("EnabledOn");
    }

    [Fact]
    public void SelectedTab_ShouldNotShowFocus_InPageMode()
    {
        Layout layout = CreateLayout(GamepadNavigationMode.TabOrder);
        layout.Tabs.IsTabStripFocusable = false;
        List<string> first = RecordStates(layout.Tabs.TabItems[0]);

        layout.Tabs.IsFocused = true;
        layout.Tabs.TabItems[0].UpdateState();

        first[^1].ShouldBe("EnabledOn");
    }

    #endregion
}
