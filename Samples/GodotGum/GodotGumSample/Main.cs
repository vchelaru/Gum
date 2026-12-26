using Godot;
using Gum;
using GumKeys = Gum.Forms.Input.Keys;

namespace GodotGumSample;

/// <summary>
/// A Gum screen over a Godot scene. WASD moves the player and a click outside the UI places it, so it is easy to
/// see that the game keeps getting the input Gum does not use.
/// </summary>
public partial class Main : Node2D
{
    private static GumService GumUI => GumService.Default;

    private AutomatedRun? _automatedRun;

    public Vector2 PlayerPosition { get; private set; } = new Vector2(760, 420);

    public int WorldClicks { get; private set; }

    public int UnhandledKeys { get; private set; }

    public override void _Ready()
    {
        GumUI.Initialize(this);
        GumUI.UseKeyboardDefaults();
        GumUI.UseGamepadDefaults();
        GumScreen.Build();

        _automatedRun = AutomatedRun.FromCommandLine(this);
    }

    public override void _Process(double delta)
    {
        _automatedRun?.BeforeUpdate();

        GumUI.Update(delta);
        GumUI.Draw();
        _automatedRun?.AfterDraw();

        Vector2 direction = new Vector2(
            (GumUI.Keyboard.KeyDown(GumKeys.D) ? 1 : 0) - (GumUI.Keyboard.KeyDown(GumKeys.A) ? 1 : 0),
            (GumUI.Keyboard.KeyDown(GumKeys.S) ? 1 : 0) - (GumUI.Keyboard.KeyDown(GumKeys.W) ? 1 : 0));
        PlayerPosition += direction * (float)(200 * delta);
        QueueRedraw();
    }

    // Godot calls this only for input that neither Gum nor a Godot control used.
    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (inputEvent is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click)
        {
            PlayerPosition = click.Position;
            WorldClicks++;
        }
        else if (inputEvent is InputEventKey { Pressed: true })
        {
            UnhandledKeys++;
        }
    }

    public override void _Draw()
    {
        Vector2 size = GetViewportRect().Size;
        for (float x = 0; x < size.X; x += 64)
        {
            DrawLine(new Vector2(x, 0), new Vector2(x, size.Y), new Color(1, 1, 1, 0.08f));
        }
        for (float y = 0; y < size.Y; y += 64)
        {
            DrawLine(new Vector2(0, y), new Vector2(size.X, y), new Color(1, 1, 1, 0.08f));
        }
        DrawCircle(PlayerPosition, 24, Colors.Orange);
    }
}
