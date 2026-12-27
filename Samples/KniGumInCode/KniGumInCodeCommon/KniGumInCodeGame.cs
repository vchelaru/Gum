using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using Microsoft.Xna.Framework.Media;
using Gum.GueDeriving;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Gum.Wireframe;
using Gum;
using Gum.Forms.Controls;

namespace KniGumInCode;

public class KniGumInCodeGame : Game
{
    private GraphicsDeviceManager _graphics;
    private SpriteBatch _spriteBatch;
    static GumService GumUI => GumService.Default;
    Layer layer;

    public KniGumInCodeGame()
    {
        // Gum.Shapes draws with Apos.Shapes, which needs the HiDef profile.
        _graphics = new GraphicsDeviceManager(this) { GraphicsProfile = GraphicsProfile.HiDef };
        Content.RootDirectory = "Content";
        IsMouseVisible = true;

        _graphics.SupportedOrientations = DisplayOrientation.LandscapeLeft | DisplayOrientation.LandscapeRight;
#if (ANDROID || iOS)
        graphics.IsFullScreen = true;
#endif

    }

    protected override void Initialize()
    {
        GumUI.Initialize(this, Gum.Forms.DefaultVisualsVersion.Newest);

        GumUI.UseKeyboardDefaults();

        GumUI.UseGamepadDefaults();

        // Scales the whole canvas to fit the window.
        GumUI.EnableZoomToWindow();

        // uncomment one of these to create a layout. Only have one uncommented or else UI overlaps
        CreateMixedLayout();
        //CreateTextLayout();
        //CreateInvisibleLayout();
        //new MonoGameGumInCode.Screens.LottieScreen().AddToRoot();

        CreateAddOnStatus();

        base.Initialize();
    }

    private void CreateInvisibleLayout()
    {
        GraphicalUiElement.CanvasWidth = 800;
        GraphicalUiElement.CanvasHeight = 600;

        GraphicalUiElement parentContainer = new(new InvisibleRenderable(), null!)
        {
            X = 5,
            Y = 5,
            Width = 40,
            Height = 0,

            HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren,
            ChildrenLayout = Gum.Managers.ChildrenLayout.LeftToRightStack,
            WrapsChildren = true
        };

        for (int i = 0; i < 10; i++)
        {
            GraphicalUiElement buttonWrapper = new(new InvisibleRenderable(), null!)
            {
                WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute,
                Width = 20,
                XOrigin = RenderingLibrary.Graphics.HorizontalAlignment.Left,
                XUnits = Gum.Converters.GeneralUnitType.PixelsFromSmall,
                X = 0,

                HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute,
                Height = 1
            };

            parentContainer.Children.Add(buttonWrapper);
        }

        parentContainer.UpdateLayout();
    }

    private void CreateTextLayout()
    {
        var container = new ContainerRuntime();
        container.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToParent;
        container.HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToParent;
        // Give it 2 pixels on each side so text doesn't bump up against the edge of the screen
        container.X = 2;
        container.Y = 2;
        container.Width = -4;
        container.Height = -4;
        container.ChildrenLayout = Gum.Managers.ChildrenLayout.TopToBottomStack;
        container.StackSpacing = 4;
        container.AddToManagers();

        var textRuntime = new TextRuntime();
        textRuntime.Text = "Hi, I'm default text";
        container.Children.Add(textRuntime);

        var withOutline = new TextRuntime();
        withOutline.Text = "I am text that has an outline.";
        (withOutline.Component as RenderingLibrary.Graphics.Text).RenderBoundary = true;
        container.Children.Add(withOutline);
    }

