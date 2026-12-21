// The Gum feature gallery on SDL3 + SDL_Renderer. Same screens as SilkNetGumSample; the app owns SDL's window,
// renderer and event loop and forwards each event to GumUI.HandleEvent.
//
//   dotnet run                                    interactive window (Esc quits)
//   --driver opengl                               pick SDL's renderer (direct3d11 or opengl; SDL's default otherwise)
//   --screen <name>                               start on a gallery screen (Forms, Sprite, NineSlice, Text, ...)
//   --screenshot <png> [--label <text>]           hidden window: render a few frames, save the PNG with the label, exit
//   --input-test                                  hidden window: push real SDL input events through SDL_PushEvent and
//                                                 check the Forms controls react; exit code 0 = pass
using System.Diagnostics;
using System.Runtime.InteropServices;
using Gum;
using Gum.Forms.Controls;
using Gum.Forms.Input;
using Gum.Wireframe;
using GumSamples;
using SDL3;
using SkiaSharp;

static class Program
{
    static readonly GumGallery gallery = new GumGallery();

    static GumService GumUI => GumService.Default;

    static string? Arg(string[] args, string name)
    {
        int at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
    }

    static int Main(string[] args)
    {
        string? driver = Arg(args, "--driver");
        string? screenshotPath = Arg(args, "--screenshot");
        if (screenshotPath != null) screenshotPath = Path.GetFullPath(screenshotPath);
        // Content (resources/, fonts) is linked into the output folder only, and screens open some files
        // by relative path, so `dotnet run` from the project folder must not leave the cwd there.
        Directory.SetCurrentDirectory(AppContext.BaseDirectory);
        string? label = Arg(args, "--label");
        string? screen = Arg(args, "--screen");
        bool inputTest = args.Contains("--input-test");
        bool hidden = screenshotPath != null || inputTest || Environment.GetEnvironmentVariable("GUM_SAMPLE_HIDDEN") == "1";

        if (!SDL.Init(SDL.InitFlags.Video))
        {
            Console.Error.WriteLine($"SDL_Init failed: {SDL.GetError()}");
            return 1;
        }

        IntPtr window = SDL.CreateWindow("Gum on SDL3 + SDL_Renderer", 1400, 900,
            SDL.WindowFlags.Resizable | (hidden ? SDL.WindowFlags.Hidden : 0));
        IntPtr renderer = window == IntPtr.Zero ? IntPtr.Zero : SDL.CreateRenderer(window, driver);
        if (renderer == IntPtr.Zero)
        {
            Console.Error.WriteLine($"SDL window/renderer creation failed: {SDL.GetError()}");
            return 1;
        }

        try
        {
            // Turns a ContainerRuntime.SourceShaderFile (.sksl) into a runtime effect, as in SilkNetGumSample.
            SkiaGum.CustomSetPropertyOnRenderable.RenderTargetEffectResolver =
                SilkNetGum.Screens.RenderTargetShaderScreen.CompileEffectFromFile;

            GumUI.Initialize(window, renderer, "Content/GumProject/GumProject.gumx");
            Console.WriteLine($"SDL renderer: {GumUI.RendererName}");

            GumUI.UseKeyboardDefaults();
            GumUI.UseGamepadDefaults();
            GumUI.EnableZoomToWindow();

            gallery.Build(inputTest ? "Forms" : screen);

            InputTest? test = inputTest ? new InputTest(window) : null;
            return Run(window, renderer, screenshotPath, label, test);
        }
        finally
        {
            GumUI.Uninitialize();
            SDL.DestroyRenderer(renderer);
            SDL.DestroyWindow(window);
            SDL.Quit();
        }
    }

    static int Run(IntPtr window, IntPtr renderer, string? screenshotPath, string? label, InputTest? test)
    {
        Stopwatch totalTime = Stopwatch.StartNew();
        double previousSeconds = 0;
        const double targetFrameSeconds = 1.0 / 60.0;
        Stopwatch frameTimer = new Stopwatch();
        int frame = 0;

        while (true)
        {
            frameTimer.Restart();

            test?.BeforePoll();
            while (SDL.PollEvent(out SDL.Event e))
            {
                if ((SDL.EventType)e.Type is SDL.EventType.Quit or SDL.EventType.WindowCloseRequested)
                {
                    return 0;
                }
                GumUI.HandleEvent(e);
            }

            if (GumUI.Keyboard.KeyPushed(Keys.Escape))
            {
                return 0;
            }

            // Hidden runs advance a fixed 1/60 s per frame so they don't depend on wall time.
            double seconds = screenshotPath != null || test != null ? frame / 60.0 : totalTime.Elapsed.TotalSeconds;
            GumUI.Update(seconds);
            gallery.Tick(seconds - previousSeconds);
            previousSeconds = seconds;

            if (test != null)
            {
                int? result = test.Step(frame);
                if (result != null)
                {
                    return result.Value;
                }
            }

            if (screenshotPath != null && frame == 5)
            {
                return SaveScreenshot(renderer, screenshotPath, label);
            }

            // Matches MonoGameGumInCode's Color.CornflowerBlue clear.
            SDL.SetRenderDrawColor(renderer, 100, 149, 237, 255);
            SDL.RenderClear(renderer);
            GumUI.Draw();
            SDL.RenderPresent(renderer);
            frame++;

            if (screenshotPath == null && test == null)
            {
                double remaining = targetFrameSeconds - frameTimer.Elapsed.TotalSeconds;
                if (remaining > 0) Thread.Sleep((int)(remaining * 1000));
            }
        }
    }

