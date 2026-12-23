using System.Collections.Generic;
using Gum.Automation;
using Gum.Forms.Controls;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A control that reacts to a push elsewhere (a focused TextBox or PasswordBox, an open ComboBox) has at
/// most one action waiting for that push, and none once it lost focus, closed or was removed (#9637).
/// </summary>
public class ClickOffActionQueueTests : BeginnerDriverTestBase
{
    static int PendingCount => InteractiveGue.PendingNextPushActionCount;

    TextBox AddTextBox(string name, int y = 30, bool losesFocusWhenClickedOff = true)
    {
        TextBox textBox = new();
        textBox.Width = 200;
        textBox.X = 20;
        textBox.Y = y;
        textBox.LosesFocusWhenClickedOff = losesFocusWhenClickedOff;
        return AddToRoot(textBox, name);
    }

    void ClickElsewhere()
    {
        Driver.Click(500, 400);
        Driver.Step();
    }

    #region TextBox

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IsFocused_SetEveryFrame_QueuesOneAction(bool losesFocusWhenClickedOff)
    {
        TextBox textBox = AddTextBox("Box", losesFocusWhenClickedOff: losesFocusWhenClickedOff);

        for (int i = 0; i < 20; i++)
        {
            textBox.IsFocused = true;
            textBox.IsFocused = true;
            Driver.Step();
        }

        PendingCount.ShouldBe(1);
        ClickElsewhere();
        textBox.IsFocused.ShouldBe(!losesFocusWhenClickedOff);
        PendingCount.ShouldBe(losesFocusWhenClickedOff ? 0 : 1);
    }

    [Fact]
    public void IsFocused_SetRepeatedlyOnPasswordBox_QueuesOneAction()
    {
        PasswordBox passwordBox = AddToRoot(new PasswordBox(), "Password");

        passwordBox.IsFocused = true;
        passwordBox.IsFocused = true;
        Driver.Step();
        passwordBox.IsFocused = true;

        PendingCount.ShouldBe(1);
    }

    [Fact]
    public void LosesFocusWhenClickedOffFalse_FocusLostAndRegained_KeepsOneActionThroughEveryClick()
    {
        TextBox textBox = AddTextBox("Box", losesFocusWhenClickedOff: false);

        for (int i = 0; i < 5; i++)
        {
            textBox.IsFocused = true;
            Driver.Step();
            ClickElsewhere();
            textBox.IsFocused.ShouldBeTrue();
            PendingCount.ShouldBe(1);

            textBox.IsFocused = false;
            PendingCount.ShouldBe(0);
            Driver.Step();
        }
    }

    [Fact]
    public void Click_OnTextBoxRepeatedly_QueuesOneActionAndKeepsFocus()
    {
        TextBox textBox = AddTextBox("Box");

        for (int i = 0; i < 4; i++)
        {
            Driver.Click("Box");
            Driver.Step();
        }

        textBox.IsFocused.ShouldBeTrue();
        PendingCount.ShouldBe(1);
    }

    [Fact]
    public void Click_BetweenTwoTextBoxes_MovesFocusBothWaysWithOneAction()
    {
        TextBox first = AddTextBox("First");
        TextBox second = AddTextBox("Second", y: 100);

        for (int i = 0; i < 3; i++)
        {
            Driver.Click("First");
            Driver.Step();
            first.IsFocused.ShouldBeTrue();
            second.IsFocused.ShouldBeFalse();
            PendingCount.ShouldBe(1);

            Driver.Click("Second");
            Driver.Step();
            first.IsFocused.ShouldBeFalse();
            second.IsFocused.ShouldBeTrue();
            PendingCount.ShouldBe(1);
        }
    }

    [Fact]
    public void IsFocused_MovedAwayAndBackEveryFrame_ClickElsewhereStillRemovesFocus()
    {
        TextBox first = AddTextBox("First");
        TextBox second = AddTextBox("Second", y: 100);

        void MoveAwayAndBack()
        {
            first.IsFocused = true;
            second.IsFocused = true;
            first.IsFocused = true;
        }

        for (int i = 0; i < 5; i++)
        {
            MoveAwayAndBack();
            Driver.Step();
        }
        PendingCount.ShouldBe(1);

        // The push lands in a frame whose focus already moved away and back.
        Driver.MoveTo(500, 400);
        MoveAwayAndBack();
        Driver.Cursor.SetButton(MouseButton.Primary, held: true);
        Driver.Step();

        first.IsFocused.ShouldBeFalse();
        second.IsFocused.ShouldBeFalse();
        PendingCount.ShouldBe(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Push_ThatSetsFocusFromAnotherControl_KeepsFocus(bool wasFocusedBefore)
    {
        TextBox textBox = AddTextBox("Box");
        Button button = new();
        button.X = 300;
        AddToRoot(button, "Button");
        button.Push += (_, _) => textBox.IsFocused = true;
        if (wasFocusedBefore)
        {
            textBox.IsFocused = true;
            Driver.Step();
            textBox.IsFocused = false;
            Driver.Step();
        }

        Driver.Click("Button");
        Driver.Step();

        textBox.IsFocused.ShouldBeTrue();
        PendingCount.ShouldBe(1);
    }

    [Fact]
    public void Remove_FromRootWhileFocused_LeavesNoAction()
    {
        TextBox textBox = AddTextBox("Box");
        textBox.IsFocused = true;
        Driver.Step();
        PendingCount.ShouldBe(1);

        textBox.RemoveFromRoot();

        PendingCount.ShouldBe(0);
    }

    // Removing a control from a parent other than a root leaves it focused, so its action waits for the
    // next push, which drops it.
    [Fact]
    public void Remove_FromPanelWhileFocused_NextClickDropsTheActionAndFocusingAgainQueuesOne()
    {
        StackPanel panel = AddToRoot(new StackPanel(), "Panel");
        TextBox textBox = new();
        textBox.LosesFocusWhenClickedOff = false;
        panel.AddChild(textBox);
        textBox.IsFocused = true;
        Driver.Step();

        textBox.Visual.Parent = null;
        PendingCount.ShouldBeLessThanOrEqualTo(1);
        ClickElsewhere();
        PendingCount.ShouldBe(0);

        panel.AddChild(textBox);
        textBox.LosesFocusWhenClickedOff = true;
        textBox.IsFocused = true;
        Driver.Step();
        PendingCount.ShouldBe(1);
        ClickElsewhere();
        textBox.IsFocused.ShouldBeFalse();
    }

    #endregion

    #region ComboBox

    [Fact]
    public void ComboBox_OpenedAndClosedRepeatedly_HasOneActionOnlyWhileOpen()
    {
        ComboBox comboBox = AddToRoot(new ComboBox(), "Combo");
        comboBox.Items!.Add("Apple");
        List<int> whileOpen = new();
        List<int> whileClosed = new();

        for (int i = 0; i < 3; i++)
        {
            comboBox.IsDropDownOpen = true;
            whileOpen.Add(PendingCount);
            Driver.Step();
            comboBox.IsDropDownOpen = false;
            whileClosed.Add(PendingCount);
        }

        whileOpen.ShouldBe(new[] { 1, 1, 1 });
        whileClosed.ShouldBe(new[] { 0, 0, 0 });

        comboBox.IsDropDownOpen = true;
        Driver.Step();
        ClickElsewhere();
        comboBox.IsDropDownOpen.ShouldBeFalse();
        PendingCount.ShouldBe(0);
    }

    #endregion
}