    // The add-on packages set themselves up with no call above (#9366): a rounded rectangle needs Gum.Shapes, a font for
    // any size needs KernSmith, and Gum.Expressions evaluates arithmetic. AddOnStatus reports each for the browser tests.
    private void CreateAddOnStatus()
    {
        new RectangleRuntime
        {
            Name = "AddOnShape", X = 560, Y = 10, Width = 120, Height = 60, CornerRadius = 20, IsFilled = true,
            FillColor = new Color(255, 140, 0),
        }.AddToRoot();

        TextRuntime status = new TextRuntime { Name = "AddOnStatus", X = 560, Y = 80, FontSize = 22 };
        status.AddToRoot();
        // A rasterizer that fails falls back to another font, so check this text's font is in KernSmith's atlas.
        bool kernSmithRasterized = CustomSetPropertyOnRenderable.InMemoryFontCreator is KernSmith.Gum.KernSmithFontCreator creator
            && status.Typeface?.Texture is Texture2D texture
            && System.Linq.Enumerable.Contains(creator.AtlasPages, texture);
        status.Text = "shapes=" + Gum.Renderables.ShapeRenderer.Self.IsInitialized +
                      " font=" + CustomSetPropertyOnRenderable.InMemoryFontCreator?.GetType().Name +
                      " rasterized=" + kernSmithRasterized +
                      " expressions=" + EvaluatesArithmetic();
    }

    // Parses with Roslyn at startup, as a project with arithmetic variable references does; the first click after it
    // must still work (#9373).
    private static bool EvaluatesArithmetic()
    {
        object result = GumRuntime.ElementSaveExtensions.CustomEvaluateExpression?.Invoke(
            new Gum.DataTypes.Variables.StateSave(), "40 + 60", "float", null);
        return Equals(result, 100f);
    }

    private void CreateMixedLayout()
    {
        CreateVisualsStack();

        CreateFormsStack();

        CreateShaderSquares();
    }

    // Two red squares, one drawn through Grayscale.fx (compiled at runtime by ShadowDusk, in the browser too).
    private void CreateShaderSquares()
    {
        ContainerRuntime shaded = CreateRedSquare("ShaderSquare", 180);
        shaded.SourceShaderFile = "Grayscale.fx";

        CreateRedSquare("PlainSquare", 300);
    }

    private static ContainerRuntime CreateRedSquare(string name, float y)
    {
        var container = new ContainerRuntime();
        container.Name = name;
        container.X = 300;
        container.Y = y;
        container.Width = 100;
        container.Height = 100;
        container.IsRenderTarget = true;
        container.AddChild(new RectangleRuntime
        {
            Width = 100,
            Height = 100,
            IsFilled = true,
            FillColor = Color.Red,
            StrokeWidth = 0,
            IsAntialiased = false,
        });
        container.AddToRoot();
        return container;
    }

    private void CreateFormsStack()
    {
        var stackPanel = new StackPanel();
        stackPanel.AddToRoot();
        stackPanel.X = 300;
        stackPanel.Spacing = 4;

        for(int i = 0; i < 2; i++)
        {
            var textBox = new TextBox();
            // Names let browser automation find these (see KniGumInCode.BlazorGL/README.md).
            textBox.Name = "TextBox" + (i + 1);
            stackPanel.AddChild(textBox);
            textBox.Width = 250;
        }

        var comboBox = new ComboBox();
        comboBox.Name = "OptionsComboBox";
        stackPanel.AddChild(comboBox);
        for(int i = 0; i < 5; i++)
        {
            comboBox.Items.Add("Option " + (i + 1));
        }

        PasswordBox passwordBox = new PasswordBox { Name = "PasswordBox", X = 410, Y = 240, Width = 200, MaxLength = 6 };
        passwordBox.AddToRoot();

        // In the lower half, which a phone's keyboard covers.
        TextBox multiLineTextBox = new TextBox
        {
            Name = "MultiLineTextBox", X = 410, Y = 380, Width = 200, Height = 80,
            AcceptsReturn = true, AcceptsTab = true, TextWrapping = Gum.Forms.TextWrapping.Wrap,
        };
        multiLineTextBox.AddToRoot();
    }

