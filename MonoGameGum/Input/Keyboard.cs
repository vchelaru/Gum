using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ToolsUtilities;

namespace Gum.Input;


/// <summary>
/// Provides keyboard input handling for XNA-like projects such as MonoGame and KNI.
/// </summary>
public partial class Keyboard : IInputReceiverKeyboardMonoGame
{
    #region Fields/Properties

    // Stored so the Android partial class can reach Game.Services.GetService<View>()
    // to drive the on-screen keyboard. Null on headless/test paths.
    internal Game? _game;

    HashSet<char> ignoredWindowTextInputCharacters;
    /// <summary>
    /// Gets or sets the processor responsible for reading and reporting raw input data.
    /// </summary>
    /// <remarks>
    /// This is sety by default on the Keyboard and should not be modified except for unit tests or
    /// to customize how input reading is done in advanced scenarios.
    /// </remarks>
    public KeyboardStateProcessor KeyboardStateProcessor { get; set; } = new KeyboardStateProcessor();

    bool[] mKeysTyped;
    double[] mLastTimeKeyTyped;
    bool[] mLastTypedFromPush;

    char[] mKeyToChar;

    /// <summary>
    /// Delay that happens after initial keypress, before the key is repeated.
    /// </summary>
    public TimeSpan RepeatDelay { get; set; } = KeyRepeatTimer.DefaultDelay;
    /// <summary>
    /// Time to wait before repeating the character (letter, number, symbol) that is held down
    /// </summary>
    public TimeSpan RepeatRate { get; set; } = KeyRepeatTimer.DefaultRate;

    /// <summary>
    /// Web builds only: whether Tab and Shift+Tab stay in the game while it has focus. When true (the default),
    /// Gum blocks the browser's own Tab action, so Tab moves between Gum controls instead of moving the
    /// browser's focus off the game. Setting it to false stops Gum from blocking Tab; on KNI web builds this lets
    /// keyboard users Tab past a game embedded in a page. Gum never blocks Tab inside another element on the page,
    /// such as an HTML text input, or Tab with Ctrl, Alt or Meta held.
    /// </summary>
    public bool KeepTabInGame { get; set; } = true;

    /// <summary>
    /// Returns whether either Shift key is currently held down.
    /// </summary>
    public bool IsShiftDown => KeyDownCore(Keys.LeftShift) || KeyDownCore(Keys.RightShift);

    /// <summary>
    /// Returns whether either Control key is currently held down.
    /// </summary>
    public bool IsCtrlDown => KeyDownCore(Keys.LeftControl) || KeyDownCore(Keys.RightControl);

    /// <summary>
    /// Returns whether either Command key is held on macOS, where MonoGame reports it as a Windows key. Always
    /// false elsewhere, so the Windows key never triggers text shortcuts (Windows+V is the clipboard history).
    /// </summary>
    public bool IsCommandDown => OperatingSystem.IsMacOS() && (KeyDownCore(Keys.LeftWindows) || KeyDownCore(Keys.RightWindows));

    /// <summary>
    /// Returns whether either Alt key is currently held down.
    /// </summary>
    public bool IsAltDown => KeyDownCore(Keys.LeftAlt) || KeyDownCore(Keys.RightAlt);

    bool[] mKeysIgnoredForThisFrame;

    List<Keys> keysTypedInternal = new List<Keys>();


    /// <summary>
    /// Returns a collection of keys that were typed this frame.
    /// </summary>
    public IReadOnlyCollection<Microsoft.Xna.Framework.Input.Keys> KeysTyped
    {
        get
        {
            keysTypedInternal.Clear();

            for (int i = 0; i < NumberOfKeys; i++)
            {
                var key = (Keys)i;
                if (KeyTypedCore(key))
                {
                    keysTypedInternal.Add(key);
                }
            }
            return keysTypedInternal;
        }
    }

    // Returns one reused sequence: enumerate it once, right away, and do not keep it past the next read.
    IEnumerable<Gum.Forms.Input.Keys> IInputReceiverKeyboard.KeysTyped => _gumKeysTyped ??= new GumKeysTypedSequence(this);

    private GumKeysTypedSequence? _gumKeysTyped;

    /// <summary>
    /// The keys typed this frame as one object this keyboard keeps instead of a new iterator per read (#8472):
    /// every focused control reads it every frame. It is its own enumerator over a snapshot it owns, so a read
    /// made while another is still being enumerated gets a fresh snapshot instead.
    /// </summary>
    private sealed class GumKeysTypedSequence : IEnumerable<Gum.Forms.Input.Keys>, IEnumerator<Gum.Forms.Input.Keys>
    {
        private readonly Keyboard _keyboard;
        private readonly List<Gum.Forms.Input.Keys> _snapshot = new List<Gum.Forms.Input.Keys>();
        private int _index;
        private bool _inUse;

