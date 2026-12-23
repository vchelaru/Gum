using Gum.DataTypes.Variables;
using Gum.Wireframe;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Microsoft.Xna.Framework.Input;
using MonoGameGum.Tests.Input;
using Gum.Input;
using Moq;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Xunit;
using GamePad = Gum.Input.GamePad;

namespace MonoGameGum.Tests.Forms;
public class ButtonTests : BaseTestClass
{
    // Issue #5406: a render-only host (SkiaGum, headless SVG export) has no cursor, so building and
    // updating a Button must not dereference one; only the enabled/focused states apply.
    [Fact]
    public void UpdateState_WithNoMainCursor_ShouldUseEnabledAndFocusStatesOnly()
    {
        FrameworkElement.MainCursor = null!;
        Button button = new();
        string lastStateSet = string.Empty;
        foreach (string stateName in new[] { FrameworkElement.EnabledStateName, FrameworkElement.DisabledStateName, FrameworkElement.FocusedStateName })
        {
            button.GetState(stateName).Apply = () => lastStateSet = stateName;
        }

        button.IsEnabled = false;
        lastStateSet.ShouldBe(FrameworkElement.DisabledStateName);

        button.IsEnabled = true;
        button.IsFocused = true;
        lastStateSet.ShouldBe(FrameworkElement.FocusedStateName);

        button.IsFocused = false;
        lastStateSet.ShouldBe(FrameworkElement.EnabledStateName);
    }

    [Fact]
    public void Constructor_ShouldAssignVisual()
    {
        Button button = new();

        button.Visual.ShouldNotBeNull();

        button.Visual.ShouldBeOfType<Gum.Forms.DefaultVisuals.V3.ButtonVisual>();
    }

    [Fact]
    public void Visual_HasEvents_ShouldBeTrue()
    {
        Button sut = new();
        sut.Visual.HasEvents.ShouldBeTrue();
    }

    [Fact]
    public void UpdateState_ShouldSetPushed_IfPushedWithKeyboard()
    {
        bool wasApplied = false;
        Button button = new();
        button.IsFocused = true;

        var buttonState = button.GetState(FrameworkElement.PushedStateName);
        buttonState.Clear();
        buttonState.Apply = () =>
        {
            // just to make sure it gets called
            wasApplied = true;
        };

        var keyboard = new Mock<IInputReceiverKeyboardMonoGame>();
        // KeyCombo.IsComboPushed now routes through the shared Gum.Forms.Input.Keys overload.
        keyboard.As<Gum.Wireframe.IInputReceiverKeyboard>()
            .Setup(k => k.KeyPushed(Gum.Forms.Input.Keys.Enter))
            .Returns(true);
        keyboard.As<Gum.Wireframe.IInputReceiverKeyboard>()
            .Setup(k => k.KeyDown(Gum.Forms.Input.Keys.Enter))
            .Returns(true);
        FrameworkElement.KeyboardsForUiControl.Add(keyboard.Object);

        button.OnFocusUpdate();
        button.UpdateState();

        wasApplied.ShouldBeTrue();
    }


    [Fact]
    public void UpdateState_ShouldNotSetPushed_IfKeyboardDownNoPush()
    {
        bool wasApplied = false;
        Button button = new();
        button.IsFocused = true;

        var buttonState = button.GetState(FrameworkElement.PushedStateName);
        buttonState.Clear();
        buttonState.Apply = () =>
        {
            // just to make sure it gets called
            wasApplied = true;
        };

        var keyboard = new Mock<IInputReceiverKeyboardMonoGame>();
        keyboard.As<Gum.Wireframe.IInputReceiverKeyboard>()
            .Setup(k => k.KeyPushed(Gum.Forms.Input.Keys.Enter))
            .Returns(false);
        keyboard.As<Gum.Wireframe.IInputReceiverKeyboard>()
            .Setup(k => k.KeyDown(Gum.Forms.Input.Keys.Enter))
            .Returns(true);
        FrameworkElement.KeyboardsForUiControl.Add(keyboard.Object);

        button.OnFocusUpdate();
        button.UpdateState();

        wasApplied.ShouldBeFalse();
    }

    [Fact]
    public void PerformClick_WhenEnabled_ShouldRaiseClick()
    {
        Button button = new();
        int clickCount = 0;
        button.Click += (_, _) => clickCount++;

        button.PerformClick();

        clickCount.ShouldBe(1);
    }

    [Fact]
    public void PerformClick_WhenDisabled_ShouldNotRaiseClick()
    {
        Button button = new();
        int clickCount = 0;
        button.Click += (_, _) => clickCount++;
        button.IsEnabled = false;

        button.PerformClick();

        clickCount.ShouldBe(0);
    }

    [Fact]
    public void PerformClick_WhenParentDisabled_ShouldNotRaiseClick()
    {
        StackPanel parent = new();
        Button button = new();
        parent.AddChild(button);
        int clickCount = 0;
        button.Click += (_, _) => clickCount++;
        parent.IsEnabled = false;

        button.PerformClick();

        clickCount.ShouldBe(0);
    }

