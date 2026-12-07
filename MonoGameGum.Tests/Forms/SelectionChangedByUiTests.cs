using System.Collections.Generic;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Input;
using Gum.Wireframe;
using Microsoft.Xna.Framework.Input;
using Moq;
using Shouldly;
using Xunit;
using Keys = Gum.Forms.Input.Keys;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// SelectionChangedByUi on ListBox, ComboBox and TabControl is raised for the player's picks (mouse,
/// keyboard, gamepad) right after SelectionChanged, and never when code changes the selection (#8939).
/// </summary>
public class SelectionChangedByUiTests : BaseTestClass
{
    #region Helpers

    private static void UseMouseCursor()
    {
        Mock<ICursor> cursor = new();
        cursor.Setup(c => c.LastInputDevice).Returns(InputDevice.Mouse);
        FormsUtilities.SetCursor(cursor.Object);
    }

    private static void TypeKey(Keys key, bool ctrl = false)
    {
        Mock<IInputReceiverKeyboardMonoGame> keyboard = new();
        keyboard.As<IInputReceiverKeyboard>().Setup(k => k.KeyTyped(key)).Returns(true);
        keyboard.As<IInputReceiverKeyboard>().Setup(k => k.KeysTyped).Returns(new List<Keys>());
        keyboard.As<IInputReceiverKeyboard>().Setup(k => k.IsCtrlDown).Returns(ctrl);
        FrameworkElement.KeyboardsForUiControl.Add(keyboard.Object);
    }

    private static ListBox CreateFocusedListBox()
    {
        ListBox listBox = ComboBoxListBoxGamepadTests.CreateListBox();
        listBox.SelectedIndex = 1;
        listBox.IsFocused = true;
        listBox.DoListItemsHaveFocus = true;
        listBox.ListBoxItems[1].IsFocused = true;
        return listBox;
    }

    private static List<string> Log(ListBox listBox)
    {
        List<string> log = new();
        listBox.SelectionChanged += (_, _) => log.Add("SelectionChanged");
        listBox.SelectionChangedByUi += (_, _) => log.Add("SelectionChangedByUi");
        return log;
    }

    private static List<string> Log(ComboBox comboBox)
    {
        List<string> log = new();
        comboBox.SelectionChanged += (_, _) => log.Add("SelectionChanged");
        comboBox.SelectionChangedByUi += (_, _) => log.Add("SelectionChangedByUi");
        return log;
    }

    private static List<string> Log(TabControl tabControl)
    {
        List<string> log = new();
        tabControl.SelectionChanged += (_, _) => log.Add("SelectionChanged");
        tabControl.SelectionChangedByUi += (_, _) => log.Add("SelectionChangedByUi");
        return log;
    }

    private static readonly string[] RaisedAfterSelectionChanged = { "SelectionChanged", "SelectionChangedByUi" };

    private static TabControl CreateTabControl()
    {
        TabControl tabControl = new();
        tabControl.AddTab("A", new Button());
        tabControl.AddTab("B", new Button());
        tabControl.AddTab("C", new Button());
        tabControl.AddToRoot();
        tabControl.SelectedIndex = 0;
        return tabControl;
    }

    #endregion

    #region ListBox

    [Fact]
    public void ListBox_MouseClickOnRow_RaisesAfterSelectionChanged()
    {
        ListBox listBox = ComboBoxListBoxGamepadTests.CreateListBox();
        UseMouseCursor();
        List<string> log = Log(listBox);

        listBox.ListBoxItems[2].Visual.TryCallPush();

        listBox.SelectedIndex.ShouldBe(2);
        log.ShouldBe(RaisedAfterSelectionChanged);
    }

    [Fact]
    public void ListBox_KeyboardDown_Raises()
    {
        ListBox listBox = CreateFocusedListBox();
        List<string> log = Log(listBox);
        TypeKey(Keys.Down);

        listBox.OnFocusUpdate();

        listBox.SelectedIndex.ShouldBe(2);
        log.ShouldBe(RaisedAfterSelectionChanged);
    }

    [Fact]
    public void ListBox_GamepadDown_Raises()
    {
        ListBox listBox = CreateFocusedListBox();
        List<string> log = Log(listBox);
        PadHarness pad = new();

        pad.Tap(Buttons.DPadDown);

        listBox.SelectedIndex.ShouldBe(2);
        log.ShouldBe(RaisedAfterSelectionChanged);
    }

    [Fact]
    public void ListBox_GamepadDown_InWrappingList_Raises()
    {
        ListBox listBox = CreateFocusedListBox();
        listBox.InnerPanel.WrapsChildren = true;
        List<string> log = Log(listBox);
        PadHarness pad = new();

        pad.Tap(Buttons.DPadDown);

        listBox.SelectedIndex.ShouldBe(2);
        log.ShouldBe(RaisedAfterSelectionChanged);
    }