        public GumKeysTypedSequence(Keyboard keyboard)
        {
            _keyboard = keyboard;
        }

        public Gum.Forms.Input.Keys Current => _snapshot[_index];

        object System.Collections.IEnumerator.Current => Current;

        public IEnumerator<Gum.Forms.Input.Keys> GetEnumerator()
        {
            if (_inUse)
            {
                return _keyboard.KeysTyped.Select(key => (Gum.Forms.Input.Keys)(int)key).ToList().GetEnumerator();
            }

            _inUse = true;
            _snapshot.Clear();
            // KeysTyped refills keysTypedInternal; walking the List itself avoids a boxed enumerator.
            _ = _keyboard.KeysTyped;
            foreach (Keys key in _keyboard.keysTypedInternal)
            {
                _snapshot.Add((Gum.Forms.Input.Keys)(int)key);
            }
            _index = -1;
            return this;
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

        public bool MoveNext() => ++_index < _snapshot.Count;

        public void Reset() => _index = -1;

        public void Dispose()
        {
            _inUse = false;
        }
    }

    /// <summary>
    /// Returns whether the specified key is currently held down, accepting a shared
    /// <see cref="Gum.Forms.Input.Keys"/> value. Casts directly to XNA <see cref="Keys"/>
    /// because both enums share the same numeric values.
    /// </summary>
    public bool KeyDown(Gum.Forms.Input.Keys key) => KeyDownCore((Keys)(int)key);

    /// <summary>
    /// Returns whether the specified key was pressed this frame, accepting a shared
    /// <see cref="Gum.Forms.Input.Keys"/> value.
    /// </summary>
    public bool KeyPushed(Gum.Forms.Input.Keys key) => KeyPushedCore((Keys)(int)key);

    /// <summary>
    /// Returns whether the specified key was released this frame, accepting a shared
    /// <see cref="Gum.Forms.Input.Keys"/> value.
    /// </summary>
    public bool KeyReleased(Gum.Forms.Input.Keys key) => KeyReleasedCore((Keys)(int)key);

    /// <summary>
    /// Returns whether the specified key was "typed" this frame (pushed or OS-repeat),
    /// accepting a shared <see cref="Gum.Forms.Input.Keys"/> value.
    /// </summary>
    public bool KeyTyped(Gum.Forms.Input.Keys key) => KeyTypedCore((Keys)(int)key);

    public const int NumberOfKeys = 255;

    #endregion

    /// <summary>
    /// Constructs a <see cref="Keyboard"/> for the current (MonoGame/KNI/FNA) platform, passing
    /// the <see cref="Game"/> so it can subscribe to the Game's Window TextInput event. Mirrors
    /// the Raylib/Sokol platforms' <c>Keyboard.CreateForCurrentPlatform()</c>.
    /// </summary>
    /// <param name="game">The optional <see cref="Game"/> instance, used to subscribe to the
    /// Game's Window TextInput event if it is available on the current platform.</param>
    internal static Keyboard CreateForCurrentPlatform(Game? game)
    {
        Keyboard keyboard = new Keyboard(game);
        BrowserInputEvents.Default.Attach(keyboard);
        return keyboard;
    }

    /// <summary>
    /// Instantiates a new Keyboard instance, optionally subscribing to the provided Game's Window TextInput event.
    /// </summary>
    /// <param name="game">The optional Game. If passed, the keyboard attempts to subscribe to the Game's Window TextInput event
    /// if it is available on the current platform.</param>
    public Keyboard(Game? game = null)
    {
        _game = game;

        // characters 1 - 26 are CTRL+letter characters
        // for example CTRL+A is 1, CTRL+B is 2, etc.
        // 27, 28, and 29 are also ignored, these are ctrl and
        // [, ], and \
        ignoredWindowTextInputCharacters = new HashSet<char>();
        for (int i = 0; i <= 29; i++)
        {
            ignoredWindowTextInputCharacters.Add((char)i);
        }

        mKeysTyped = new bool[NumberOfKeys];
        mLastTimeKeyTyped = new double[NumberOfKeys];
        mLastTypedFromPush = new bool[NumberOfKeys];
        mKeysIgnoredForThisFrame = new bool[NumberOfKeys];

        FillKeyCodes();

        for (int i = 0; i < NumberOfKeys; i++)
        {
            mLastTimeKeyTyped[i] = 0;
            mKeysTyped[i] = false;
            mLastTypedFromPush[i] = false;
        }
        try
        {
            var isMobile = System.OperatingSystem.IsAndroid() || System.OperatingSystem.IsIOS();
            // this isn't supported on mobile:
            if (!isMobile)
            {
                TrySubscribeToGameWindowInput(game);
            }
        }
        catch
        {

        }
    }

