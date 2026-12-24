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
    /// Whether the game window's key events may be recorded. False for a subclass, which may replace or filter
    /// the polled keys; events would bypass that.
    /// </summary>
    internal bool AcceptsWindowKeys => GetType() == typeof(KeyboardStateProcessor);

    /// <summary>Wall-clock milliseconds, replaced in tests.</summary>
    internal Func<long> ReadMilliseconds { get; set; } = () => Environment.TickCount64;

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
        DropQueuedKeys();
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
        DropStaleKeys();
        if (!_isPlayingQueue)
        {
            DropQueuedKeys();
        }
        _unseenKeyCount = 0;
        _lastEditingPressIndex = -1;
        _editingKeysPlayedBeforeThisUpdate = _editingKeysPlayed;
        mKeyboardState = ApplyKeyTransitions(IgnoreKeysPressedOutsideGame(GetKeyboardState()));
        // Text still waiting for a key keeps the queue going, so a key pressed next plays after that text.
        _hasTextSinceLastChange = _lastTextPosition > _editingKeysPlayedBeforeThisUpdate;
        _isPlayingQueue = _keyTransitions.Count > 0 || _hasTextSinceLastChange;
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

    // Key changes reported by a platform that raises key events (a browser build, #9134; a desktop
    // MonoGame or KNI window, #9705), oldest first. Polling once per frame misses a key pressed and
    // released between two frames, so Update plays these out one per frame instead; with none queued it
    // uses the polled state.
    readonly record struct KeyTransition(Keys Key, bool IsDown, bool IsEditingPress, bool PlaysAfterText);

    readonly System.Collections.Generic.List<KeyTransition> _keyTransitions =
        new System.Collections.Generic.List<KeyTransition>();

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

    /// <summary>
    /// Records a key change from a desktop game window. Unlike <see cref="RecordKeyDown"/>, the change is
    /// played from the queue only when some key changed twice since the last <see cref="Update"/>, which
    /// polling can't see. Otherwise the polled state already has every change and is used as it is.
    /// </summary>
    internal void RecordWindowKey(Keys key, bool isDown)
    {
        _lastEditingPressIndex = -1;
        // MonoGame and KNI report every key they have no name for as None, so its presses and releases
        // can't be told apart. The polled state still reports it.
        if (key == Keys.None || IsKeyDownAfterQueue(key) == isDown)
        {
            return;
        }

        for (int i = _keyTransitions.Count - _unseenKeyCount; i < _keyTransitions.Count; i++)
        {
            if (_keyTransitions[i].Key == key)
            {
                _isPlayingQueue = true;
            }
        }

        bool isEditingPress = isDown && IsEditingPress(key);
        // Text and an editing key that play on the same Update apply key first, so a key pressed right after
        // text waits one Update when nothing queued between them already keeps them apart.
        bool playsAfterText = isEditingPress && _hasTextSinceLastChange &&
            (_keyTransitions.Count == 0 || _keyTransitions[_keyTransitions.Count - 1].IsEditingPress);
        AddKeyTransition(new KeyTransition(key, isDown, isEditingPress, playsAfterText));
        if (isEditingPress)
        {
            _editingKeysQueued++;
            _lastEditingPressIndex = _keyTransitions.Count - 1;
        }
    }

    void RecordKeyChange(Keys key, bool isDown)
    {
        if (IsKeyDownAfterQueue(key) != isDown)
        {
            _isPlayingQueue = true;
            AddKeyTransition(new KeyTransition(key, isDown, IsEditingPress: false, PlaysAfterText: false));
        }
    }

    void AddKeyTransition(KeyTransition transition)
    {
        _keyTransitions.Add(transition);
        _hasTextSinceLastChange = false;
        _unseenKeyCount++;
        _oldestUnseenKeyTime ??= ReadMilliseconds();
    }

    // Whether the queued changes play one per Update. Stays true until the queue is empty, so changes that
    // arrive while it plays keep their order. When false, Update forgets them and uses the polled state.
    bool _isPlayingQueue;

    // How many changes, at the end of the queue, were recorded since the last Update.
    int _unseenKeyCount;

    // A game that keeps running without updating Gum still receives key events. Presses older than this at
    // the next Update are dropped instead of replayed. A slow frame is not affected: the window delivers
    // the keys pressed during it just before the Update that follows.
    const long StaleKeyMilliseconds = 1000;

    // When the oldest change recorded since the last Update arrived.
    long? _oldestUnseenKeyTime;

    void DropStaleKeys()
    {
        if (_oldestUnseenKeyTime is long time && ReadMilliseconds() - time > StaleKeyMilliseconds)
        {
            DropQueuedKeys();
        }
        _oldestUnseenKeyTime = null;
    }

    /// <summary>Forgets the key changes not played yet, so the next <see cref="Update"/> uses the polled state.</summary>
    internal void DropQueuedKeys()
    {
        _keyTransitions.Clear();
        _isPlayingQueue = false;
        _unseenKeyCount = 0;
        _hasTextSinceLastChange = false;
        _lastEditingPressIndex = -1;
        _oldestUnseenKeyTime = null;
        _editingKeysPlayed = _editingKeysQueued;
    }

    // While the queue plays, text typed after a window key that edits or moves (Backspace, Tab, Ctrl+A)
    // waits for that key. These count such presses, in order.
    long _editingKeysQueued;
    long _editingKeysPlayed;
    long _editingKeysPlayedBeforeThisUpdate;

    // Whether a character that is not delivered yet arrived after the latest queued change.
    bool _hasTextSinceLastChange;

    // The position of the latest character that is not a control character.
    long _lastTextPosition;

    // The editing press that was the latest window event, or -1.
    int _lastEditingPressIndex = -1;

    /// <summary>
    /// Notes a character arriving from the game window and returns its position for
    /// <see cref="CanDeliverText"/>. A character right after a key press was typed by it, so it never waits
    /// for that press, and unless it is a control character the press is not an editing one (AltGr+Q).
    /// </summary>
    internal long RecordWindowCharacter(char character)
    {
        int index = _lastEditingPressIndex;
        _lastEditingPressIndex = -1;
        if (char.IsControl(character))
        {
            return index < 0 ? _editingKeysQueued : _editingKeysQueued - 1;
        }

        if (index >= 0)
        {
            _keyTransitions[index] = _keyTransitions[index] with { IsEditingPress = false, PlaysAfterText = false };
            _editingKeysQueued--;
        }
        _hasTextSinceLastChange = true;
        _lastTextPosition = _editingKeysQueued;
        return _lastTextPosition;
    }

    /// <summary>
    /// Whether text recorded at <paramref name="textPosition"/> can be delivered: every editing key pressed
    /// before it played on an earlier Update. A position this processor never reached comes from a
    /// processor it replaced, and doesn't wait.
    /// </summary>
    internal bool CanDeliverText(long textPosition) =>
        textPosition <= _editingKeysPlayedBeforeThisUpdate || textPosition > _editingKeysQueued;

    bool IsEditingPress(Keys key)
    {
        switch (key)
        {
            case Keys.LeftShift:
            case Keys.RightShift:
            case Keys.LeftControl:
            case Keys.RightControl:
            case Keys.LeftAlt:
            case Keys.RightAlt:
            case Keys.LeftWindows:
            case Keys.RightWindows:
            case Keys.CapsLock:
                return false;
        }

        bool isTextKey = key == Keys.Space ||
            (key >= Keys.D0 && key <= Keys.Z) ||
            (key >= Keys.NumPad0 && key <= Keys.Divide) ||
            (key >= Keys.OemSemicolon && key <= Keys.OemBackslash);

        // With Ctrl or Command a text key is a shortcut.
        return !isTextKey ||
            IsKeyDownAfterQueue(Keys.LeftControl) || IsKeyDownAfterQueue(Keys.RightControl) ||
            IsKeyDownAfterQueue(Keys.LeftWindows) || IsKeyDownAfterQueue(Keys.RightWindows);
    }

    bool IsKeyDownAfterQueue(Keys key)
    {
        bool isDown = mKeyboardState.IsKeyDown(key);
        foreach (KeyTransition transition in _keyTransitions)
        {
            if (transition.Key == key)
            {
                isDown = transition.IsDown;
            }
        }
        return isDown;
    }

    /// <summary>
    /// Whether a change of this key is still queued. A key that is down with a change queued was already released.
    /// </summary>
    internal bool IsStillQueued(Keys key)
    {
        foreach (KeyTransition transition in _keyTransitions)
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

        KeyTransition played = _keyTransitions[0];
        if (played.PlaysAfterText)
        {
            _keyTransitions[0] = played with { PlaysAfterText = false };
            return WithQueuedKeysUnchanged(polled, null);
        }
        _keyTransitions.RemoveAt(0);
        if (played.IsEditingPress)
        {
            _editingKeysPlayed++;
        }
        return WithQueuedKeysUnchanged(polled, played);
    }

    KeyboardState WithQueuedKeysUnchanged(KeyboardState polled, KeyTransition? played)
    {
        System.Collections.Generic.List<Keys> down = new System.Collections.Generic.List<Keys>();
        if (played?.IsDown == true)
        {
            down.Add(played.Value.Key);
        }
        foreach (Keys key in polled.GetPressedKeys())
        {
            if (key != played?.Key && !IsStillQueued(key))
            {
                down.Add(key);
            }
        }
        foreach (Keys key in mLastFrameKeyboardState.GetPressedKeys())
        {
            if (key != played?.Key && IsStillQueued(key))
            {
                down.Add(key);
            }
        }
        return new KeyboardState(down.ToArray());
    }

}
