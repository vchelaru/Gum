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
/// On a platform whose text input has to be started (FNA), it is on only while a text control has focus,
/// because it also opens the on-screen keyboard (#9524).
/// </summary>
public class KeyboardTextInputFocusTests : BaseTestClass
{
    private readonly IInputReceiverKeyboard? _originalKeyboard = FormsUtilities.Keyboard;
    private readonly FakeStartableTextInput _window = new FakeStartableTextInput();
    private readonly Keyboard _keyboard;

    public KeyboardTextInputFocusTests()
    {
        _keyboard = new Keyboard(_window);
        FormsUtilities.SetKeyboard(_keyboard);
    }

    public override void Dispose()
    {
        InteractiveGue.CurrentInputReceiver = null;
        if (_originalKeyboard != null)
        {
            FormsUtilities.SetKeyboard(_originalKeyboard);
        }
        base.Dispose();
    }

    private sealed class FakeStartableTextInput : IStartableTextInputSource
    {
        private readonly SharedTextInput? _shared;
        private Action<char>? _onCharacter;

        public FakeStartableTextInput(SharedTextInput? shared = null) => _shared = shared;

        public List<string> Calls { get; } = new List<string>();

        public void Subscribe(Action<char> onCharacter) => _onCharacter += onCharacter;

        public void Unsubscribe(Action<char> onCharacter) => _onCharacter -= onCharacter;

        public void StartTextInput()
        {
            Calls.Add("start");
            _shared?.StartTextInput();
        }

        public void StopTextInput()
        {
            Calls.Add("stop");
            _shared?.StopTextInput();
        }

        public void Type(char character) => _onCharacter?.Invoke(character);
    }

    public static TheoryData<Type> TextControls => new TheoryData<Type> { typeof(TextBox), typeof(PasswordBox) };

    [Theory]
    [MemberData(nameof(TextControls))]
    public void Focus_OnTextControl_RunsTextInputOnlyWhileFocused(Type controlType)
    {
        TextBoxBase control = (TextBoxBase)Activator.CreateInstance(controlType)!;
        control.AddToRoot();
        _window.Calls.ShouldBeEmpty("because no text control has focus yet");

        control.IsFocused = true;
        _window.Calls.ShouldBe(new[] { "start" });
        _window.Type('a');
        _keyboard.Activity(1);
        _keyboard.GetStringTyped().ShouldBe("a");

        control.IsFocused = false;
        _window.Calls.ShouldBe(new[] { "start", "stop" });
    }

    [Fact]
    public void Focus_OnButton_DoesNotStartTextInput()
    {
        Button button = new Button();
        button.AddToRoot();

        button.IsFocused = true;

        _window.Calls.ShouldBeEmpty();
    }

    [Fact]
    public void Focus_MovedToAnotherTextControl_KeepsTextInputOn()
    {
        TextBox first = new TextBox();
        first.AddToRoot();
        PasswordBox second = new PasswordBox();
        second.AddToRoot();
        first.IsFocused = true;

        second.IsFocused = true;
        first.IsFocused.ShouldBeFalse();
        InteractiveGue.CurrentInputReceiver = first;

        _window.Calls.ShouldBe(new[] { "start" });
    }

    [Fact]
    public void Focus_MovedToButton_StopsTextInput()
    {
        TextBox textBox = new TextBox();
        textBox.AddToRoot();
        Button button = new Button();
        button.AddToRoot();
        textBox.IsFocused = true;

        button.IsFocused = true;

        _window.Calls.ShouldBe(new[] { "start", "stop" });
    }

    [Fact]
    public void Focus_RefusedByDisabledTextControl_StopsTextInput()
    {
        TextBox textBox = new TextBox();
        textBox.AddToRoot();
        TextBox disabled = new TextBox();
        disabled.AddToRoot();
        disabled.IsEnabled = false;
        textBox.IsFocused = true;

        // What a click on the disabled TextBox does.
        InteractiveGue.CurrentInputReceiver = disabled;

        InteractiveGue.CurrentInputReceiver.ShouldBeNull();
        _window.Calls.ShouldBe(new[] { "start", "stop" });
    }

    public static TheoryData<string> WaysToLoseTheControl =>
        new TheoryData<string> { "hide", "hide parent", "disable", "remove", "remove parent", "clear root" };

