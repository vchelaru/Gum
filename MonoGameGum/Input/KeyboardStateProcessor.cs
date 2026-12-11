using Microsoft.Xna.Framework.Input;
using System;

namespace Gum.Input;

// Shared by link with the KNI Skia host (Runtimes/KniSkiaGum), which mirrors KniGum's keyboard API.
// Keep it free of #if platform symbols: the KNI Skia project defines none of them.

/// <summary>
/// Wraps MonoGame's <see cref="KeyboardState"/> to provide per-frame pushed, released, and held-down
/// queries. Typically not used directly — <see cref="Keyboard"/> owns an instance and delegates all
/// raw state reads to it. The property <see cref="Keyboard.KeyboardStateProcessor"/> is exposed
/// publicly to allow substitution in unit tests or advanced input scenarios.
/// </summary>
public class KeyboardStateProcessor
{
    KeyboardState mLastFrameKeyboardState = new KeyboardState();
    KeyboardState mKeyboardState;

    /// <summary>
    /// Reads the device in <see cref="Update"/>. Replaced in tests; <c>Keyboard.GetState</c> is a static device read.
    /// </summary>
    internal Func<KeyboardState> ReadKeyboardState { get; set; } = Microsoft.Xna.Framework.Input.Keyboard.GetState;

    /// <summary>
    /// Whether the game has keyboard focus, for a platform whose engine also reports keys typed outside the
    /// game, such as a MonoGame web build reading the whole page (#9147). Null where the engine reports only
    /// the game's own keys.
    /// </summary>
    internal Func<bool>? ReadIsGameFocused { get; set; }

