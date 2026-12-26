using System.Collections.Generic;
using GumKeys = Gum.Forms.Input.Keys;

namespace Gum.Input;

/// <summary>
/// A <see cref="TablePolledKeyboard{TDeviceKey}"/> for an engine that reports key presses and releases as events
/// rather than a device to poll (SDL3, Godot). The host calls <see cref="SetKey"/> from its event handler.
/// </summary>
/// <typeparam name="TDeviceKey">The host engine's key type.</typeparam>
public abstract class EventKeyboard<TDeviceKey> : TablePolledKeyboard<TDeviceKey>
{
    private readonly HashSet<TDeviceKey> _held = new HashSet<TDeviceKey>();

    // Keys pressed since the last poll. A key released before that poll still reads as down for one frame.
    private HashSet<TDeviceKey> _pressedSincePoll = new HashSet<TDeviceKey>();
    private HashSet<TDeviceKey> _pressedBeforePoll = new HashSet<TDeviceKey>();

    /// <summary>Creates a keyboard with no key held that polls the keys in <paramref name="gumToDevice"/>.</summary>
    protected EventKeyboard(IReadOnlyDictionary<GumKeys, TDeviceKey> gumToDevice) : base(gumToDevice)
    {
    }

    /// <summary>Applies a key press (or its repeat) or release.</summary>
    protected void SetKey(TDeviceKey key, bool isDown)
    {
        if (isDown)
        {
            if (_held.Add(key))
            {
                _pressedSincePoll.Add(key);
            }
        }
        else
        {
            _held.Remove(key);
        }
    }

    /// <summary>Releases every key, for a window that lost focus: the engine may report no release for them.</summary>
    protected void ReleaseKeys()
    {
        _held.Clear();
        _pressedSincePoll.Clear();
    }

    /// <inheritdoc/>
    protected override void BeginPoll()
    {
        (_pressedBeforePoll, _pressedSincePoll) = (_pressedSincePoll, _pressedBeforePoll);
        _pressedSincePoll.Clear();
    }

    /// <inheritdoc/>
    protected override bool IsDeviceKeyPressed(TDeviceKey deviceKey) =>
        _held.Contains(deviceKey) || _pressedBeforePoll.Contains(deviceKey);
}