    // Composites one frame into an SDL target texture (a hidden window's back buffer is not reliable to read) and
    // reads it back with SDL_RenderReadPixels. Test-only readback; the runtime itself never reads pixels back.
    static int SaveScreenshot(IntPtr renderer, string path, string? label)
    {
        SDL.GetRenderOutputSize(renderer, out int width, out int height);
        IntPtr frameTexture = SDL.CreateTexture(renderer, SDL.PixelFormat.ABGR8888, SDL.TextureAccess.Target, width, height);
        if (frameTexture == IntPtr.Zero)
        {
            Console.Error.WriteLine($"SDL_CreateTexture failed: {SDL.GetError()}");
            return 1;
        }
        try
        {
            SDL.SetRenderTarget(renderer, frameTexture);
            SDL.SetRenderDrawColor(renderer, 100, 149, 237, 255);
            SDL.RenderClear(renderer);
            GumUI.Draw();
            byte[] rgba = ReadPixels(renderer, out int readWidth, out int readHeight);

            using SKBitmap bitmap = new SKBitmap(new SKImageInfo(readWidth, readHeight, SKColorType.Rgba8888, SKAlphaType.Unpremul));
            Marshal.Copy(rgba, 0, bitmap.GetPixels(), rgba.Length);
            if (!string.IsNullOrEmpty(label))
            {
                using SKCanvas canvas = new SKCanvas(bitmap);
                using SKFont font = new SKFont(SKTypeface.Default, 28);
                using SKPaint back = new SKPaint { Color = new SKColor(0, 0, 0, 200) };
                using SKPaint text = new SKPaint { Color = SKColors.Yellow, IsAntialias = true };
                float textWidth = font.MeasureText(label);
                canvas.DrawRect(readWidth - textWidth - 24, readHeight - 48, textWidth + 24, 48, back);
                canvas.DrawText(label, readWidth - textWidth - 12, readHeight - 14, SKTextAlign.Left, font, text);
            }
            using SKData png = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(path, png.ToArray());
            Console.WriteLine($"Wrote {path} ({readWidth}x{readHeight})");
            return 0;
        }
        finally
        {
            SDL.SetRenderTarget(renderer, IntPtr.Zero);
            SDL.DestroyTexture(frameTexture);
        }
    }

    static byte[] ReadPixels(IntPtr renderer, out int width, out int height)
    {
        IntPtr read = SDL.RenderReadPixels(renderer, null);
        if (read == IntPtr.Zero) throw new InvalidOperationException($"SDL_RenderReadPixels failed: {SDL.GetError()}");
        IntPtr rgba = SDL.ConvertSurface(read, SDL.PixelFormat.ABGR8888);
        SDL.DestroySurface(read);
        if (rgba == IntPtr.Zero) throw new InvalidOperationException($"SDL_ConvertSurface failed: {SDL.GetError()}");
        try
        {
            SDL.Surface surface = Marshal.PtrToStructure<SDL.Surface>(rgba);
            width = surface.Width;
            height = surface.Height;
            byte[] bytes = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
            {
                Marshal.Copy(surface.Pixels + y * surface.Pitch, bytes, y * width * 4, width * 4);
            }
            return bytes;
        }
        finally
        {
            SDL.DestroySurface(rgba);
        }
    }

    /// <summary>
    /// Drives the Forms screen with real SDL events pushed onto SDL's queue (SDL_PushEvent), so they travel the
    /// app's SDL_PollEvent loop, GumService.HandleEvent and Gum's cursor and keyboard exactly as OS input does.
    /// One step per frame; each push gets a frame for Gum to see it before the check.
    /// </summary>
    sealed class InputTest
    {
        private readonly uint _windowId;
        private readonly List<(string Name, Action Push, Func<bool> Check)> _steps = new();
        private int _stepIndex;
        private int _failures;
        private int _waitUntilFrame = 3;
        private bool _pushed;

