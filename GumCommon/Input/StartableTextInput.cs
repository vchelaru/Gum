using Gum.Forms.Controls;
using Gum.Wireframe;
using System;

namespace Gum.Input;

/// <summary>
/// Text input the platform delivers only between <see cref="StartTextInput"/> and <see cref="StopTextInput"/>, which
/// also open and close an on-screen keyboard (FNA and SDL3, #9524).
/// </summary>
internal interface IStartableTextInput
{
    void StartTextInput();
    void StopTextInput();
}

/// <summary>
/// The platform's text input switch, shared by every keyboard that uses it: on while any of them needs it, so one
/// service losing focus does not stop the typing in another. Text input the game already turned on stays on when Gum
/// is done with it.
/// </summary>
internal sealed class SharedTextInput : IStartableTextInput
{
    private readonly Action _start;
    private readonly Action _stop;
    private readonly Func<bool> _isActive;
    private int _users;
    private bool _wasActiveBeforeStart;

    public SharedTextInput(Action start, Action stop, Func<bool> isActive)
    {
        _start = start;
        _stop = stop;
        _isActive = isActive;
    }

    public void StartTextInput()
    {
        _users++;
        if (_users == 1)
        {
            _wasActiveBeforeStart = _isActive();
            _start();
        }
    }

    public void StopTextInput()
    {
        _users--;
        if (_users == 0 && !_wasActiveBeforeStart)
        {
            _stop();
        }
    }
}

/// <summary>One keyboard's use of an <see cref="IStartableTextInput"/>: on only while a text control has focus.</summary>
internal sealed class FocusedTextInput
{
    private IStartableTextInput? _started;

    /// <summary>Starts <paramref name="textInput"/> for a text control that got focus. Does nothing if already started.</summary>
    public void Show(IStartableTextInput? textInput)
    {
        if (_started == null && textInput != null)
        {
            textInput.StartTextInput();
            _started = textInput;
        }
    }

    /// <summary>Stops text input for a text control that lost focus, unless focus moved to another text control.</summary>
    public void Hide()
    {
        // CurrentInputReceiver is already the new control while the old one loses focus. Staying on keeps an
        // on-screen keyboard from closing and reopening.
        if (InteractiveGue.CurrentInputReceiver is not TextBoxBase)
        {
            Stop();
        }
    }

    /// <summary>Stops text input whatever has focus, for a keyboard that is replaced or disposed.</summary>
    public void Stop()
    {
        _started?.StopTextInput();
        _started = null;
    }
}
