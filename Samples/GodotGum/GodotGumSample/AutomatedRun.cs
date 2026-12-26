using Godot;
using Gum;
using Gum.Wireframe;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GumControl = Gum.Forms.Controls.FrameworkElement;
using GumForms = Gum.Forms.Controls;

namespace GodotGumSample;

/// <summary>
/// Drives the sample with Godot's own input events (<c>Input.ParseInputEvent</c>, the queue real input goes
/// through) and checks how Gum, Godot's controls and the game react. Exits with 0 when every check passed.
/// <code>
/// godot --path . -- --input-test [--screenshots folder] [--note text]
/// </code>
/// Each screenshot has the rendering driver, the window size, the step and the note drawn into it.
/// </summary>
public sealed class AutomatedRun
{
    private static GumService GumUI => GumService.Default;

    // Outlives the scene, which one of the steps changes.
    private static AutomatedRun? _current;

    private Main _main;
    private readonly string? _screenshotFolder;
    private readonly string _note;
    private readonly List<(string Name, Action Act, Func<bool> Check, string? Screenshot)> _steps = new();
    private readonly Queue<Action> _queued = new();
    private int _step;
    private int _failures;
    private int _framesToWait = 10;
    private bool _hasActed;
    private bool _hasDrawn = true;
    private bool _isWaitingForScreenshot;
    private MouseButtonMask _heldButtons;

    private AutomatedRun(Main main, string? screenshotFolder, string note)
    {
        _main = main;
        _screenshotFolder = screenshotFolder;
        _note = note;
        AddSteps();
    }