    // Takes the window's text events from a source other than a Game window, so tests can raise them.
    internal Keyboard(IWindowTextInputSource windowTextInputSource) : this((Game?)null)
    {
        this.windowTextInputSource = windowTextInputSource;
        TrySubscribeToGameWindowInput(null);
    }

    // Takes the window's text and key events from sources other than a Game window, so tests can raise them.
    internal Keyboard(IWindowTextInputSource windowTextInputSource, IWindowKeyEventSource windowKeyEventSource) : this((Game?)null)
    {
        this.windowTextInputSource = windowTextInputSource;
        _windowKeyEventSource = windowKeyEventSource;
        TrySubscribeToGameWindowInput(null);
    }

    // Returns the game window's text events, or null where there are none. MonoGame's AndroidGameWindow
    // has no TextInput event; Android uses the IME listener in Keyboard.Android.cs instead, which fills
    // processedString for GetTypedText.
    private static IWindowTextInputSource? CreateWindowTextInputSource(Game? game)
    {
        if (game?.Window == null)
        {
            return null;
        }
#if FNA
        return new FnaWindowTextInputSource();
#elif ANDROID
        return null;
#else
        return new GameWindowTextInputSource(game.Window);
#endif
    }

    // Returns the window's key events, or null where the window has none (FNA, mobile). Null in a web build
    // too: BrowserInputEvents already records those keys, and KNI's browser window raises them as well.
    internal static IWindowKeyEventSource? CreateWindowKeyEventSource(GameWindow? window, bool isBrowser)
    {
#if FNA || ANDROID
        return null;
#else
        return window == null || isBrowser ? null : new GameWindowKeyEventSource(window);
#endif
    }

    private void TrySubscribeToGameWindowKeys(Game? game)
    {
        if (_isSubscribedToWindowKeys || isStoppedFromWindowTextInput)
        {
            return;
        }

        _windowKeyEventSource ??= CreateWindowKeyEventSource(game?.Window, OperatingSystem.IsBrowser());
        if (_windowKeyEventSource == null)
        {
            return;
        }

        _windowKeyEventSource.Subscribe(HandleWindowKey);
        _isSubscribedToWindowKeys = true;
    }

    private void HandleWindowKey(Keys key, bool isDown)
    {
        KeyboardStateProcessor processor = KeyboardStateProcessor;
        if (processor.AcceptsWindowKeys)
        {
            processor.RecordWindowKey(key, isDown);
        }
    }

    private void TrySubscribeToGameWindowInput(Game? game)
    {
        TrySubscribeToGameWindowKeys(game);

        if (windowTextInputBuffer != null || isStoppedFromWindowTextInput)
        {
            return;
        }

        windowTextInputSource ??= CreateWindowTextInputSource(game);
        if (windowTextInputSource == null)
        {
            return;
        }

        var succeeded = false;
        try
        {
            windowTextInputSource.Subscribe(HandleWindowCharacter);
            succeeded = true;
        }
        catch
        {

        }

        if (succeeded)
        {
            windowTextInputBuffer = new StringBuilder();
        }
    }

    /// <summary>
    /// Stops receiving the game window's text input and the window's or browser's key events, so a keyboard that is
    /// no longer installed stops buffering typed text and neither source keeps it alive.
    /// <c>FormsUtilities.SetKeyboard</c> calls this on the keyboard it replaces (#9438).
    /// </summary>
    internal void StopWindowTextInput()
    {
        isStoppedFromWindowTextInput = true;
        StopTextInput();
        if (windowTextInputBuffer != null)
        {
            windowTextInputSource?.Unsubscribe(HandleWindowCharacter);
            windowTextInputBuffer = null;
            _textPositions.Clear();
        }
        if (_isSubscribedToWindowKeys)
        {
            _windowKeyEventSource?.Unsubscribe(HandleWindowKey);
            _isSubscribedToWindowKeys = false;
        }
        KeyboardStateProcessor.DropQueuedKeys();
        if (BrowserInputEvents.Default.DetachKeyboard(this))
        {
            wasAttachedToBrowserBeforeStop = true;
        }
    }

