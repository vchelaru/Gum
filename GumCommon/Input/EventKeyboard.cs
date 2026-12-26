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

    /// <summary>Creates a keyboard with no key held that polls the keys in <paramref name="gumToDevice"/>.</summary>
    protected EventKeyboard(IReadOnlyDictionary<GumKeys, TDeviceKey> gumToDevice) : base(gumToDevice)
    {
    }

    /// <summary>Applies a key press (or its repeat) or release.</summary>
    protected void SetKey(TDeviceKey key, bool isDown)
    {
        if (isDown)
        {
            _held.Add(key);
        }
        else
        {
            _held.Remove(key);
        }
    }

    /// <summary>Releases every key, for a window that lost focus: the engine may report no release for them.</summary>
    protected void ReleaseKeys() => _held.Clear();

    /// <inheritdoc/>
    protected override bool IsDeviceKeyPressed(TDeviceKey deviceKey) => _held.Contains(deviceKey);
}