    public static AutomatedRun? FromCommandLine(Main main)
    {
        if (_current != null)
        {
            _current._main = main;
            return _current;
        }

        string[] args = OS.GetCmdlineUserArgs();
        string? Value(string name)
        {
            int index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
        return _current = args.Contains("--input-test")
            ? new AutomatedRun(main, Value("--screenshots"), Value("--note") ?? "")
            : null;
    }

    private void AddSteps()
    {
        GumForms.Button button = Find<GumForms.Button>("ClickButton");
        GumForms.TextBox textBox = Find<GumForms.TextBox>("NameBox");
        GumForms.CheckBox checkBox = Find<GumForms.CheckBox>("SoundCheck");
        GumForms.Slider slider = Find<GumForms.Slider>("VolumeSlider");
        GumForms.ComboBox combo = Find<GumForms.ComboBox>("QualityCombo");
        GumForms.ListBox list = Find<GumForms.ListBox>("ItemList");
        LineEdit lineEdit = _main.GetNode<LineEdit>("GodotPanel/GodotLineEdit");
        Godot.Button godotButton = _main.GetNode<Godot.Button>("GodotPanel/GodotButton");
        int godotClicks = 0;
        godotButton.Pressed += () => godotClicks++;
        Vector2 empty = new Vector2(1000, 500);
        Vector2 before = default;
        int clicksBefore = 0;
        double scrollBefore = 0;

        Step("start", () => { }, () => true, "1-start");

        Step("hover a Gum button", () => Move(Center(button)), () => GumUI.Cursor.VisualOver == button.Visual, "2-hover");
        Step("press it", () => Press(Center(button)), () => GumUI.Cursor.VisualPushed == button.Visual, "3-pressed");
        Step("release it", () => Release(Center(button)), () => button.Text == "Clicked 1");
        Step("press and release within one frame", () => { Press(Center(button)); Release(Center(button)); }, () => button.Text == "Clicked 2");
        Step("the game got no click", () => { }, () => _main.WorldClicks == 0);
        Step("the panel between controls holds the mouse", () => Click(new Vector2(450, 560)), () => _main.WorldClicks == 0);
        Step("a click outside the UI reaches the game", () => Click(empty), () => _main.WorldClicks == 1 && _main.PlayerPosition == empty);
        Step("a click with no move before it presses the Gum button", () => { Press(Center(button)); Release(Center(button)); }, () => button.Text == "Clicked 3");

        Step("a focused button leaves W to the game", () => { before = _main.PlayerPosition; Type(Key.W, 'w'); }, () => _main.PlayerPosition.Y < before.Y);

        Step("click the TextBox", () => Click(Center(textBox)), () => textBox.IsFocused);
        Step("type with characters Godot resolved", () => { Type(Key.H, 'H'); Type(Key.E, 'é'); Type(Key.Y, 'y'); Type(Key.Space, ' '); Type(Key.None, 0x1F600); },
            () => textBox.Text == "Héy \U0001F600", "4-typed-text");
        Step("the game got none of the keys", () => { }, () => _main.UnhandledKeys == 1);
        Step("Backspace", () => Type(Key.Backspace), () => textBox.Text!.Length < "Héy \U0001F600".Length);
        Step("select all and copy", () => { KeyDown(CommandKey); Type(Key.A); Type(Key.C); KeyUp(CommandKey); }, () => textBox.SelectionLength > 0);
        Step("a Godot LineEdit takes the focus", () => Click(Center(lineEdit)), () => lineEdit.HasFocus() && !textBox.IsFocused);
        Step("typing goes to the LineEdit only", () => { before.X = textBox.Text!.Length; Type(Key.G, 'g'); }, () => lineEdit.Text == "g" && textBox.Text!.Length == (int)before.X);
        Step("the TextBox takes it back", () => Click(Center(textBox)), () => textBox.IsFocused && !lineEdit.HasFocus());
        Step("a click outside takes the focus from the TextBox", () => Click(empty), () => InteractiveGue.CurrentInputReceiver == null);
        Step("click the TextBox again", () => Click(Center(textBox)), () => textBox.IsFocused);
        Step("Tab moves on inside Gum", () => Type(Key.Tab), () => !textBox.IsFocused && InteractiveGue.CurrentInputReceiver != null);

        Step("click the CheckBox", () => Click(Center(checkBox)), () => checkBox.IsChecked == true);
        Step("drag the slider past its end", () =>
        {
            Vector2 center = Center(slider);
            Press(center);
            _queued.Enqueue(() => Move(center + new Vector2(60, 0)));
            _queued.Enqueue(() => Move(new Vector2(700, center.Y)));
            _queued.Enqueue(() => Release(new Vector2(700, center.Y)));
        }, () => slider.Value == slider.Maximum && _main.WorldClicks == 2);
        Step("wheel over the ListBox", () => { scrollBefore = list.VerticalScrollBarValue; Wheel(Center(list), MouseButton.WheelDown); }, () => list.VerticalScrollBarValue > scrollBefore);
        Step("trackpad scroll over the ListBox", () => { scrollBefore = list.VerticalScrollBarValue; Pan(Center(list), 1.5f); }, () => list.VerticalScrollBarValue > scrollBefore);

        Step("open the ComboBox", () => Click(Center(combo)), () => combo.IsDropDownOpen, "5-dropdown");
        Step("a click outside closes it", () => Click(empty), () => !combo.IsDropDownOpen);

        Step("a Godot button in front of Gum gets the click", () =>
        {
            clicksBefore = _main.WorldClicks;
            godotButton.Reparent(_main);
            godotButton.GlobalPosition = Center(button) - godotButton.Size / 2;
            GumUI.CanvasLayer!.Layer = -1;
            Click(Center(button));
        }, () => godotClicks == 1 && button.Text == "Clicked 3" && _main.WorldClicks == clicksBefore);
        Step("and closes a drop-down", () =>
        {
            // Without the focus moving, which also closes it.
            godotButton.FocusMode = Control.FocusModeEnum.None;
            combo.IsDropDownOpen = true;
            Click(Center(button));
        }, () => godotClicks == 2 && !combo.IsDropDownOpen);
        Step("back behind Gum it doesn't", () =>
        {
            GumUI.CanvasLayer!.Layer = 1;
            Click(Center(button));
        }, () => godotClicks == 2 && button.Text == "Clicked 4" && _main.WorldClicks == clicksBefore);
        Step("put it back", () => godotButton.Reparent(_main.GetNode("GodotPanel")), () => true);

        Step("make the window smaller", () => _main.GetWindow().Size = new Vector2I(900, 560), () => IsCanvas(900, 560), "6-resized-smaller");
        Step("make the window larger", () => _main.GetWindow().Size = new Vector2I(1400, 800), () => IsCanvas(1400, 800), "7-resized-larger");
        Step("click after resizing", () => Click(Center(button)), () => button.Text == "Clicked 5");
        Step("stretch the canvas to the window", () =>
        {
            Window window = _main.GetWindow();
            window.ContentScaleSize = new Vector2I(700, 400);
            window.ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
        }, () => IsCanvas(700, 400), "8-stretched");
        Step("click while stretched", () => Click(Center(button)), () => button.Text == "Clicked 6");

        Step("load a res:// project, twice", LoadProjectTwice, () => GumUI.Root.Children.Count == 0);

        GumForms.TextBox lateBox = null!;
        void FocusNewTextBox()
        {
            lateBox = new GumForms.TextBox();
            lateBox.Visual.AddToRoot();
            lateBox.IsFocused = true;
        }
        Step("a second Initialize takes the focus from the old UI", () =>
        {
            FocusNewTextBox();
            _queued.Enqueue(() => GumUI.Initialize(_main));
        }, () => InteractiveGue.CurrentInputReceiver == null);
        Step("a TextBox focused right after it keeps the focus", () =>
        {
            FocusNewTextBox();
            _queued.Enqueue(() =>
            {
                GumUI.Initialize(_main);
                FocusNewTextBox();
            });
        }, () => lateBox.IsFocused && _main.GetViewport().GuiGetFocusOwner() != null);
        Step("removing it gives up Godot's focus too", () => lateBox.Visual.RemoveFromRoot(),
            () => InteractiveGue.CurrentInputReceiver == null && _main.GetViewport().GuiGetFocusOwner() == null);

        bool isReleased = false;
        Step("Uninitialize and start again", () =>
        {
            GumUI.Uninitialize();
            isReleased = GumUI.CanvasLayer == null;
            GumUI.Initialize(_main);
            GumScreen.Build();
            Click(Center(Find<GumForms.Button>("ClickButton")));
        }, () => isReleased && Find<GumForms.Button>("ClickButton").Text == "Clicked 1", "9-started-again");
        Step("the game goes on after Gum's host is freed", () =>
        {
            Node host = new Node();
            _main.AddChild(host);
            GumUI.Initialize(host);
            GumScreen.Build();
            _queued.Enqueue(host.Free);
        }, () => GumUI.CanvasLayer == null);

        Main oldMain = null!;
        Step("a Gum button changes the scene", () =>
        {
            oldMain = _main;
            GumUI.Initialize(_main);
            GumScreen.Build();
            GumForms.Button reload = Find<GumForms.Button>("ClickButton");
            reload.Click += (_, _) => _main.GetTree().ReloadCurrentScene();
            Click(Center(reload));
        }, () => _main != oldMain && Find<GumForms.Button>("ClickButton").Text == "Click me", "10-scene-changed");
        Step("a window that loses the focus releases buttons and keys", () =>
        {
            Press(empty / 2);
            KeyDown(Key.W, 'w');
            _queued.Enqueue(() => _main.GetTree().Root.PropagateNotification((int)Node.NotificationWMWindowFocusOut));
        }, () => !GumUI.Cursor.PrimaryDown && !GumUI.Keyboard.KeyDown(Gum.Forms.Input.Keys.W));
        Step("click in the new scene", () =>
        {
            Release(empty / 2);
            KeyUp(Key.W);
            Click(Center(Find<GumForms.Button>("ClickButton")));
        }, () => Find<GumForms.Button>("ClickButton").Text == "Clicked 1");
    }

    // Loading a project changes the folder Gum looks in, which must not break the next res:// path.
    private void LoadProjectTwice()
    {
        const string folder = "res://AutomatedRunProject";
        Directory.CreateDirectory(ProjectSettings.GlobalizePath(folder));
        File.WriteAllText(ProjectSettings.GlobalizePath(folder + "/Empty.gumx"), "<GumProjectSave />");
        try
        {
            GumUI.Initialize(_main, folder + "/Empty.gumx");
            GumUI.Initialize(_main, folder + "/Empty.gumx");
        }
        finally
        {
            Directory.Delete(ProjectSettings.GlobalizePath(folder), recursive: true);
        }
    }

    private static Key CommandKey => OperatingSystem.IsMacOS() ? Key.Meta : Key.Ctrl;

    private static bool IsCanvas(int width, int height) =>
        GumUI.CanvasWidth == width && GumUI.CanvasHeight == height
        && GumUI.Root.AbsoluteWidth == width;

    private void Step(string name, Action act, Func<bool> check, string? screenshot = null) =>
        _steps.Add((name, act, check, screenshot));

    /// <summary>Call every frame after Gum's Draw.</summary>
    public void AfterDraw() => _hasDrawn = true;

    /// <summary>Call every frame before Gum's Update.</summary>
    public void BeforeUpdate()
    {
        // Godot prints an exception from _Process and goes on with the next frame.
        if (!_hasDrawn)
        {
            GD.Print("FAIL  the last frame threw an exception");
            _failures++;
        }
        _hasDrawn = false;

        if (_isWaitingForScreenshot)
        {
            return;
        }
        if (_queued.Count > 0)
        {
            _queued.Dequeue()();
            _framesToWait = 4;
            return;
        }
        if (_framesToWait-- > 0)
        {
            return;
        }
        if (_step == _steps.Count)
        {
            GD.Print(_failures == 0 ? $"INPUT TEST PASS ({_step} steps)" : $"INPUT TEST FAIL ({_failures} of {_step})");
            _main.GetTree().Quit(_failures == 0 ? 0 : 1);
            _framesToWait = int.MaxValue;
            return;
        }

        (string name, Action act, Func<bool> check, string? screenshot) = _steps[_step];
        if (!_hasActed)
        {
            act();
            _hasActed = true;
            _framesToWait = 5;
            return;
        }

        bool passed = check();
        GD.Print(passed ? "PASS  " : "FAIL  ", name);
        _failures += passed ? 0 : 1;
        _step++;
        _hasActed = false;
        _framesToWait = 0;
        if (screenshot != null && _screenshotFolder != null)
        {
            _isWaitingForScreenshot = true;
            RenderingServer.FramePostDraw += SaveAndGoOn;
        }

        void SaveAndGoOn()
        {
            RenderingServer.FramePostDraw -= SaveAndGoOn;
            SaveScreenshot(Path.Combine(_screenshotFolder!, screenshot + ".png"), name);
            _isWaitingForScreenshot = false;
        }
    }

    // Reads the finished frame back from Godot and draws the label into it.
    private void SaveScreenshot(string path, string step)
    {
        Image image = _main.GetViewport().GetTexture().GetImage();
        image.Convert(Image.Format.Rgba8);
        byte[] pixels = image.GetData();
        string label = $"Godot {Engine.GetVersionInfo()["string"]}  {RenderingServer.GetCurrentRenderingDriverName()}  " +
            $"{image.GetWidth()}x{image.GetHeight()}  {step}  {_note}";

        using SKBitmap bitmap = new SKBitmap(new SKImageInfo(image.GetWidth(), image.GetHeight(), SKColorType.Rgba8888, SKAlphaType.Unpremul));
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bitmap.GetPixels(), pixels.Length);
        using SKCanvas canvas = new SKCanvas(bitmap);
        using SKFont font = new SKFont(SKTypeface.Default, 18);
        using SKPaint back = new SKPaint { Color = SKColors.Black };
        using SKPaint text = new SKPaint { Color = SKColors.Yellow, IsAntialias = true };
        canvas.DrawRect(0, bitmap.Height - 26, bitmap.Width, 26, back);
        canvas.DrawText(label, 8, bitmap.Height - 8, SKTextAlign.Left, font, text);
        Directory.CreateDirectory(_screenshotFolder!);
        using FileStream file = File.Create(path);
        bitmap.Encode(file, SKEncodedImageFormat.Png, 100);
        GD.Print("Wrote ", path);
    }