    /// <summary>
    /// Undoes <see cref="StopWindowTextInput"/>: subscribes to the game window's text input and keys again and,
    /// if the browser fed this keyboard before, to the browser's key events. Text typed while stopped is
    /// not delivered.
    /// </summary>
    internal void ResumeWindowTextInput()
    {
        if (!isStoppedFromWindowTextInput)
        {
            return;
        }

        isStoppedFromWindowTextInput = false;
        var isMobile = System.OperatingSystem.IsAndroid() || System.OperatingSystem.IsIOS();
        if (!isMobile)
        {
            TrySubscribeToGameWindowInput(_game);
        }
        if (wasAttachedToBrowserBeforeStop)
        {
            wasAttachedToBrowserBeforeStop = false;
            BrowserInputEvents.Default.Attach(this);
        }
    }

#if !ANDROID
    /// <inheritdoc/>
    bool IInputReceiverKeyboard.RequiresShowKeyboardToType => windowTextInputSource is IStartableTextInputSource;

    /// <inheritdoc/>
    void IInputReceiverKeyboard.ShowKeyboard()
    {
        if (!_isTextInputStarted && !isStoppedFromWindowTextInput &&
            windowTextInputSource is IStartableTextInputSource startable)
        {
            startable.StartTextInput();
            _isTextInputStarted = true;
        }
    }

    /// <inheritdoc/>
    void IInputReceiverKeyboard.HideKeyboard()
    {
        // Focus moving to another text control: CurrentInputReceiver is already the new one while the old
        // one loses focus. Staying on keeps an on-screen keyboard from closing and reopening.
        if (InteractiveGue.CurrentInputReceiver is not Gum.Forms.Controls.TextBoxBase)
        {
            StopTextInput();
        }
    }
#endif

    private void StopTextInput()
    {
        if (_isTextInputStarted)
        {
            (windowTextInputSource as IStartableTextInputSource)?.StopTextInput();
            _isTextInputStarted = false;
        }
    }

    bool _isTextInputStarted;

    // Null until TrySubscribeToGameWindowInput first finds a window.
    IWindowTextInputSource? windowTextInputSource;
    IWindowKeyEventSource? _windowKeyEventSource;
    bool _isSubscribedToWindowKeys;
    // Set while replaced, so the lazy subscribe in Activity does not undo StopWindowTextInput.
    bool isStoppedFromWindowTextInput;
    bool wasAttachedToBrowserBeforeStop;

    // Null while not subscribed; the handler is subscribed just before it is assigned, so it skips
    // input that arrives in that window.
    StringBuilder? windowTextInputBuffer;
    // For each buffered character, the editing keys queued before it (KeyboardStateProcessor.CanDeliverText).
    readonly List<long> _textPositions = new List<long>();
    // This frame's typed text, set once per Activity from GetTypedText.
    string typedTextThisFrame = string.Empty;
    // Whether Enter (main or number pad) was typed this frame; see AppendNumPadEnter.
    bool enterTypedThisFrame;

    private void HandleWindowCharacter(char character)
    {
        var buffer = windowTextInputBuffer;
        if (buffer == null)
        {
            return;
        }

        lock (buffer)
        {
            long textPosition = KeyboardStateProcessor.RecordWindowCharacter(character);

            // In DirectX environments, which use Windows Forms, certain characters
            // are returned for certain hotkey combinations like '\u0001' for CTRL+A.
            // We need to ignore these:
            if (ignoredWindowTextInputCharacters.Contains(character) == false)
            {
                buffer.Append(character);
                _textPositions.Add(textPosition);
            }
        }
    }

    /// <summary>
    /// Returns the text typed this frame, as produced by <see cref="GetTypedText"/> during
    /// <see cref="Activity(double)"/>.
    /// </summary>
    public string GetStringTyped() => typedTextThisFrame;

    /// <summary>
    /// Returns whether the specified XNA key is currently held down.
    /// </summary>
    public bool KeyDown(Keys key) => KeyDownCore(key);

    private bool KeyDownCore(Keys key)
    {
        if (mKeysIgnoredForThisFrame[(int)key])
        {
            return false;
        }

#if ANDROID
			if(KeyDownAndroid(key))
			{
				return KeyDownAndroid(key);
			}
#endif



        return
            //!InputManager.CurrentFrameInputSuspended && 
            KeyboardStateProcessor.IsKeyDown(key);
    }

    /// <summary>
    /// Returns whether the specified XNA key was "typed" this frame (pushed or repeating while held).
    /// </summary>
    public bool KeyTyped(Keys key) => KeyTypedCore(key);

