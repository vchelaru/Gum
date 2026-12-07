using System;
using Gum.DataTypes;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Input;
using Gum.Wireframe;
using Moq;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Forms events raised from a visual's cursor event pass on its InputEventArgs, so a handler can read the
/// cursor (#8929). A click raised from code passes an InputEventArgs naming the device it was given, or none.
/// </summary>
public class InputEventArgsFormsForwardingTests : BaseTestClass
{
    #region Helpers

    private Mock<ICursor> _cursor = null!;

    private static readonly object NotInputEventArgs = new();

    private static object? DeviceOf(EventArgs args) =>
        args is InputEventArgs inputArgs ? inputArgs.InputDevice : NotInputEventArgs;

    private void InstallCursor()
    {
        _cursor = new Mock<ICursor>();
        _cursor.SetupProperty(c => c.VisualOver);
        _cursor.SetupProperty(c => c.WindowPushed);
        _cursor.SetupProperty(c => c.CustomCursor);
        _cursor.Setup(c => c.LastInputDevice).Returns(InputDevice.Mouse);
        FormsUtilities.SetCursor(_cursor.Object);
        FrameworkElement.MainCursor = _cursor.Object;
    }

    private void UpdateWithCursorOver(GraphicalUiElement visual)
    {
        float x = visual.AbsoluteLeft + visual.AbsoluteWidth / 2;
        float y = visual.AbsoluteTop + visual.AbsoluteHeight / 2;
        _cursor.Setup(c => c.X).Returns((int)x);
        _cursor.Setup(c => c.Y).Returns((int)y);
        _cursor.Setup(c => c.XRespectingGumZoomAndBounds()).Returns(x);
        _cursor.Setup(c => c.YRespectingGumZoomAndBounds()).Returns(y);
        Gum.GumService.Default.Update(new Microsoft.Xna.Framework.GameTime());
    }

    // A push on the visual, then the release.
    private void PushAndReleaseOn(GraphicalUiElement visual)
    {
        _cursor.Setup(c => c.PrimaryPush).Returns(true);
        _cursor.Setup(c => c.PrimaryDown).Returns(true);
        UpdateWithCursorOver(visual);
        _cursor.Setup(c => c.PrimaryPush).Returns(false);
        _cursor.Setup(c => c.PrimaryDown).Returns(false);
        _cursor.Setup(c => c.PrimaryClick).Returns(true);
        UpdateWithCursorOver(visual);
        _cursor.Setup(c => c.PrimaryClick).Returns(false);
    }

    private static void Size(FrameworkElement control)
    {
        control.Visual.WidthUnits = DimensionUnitType.Absolute;
        control.Visual.HeightUnits = DimensionUnitType.Absolute;
        control.Visual.Width = 100;
        control.Visual.Height = 30;
    }

    #endregion

    [Fact]
    public void ButtonPush_ShouldPassTheCursor()
    {
        InstallCursor();
        Button button = new Button();
        button.AddToRoot();
        Size(button);
        object? device = NotInputEventArgs;
        button.Push += (_, args) => device = DeviceOf(args);

        PushAndReleaseOn(button.Visual);

        device.ShouldBe(_cursor.Object);
    }

    [Fact]
    public void ButtonPerformClick_ShouldPassInputEventArgsWithNoDevice_WhenGivenNone()
    {
        Button button = new Button();
        object? device = NotInputEventArgs;
        button.Click += (_, args) => device = DeviceOf(args);

        button.PerformClick();

        device.ShouldBeNull();
    }

    [Fact]
    public void ListBoxItemPushedAndClicked_ShouldPassTheCursor()
    {
        InstallCursor();
        ListBox listBox = new ListBox();
        listBox.AddToRoot();
        listBox.Items.Add("Item");
        listBox.Visual.UpdateLayout();
        ListBoxItem item = listBox.ListBoxItems[0];
        object? pushedDevice = NotInputEventArgs;
        object? clickedDevice = NotInputEventArgs;
        listBox.ItemPushed += (_, args) => pushedDevice = DeviceOf(args);
        listBox.ItemClicked += (_, args) => clickedDevice = DeviceOf(args);

        PushAndReleaseOn(item.Visual);

        pushedDevice.ShouldBe(_cursor.Object);
        clickedDevice.ShouldBe(_cursor.Object);
    }

    [Fact]
    public void MenuItemClicked_ShouldPassTheCursor()
    {
        InstallCursor();
        Menu menu = new Menu();
        menu.AddToRoot();
        MenuItem item = new MenuItem { Header = "Item" };
        menu.Items!.Add(item);
        menu.Visual.UpdateLayout();
        object? device = NotInputEventArgs;
        item.Clicked += (_, args) => device = DeviceOf(args);

        PushAndReleaseOn(item.Visual);

        device.ShouldBe(_cursor.Object);
    }

    [Fact]
    public void TabItemPushed_ShouldPassTheCursor()
    {
        InstallCursor();
        TabItem tabItem = new TabItem();
        tabItem.AddToRoot();
        Size(tabItem);
        object? device = NotInputEventArgs;
        tabItem.Pushed += (_, args) => device = DeviceOf(args);

        PushAndReleaseOn(tabItem.Visual);

        device.ShouldBe(_cursor.Object);
    }
}