        public InputTest(IntPtr window)
        {
            _windowId = SDL.GetWindowID(window);

            Button? navText = null, navForms = null, normalButton = null;
            TextBox? textBox = null;
            ListBox? listBox = null;
            Slider? slider = null;
            double scrollBefore = 0;
            double sliderBefore = 0;

            void Find()
            {
                navText = FindByName<Button>("NavText");
                navForms = FindByName<Button>("NavForms");
                normalButton = FindFirst<Button>(b => b.Text == "Normal Button");
                textBox = FindByName<TextBox>("NormalTextBox");
                listBox = FindFirst<ListBox>(_ => true);
                slider = FindFirst<Slider>(s => s.IsEnabled);
            }

            // The Forms screen's TextBox sits below a 900-pixel-tall window; a taller window brings it on screen and
            // checks that a resize reaches Gum (new SDL texture, re-layout).
            Add("Expand fit mode, resize window to 1400x1300", () => { GumUI.EnableExpandToWindow(); SDL.SetWindowSize(window, 1400, 1300); }, () =>
            {
                SDL.GetRenderOutputSize(SDL.GetRenderer(window), out int w, out int h);
                Console.WriteLine($"  output {w}x{h}, Gum canvas {GumUI.CanvasWidth}x{GumUI.CanvasHeight}, zoom {RenderingLibrary.SystemManagers.Default.Renderer.Camera.Zoom}");
                return h == 1300 && GumUI.CanvasHeight == 1300;
            });
            Add("find controls", Find, () => navText != null && navForms != null && normalButton != null && textBox != null && listBox != null && slider != null);
            Add("hover Normal Button", () => Move(Center(normalButton!)), () => GumUI.Cursor.VisualOver == normalButton!.Visual);
            Add("click nav Text -> Text screen", () => Click(Center(navText!)), () => gallery.CurrentCodeScreen?.GetType().Name == "TextScreen");
            Add("click nav Forms -> Forms screen", () => Click(Center(navForms!)), () => gallery.CurrentCodeScreen?.GetType().Name == "FormsScreen");
            Add("find controls again", Find, () => textBox != null && listBox != null && slider != null);
            Add("click TextBox focuses it", () => Click(Center(textBox!)), () => textBox!.IsFocused);
            Add("type 'Hello' (SDL_EVENT_TEXT_INPUT)", () => TypeText("Hello"), () => textBox!.Text == "Hello");
            Add("Backspace down", () => Key(SDL.Scancode.Backspace, true), () => textBox!.Text == "Hell");
            Add("Backspace up", () => Key(SDL.Scancode.Backspace, false), () => textBox!.Text == "Hell");
            Add("Ctrl down", () => Key(SDL.Scancode.LCtrl, true), () => true);
            Add("Ctrl+A selects all", () => Key(SDL.Scancode.A, true), () => textBox!.SelectionLength == 4);
            Add("release A and Ctrl", () => { Key(SDL.Scancode.A, false); Key(SDL.Scancode.LCtrl, false); }, () => true);
            Add("Tab down moves focus off the TextBox", () => Key(SDL.Scancode.Tab, true), () => !textBox!.IsFocused);
            Add("Tab up", () => Key(SDL.Scancode.Tab, false), () => true);
            Add("wheel over ListBox scrolls it", () =>
            {
                // The screen's ten items all fit; more make the list scrollable.
                for (int i = 10; i < 40; i++) listBox!.Items!.Add("Item " + i);
                scrollBefore = listBox!.VerticalScrollBarValue;
                Move(Center(listBox));
                Wheel(-3);
            }, () => listBox!.VerticalScrollBarValue > scrollBefore);
            Add("press on slider's left end", () =>
            {
                sliderBefore = slider!.Value;
                (float x, float y) = Center(slider);
                Move((slider.Visual.AbsoluteLeft + 6, y));
                Button(1, true, (slider.Visual.AbsoluteLeft + 6, y));
            }, () => true);
            Add("drag to the right end and release", () =>
            {
                (float _, float y) = Center(slider!);
                float right = slider!.Visual.AbsoluteLeft + slider.Visual.AbsoluteWidth - 2;
                Move((right, y));
            }, () => true);
            Add("release raises slider value", () =>
            {
                (float _, float y) = Center(slider!);
                Button(1, false, (slider!.Visual.AbsoluteLeft + slider.Visual.AbsoluteWidth - 2, y));
            }, () => slider!.Value > sliderBefore);
        }

        void Add(string name, Action push, Func<bool> check) => _steps.Add((name, push, check));

