using Gum.Input;
using Microsoft.Xna.Framework.Input;
using System;
using System.Collections.Generic;
using System.Linq;
using Keyboard = Gum.Input.Keyboard;

namespace MonoGameGum.Tests.Input;

/// <summary>
/// Stands in for a desktop game window: raises key and text events in the order SDL does (key down, its
/// text, key up) and reports the held keys the way <c>Keyboard.GetState</c> would. Everything pressed
/// between two <c>Keyboard.Activity</c> calls happened during one frame.
/// </summary>
internal sealed class FakeGameWindowInput : IWindowTextInputSource, IWindowKeyEventSource
{
    private readonly HashSet<Keys> _held = new HashSet<Keys>();
    private Action<char>? _onCharacter;
    private Action<Keys, bool>? _onKey;

    public bool HasKeySubscriber => _onKey != null;

    public Keyboard CreateKeyboard()
    {
        Keyboard keyboard = new Keyboard(this, this);
        keyboard.KeyboardStateProcessor.ReadKeyboardState = () => new KeyboardState(_held.ToArray());
        return keyboard;
    }

    void IWindowTextInputSource.Subscribe(Action<char> onCharacter) => _onCharacter += onCharacter;

    void IWindowTextInputSource.Unsubscribe(Action<char> onCharacter) => _onCharacter -= onCharacter;

    void IWindowKeyEventSource.Subscribe(Action<Keys, bool> onKey) => _onKey += onKey;

    void IWindowKeyEventSource.Unsubscribe(Action<Keys, bool> onKey) => _onKey -= onKey;

    public void Down(Keys key)
    {
        _held.Add(key);
        _onKey?.Invoke(key, true);
        if (GetCharacter(key) is char character)
        {
            _onCharacter?.Invoke(character);
        }
    }

    public void Up(Keys key)
    {
        _held.Remove(key);
        _onKey?.Invoke(key, false);
    }

    public void Tap(params Keys[] keys)
    {
        foreach (Keys key in keys)
        {
            Down(key);
            Up(key);
        }
    }

    /// <summary>Taps <paramref name="keys"/> while <paramref name="modifier"/> is held.</summary>
    public void Chord(Keys modifier, params Keys[] keys)
    {
        Down(modifier);
        Tap(keys);
        Up(modifier);
    }

    /// <summary>The window loses focus with keys down, and no key-up is ever reported for them.</summary>
    public void LoseFocusWithoutKeyUps() => _held.Clear();

    private char? GetCharacter(Keys key)
    {
        if (_held.Contains(Keys.LeftControl))
        {
            return null;
        }
        return key switch
        {
            >= Keys.A and <= Keys.Z => (char)((int)key + (_held.Contains(Keys.LeftShift) ? 0 : 32)),
            >= Keys.D0 and <= Keys.D9 => (char)key,
            Keys.Space => ' ',
            Keys.Back => '\b',
            Keys.Tab => '\t',
            Keys.Enter => '\r',
            Keys.Escape => (char)27,
            Keys.Delete => (char)127,
            _ => null,
        };
    }
}
