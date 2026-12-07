using System;
using System.Collections.Generic;
using Gum.Forms.Controls;
using Gum.Input;
using Gum.Wireframe;
using Moq;
using Shouldly;
using Xunit;
using GamepadButton = Gum.Input.GamepadButton;
using Keys = Gum.Forms.Input.Keys;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Clicks and pushes raised by keyboard or gamepad navigation pass an InputEventArgs naming that device (#8929).
/// </summary>
public class InputEventArgsNavigationDeviceTests : BaseTestClass
{
    #region Helpers

    private static readonly object NotInputEventArgs = new();

    private static object? DeviceOf(EventArgs args) =>
        args is InputEventArgs inputArgs ? inputArgs.InputDevice : NotInputEventArgs;

    public InputEventArgsNavigationDeviceTests()
    {
        // A still cursor away from every control, so only the keyboard and gamepad act.
        Mock<ICursor> cursor = new();
        cursor.SetupProperty(c => c.VisualOver);
        cursor.SetupProperty(c => c.WindowPushed);
        cursor.Setup(c => c.LastInputDevice).Returns(InputDevice.Mouse);
        cursor.Setup(c => c.X).Returns(-1000);
        cursor.Setup(c => c.Y).Returns(-1000);
        cursor.Setup(c => c.XRespectingGumZoomAndBounds()).Returns(-1000);
        cursor.Setup(c => c.YRespectingGumZoomAndBounds()).Returns(-1000);
        Gum.Forms.FormsUtilities.SetCursor(cursor.Object);
    }

    private static IInputReceiverKeyboard AddKeyboardPressing(Keys key)
    {
        Mock<IInputReceiverKeyboardMonoGame> keyboard = new();
        keyboard.As<IInputReceiverKeyboard>().Setup(k => k.KeyDown(key)).Returns(true);
        keyboard.As<IInputReceiverKeyboard>().Setup(k => k.KeyPushed(key)).Returns(true);
        keyboard.As<IInputReceiverKeyboard>().Setup(k => k.KeyTyped(key)).Returns(true);
        keyboard.As<IInputReceiverKeyboard>().Setup(k => k.KeysTyped).Returns(new List<Keys> { key });
        FrameworkElement.KeyboardsForUiControl.Add(keyboard.Object);
        return keyboard.Object;
    }

    private static GamePad AddGamepadPressing(GamepadButton button)
    {
        GamePad gamepad = new GamePad();
        gamepad.SetButtonState(button, true);
        gamepad.Activity(1);
        FrameworkElement.GamePadsForUiControl.Add(gamepad);
        return gamepad;
    }

    private static ListBox CreateListBoxWithFocusedItems()
    {
        ListBox listBox = new ListBox();
        listBox.AddToRoot();
        listBox.Items!.Add("a");
        listBox.Items.Add("b");
        listBox.SelectedIndex = 0;
        listBox.IsFocused = true;
        listBox.DoListItemsHaveFocus = true;
        return listBox;
    }

    private static (Menu menu, MenuItem leaf) CreateFocusedMenuWithHighlightedLeaf()
    {
        Menu menu = new Menu();
        menu.AddToRoot();
        MenuItem leaf = new MenuItem { Header = "Leaf" };
        menu.Items!.Add(leaf);
        menu.IsFocused = true;
        leaf.SetHighlightFromNavigation(true);
        return (menu, leaf);
    }

    #endregion

    [Fact]
    public void TextBoxGamepadA_ShouldRaiseVisualClickNamingTheGamepad()
    {
        TextBox textBox = new TextBox();
        textBox.AddToRoot();
        textBox.IsFocused = true;
        object? device = NotInputEventArgs;
        textBox.Visual.Click += (_, args) => device = DeviceOf(args);
        GamePad gamepad = AddGamepadPressing(GamepadButton.A);

        textBox.OnFocusUpdate();

        device.ShouldBe(gamepad);
    }

    [Fact]
    public void ListBoxKeyboardConfirm_ShouldRaiseItemPushedNamingTheKeyboard()
    {
        ListBox listBox = CreateListBoxWithFocusedItems();
        object? device = NotInputEventArgs;
        listBox.ItemPushed += (_, args) => device = DeviceOf(args);
        IInputReceiverKeyboard keyboard = AddKeyboardPressing(Keys.Enter);

        listBox.OnFocusUpdate();

        device.ShouldBe(keyboard);
    }

    [Fact]
    public void ListBoxGamepadB_ShouldRaiseItemPushedNamingTheGamepad()
    {
        ListBox listBox = CreateListBoxWithFocusedItems();
        object? device = NotInputEventArgs;
        listBox.ItemPushed += (_, args) => device = DeviceOf(args);
        GamePad gamepad = AddGamepadPressing(GamepadButton.B);

        listBox.OnFocusUpdate();

        device.ShouldBe(gamepad);
    }

    [Fact]
    public void MenuKeyboardConfirm_ShouldRaiseClickedNamingTheKeyboard()
    {
        (Menu menu, MenuItem leaf) = CreateFocusedMenuWithHighlightedLeaf();
        object? device = NotInputEventArgs;
        leaf.Clicked += (_, args) => device = DeviceOf(args);
        IInputReceiverKeyboard keyboard = AddKeyboardPressing(Keys.Enter);

        menu.OnFocusUpdate();

        device.ShouldBe(keyboard);
    }

    [Fact]
    public void MenuGamepadA_ShouldRaiseClickedNamingTheGamepad()
    {
        (Menu menu, MenuItem leaf) = CreateFocusedMenuWithHighlightedLeaf();
        object? device = NotInputEventArgs;
        leaf.Clicked += (_, args) => device = DeviceOf(args);
        GamePad gamepad = AddGamepadPressing(GamepadButton.A);

        menu.OnFocusUpdate();

        device.ShouldBe(gamepad);
    }
}