        /// <summary>Runs after Update each frame. Returns the exit code when done.</summary>
        public int? Step(int frame)
        {
            if (frame < _waitUntilFrame) return null;
            if (_stepIndex >= _steps.Count)
            {
                Console.WriteLine(_failures == 0 ? "INPUT TEST PASS" : $"INPUT TEST FAIL ({_failures})");
                return _failures == 0 ? 0 : 1;
            }

            var step = _steps[_stepIndex];
            if (!_pushed)
            {
                step.Push();
                _pushed = true;
                // Two frames: one for HandleEvent + Update to see the push, one for layout and events to settle.
                _waitUntilFrame = frame + 2 + _queued.Count;
                return null;
            }

            bool pass;
            try { pass = step.Check(); }
            catch (Exception ex) { pass = false; Console.WriteLine($"  {ex.GetType().Name}: {ex.Message}"); }
            Console.WriteLine($"{(pass ? "PASS" : "FAIL")}  {step.Name}");
            if (!pass) _failures++;
            _stepIndex++;
            _pushed = false;
            _waitUntilFrame = frame + 1;
            return null;
        }

        static T? FindByName<T>(string name) where T : FrameworkElement =>
            FindFirst<T>(element => element.Name == name);

        static T? FindFirst<T>(Func<T, bool> match) where T : FrameworkElement
        {
            Stack<GraphicalUiElement> stack = new(GumUI.Root.Children.OfType<GraphicalUiElement>());
            while (stack.Count > 0)
            {
                GraphicalUiElement visual = stack.Pop();
                if ((visual as InteractiveGue)?.FormsControlAsObject is T element && match(element)) return element;
                foreach (GraphicalUiElement child in visual.Children.OfType<GraphicalUiElement>()) stack.Push(child);
            }
            return null;
        }

        // Gum world coordinates to the window's pixels, through the camera (zoom-to-window may scale).
        static (float X, float Y) Center(FrameworkElement element)
        {
            GraphicalUiElement visual = element.Visual;
            return (visual.AbsoluteLeft + visual.AbsoluteWidth / 2, visual.AbsoluteTop + visual.AbsoluteHeight / 2);
        }

        static (float X, float Y) ToScreen((float X, float Y) world)
        {
            RenderingLibrary.SystemManagers.Default.Renderer.Camera.WorldToScreen(world.X, world.Y, out float x, out float y);
            return (x, y);
        }

        void Push(SDL.Event e)
        {
            if (!SDL.PushEvent(ref e)) Console.WriteLine($"  SDL_PushEvent failed: {SDL.GetError()}");
        }

        void Move((float X, float Y) world)
        {
            (float x, float y) = ToScreen(world);
            SDL.Event e = default;
            e.Motion.Type = SDL.EventType.MouseMotion;
            e.Motion.WindowID = _windowId;
            e.Motion.X = x;
            e.Motion.Y = y;
            Push(e);
        }

        void Button(byte button, bool down, (float X, float Y) world)
        {
            (float x, float y) = ToScreen(world);
            SDL.Event e = default;
            e.Button.Type = down ? SDL.EventType.MouseButtonDown : SDL.EventType.MouseButtonUp;
            e.Button.WindowID = _windowId;
            e.Button.Button = button;
            e.Button.Down = down;
            e.Button.Clicks = 1;
            e.Button.X = x;
            e.Button.Y = y;
            Push(e);
        }

        // A person moves onto a control, presses, then releases, each in a later frame than the last. Events polled in
        // the same frame collapse into one cursor state, so the press and release go out on the next two frames.
        void Click((float X, float Y) world)
        {
            Move(world);
            _queued.Enqueue(() => Button(1, true, world));
            _queued.Enqueue(() => Button(1, false, world));
        }

        private readonly Queue<Action> _queued = new();

        /// <summary>Call before each frame's poll: pushes the next queued event, one per frame.</summary>
        public void BeforePoll()
        {
            if (_queued.Count > 0)
            {
                _queued.Dequeue()();
            }
        }

        void Wheel(float notches)
        {
            SDL.Event e = default;
            e.Wheel.Type = SDL.EventType.MouseWheel;
            e.Wheel.WindowID = _windowId;
            e.Wheel.Y = notches;
            e.Wheel.Direction = SDL.MouseWheelDirection.Normal;
            Push(e);
        }

        void Key(SDL.Scancode scancode, bool down)
        {
            SDL.Event e = default;
            e.Key.Type = down ? SDL.EventType.KeyDown : SDL.EventType.KeyUp;
            e.Key.WindowID = _windowId;
            e.Key.Scancode = scancode;
            e.Key.Down = down;
            Push(e);
        }

        void TypeText(string text)
        {
            // Kept alive for the run: the event holds the pointer until it is polled.
            IntPtr utf8 = Marshal.StringToCoTaskMemUTF8(text);
            SDL.Event e = default;
            e.Text.Type = SDL.EventType.TextInput;
            e.Text.WindowID = _windowId;
            e.Text.Text = utf8;
            Push(e);
        }
    }
}