    /// <summary>
    /// Returns whether any key was pushed (down this frame, not down last frame).
    /// </summary>
    public virtual bool AnyKeyPushed()
    {
        // loop through all pressed keys...
        for (int i = 0; i < Keyboard.NumberOfKeys; i++)
        {
            // And see if it's pushed (was not down this frame, is down this frame)
            if (KeyPushed((Keys)i))
            {
                // if so, we can return true
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Clears the keyboard states, simulating the keyboard
    /// not having any values down or pressed
    /// </summary>
    public virtual void Clear()
    {
        mKeyboardState = new KeyboardState();
        mLastFrameKeyboardState = new KeyboardState();
        _keyTransitions.Clear();
        _keysIgnoredUntilReleased.Clear();
    }

    /// <summary>
    /// Returns whether the specified key is currently held down.
    /// </summary>
    /// <param name="key">The key to query.</param>
    public virtual bool IsKeyDown(Keys key)
    {
        return mKeyboardState.IsKeyDown(key);
    }

    /// <summary>
    /// Returns whether the specified key was pressed this frame (down this frame, not down last frame).
    /// </summary>
    /// <param name="key">The key to query.</param>
    public virtual bool KeyPushed(Keys key)
    {
        return mKeyboardState.IsKeyDown(key) &&
            !mLastFrameKeyboardState.IsKeyDown(key);
    }

    /// <summary>
    /// Returns whether the specified key was released this frame (down last frame, not down this frame).
    /// </summary>
    /// <param name="key">The key to query.</param>
    public virtual bool KeyReleased(Keys key)
    {
        return mLastFrameKeyboardState.IsKeyDown(key) &&
            !mKeyboardState.IsKeyDown(key);
    }

    /// <summary>
    /// Advances the processor by one frame, capturing the current <see cref="KeyboardState"/>.
    /// Called internally by <c>Keyboard.Activity</c> — not typically called directly.
    /// </summary>
    public virtual void Update()
    {
        mLastFrameKeyboardState = mKeyboardState;
        mKeyboardState = ApplyKeyTransitions(IgnoreKeysPressedOutsideGame(GetKeyboardState()));
    }

    /// <summary>
    /// Reads the keyboard for this frame. <see cref="Update"/> calls it; a subclass overrides it to
    /// replace the input source, for automation and tests, without reading the OS keyboard.
    /// </summary>
    protected virtual KeyboardState GetKeyboardState() => ReadKeyboardState();

    // Keys the engine reported down while the game didn't have keyboard focus (#9147). Each stays ignored
    // until the engine reports it up or the game records a fresh press of it, so a key held in another page
    // element never pushes in the game and a key held in the game releases when focus leaves.
    readonly System.Collections.Generic.HashSet<Keys> _keysIgnoredUntilReleased = new System.Collections.Generic.HashSet<Keys>();

    KeyboardState IgnoreKeysPressedOutsideGame(KeyboardState polled)
    {
        if (ReadIsGameFocused == null)
        {
            return polled;
        }

        Keys[] pressed = polled.GetPressedKeys();
        if (_keysIgnoredUntilReleased.Count > 0)
        {
            _keysIgnoredUntilReleased.IntersectWith(pressed);
        }
        if (pressed.Length > 0 && !ReadIsGameFocused())
        {
            _keysIgnoredUntilReleased.UnionWith(pressed);
        }
        if (_keysIgnoredUntilReleased.Count == 0)
        {
            return polled;
        }

        System.Collections.Generic.List<Keys> down = new System.Collections.Generic.List<Keys>(pressed.Length);
        foreach (Keys key in pressed)
        {
            if (!_keysIgnoredUntilReleased.Contains(key))
            {
                down.Add(key);
            }
        }
        return new KeyboardState(down.ToArray());
    }

    // Key changes reported by a platform that raises key events (a KNI or MonoGame browser build, #9134),
    // oldest first. Polling once per frame misses a key pressed and released between two frames, so
    // Update plays these out one per frame instead; with none queued it uses the polled state.
    readonly System.Collections.Generic.Queue<(Keys Key, bool IsDown)> _keyTransitions =
        new System.Collections.Generic.Queue<(Keys Key, bool IsDown)>();

    /// <summary>
    /// Records that a key went down, from a platform that raises key events. A key already down is
    /// ignored, so a held key's repeated key-down events change nothing. Each change plays out on its
    /// own frame, so a key pressed and released between two frames still pushes, then releases.
    /// </summary>
    internal void RecordKeyDown(Keys key)
    {
        // A fresh press in the game, so a key that went down outside it counts again.
        _keysIgnoredUntilReleased.Remove(key);
        RecordKeyChange(key, isDown: true);
    }

    /// <summary>Records that a key went up. A key already up is ignored. See <see cref="RecordKeyDown"/>.</summary>
    internal void RecordKeyUp(Keys key) => RecordKeyChange(key, isDown: false);

    void RecordKeyChange(Keys key, bool isDown)
    {
        if (IsKeyDownAfterQueue(key) != isDown)
        {
            _keyTransitions.Enqueue((key, isDown));
        }
    }

    bool IsKeyDownAfterQueue(Keys key)
    {
        bool isDown = mKeyboardState.IsKeyDown(key);
        foreach ((Keys Key, bool IsDown) transition in _keyTransitions)
        {
            if (transition.Key == key)
            {
                isDown = transition.IsDown;
            }
        }
        return isDown;
    }

    bool IsStillQueued(Keys key)
    {
        foreach ((Keys Key, bool IsDown) transition in _keyTransitions)
        {
            if (transition.Key == key)
            {
                return true;
            }
        }
        return false;
    }

    // Plays the oldest queued change. A key it does not touch keeps last frame's state while later
    // changes for it are still queued, and otherwise takes the polled state.
    KeyboardState ApplyKeyTransitions(KeyboardState polled)
    {
        if (_keyTransitions.Count == 0)
        {
            return polled;
        }

        (Keys Key, bool IsDown) played = _keyTransitions.Dequeue();
        System.Collections.Generic.List<Keys> down = new System.Collections.Generic.List<Keys>();
        if (played.IsDown)
        {
            down.Add(played.Key);
        }
        foreach (Keys key in polled.GetPressedKeys())
        {
            if (key != played.Key && !IsStillQueued(key))
            {
                down.Add(key);
            }
        }
        foreach (Keys key in mLastFrameKeyboardState.GetPressedKeys())
        {
            if (key != played.Key && IsStillQueued(key))
            {
                down.Add(key);
            }
        }
        return new KeyboardState(down.ToArray());
    }

}