    private void CreateVisualsStack()
    {
        bool addLayeredObject = false;
        if (addLayeredObject)
        {
            layer = SystemManagers.Default.Renderer.AddLayer();
            layer.LayerCameraSettings = new LayerCameraSettings();
            layer.LayerCameraSettings.IsInScreenSpace = true;

            var layeredRectangle = new RectangleRuntime();
            layeredRectangle.X = 10;
            layeredRectangle.Y = 10;
            layeredRectangle.Width = 120;
            layeredRectangle.Height = 120;
            layeredRectangle.IsFilled = true;
            layeredRectangle.FillColor = Color.Blue;
            layeredRectangle.StrokeWidth = 0;
            layeredRectangle.IsAntialiased = false;
            layeredRectangle.AddToManagers(SystemManagers.Default, layer);
        }

        var container = new ContainerRuntime();
        container.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToParent;
        container.HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToParent;
        container.Width = 0;
        container.Height = 0;
        container.ChildrenLayout = Gum.Managers.ChildrenLayout.TopToBottomStack;
        container.AddToRoot();

        AddText(container, "This is a colored rectangle:").Name = "TitleText";

        var coloredRectangleInstance = new RectangleRuntime();
        coloredRectangleInstance.Name = "ColoredRectangle";
        coloredRectangleInstance.X = 10;
        coloredRectangleInstance.Y = 10;
        coloredRectangleInstance.Width = 120;
        coloredRectangleInstance.Height = 24;
        coloredRectangleInstance.IsFilled = true;
        coloredRectangleInstance.FillColor = Color.White;
        coloredRectangleInstance.StrokeWidth = 0;
        coloredRectangleInstance.IsAntialiased = false;
        container.Children.Add(coloredRectangleInstance);

        AddText(container, "This is a (line) rectangle:");

        var lineRectangle = new RectangleRuntime();
        lineRectangle.X = 10;
        lineRectangle.Y = 10;
        lineRectangle.Width = 120;
        lineRectangle.Height = 24;
        lineRectangle.StrokeColor = Color.Pink;
        container.Children.Add(lineRectangle);


        AddText(container, "This is a sprite:");

        var sprite = new SpriteRuntime();
        sprite.X = 10;
        sprite.Y = 10;
        sprite.SourceFileName = "BearTexture.png";
        container.Children.Add(sprite);

        AddText(container, "This is a NineSlice:");
        var nineSlice = new NineSliceRuntime();
        nineSlice.X = 10;
        nineSlice.Y = 10;
        nineSlice.SourceFileName = "Frame.png";
        nineSlice.Width = 256;
        nineSlice.Height = 48;
        container.Children.Add(nineSlice);

        var customText = new TextRuntime();
        customText.Width = 300;
        customText.UseCustomFont = true;
        customText.CustomFontFile = "WhitePeaberryOutline/WhitePeaberryOutline.fnt";
        customText.Text = "Hello, I am using a custom font.\nPretty cool huh?";
        container.Children.Add(customText);

        AddText(container, "This is a polygon:");
        var polygon = new PolygonRuntime();
        polygon.Name = "PolygonRuntime";
        polygon.X = 10;
        polygon.Y = 10;
        polygon.Color = Color.Red;

        var size = 30;

        polygon.Width = size;
        polygon.Height = size;
        polygon.StrokeDashLength = 2f;
        polygon.StrokeGapLength = 2f;
        polygon.SetPoints(new System.Numerics.Vector2[]
        {
            new System.Numerics.Vector2(0, 0),
            new System.Numerics.Vector2(0, size),
            new System.Numerics.Vector2(size, size),
            new System.Numerics.Vector2(size, 0),
            new System.Numerics.Vector2(0, 0),
        });
        container.Children.Add(polygon);
    }

    private static TextRuntime AddText(ContainerRuntime container, string text)
    {
        var textInstance = new TextRuntime();

        // adds a gap between this text and the item above
        textInstance.Y = 8;

        textInstance.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        textInstance.Width = 0;

        textInstance.HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;

        // Makes it so the item below appears closer to the text:
        textInstance.Height = -8;

        textInstance.Text = text;
        container.Children.Add(textInstance);
        return textInstance;
    }

    protected override void LoadContent()
    {
        _spriteBatch = new SpriteBatch(GraphicsDevice);

        // TODO: Use this.Content to load your game content here
    }

    protected override void UnloadContent()
    {
        // TODO: Unload any non ContentManager content here
    }

    protected override void Update(GameTime gameTime)
    {
        GumUI.Update(gameTime);

        bool moveCameraWithMouse = false;
        if(moveCameraWithMouse)
        {
            MoveCameraWithMouse();

        }

        base.Update(gameTime);
    }

    private static void MoveCameraWithMouse()
    {
        var camera = SystemManagers.Default.Renderer.Camera;
        var mouseState = Mouse.GetState();
        camera.X = mouseState.X;
        camera.Y = mouseState.Y;
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.CornflowerBlue);

        GumUI.Draw();


        base.Draw(gameTime);
    }
}