    [Fact]
    public void ListBox_SelectionChangedInCode_DoesNotRaise()
    {
        ListBox listBox = ComboBoxListBoxGamepadTests.CreateListBox();
        int raisedCount = 0;
        int selectionChangedCount = 0;
        listBox.SelectionChanged += (_, _) => selectionChangedCount++;
        listBox.SelectionChangedByUi += (_, _) => raisedCount++;

        listBox.SelectedIndex = 1;
        listBox.SelectedObject = "Item 2";
        listBox.ListBoxItems[3].IsSelected = true;
        listBox.SelectedItems.Add("Item 0");
        listBox.SelectedIndex = -1;

        selectionChangedCount.ShouldBe(5);
        raisedCount.ShouldBe(0);
    }

    [Fact]
    public void Probe_ListBox_CodeChangeInsideHandlerDuringKeyboard_ByUiOnlyOnce()
    {
        ListBox listBox = CreateFocusedListBox();
        bool hasSetInCode = false;
        listBox.SelectionChanged += (_, _) =>
        {
            if (!hasSetInCode)
            {
                hasSetInCode = true;
                listBox.SelectedIndex = 0;
            }
        };
        int raisedCount = 0;
        listBox.SelectionChangedByUi += (_, _) => raisedCount++;
        TypeKey(Keys.Down);

        listBox.OnFocusUpdate();

        listBox.SelectedIndex.ShouldBe(0);
        raisedCount.ShouldBe(1);
    }

    [Fact]
    public void Probe_ComboBox_CodeChangeInsideHandlerDuringGamepad_ByUiOnlyOnce()
    {
        ComboBox comboBox = ComboBoxListBoxGamepadTests.CreateComboBox();
        comboBox.SelectedIndex = 1;
        comboBox.IsDropDownOpen = true;
        comboBox.IsFocused = true;
        bool hasSetInCode = false;
        comboBox.SelectionChanged += (_, _) =>
        {
            if (!hasSetInCode)
            {
                hasSetInCode = true;
                comboBox.SelectedIndex = 0;
            }
        };
        int raisedCount = 0;
        comboBox.SelectionChangedByUi += (_, _) => raisedCount++;
        PadHarness pad = new();

        pad.Tap(Buttons.DPadDown);

        comboBox.SelectedIndex.ShouldBe(0);
        raisedCount.ShouldBe(1);
    }

    [Fact]
    public void Probe_TabControl_CodeChangeInsideHandlerDuringKeyboard_ByUiOnlyOnce()
    {
        TabControl tabControl = CreateTabControl();
        bool hasSetInCode = false;
        tabControl.SelectionChanged += (_, _) =>
        {
            if (!hasSetInCode)
            {
                hasSetInCode = true;
                tabControl.SelectedIndex = 2;
            }
        };
        int raisedCount = 0;
        tabControl.SelectionChangedByUi += (_, _) => raisedCount++;
        TypeKey(Keys.Right);

        tabControl.OnFocusUpdate();

        tabControl.SelectedIndex.ShouldBe(2);
        raisedCount.ShouldBe(1);
    }

    [Fact]
    public void ListBox_CodeChangeAfterClick_DoesNotRaise()
    {
        ListBox listBox = ComboBoxListBoxGamepadTests.CreateListBox();
        UseMouseCursor();
        listBox.ListBoxItems[2].Visual.TryCallPush();
        int raisedCount = 0;
        listBox.SelectionChangedByUi += (_, _) => raisedCount++;

        listBox.SelectedIndex = 0;

        raisedCount.ShouldBe(0);
    }

    #endregion

    #region ComboBox

    [Fact]
    public void ComboBox_MouseClickOnDropDownRow_RaisesAfterSelectionChanged()
    {
        ComboBox comboBox = ComboBoxListBoxGamepadTests.CreateComboBox();
        comboBox.IsDropDownOpen = true;
        UseMouseCursor();
        List<string> log = Log(comboBox);

        comboBox.ListBox.ListBoxItems[2].Visual.TryCallPush();

        comboBox.SelectedIndex.ShouldBe(2);
        log.ShouldBe(RaisedAfterSelectionChanged);
    }

    [Fact]
    public void ComboBox_GamepadDownWhileOpen_Raises()
    {
        ComboBox comboBox = ComboBoxListBoxGamepadTests.CreateComboBox();
        comboBox.SelectedIndex = 1;
        comboBox.IsDropDownOpen = true;
        comboBox.IsFocused = true;
        List<string> log = Log(comboBox);
        PadHarness pad = new();

        pad.Tap(Buttons.DPadDown);

        comboBox.SelectedIndex.ShouldBe(2);
        log.ShouldBe(RaisedAfterSelectionChanged);
    }