    [Theory]
    [MemberData(nameof(WaysToLoseTheControl))]
    public void FocusedTextControl_NoLongerUsable_StopsTextInput(string way)
    {
        StackPanel panel = new StackPanel();
        panel.AddToRoot();
        TextBox textBox = new TextBox();
        panel.AddChild(textBox);
        textBox.IsFocused = true;

        switch (way)
        {
            case "hide": textBox.IsVisible = false; break;
            case "hide parent": panel.IsVisible = false; break;
            case "disable": textBox.IsEnabled = false; break;
            case "remove": panel.RemoveChild(textBox); break;
            case "remove parent": panel.RemoveFromRoot(); break;
            case "clear root": Gum.GumService.Default.Root.Children.Clear(); break;
        }
        Gum.GumService.Default.Update(new Microsoft.Xna.Framework.GameTime());

        _window.Calls.ShouldBe(new[] { "start", "stop" });
    }

    [Fact]
    public void FocusedTextControl_MovedToAnotherParent_KeepsFocusAndTextInput()
    {
        StackPanel from = new StackPanel();
        from.AddToRoot();
        StackPanel to = new StackPanel();
        to.AddToRoot();
        TextBox textBox = new TextBox();
        from.AddChild(textBox);
        textBox.IsFocused = true;

        from.RemoveChild(textBox);
        to.AddChild(textBox);
        Gum.GumService.Default.Update(new Microsoft.Xna.Framework.GameTime());

        textBox.IsFocused.ShouldBeTrue();
        _window.Calls.ShouldBe(new[] { "start" });
    }

    [Fact]
    public void SetKeyboard_WhileTextControlIsFocused_MovesTextInputToTheInstalledKeyboard()
    {
        TextBox textBox = new TextBox();
        textBox.AddToRoot();
        textBox.IsFocused = true;

        FormsUtilities.SetKeyboard(new Mock<IInputReceiverKeyboard>().Object);
        _window.Calls.ShouldBe(new[] { "start", "stop" });

        FormsUtilities.SetKeyboard(_keyboard);
        _window.Calls.ShouldBe(new[] { "start", "stop", "start" });
    }

    [Fact]
    public void StopWindowTextInput_WhileTextControlIsFocused_StopsTextInput()
    {
        TextBox textBox = new TextBox();
        textBox.AddToRoot();
        textBox.IsFocused = true;

        // What GumService.Uninitialize does to the installed keyboard.
        _keyboard.StopWindowTextInput();

        _window.Calls.ShouldBe(new[] { "start", "stop" });
    }

    [Fact]
    public void SharedTextInput_TwoKeyboards_StaysOnUntilBothStop()
    {
        List<string> platformCalls = new List<string>();
        SharedTextInput shared = new SharedTextInput(
            () => platformCalls.Add("start"), () => platformCalls.Add("stop"), isActive: () => false);
        FakeStartableTextInput firstWindow = new FakeStartableTextInput(shared);
        FakeStartableTextInput secondWindow = new FakeStartableTextInput(shared);
        IInputReceiverKeyboard first = new Keyboard(firstWindow);
        IInputReceiverKeyboard second = new Keyboard(secondWindow);

        first.ShowKeyboard();
        second.ShowKeyboard();
        first.HideKeyboard();
        platformCalls.ShouldBe(new[] { "start" });

        second.HideKeyboard();
        platformCalls.ShouldBe(new[] { "start", "stop" });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SharedTextInput_AfterFocusLeaves_IsOnOnlyIfTheGameTurnedItOn(bool gameTurnedItOn)
    {
        bool isActive = gameTurnedItOn;
        SharedTextInput shared = new SharedTextInput(() => isActive = true, () => isActive = false, () => isActive);
        FormsUtilities.SetKeyboard(new Keyboard(new FakeStartableTextInput(shared)));
        TextBox textBox = new TextBox();
        textBox.AddToRoot();

        // Twice, so what Gum remembers from the first focus does not leak into the second.
        for (int i = 0; i < 2; i++)
        {
            textBox.IsFocused = true;
            isActive.ShouldBeTrue();

            textBox.IsFocused = false;
            isActive.ShouldBe(gameTurnedItOn);
        }
    }
}