    private static T Find<T>(string name) where T : GumControl
    {
        Stack<GraphicalUiElement> remaining = new(GumUI.Root.Children);
        while (remaining.Count > 0)
        {
            GraphicalUiElement visual = remaining.Pop();
            if ((visual as InteractiveGue)?.FormsControlAsObject is T control && control.Name == name)
            {
                return control;
            }
            foreach (GraphicalUiElement child in visual.Children)
            {
                remaining.Push(child);
            }
        }
        throw new InvalidOperationException($"No {typeof(T).Name} named {name}.");
    }

    private static Vector2 Center(GumControl control) => new Vector2(
        control.Visual.AbsoluteLeft + control.Visual.AbsoluteWidth / 2,
        control.Visual.AbsoluteTop + control.Visual.AbsoluteHeight / 2);

    private static Vector2 Center(Control control) => control.GetGlobalRect().GetCenter();

    // ParseInputEvent takes window positions, as the operating system reports them.
    private Vector2 ToWindow(Vector2 position) => _main.GetViewport().GetFinalTransform() * position;

    private void Move(Vector2 position) => Input.ParseInputEvent(new InputEventMouseMotion
    {
        Position = ToWindow(position),
        GlobalPosition = ToWindow(position),
        ButtonMask = _heldButtons,
    });

