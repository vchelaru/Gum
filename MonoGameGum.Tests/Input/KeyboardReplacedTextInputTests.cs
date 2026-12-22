using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Input;
using Gum.Wireframe;
using Moq;
using Shouldly;
using System;
using System.Collections.Generic;
using Xunit;
using Keyboard = Gum.Input.Keyboard;

namespace MonoGameGum.Tests.Input;

/// <summary>
/// A keyboard replaced through <see cref="FormsUtilities.SetKeyboard"/> stops receiving the window's text
/// input, and installing it again subscribes it again (#9438).
/// </summary>
public class KeyboardReplacedTextInputTests : BaseTestClass
{
    private readonly IInputReceiverKeyboard? _originalKeyboard = FormsUtilities.Keyboard;

    public override void Dispose()
    {
        BrowserInputEvents.Default.Detach();
        if (_originalKeyboard != null)
        {
            FormsUtilities.SetKeyboard(_originalKeyboard);
        }
        base.Dispose();
    }

    private sealed class FakeWindowTextInput : IWindowTextInputSource
    {
        private readonly List<Action<char>> _subscribers = new();

        public int SubscriberCount => _subscribers.Count;

        public void Subscribe(Action<char> onCharacter) => _subscribers.Add(onCharacter);

        public void Unsubscribe(Action<char> onCharacter) => _subscribers.Remove(onCharacter);

        public void Type(string text)
        {
            foreach (char character in text)
            {
                foreach (Action<char> subscriber in _subscribers.ToArray())
                {
                    subscriber(character);
                }
            }
        }
    }

    [Fact]
    public void SetKeyboard_ReplacedKeyboard_StopsReceivingWindowTextInputUntilInstalledAgain()
    {
        FakeWindowTextInput window = new FakeWindowTextInput();
        Keyboard replaced = new Keyboard(window);
        FormsUtilities.SetKeyboard(replaced);

        FormsUtilities.SetKeyboard(new Mock<IInputReceiverKeyboard>().Object);
        window.Type("hello world");
        replaced.Activity(1);

        window.SubscriberCount.ShouldBe(0, "because the window must not keep a replaced keyboard alive");
        replaced.GetStringTyped().ShouldBe("", "because text typed after the replacement belongs to the new keyboard");

        FormsUtilities.SetKeyboard(replaced);
        window.Type("hi");
        replaced.Activity(2);

        window.SubscriberCount.ShouldBe(1);
        replaced.GetStringTyped().ShouldBe("hi");
    }

    [Fact]
    public void SetKeyboard_ReplacedKeyboard_StopsReceivingBrowserKeyEventsUntilInstalledAgain()
    {
        Keyboard replaced = new Keyboard(new FakeWindowTextInput());
        BrowserInputEvents.Default.Attach(replaced);
        FormsUtilities.SetKeyboard(replaced);

        FormsUtilities.SetKeyboard(new Mock<IInputReceiverKeyboard>().Object);

        BrowserInputEvents.Default.DetachKeyboard(replaced).ShouldBeFalse(
            "because the browser must not keep feeding a replaced keyboard");

        FormsUtilities.SetKeyboard(replaced);

        BrowserInputEvents.Default.DetachKeyboard(replaced).ShouldBeTrue(
            "because installing the keyboard again restores the browser feed it had");
    }

    [Fact]
    public void SetKeyboard_SameKeyboardAgain_KeepsReceivingWindowTextInput()
    {
        FakeWindowTextInput window = new FakeWindowTextInput();
        Keyboard keyboard = new Keyboard(window);
        FormsUtilities.SetKeyboard(keyboard);

        FormsUtilities.SetKeyboard(keyboard);
        window.Type("a");
        keyboard.Activity(1);

        window.SubscriberCount.ShouldBe(1);
        keyboard.GetStringTyped().ShouldBe("a");
    }
}