    private bool KeyTypedCore(Keys key)
    {
        if (mKeysIgnoredForThisFrame[(int)key])
        {
            return false;
        }

#if ANDROID
        if (KeyPushedAndroid(key))
        {
            return true;
        }
#endif

        return
            //!InputManager.CurrentFrameInputSuspended && 
            mKeysTyped[(int)key];
    }

    /// <summary>
    /// Returns whether the specified XNA key was pressed this frame.
    /// </summary>
    public bool KeyPushed(Keys key) => KeyPushedCore(key);

    private bool KeyPushedCore(Keys key)
    {
        if (mKeysIgnoredForThisFrame[(int)key] /*|| InputManager.mIgnorePushesThisFrame*/)
        {
            return false;
        }

#if ANDROID
			if(KeyPushedAndroid(key))
			{
				return true;
			}
#endif


        return /* !InputManager.CurrentFrameInputSuspended && */ KeyboardStateProcessor.KeyPushed(key);
    }

    /// <summary>
    /// Returns whether the specified XNA key was released this frame.
    /// </summary>
    public bool KeyReleased(Keys key) => KeyReleasedCore(key);

    private bool KeyReleasedCore(Keys key)
    {
        if (mKeysIgnoredForThisFrame[(int)key] /*|| InputManager.mIgnorePushesThisFrame*/)
        {
            return false;
        }

        return /* !InputManager.CurrentFrameInputSuspended && */ KeyboardStateProcessor.KeyReleased(key);

    }

    /// <summary>
    /// Gathers all the keyboard input since the last frame using Monogame's TextInput and Keyboard.GetKeys()
    /// Since Keyboard.GetKeys() doesn't handle repeate rate, attempts to handle that also by ignorning keys 
    /// pressed too fast.
    /// </summary>
    /// <param name="currentTime"></param>
    public void Activity(double currentTime)
    {
#if ANDROID
			ProcessAndroidKeys();
#endif

        var isMobile = System.OperatingSystem.IsAndroid() || System.OperatingSystem.IsIOS();
        // this isn't supported on mobile:


        // This could be done in initialize, we don't want
        // to break projects. Instead, GumService.Initialize
        // now has the GraphicsDevice version obsolete
        if (windowTextInputBuffer == null && _game != null && !isMobile)
        {
            try
            {
                // Only happens once per run of the application/game
                // Probably should't attempt to do this on platforms that don't support it?
                TrySubscribeToGameWindowInput(_game);
            }
            catch
            {

            }
        }

        enterTypedThisFrame = false;

        // Gather all the keys from Keyboard.GetState()
        KeyboardStateProcessor.Update();

        // Process any fresh key presses from Keyboard.GetState()
        HandleFreshKeyPress(currentTime);

        // Process any held down keys from Keyboard.GetState()
        HandleKeyStillDown(currentTime);

        // After the key handling, so the key-press fallback in GetTypedText sees this frame's keys.
        // TextBox reads the result through GetStringTyped.
        typedTextThisFrame = GetTypedText() ?? string.Empty;
        // Text typed in another page element on a web build whose engine reads the whole page (#9147).
        if (typedTextThisFrame.Length > 0 && KeyboardStateProcessor.ReadIsGameFocused?.Invoke() == false)
        {
            typedTextThisFrame = string.Empty;
        }
    }

    /// <summary>
    /// Returns the text typed this frame. <see cref="Activity(double)"/> calls it once per frame, after this
    /// frame's keys are read, and <see cref="GetStringTyped"/> returns the result. The default returns the
    /// game window's text events when the keyboard is subscribed to them (while queued key presses
    /// play, text typed after a key such as Backspace or Tab waits for that key), and otherwise the characters of
    /// this frame's typed keys, skipping Ctrl+V/C/Z/A/X. A subclass overrides it to replace the input source,
    /// for automation and tests; an override returns the characters to deliver, such as "Hello", or an
    /// empty string when nothing was typed. It never returns null.
    /// </summary>
    protected virtual string GetTypedText()
    {
        StringBuilder? buffer = windowTextInputBuffer;
        if (buffer != null)
        {
            string text;
            lock (buffer)
            {
                int ready = 0;
                while (ready < buffer.Length && KeyboardStateProcessor.CanDeliverText(_textPositions[ready]))
                {
                    ready++;
                }
                // ToString(0, 0) allocates a new empty string.
                text = ready == 0 ? string.Empty : buffer.ToString(0, ready);
                buffer.Remove(0, ready);
                _textPositions.RemoveRange(0, ready);
            }
            return AppendNumPadEnter(text);
        }

#if ANDROID
        return processedString;
#else
        string returnString = "";

        bool isCtrlPressed = IsCtrlDown;

        for (int i = 0; i < NumberOfKeys; i++)
        {
            if (mKeysTyped[i])
            {
                // If the user pressed CTRL + some key combination then ignore that input so that
                // the letters aren't written.
                Keys asKey = (Keys)i;

                if (isCtrlPressed && (asKey == Keys.V || asKey == Keys.C || asKey == Keys.Z || asKey == Keys.A || asKey == Keys.X))
                {
                    continue;
                }
                returnString += KeyToStringAtCurrentState(i);
            }
        }

        return returnString;
#endif
    }