    private void Press(Vector2 position) => SendButton(position, MouseButton.Left, true);

    private void Release(Vector2 position) => SendButton(position, MouseButton.Left, false);

    private void Click(Vector2 position)
    {
        Move(position);
        _queued.Enqueue(() => Press(position));
        _queued.Enqueue(() => Release(position));
    }

    private void Wheel(Vector2 position, MouseButton direction)
    {
        Move(position);
        SendButton(position, direction, true);
        SendButton(position, direction, false);
    }

    private void SendButton(Vector2 position, MouseButton button, bool isPressed)
    {
        MouseButtonMask mask = (MouseButtonMask)(1 << ((int)button - 1));
        _heldButtons = isPressed ? _heldButtons | mask : _heldButtons & ~mask;
        Input.ParseInputEvent(new InputEventMouseButton
        {
            Position = ToWindow(position),
            GlobalPosition = ToWindow(position),
            ButtonIndex = button,
            ButtonMask = _heldButtons,
            Pressed = isPressed,
        });
    }

    private void Pan(Vector2 position, float delta)
    {
        Move(position);
        Input.ParseInputEvent(new InputEventPanGesture { Position = ToWindow(position), Delta = new Vector2(0, delta) });
    }

    private static void Type(Key key, int unicode = 0)
    {
        KeyDown(key, unicode);
        KeyUp(key);
    }

    private static void KeyDown(Key key, int unicode = 0) => SendKey(key, unicode, true);

    private static void KeyUp(Key key) => SendKey(key, 0, false);

    private static void SendKey(Key key, int unicode, bool isPressed) => Input.ParseInputEvent(new InputEventKey
    {
        Keycode = key,
        PhysicalKeycode = key,
        Unicode = unicode,
        Pressed = isPressed,
    });
}