    [Fact]
    public void OnFocusUpdate_ShouldClickOnEnter()
    {
        Button button = new ();
        var wasClicked = false;
        button.Click += (sender, args) => wasClicked = true;
        FrameworkElement.KeyboardsForUiControl.Clear();

        var mockKeyboard = new Mock<IInputReceiverKeyboardMonoGame>();
        mockKeyboard.As<Gum.Wireframe.IInputReceiverKeyboard>()
            .Setup(k => k.KeyPushed(Gum.Forms.Input.Keys.Enter))
            .Returns(true);


        FrameworkElement.KeyboardsForUiControl.Add(mockKeyboard.Object);

        button.OnFocusUpdate();

        wasClicked.ShouldBeTrue();
    }

    [Fact]
    public void OnFocusUpdate_ShouldPushOnEnter()
    {
        Button button = new();
        var wasPushed = false;
        button.Push += (sender, args) => wasPushed = true;
        FrameworkElement.KeyboardsForUiControl.Clear();

        var mockKeyboard = new Mock<IInputReceiverKeyboardMonoGame>();
        mockKeyboard.As<Gum.Wireframe.IInputReceiverKeyboard>()
            .Setup(k => k.KeyPushed(Gum.Forms.Input.Keys.Enter))
            .Returns(true);

        FrameworkElement.KeyboardsForUiControl.Add(mockKeyboard.Object);

        button.OnFocusUpdate();

        wasPushed.ShouldBeTrue();
    }

#if !SKIA_LINKED_TESTS // uses Microsoft.Xna GamePadState; Skia twin in GamepadLinkedGapTests
    [Fact]
    public void OnFocusUpdate_ShouldPushOnGamepadClickButton()
    {
        Button button = new();
        button.IsFocused = true;
        var wasPushed = false;
        button.Push += (sender, args) => wasPushed = true;

        GamePad gamepad = new();
        gamepad.Activity(new GamePadState(), 0);

        var pressedState = new GamePadState(
            new GamePadThumbSticks(new Microsoft.Xna.Framework.Vector2(0, 0), new Microsoft.Xna.Framework.Vector2(0, 0)),
            new GamePadTriggers(0, 0),
            new GamePadButtons(Buttons.A),
            new GamePadDPad(
                ButtonState.Released,
                ButtonState.Released,
                ButtonState.Released,
                ButtonState.Released));

        InteractiveGue.CurrentGameTime = 1;
        gamepad.Activity(pressedState, 1);
        FrameworkElement.GamePadsForUiControl.Add(gamepad);

        button.OnFocusUpdate();

        wasPushed.ShouldBeTrue();
    }
#endif

    [Fact]
    public void OnFocusUpdate_ShouldNotClick_OnNonEnterKeyboardPresses()
    {

        Button button = new();
        var wasClicked = false;
        button.Click += (sender, args) => wasClicked = true;

        var mockKeyboard = new Mock<IInputReceiverKeyboardMonoGame>();
        mockKeyboard.As<Gum.Wireframe.IInputReceiverKeyboard>()
            .Setup(k => k.KeyPushed(Gum.Forms.Input.Keys.Space))
            .Returns(true);

        mockKeyboard.As<Gum.Wireframe.IInputReceiverKeyboard>()
            .Setup(k => k.KeyPushed(Gum.Forms.Input.Keys.Right))
            .Returns(true);

        FrameworkElement.KeyboardsForUiControl.Add(mockKeyboard.Object);

        button.OnFocusUpdate();

        wasClicked.ShouldBeFalse();
    }

    [Fact]
    public void OnFocusUpdate_ShouldClick_CustomClickCombo()
    {
        Button button = new();
        var wasClicked = false;
        button.Click += (sender, args) => wasClicked = true;

        var mockKeyboard = new Mock<IInputReceiverKeyboardMonoGame>();
        mockKeyboard.As<Gum.Wireframe.IInputReceiverKeyboard>()
            .Setup(k => k.KeyPushed(Gum.Forms.Input.Keys.Space))
            .Returns(true);

        FrameworkElement.ClickCombos.Add(new KeyCombo
        {
            PushedKey = Gum.Forms.Input.Keys.Space
        });

        FrameworkElement.KeyboardsForUiControl.Add(mockKeyboard.Object);

        button.OnFocusUpdate();

        wasClicked.ShouldBeTrue();
    }