    // Handles initial Key press
    //  Reset all possible ascii keys (0->NumberOfKeys [255])
    //  Then look at the current state of each key
    //  Set that key's pressed time
    //  so we can manually handle initial repeat rate and repeat interval later
    private void HandleFreshKeyPress(double currentTime)
    {
        for (int i = 0; i < NumberOfKeys; i++)
        {
            mKeysIgnoredForThisFrame[i] = false;
            mKeysTyped[i] = false;

            if (KeyPushedCore((Keys)(i)))
            {
                mKeysTyped[i] = true;
                mLastTimeKeyTyped[i] = currentTime;
                mLastTypedFromPush[i] = true;

                HandleNumPadEnter(i);
            }
        }
    }

    // Handles key already pressed, remains down
    //  Go over each key to see if it is currently down
    //  If it is, validate it wasn't pressed too recently
    //  or validate it's been enough time since the last keydown event
    //  so we can record another key being pressed
    private void HandleKeyStillDown(double currentTime)
    {

        for (int i = 0; i < NumberOfKeys; i++)
        {
            // A key already released, whose release waits behind other queued keys, is not being held.
            if (KeyDownCore((Keys)(i)) && !KeyboardStateProcessor.IsStillQueued((Keys)i))
            {
                if ((mLastTypedFromPush[i] && currentTime - mLastTimeKeyTyped[i] > RepeatDelay.TotalSeconds) ||      // Fresh key press, with long enough initial press delay
                    (mLastTypedFromPush[i] == false && currentTime - mLastTimeKeyTyped[i] > RepeatRate.TotalSeconds) // held key, with long enough repeat rate between
                  )
                {
                    mLastTypedFromPush[i] = false;
                    mLastTimeKeyTyped[i] = currentTime;
                    mKeysTyped[i] = true;

                    HandleNumPadEnter(i);
                }
            }
        }
    }

    private void HandleNumPadEnter(int key)
    {
        if (key == 13 || key == 10)
        {
            enterTypedThisFrame = true;
        }
    }

    // Window text path only. The ENTER key (char 13 \r) is normally handled by TextInput. However, when the
    // Number Pad ENTER key is pressed, TextInput does not receive it. It is detected through the key state instead, so a newline
    // is added unless the typed text already has one, which keeps the normal ENTER key from firing twice.
    private string AppendNumPadEnter(string text)
    {
        if (enterTypedThisFrame && !text.Contains('\n') && !text.Contains('\r'))
        {
            return text + '\n';
        }
        return text;
    }

    private string KeyToStringAtCurrentState(int key)
    {
        bool isShiftDown = KeyDownCore(Keys.LeftShift) || KeyDownCore(Keys.RightShift);

        #region If Shift is down, return a different key
        if (isShiftDown && IsKeyLetterCore((Keys)key))
        {
            return ((char)(mKeyToChar[key] - 32)).ToString();
        }

        else
        {
            if (KeyDownCore(Keys.LeftShift) || KeyDownCore(Keys.RightShift))
            {
                switch ((Keys)key)
                {
                    case Keys.D1: return "!";
                    case Keys.D2: return "@";
                    case Keys.D3: return "#";
                    case Keys.D4: return "$";
                    case Keys.D5: return "%";
                    case Keys.D6: return "^";
                    case Keys.D7: return "&";
                    case Keys.D8: return "*";
                    case Keys.D9: return "(";
                    case Keys.D0: return ")";

                    case Keys.OemTilde: return "~";
                    case Keys.OemSemicolon: return ":";
                    case Keys.OemQuotes: return "\"";
                    case Keys.OemQuestion: return "?";
                    case Keys.OemPlus: return "+";
                    case Keys.OemPipe: return "|";
                    case Keys.OemPeriod: return ">";
                    case Keys.OemOpenBrackets: return "{";
                    case Keys.OemCloseBrackets: return "}";
                    case Keys.OemMinus: return "_";
                    case Keys.OemComma: return "<";
                    case Keys.Space: return " ";
                    default: return "";
                }
            }
            else if (mKeyToChar[key] != (char)0)
            {
                return mKeyToChar[key].ToString();
            }
            else
            {
                return "";
            }
        }

        #endregion

    }

