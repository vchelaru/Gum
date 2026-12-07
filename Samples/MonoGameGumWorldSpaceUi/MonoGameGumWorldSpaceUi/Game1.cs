using System;
using Gum;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace MonoGameGumWorldSpaceUi;

/// <summary>
/// Gum UI drawn into a render target, shown on a quad in a 3D scene, and clickable through the quad.
/// <see cref="Gum.Input.Cursor.PositionMapper"/> turns the mouse into render-target pixels each frame, so Gum's normal
/// hit-testing and Forms events work unchanged.
/// </summary>
public class Game1 : Game
{
    const int CanvasWidth = 400;
    const int CanvasHeight = 300;

    GumService GumUI => GumService.Default;

    readonly GraphicsDeviceManager _graphics;

    protected readonly WorldQuadProjection Projection = new WorldQuadProjection
    {
        QuadSize = new Vector2(4, 3),
        CanvasSize = new Vector2(CanvasWidth, CanvasHeight),
        View = Matrix.CreateLookAt(new Vector3(0, 0.6f, 5f), Vector3.Zero, Vector3.Up),
    };

    RenderTarget2D _uiTarget = null!;
    BasicEffect _effect = null!;
    VertexPositionTexture[] _quad = null!;

    public Game1()
    {
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1280,
            PreferredBackBufferHeight = 720,
        };
        IsMouseVisible = true;
    }

    protected override void Initialize()
    {
        GumUI.Initialize(this);
        GumUI.UseKeyboardDefaults();
        GumUI.UseGamepadDefaults();

        // Gum lays out and hit-tests in render-target pixels, not window pixels.
        GumUI.CanvasWidth = CanvasWidth;
        GumUI.CanvasHeight = CanvasHeight;
        // Each frame the mouse or touch is mapped through the quad to render-target pixels.
        GumUI.Cursor.PositionMapper = screen => Projection.MapCursorPosition(screen, GumUI.Cursor);

        BuildUi();

        base.Initialize();
    }

    void BuildUi()
    {
        var background = new RectangleRuntime { IsFilled = true, FillColor = new Color(30, 60, 90) };
        background.Dock(Dock.Fill);
        background.AddToRoot();

        var panel = new StackPanel { Spacing = 12 };
        panel.Visual.X = 20;
        panel.Visual.Y = 20;
        panel.AddToRoot();

        panel.AddChild(new Label { Text = "Gum UI on a 3D quad" });

        var button = new Button { Text = "Click me", Width = 200 };
        int clicks = 0;
        button.Click += (_, _) => button.Text = $"Clicked {++clicks}";
        panel.AddChild(button);

        // Drag the thumb off the quad: the cursor stays on the quad's edge until the button is released.
        var sliderLabel = new Label { Text = "Slider: 50" };
        var slider = new Slider { Minimum = 0, Maximum = 100, Value = 50, Width = 300 };
        slider.ValueChanged += (_, _) => sliderLabel.Text = $"Slider: {slider.Value:0}";
        panel.AddChild(slider);
        panel.AddChild(sliderLabel);

        // Scrolls with the mouse wheel or by dragging its scroll bar, through the quad like everything else.
        var listBox = new ListBox { Width = 300, Height = 100 };
        for (int i = 1; i <= 10; i++)
        {
            listBox.Items.Add($"Item {i}");
        }
        panel.AddChild(listBox);
    }

    protected override void LoadContent()
    {
        _uiTarget = new RenderTarget2D(GraphicsDevice, CanvasWidth, CanvasHeight);
        _effect = new BasicEffect(GraphicsDevice) { TextureEnabled = true };
        _quad = Projection.CreateQuadVertices();
    }

    protected override void Update(GameTime gameTime)
    {
        // The quad sways, so the cursor mapping has to follow a moving target.
        float sway = 0.6f * MathF.Sin((float)gameTime.TotalGameTime.TotalSeconds * 0.5f);
        Projection.QuadWorld = Matrix.CreateRotationX(-0.3f) * Matrix.CreateRotationY(sway);
        Projection.Viewport = GraphicsDevice.Viewport;
        Projection.Projection = Matrix.CreatePerspectiveFieldOfView(
            MathHelper.ToRadians(50), GraphicsDevice.Viewport.AspectRatio, 0.1f, 100f);

        GumUI.Update(gameTime);
        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        // 1. Gum into its render target.
        GraphicsDevice.SetRenderTarget(_uiTarget);
        GraphicsDevice.Clear(Color.Transparent);
        GumUI.Draw();
        GraphicsDevice.SetRenderTarget(null);

        // 2. The render target as the texture of a quad in the 3D scene.
        GraphicsDevice.Clear(new Color(20, 20, 24));
        GraphicsDevice.BlendState = Microsoft.Xna.Framework.Graphics.BlendState.AlphaBlend;
        GraphicsDevice.DepthStencilState = DepthStencilState.Default;
        GraphicsDevice.RasterizerState = RasterizerState.CullNone;
        GraphicsDevice.SamplerStates[0] = SamplerState.LinearClamp;
        _effect.World = Projection.QuadWorld;
        _effect.View = Projection.View;
        _effect.Projection = Projection.Projection;
        _effect.Texture = _uiTarget;
        foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            GraphicsDevice.DrawUserPrimitives(PrimitiveType.TriangleStrip, _quad, 0, 2);
        }

        base.Draw(gameTime);
    }
}
