#if !SKIA_LINKED_TESTS
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Wireframe;
using Microsoft.Xna.Framework.Input;
using Moq;
using MonoGameGum.Tests.Input;
using Shouldly;
using System;
using Xunit;
using GamePad = Gum.Input.GamePad;
using GamepadButton = Gum.Input.GamepadButton;

namespace MonoGameGum.Tests.Forms;

// SPIKE (#8757): child-first gamepad button routing.
public class GamepadButtonRoutingTests : BaseTestClass
{
    private class ShoulderConsumingButton : Button, IGamepadButtonReceiver
    {
        public int Count;
        public void OnGamepadButtonPushed(GamepadButtonRoutedEventArgs args)
        {
            if (args.Button == GamepadButton.RightShoulder || args.Button == GamepadButton.LeftShoulder)
            {
                Count++;
                args.Handled = true;
            }
        }
    }

    private static GamePad PushOnFrame(Buttons buttons, GamePadDPad dpad = default)
    {
        GamePad gamepad = new();
        InteractiveGue.CurrentGameTime = 0;
        gamepad.Activity(new GamePadState(), 0);
        InteractiveGue.CurrentGameTime = 1;
        gamepad.Activity(new GamePadState(new GamePadThumbSticks(), new GamePadTriggers(), new GamePadButtons(buttons), dpad), 1);
        FrameworkElement.GamePadsForUiControl.Add(gamepad);
        return gamepad;
    }

    private static void RunFrame(TabControl tabControl)
    {
        Mock<ICursor> cursor = new();
        Mock<IInputReceiverKeyboard> keyboard = new();
        tabControl.Visual.DoUiActivityRecursively(cursor.Object, keyboard.Object, 1);
    }

    [Fact]
    public void RightShoulder_FromButtonInPage_ShouldSwitchTabAndFocusNewPage()
    {
        TabControl tabControl = new();
        Button first = new();
        Button second = new();
        tabControl.AddTab("A", first);
        tabControl.AddTab("B", second);
        tabControl.AddToRoot();
        tabControl.SelectedIndex = 0;
        first.IsFocused = true;
        PushOnFrame(Buttons.RightShoulder);

        RunFrame(tabControl);

        tabControl.SelectedIndex.ShouldBe(1);
        InteractiveGue.CurrentInputReceiver.ShouldBe(second);
        first.IsFocused.ShouldBeFalse();
    }

    [Fact]
    public void LeftShoulder_FromButtonInPage_ShouldSwitchBack()
    {
        TabControl tabControl = new();
        Button first = new();
        Button second = new();
        tabControl.AddTab("A", first);
        tabControl.AddTab("B", second);
        tabControl.AddToRoot();
        tabControl.SelectedIndex = 0;
        tabControl.SelectedIndex = 1;
        second.IsFocused = true;
        PushOnFrame(Buttons.LeftShoulder);

        RunFrame(tabControl);

        tabControl.SelectedIndex.ShouldBe(0);
        InteractiveGue.CurrentInputReceiver.ShouldBe(first);
    }

    [Fact]
    public void RightShoulder_ShouldStayWithFocusedControl_WhenItHandlesIt()
    {
        TabControl tabControl = new();
        ShoulderConsumingButton consumer = new();
        tabControl.AddTab("A", consumer);
        tabControl.AddTab("B", new Button());
        tabControl.AddToRoot();
        tabControl.SelectedIndex = 0;
        consumer.IsFocused = true;
        PushOnFrame(Buttons.RightShoulder);

        RunFrame(tabControl);

        consumer.Count.ShouldBe(1);
        tabControl.SelectedIndex.ShouldBe(0);
        InteractiveGue.CurrentInputReceiver.ShouldBe(consumer);
    }

    [Fact]
    public void RightShoulder_ShouldDoNothing_WhenNextTabButtonIsNull()
    {
        TabControl tabControl = new();
        Button first = new();
        tabControl.AddTab("A", first);
        tabControl.AddTab("B", new Button());
        tabControl.AddToRoot();
        tabControl.SelectedIndex = 0;
        tabControl.NextTabGamepadButton = null;
        first.IsFocused = true;
        PushOnFrame(Buttons.RightShoulder);

        RunFrame(tabControl);

        tabControl.SelectedIndex.ShouldBe(0);
        InteractiveGue.CurrentInputReceiver.ShouldBe(first);
    }

    [Fact]
    public void DPadRight_OnSliderInPage_ShouldChangeValueAndNotTab()
    {
        TabControl tabControl = new();
        Slider slider = new() { Minimum = 0, Maximum = 10, Value = 5, SmallChange = 1 };
        tabControl.AddTab("A", slider);
        tabControl.AddTab("B", new Button());
        tabControl.AddToRoot();
        tabControl.SelectedIndex = 0;
        slider.IsFocused = true;
        PushOnFrame(0, new GamePadDPad(ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Pressed));

        RunFrame(tabControl);

        slider.Value.ShouldBe(6);
        tabControl.SelectedIndex.ShouldBe(0);
        InteractiveGue.CurrentInputReceiver.ShouldBe(slider);
    }

    [Fact]
    public void RouteButtonPushes_ShouldNotAllocate()
    {
        TabControl tabControl = new();
        ShoulderConsumingButton consumer = new();
        tabControl.AddTab("A", consumer);
        tabControl.AddTab("B", new Button());
        tabControl.AddToRoot();
        tabControl.SelectedIndex = 0;
        consumer.IsFocused = true;
        PushOnFrame(Buttons.RightShoulder);
        GamepadButtonRouter.RouteButtonPushes(consumer); // warm up

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            GamepadButtonRouter.RouteButtonPushes(consumer);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        consumer.Count.ShouldBe(1001);
        allocated.ShouldBe(0);
    }
}
#endif