    [Fact]
    public void ComboBox_SelectionChangedInCode_DoesNotRaise()
    {
        ComboBox comboBox = ComboBoxListBoxGamepadTests.CreateComboBox();
        int raisedCount = 0;
        int selectionChangedCount = 0;
        comboBox.SelectionChanged += (_, _) => selectionChangedCount++;
        comboBox.SelectionChangedByUi += (_, _) => raisedCount++;

        comboBox.SelectedIndex = 1;
        comboBox.SelectedObject = "Item 2";
        comboBox.ListBox.SelectedIndex = 3;

        selectionChangedCount.ShouldBe(3);
        raisedCount.ShouldBe(0);
    }

    #endregion

    #region TabControl

    [Fact]
    public void TabControl_PushTab_RaisesAfterSelectionChanged()
    {
        TabControl tabControl = CreateTabControl();
        List<string> log = Log(tabControl);

        tabControl.TabItems[1].Visual.TryCallPush();

        tabControl.SelectedIndex.ShouldBe(1);
        log.ShouldBe(RaisedAfterSelectionChanged);
    }

    [Fact]
    public void TabControl_PushSelectedTab_WhenTogglesOff_Raises()
    {
        TabControl tabControl = CreateTabControl();
        tabControl.SelectedTabTogglesOff = true;
        List<string> log = Log(tabControl);

        tabControl.TabItems[0].Visual.TryCallPush();

        tabControl.SelectedIndex.ShouldBe(-1);
        log.ShouldBe(RaisedAfterSelectionChanged);
    }

    [Fact]
    public void TabControl_ConfirmKey_WhenTogglesOff_Raises()
    {
        TabControl tabControl = CreateTabControl();
        tabControl.SelectedTabTogglesOff = true;
        List<string> log = Log(tabControl);
        Mock<IInputReceiverKeyboardMonoGame> keyboard = new();
        keyboard.As<IInputReceiverKeyboard>().Setup(k => k.KeyPushed(Keys.Enter)).Returns(true);
        keyboard.As<IInputReceiverKeyboard>().Setup(k => k.KeysTyped).Returns(new List<Keys>());
        FrameworkElement.KeyboardsForUiControl.Add(keyboard.Object);

        tabControl.OnFocusUpdate();

        tabControl.SelectedIndex.ShouldBe(-1);
        log.ShouldBe(RaisedAfterSelectionChanged);
    }

    [Fact]
    public void TabControl_RightKey_Raises()
    {
        TabControl tabControl = CreateTabControl();
        List<string> log = Log(tabControl);
        TypeKey(Keys.Right);

        tabControl.OnFocusUpdate();

        tabControl.SelectedIndex.ShouldBe(1);
        log.ShouldBe(RaisedAfterSelectionChanged);
    }

    [Fact]
    public void TabControl_CtrlTab_Raises()
    {
        TabControl tabControl = CreateTabControl();
        List<string> log = Log(tabControl);
        TypeKey(Keys.Tab, ctrl: true);

        ((IKeyboardShortcutReceiver)tabControl).OnKeyboardShortcut(new RoutedEventArgs());

        tabControl.SelectedIndex.ShouldBe(1);
        log.ShouldBe(RaisedAfterSelectionChanged);
    }

    [Fact]
    public void TabControl_NextTabGamepadButton_Raises()
    {
        TabControl tabControl = CreateTabControl();
        List<string> log = Log(tabControl);

        ((IGamepadButtonReceiver)tabControl).OnGamepadButtonPushed(
            new GamepadButtonRoutedEventArgs { Button = tabControl.NextTabGamepadButton!.Value });

        tabControl.SelectedIndex.ShouldBe(1);
        log.ShouldBe(RaisedAfterSelectionChanged);
    }

    [Fact]
    public void TabControl_SelectionChangedInCode_DoesNotRaise()
    {
        TabControl tabControl = CreateTabControl();
        int raisedCount = 0;
        int selectionChangedCount = 0;
        tabControl.SelectionChanged += (_, _) => selectionChangedCount++;
        tabControl.SelectionChangedByUi += (_, _) => raisedCount++;

        tabControl.SelectedIndex = 1;
        tabControl.TabItems[2].IsSelected = true;
        tabControl.SelectedIndex = -1;

        selectionChangedCount.ShouldBe(3);
        raisedCount.ShouldBe(0);
    }

    #endregion
}