    [Fact]
    public void PushedState_ShouldDependOnKeyCombos()
    {
        FrameworkElement.ClickCombos = new List<KeyCombo>
        {
            new KeyCombo
            {
                PushedKey = Gum.Forms.Input.Keys.Space
            }
        };

        string lastStateSet = string.Empty;
        Button button = new();
        button.IsFocused = true;

        AssignLastSetInState(button.GetState(FrameworkElement.EnabledStateName));
        AssignLastSetInState(button.GetState(FrameworkElement.HighlightedStateName));
        AssignLastSetInState(button.GetState(FrameworkElement.PushedStateName));
        AssignLastSetInState(button.GetState(FrameworkElement.FocusedStateName));

        var mockKeyboard = new Mock<IInputReceiverKeyboardMonoGame>();


        // KeyCombo.IsComboPushed / IsComboDown now route through the Gum.Forms.Input.Keys overload.
        mockKeyboard.As<Gum.Wireframe.IInputReceiverKeyboard>()
            .Setup(k => k.KeyPushed(Gum.Forms.Input.Keys.Space))
            .Returns(true);
        mockKeyboard.As<Gum.Wireframe.IInputReceiverKeyboard>()
            .Setup(k => k.KeyDown(Gum.Forms.Input.Keys.Space))
            .Returns(true);

        FrameworkElement.KeyboardsForUiControl.Add(mockKeyboard.Object);

        button.OnFocusUpdate();

        lastStateSet.ShouldBe(FrameworkElement.PushedStateName, "Because the space key was pushed and is down");


        mockKeyboard.As<Gum.Wireframe.IInputReceiverKeyboard>()
            .Setup(k => k.KeyPushed(Gum.Forms.Input.Keys.Space))
            .Returns(false);

        button.UpdateState();

        lastStateSet.ShouldBe(FrameworkElement.PushedStateName, "Becuse the button is still focused and the click button is pushed");


        mockKeyboard.As<Gum.Wireframe.IInputReceiverKeyboard>()
            .Setup(k => k.KeyReleased(Gum.Forms.Input.Keys.Space))
            .Returns(true);
        mockKeyboard.As<Gum.Wireframe.IInputReceiverKeyboard>()
            .Setup(k => k.KeyDown(Gum.Forms.Input.Keys.Space))
            .Returns(false);

        button.OnFocusUpdate();

        lastStateSet.ShouldBe(FrameworkElement.FocusedStateName, "Because the space key was released and not down, but this button has fous");

        //------------------------------internal methods------------------------------

        void AssignLastSetInState(StateSave stateSave)
        {
            stateSave.Apply = () =>
            {
                lastStateSet = stateSave.Name;
            };
        }
    }

    [Fact]
    public void ClickCombo_ModifierPressedAfterPush_StillLeavesPushedStateOnRelease()
    {
        string lastStateSet = string.Empty;
        Button button = new();
        button.IsFocused = true;
        foreach (string stateName in new[] { FrameworkElement.EnabledStateName, FrameworkElement.HighlightedStateName, FrameworkElement.PushedStateName, FrameworkElement.FocusedStateName })
        {
            StateSave stateSave = button.GetState(stateName);
            stateSave.Apply = () => lastStateSet = stateSave.Name;
        }
        var mockKeyboard = new Mock<IInputReceiverKeyboardMonoGame>();
        var keyboard = mockKeyboard.As<Gum.Wireframe.IInputReceiverKeyboard>();
        FrameworkElement.KeyboardsForUiControl.Add(mockKeyboard.Object);
        keyboard.Setup(k => k.KeyPushed(Gum.Forms.Input.Keys.Enter)).Returns(true);
        keyboard.Setup(k => k.KeyDown(Gum.Forms.Input.Keys.Enter)).Returns(true);

        button.OnFocusUpdate();
        lastStateSet.ShouldBe(FrameworkElement.PushedStateName);

        // Ctrl arrives while Enter is still held, then Enter is released.
        keyboard.Setup(k => k.KeyPushed(Gum.Forms.Input.Keys.Enter)).Returns(false);
        keyboard.Setup(k => k.KeyDown(Gum.Forms.Input.Keys.LeftControl)).Returns(true);
        button.UpdateState();
        lastStateSet.ShouldBe(FrameworkElement.PushedStateName);

        keyboard.Setup(k => k.KeyDown(Gum.Forms.Input.Keys.Enter)).Returns(false);
        keyboard.Setup(k => k.KeyReleased(Gum.Forms.Input.Keys.Enter)).Returns(true);
        button.OnFocusUpdate();

        lastStateSet.ShouldBe(FrameworkElement.FocusedStateName);
    }

    [Theory]
    [InlineData(typeof(Button))]
    [InlineData(typeof(ToggleButton))]
    [InlineData(typeof(CheckBox))]
    [InlineData(typeof(RadioButton))]
    public void Click_SenderIsTheControl(Type controlType)
    {
        // RadioButton's constructor has only an optional parameter.
        Gum.Forms.Controls.Primitives.ButtonBase control = controlType == typeof(RadioButton)
            ? new RadioButton()
            : (Gum.Forms.Controls.Primitives.ButtonBase)Activator.CreateInstance(controlType)!;
        List<object> controlSenders = new List<object>();
        List<object> visualSenders = new List<object>();
        control.Click += (sender, _) => controlSenders.Add(sender!);
        control.Visual.Click += (sender, _) => visualSenders.Add(sender!);

        control.Visual.CallClick();
        control.PerformClick();

        controlSenders.ShouldBe(new object[] { control, control });
        // PerformClick does not go through the visual.
        visualSenders.ShouldBe(new object[] { control.Visual });
    }
}
