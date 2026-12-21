using System.Collections.Generic;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Input;
using Gum.Wireframe;
using RenderingLibrary;
using Moq;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A click on a drop-down row raises the drop-down ListBox's ItemPushed and then ItemClicked, the same as
/// a plain ListBox, and the drop-down closes on the release (#9432). A tap selects the row the same way.
/// </summary>
public class ComboBoxItemClickedTests : BaseTestClass
{
    private readonly Mock<ICursor> _cursor = new();
    private InputDevice _device = InputDevice.Mouse;
    private bool _isPush;
    private bool _isDown;
    private bool _isClick;
    private double _pushTime;

    public ComboBoxItemClickedTests()
    {
        _cursor.SetupProperty(c => c.VisualOver);
        _cursor.SetupProperty(c => c.WindowPushed);
        _cursor.Setup(c => c.LastInputDevice).Returns(() => _device);
        _cursor.Setup(c => c.PrimaryPush).Returns(() => _isPush);
        _cursor.Setup(c => c.PrimaryDown).Returns(() => _isDown);
        _cursor.Setup(c => c.PrimaryClick).Returns(() => _isClick);
        _cursor.Setup(c => c.PrimaryClickNoSlide).Returns(() => _isClick);
        _cursor.Setup(c => c.LastPrimaryPushTime).Returns(() => _pushTime);
        MoveCursorTo(null);
        FormsUtilities.SetCursor(_cursor.Object);
    }

    // Null moves the cursor to the canvas corner, inside the window but away from the drop-down.
    private void MoveCursorTo(GraphicalUiElement? visual)
    {
        float x = GraphicalUiElement.CanvasWidth - 1;
        float y = GraphicalUiElement.CanvasHeight - 1;
        if (visual != null)
        {
            x = visual.GetAbsoluteX() + visual.AbsoluteWidth / 2;
            y = visual.GetAbsoluteY() + visual.AbsoluteHeight / 2;
        }
        _cursor.Setup(c => c.X).Returns((int)x);
        _cursor.Setup(c => c.Y).Returns((int)y);
        _cursor.Setup(c => c.XRespectingGumZoomAndBounds()).Returns(x);
        _cursor.Setup(c => c.YRespectingGumZoomAndBounds()).Returns(y);
    }

    private static void Frame() => Gum.GumService.Default.Update(new Microsoft.Xna.Framework.GameTime());

    private void Push(GraphicalUiElement visual)
    {
        MoveCursorTo(visual);
        _pushTime += 1;
        _isPush = true;
        _isDown = true;
        Frame();
        _isPush = false;
    }

    private void Release(GraphicalUiElement? over)
    {
        MoveCursorTo(over);
        _isDown = false;
        _isClick = true;
        Frame();
        _isClick = false;
        Frame();
    }

    private static ComboBox CreateComboBox()
    {
        ComboBox comboBox = new();
        comboBox.AddToRoot();
        comboBox.Items!.Add("Apple");
        comboBox.Items.Add("Banana");
        comboBox.Items.Add("Cherry");
        comboBox.IsDropDownOpen = true;
        return comboBox;
    }

    [Fact]
    public void Click_OnDropDownRow_RaisesItemPushedThenItemClickedOnceAndCloses()
    {
        ComboBox comboBox = CreateComboBox();
        List<string> raised = new();
        comboBox.ListBox.ItemPushed += (_, _) => raised.Add("ItemPushed");
        comboBox.ListBox.ItemClicked += (_, _) => raised.Add("ItemClicked");
        GraphicalUiElement row = comboBox.ListBox.ListBoxItems[1].Visual;

        Push(row);
        Release(row);

        raised.ShouldBe(new[] { "ItemPushed", "ItemClicked" });
        comboBox.SelectedObject.ShouldBe("Banana");
        comboBox.IsDropDownOpen.ShouldBeFalse();
    }

    [Fact]
    public void PushOnRow_ReleasedOffTheRow_ClosesWithoutItemClicked()
    {
        ComboBox comboBox = CreateComboBox();
        int clicked = 0;
        comboBox.ListBox.ItemClicked += (_, _) => clicked++;

        Push(comboBox.ListBox.ListBoxItems[2].Visual);
        Release(null);

        clicked.ShouldBe(0);
        comboBox.SelectedObject.ShouldBe("Cherry");
        comboBox.IsDropDownOpen.ShouldBeFalse();
    }

    [Fact]
    public void Tap_OnDropDownRow_SelectsItAndCloses()
    {
        ComboBox comboBox = CreateComboBox();
        _device = InputDevice.TouchScreen;
        GraphicalUiElement row = comboBox.ListBox.ListBoxItems[2].Visual;

        Push(row);
        Release(row);

        comboBox.SelectedObject.ShouldBe("Cherry");
        comboBox.Text.ShouldBe("Cherry");
        comboBox.IsDropDownOpen.ShouldBeFalse();
    }

    [Fact]
    public void PushOnRow_WhileHeld_SelectsItAndStaysOpen()
    {
        ComboBox comboBox = CreateComboBox();

        Push(comboBox.ListBox.ListBoxItems[2].Visual);
        Frame();

        comboBox.SelectedObject.ShouldBe("Cherry");
        comboBox.IsDropDownOpen.ShouldBeTrue();
    }

    // Known limitation: next-click actions skip a release outside the window, so the drop-down stays
    // open after such a release and closes on the next click inside the window.
    [Fact]
    public void PushOnRow_ReleasedOutsideTheWindow_StaysOpenUntilTheNextClick()
    {
        ComboBox comboBox = CreateComboBox();
        Push(comboBox.ListBox.ListBoxItems[2].Visual);
        _cursor.Setup(c => c.X).Returns(-50);
        _cursor.Setup(c => c.Y).Returns(-50);
        _cursor.Setup(c => c.XRespectingGumZoomAndBounds()).Returns(-50f);
        _cursor.Setup(c => c.YRespectingGumZoomAndBounds()).Returns(-50f);
        _isDown = false;
        _isClick = true;
        Frame();
        _isClick = false;
        Frame();

        comboBox.IsDropDownOpen.ShouldBeTrue();

        Push(comboBox.ListBox.ListBoxItems[0].Visual);
        Release(comboBox.ListBox.ListBoxItems[0].Visual);

        comboBox.IsDropDownOpen.ShouldBeFalse();
        comboBox.SelectedObject.ShouldBe("Apple");
    }
}
