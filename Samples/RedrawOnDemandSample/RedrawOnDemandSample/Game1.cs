using System.Diagnostics;
using System.Threading;
using Gum;
using Gum.Forms;
using Gum.Forms.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace RedrawOnDemandSample;

// Draws only when something changed: Gum reports its own changes through GumService.IsRedrawNeeded, and
// the game reports the rest (here, a counter that ticks once per second). The game paces itself with one
// sleep per frame, because MonoGame's fixed-step wait spins the CPU while it waits.
public class Game1 : Game
{
    const double FrameMilliseconds = 1000.0 / 60.0;

    readonly GraphicsDeviceManager _graphics;
    readonly GumService _gum = new GumService();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    double _nextFrameMilliseconds;

    Label _counter = null!;
    int _count;
    double _nextCountSeconds = 1;

    // Shown in the window title so skipped frames are visible.
    int _drawCount;
    int _updateCount;

    public Game1()
    {
        _graphics = new GraphicsDeviceManager(this);
        // Unthrottled loop, paced by the sleep at the end of Update. Vsync stays on so drawn frames don't tear;
        // a skipped frame never presents, so it never waits for vsync.
        IsFixedTimeStep = false;
        _graphics.SynchronizeWithVerticalRetrace = true;
        IsMouseVisible = true;
    }

    protected override void Initialize()
    {
        _gum.Initialize(this, DefaultVisualsVersion.V3);

        StackPanel panel = new StackPanel();
        panel.Spacing = 8;
        panel.X = 20;
        panel.Y = 20;
        panel.AddToRoot();

        _counter = new Label();
        _counter.Text = "Count: 0";
        panel.AddChild(_counter);

        for (int i = 0; i < 4; i++)
        {
            Button button = new Button();
            button.Text = $"Button {i}";
            panel.AddChild(button);
        }

        base.Initialize();
    }

    protected override void Update(GameTime gameTime)
    {
        _updateCount++;
        _gum.Update(gameTime);

        // The game's own visual changes. A layout or state change is already in IsRedrawNeeded; a change
        // that needs neither (Color, Alpha, texture coordinates set in code) must be reported here.
        bool gameChangedVisuals = false;
        if (gameTime.TotalGameTime.TotalSeconds >= _nextCountSeconds)
        {
            _nextCountSeconds += 1;
            _count++;
            _counter.Text = $"Count: {_count}";
            gameChangedVisuals = true;
        }

        if (!gameChangedVisuals && !_gum.IsRedrawNeeded)
        {
            SuppressDraw();
        }

        SleepUntilNextFrame();
        base.Update(gameTime);
    }

    // One sleep per frame to the next 60 Hz tick. After a long stall the schedule restarts from now
    // instead of running frames back to back to catch up.
    void SleepUntilNextFrame()
    {
        double now = _clock.Elapsed.TotalMilliseconds;
        if (_nextFrameMilliseconds < now - FrameMilliseconds)
        {
            _nextFrameMilliseconds = now;
        }
        int remaining = (int)(_nextFrameMilliseconds - now);
        if (remaining > 0)
        {
            Thread.Sleep(remaining);
        }
        _nextFrameMilliseconds += FrameMilliseconds;
    }

    protected override void Draw(GameTime gameTime)
    {
        _drawCount++;
        Window.Title = $"Draws: {_drawCount}  Updates: {_updateCount}";

        GraphicsDevice.Clear(new Color(30, 30, 40));
        _gum.Draw();
        base.Draw(gameTime);
    }
}