    /// <summary>
    /// Returns whether the specified XNA key is a letter (A through Z).
    /// </summary>
    public bool IsKeyLetter(Keys key) => IsKeyLetterCore(key);

    private static bool IsKeyLetterCore(Keys key)
    {
        return key >= Keys.A && key <= Keys.Z;
    }

    /// <summary>
    /// Returns whether the specified key is a letter (A through Z), accepting a shared
    /// <see cref="Gum.Forms.Input.Keys"/> value.
    /// </summary>
    public bool IsKeyLetter(Gum.Forms.Input.Keys key) => IsKeyLetterCore((Keys)(int)key);

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(mKeyToChar))]
    private void FillKeyCodes()
    {
        mKeyToChar = new char[NumberOfKeys];

        for (int i = 0; i < NumberOfKeys; i++)
        {
            mKeyToChar[i] = (char)0;
        }

        mKeyToChar[(int)Keys.A] = 'a';
        mKeyToChar[(int)Keys.B] = 'b';
        mKeyToChar[(int)Keys.C] = 'c';
        mKeyToChar[(int)Keys.D] = 'd';
        mKeyToChar[(int)Keys.E] = 'e';
        mKeyToChar[(int)Keys.F] = 'f';
        mKeyToChar[(int)Keys.G] = 'g';
        mKeyToChar[(int)Keys.H] = 'h';
        mKeyToChar[(int)Keys.I] = 'i';
        mKeyToChar[(int)Keys.J] = 'j';
        mKeyToChar[(int)Keys.K] = 'k';
        mKeyToChar[(int)Keys.L] = 'l';
        mKeyToChar[(int)Keys.M] = 'm';
        mKeyToChar[(int)Keys.N] = 'n';
        mKeyToChar[(int)Keys.O] = 'o';
        mKeyToChar[(int)Keys.P] = 'p';
        mKeyToChar[(int)Keys.Q] = 'q';
        mKeyToChar[(int)Keys.R] = 'r';
        mKeyToChar[(int)Keys.S] = 's';
        mKeyToChar[(int)Keys.T] = 't';
        mKeyToChar[(int)Keys.U] = 'u';
        mKeyToChar[(int)Keys.V] = 'v';
        mKeyToChar[(int)Keys.W] = 'w';
        mKeyToChar[(int)Keys.X] = 'x';
        mKeyToChar[(int)Keys.Y] = 'y';
        mKeyToChar[(int)Keys.Z] = 'z';

        mKeyToChar[(int)Keys.D1] = '1';
        mKeyToChar[(int)Keys.D2] = '2';
        mKeyToChar[(int)Keys.D3] = '3';
        mKeyToChar[(int)Keys.D4] = '4';
        mKeyToChar[(int)Keys.D5] = '5';
        mKeyToChar[(int)Keys.D6] = '6';
        mKeyToChar[(int)Keys.D7] = '7';
        mKeyToChar[(int)Keys.D8] = '8';
        mKeyToChar[(int)Keys.D9] = '9';
        mKeyToChar[(int)Keys.D0] = '0';

        mKeyToChar[(int)Keys.NumPad1] = '1';
        mKeyToChar[(int)Keys.NumPad2] = '2';
        mKeyToChar[(int)Keys.NumPad3] = '3';
        mKeyToChar[(int)Keys.NumPad4] = '4';
        mKeyToChar[(int)Keys.NumPad5] = '5';
        mKeyToChar[(int)Keys.NumPad6] = '6';
        mKeyToChar[(int)Keys.NumPad7] = '7';
        mKeyToChar[(int)Keys.NumPad8] = '8';
        mKeyToChar[(int)Keys.NumPad9] = '9';
        mKeyToChar[(int)Keys.NumPad0] = '0';

        mKeyToChar[(int)Keys.Decimal] = '.';

        mKeyToChar[(int)Keys.Space] = ' ';
        mKeyToChar[(int)Keys.Enter] = '\n';


        mKeyToChar[(int)Keys.Subtract] = '-';
        mKeyToChar[(int)Keys.Add] = '+';
        mKeyToChar[(int)Keys.Divide] = '/';
        mKeyToChar[(int)Keys.Multiply] = '*';

        mKeyToChar[(int)Keys.OemTilde] = '`';
        mKeyToChar[(int)Keys.OemSemicolon] = ';';
        mKeyToChar[(int)Keys.OemQuotes] = '\'';
        mKeyToChar[(int)Keys.OemQuestion] = '/';
        mKeyToChar[(int)Keys.OemPlus] = '=';
        mKeyToChar[(int)Keys.OemPipe] = '\\';
        mKeyToChar[(int)Keys.OemPeriod] = '.';
        mKeyToChar[(int)Keys.OemOpenBrackets] = '[';
        mKeyToChar[(int)Keys.OemCloseBrackets] = ']';
        mKeyToChar[(int)Keys.OemMinus] = '-';
        mKeyToChar[(int)Keys.OemComma] = ',';


    }

}

// The game window's text events, behind a seam so a keyboard can stop and resume them and tests can
// raise them without a window (#9438).
internal interface IWindowTextInputSource
{
    void Subscribe(Action<char> onCharacter);
    void Unsubscribe(Action<char> onCharacter);
}

// Text events the platform raises only between StartTextInput and StopTextInput, which also open and close
// an on-screen keyboard (#9524).
internal interface IStartableTextInputSource : IWindowTextInputSource
{
    void StartTextInput();
    void StopTextInput();
}

// Text input that is on or off for the whole process, shared by the keyboards of several GumServices: on while
// any of them needs it, so one service losing focus does not stop the typing in another. Text input the game
// already turned on stays on when Gum is done with it.
internal sealed class SharedTextInput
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

    public void Start()
    {
        _users++;
        if (_users == 1)
        {
            _wasActiveBeforeStart = _isActive();
            _start();
        }
    }

    public void Stop()
    {
        _users--;
        if (_users == 0 && !_wasActiveBeforeStart)
        {
            _stop();
        }
    }
}

// The game window's key events (true when the key went down), behind a seam so tests can raise them (#9705).
internal interface IWindowKeyEventSource
{
    void Subscribe(Action<Keys, bool> onKey);
    void Unsubscribe(Action<Keys, bool> onKey);
}

#if FNA
internal sealed class FnaWindowTextInputSource : IStartableTextInputSource
{
    private static readonly SharedTextInput _sharedTextInput = new SharedTextInput(
        Microsoft.Xna.Framework.Input.TextInputEXT.StartTextInput,
        Microsoft.Xna.Framework.Input.TextInputEXT.StopTextInput,
        Microsoft.Xna.Framework.Input.TextInputEXT.IsTextInputActive);

    public void Subscribe(Action<char> onCharacter) =>
        Microsoft.Xna.Framework.Input.TextInputEXT.TextInput += onCharacter;

    public void Unsubscribe(Action<char> onCharacter) =>
        Microsoft.Xna.Framework.Input.TextInputEXT.TextInput -= onCharacter;

    public void StartTextInput() => _sharedTextInput.Start();

    public void StopTextInput() => _sharedTextInput.Stop();
}
#elif !ANDROID
internal sealed class GameWindowTextInputSource : IWindowTextInputSource
{
    private readonly GameWindow _window;
    private Action<char>? _onCharacter;

    public GameWindowTextInputSource(GameWindow window) => _window = window;

    public void Subscribe(Action<char> onCharacter)
    {
        _onCharacter = onCharacter;
        _window.TextInput += HandleTextInput;
    }

    public void Unsubscribe(Action<char> onCharacter)
    {
        _window.TextInput -= HandleTextInput;
        _onCharacter = null;
    }

    private void HandleTextInput(object? sender, TextInputEventArgs e) => _onCharacter?.Invoke(e.Character);
}

internal sealed class GameWindowKeyEventSource : IWindowKeyEventSource
{
    private readonly GameWindow _window;
    private Action<Keys, bool>? _onKey;

    public GameWindowKeyEventSource(GameWindow window) => _window = window;

    public void Subscribe(Action<Keys, bool> onKey)
    {
        _onKey = onKey;
        _window.KeyDown += HandleKeyDown;
        _window.KeyUp += HandleKeyUp;
    }

    public void Unsubscribe(Action<Keys, bool> onKey)
    {
        _window.KeyDown -= HandleKeyDown;
        _window.KeyUp -= HandleKeyUp;
        _onKey = null;
    }

    private void HandleKeyDown(object? sender, InputKeyEventArgs e) => _onKey?.Invoke(e.Key, true);

    private void HandleKeyUp(object? sender, InputKeyEventArgs e) => _onKey?.Invoke(e.Key, false);
}
#endif
