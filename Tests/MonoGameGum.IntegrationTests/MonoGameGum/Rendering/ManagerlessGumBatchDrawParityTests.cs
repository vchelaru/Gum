using System;
using System.Collections.Generic;
using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using KernSmith.Gum;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// A visual created in code with no managers (never added to Root or to managers) and drawn only through
/// <see cref="GumBatch"/> draws the same pixels as the same visual under Root drawn by GumService.Draw.
/// Each case draws a fresh visual through one GumBatch path and compares it with the Root reference.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class ManagerlessGumBatchDrawParityTests : BaseTestClass
{
    private const int Width = 160;
    private const int Height = 120;

    // Two draws of the same scene through different paths may differ by rounding in a few channels.
    private const int MaxChannelDifference = 2;

    private static readonly string TestFontPath = System.IO.Path.GetFullPath(
        System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "SkiaGum.Tests", "Assets", "Fonts", "TestFont.ttf"));

    public enum Scene
    {
        ColoredRectangle,
        DefaultFontText,
        BbCodeText,
        OversampledTextAtZoom2,
        GrownFontTextAtZoom2,
        FilledRectangleWithScreenPixelStrokeAtZoom2,
        RectangleWithScreenPixelCornerRadiusAtZoom2,
        CircleWithStroke,
        Polygon,
        SpriteWithTexture,
        NineSliceWithTexture,
        ClipsChildren,
        ContainerAlpha,
        InvisibleChild,
        AdditiveBlend,
        RotatedWrappedText,
        TextMaxLettersToShow,
        StackedChildren,
        CameraPositionOffset,
        CameraZoom2,
        Button,
        Label,
        TextBoxWithSelection,
        ListBoxScrolled,
        CheckBox,
        Slider,
    }

    public enum GumBatchPath
    {
        Immediate,
        Deferred,
        ManagedVisual,
        IdentityMatrix,
        NestedInManagerlessParent,
    }

    public static IEnumerable<object[]> Cases()
    {
        foreach (Scene scene in Enum.GetValues<Scene>())
        {
            foreach (GumBatchPath path in Enum.GetValues<GumBatchPath>())
            {
                yield return new object[] { scene, path };
            }
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void GumBatchDraw_MatchesRootDraw(Scene scene, GumBatchPath path)
    {
        using ShapeGameLease game = new();
        game.RunOneFrame();

        SystemManagers managers = SystemManagers.Default;
        Camera camera = managers.Renderer.Camera;
        float savedZoom = camera.Zoom;
        float savedCameraX = camera.X;
        float savedCameraY = camera.Y;
        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        List<Texture2D> textures = new();
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(game.GraphicsDevice);
            TextRuntime.UseFontOversampling = true;
            ApplyCamera(scene, camera);

            GraphicalUiElement reference = CreateScene(scene, game.GraphicsDevice, textures);
            reference.AddToRoot();
            Color[] expected;
            try
            {
                expected = RenderThroughRoot(game.GraphicsDevice);
            }
            finally
            {
                reference.RemoveFromRoot();
            }

            // Guards against a blank-vs-blank pass: with the exact compare below, the GumBatch draw must match real content.
            CountNonBlack(expected).ShouldBeGreaterThan(0, "the reference scene must draw something");

            GraphicalUiElement visual = CreateScene(scene, game.GraphicsDevice, textures);
            GraphicalUiElement root = visual;
            if (path == GumBatchPath.ManagedVisual)
            {
                visual.AddToRoot();
            }
            else if (path == GumBatchPath.NestedInManagerlessParent)
            {
                ContainerRuntime parent = new();
                parent.Width = Width;
                parent.Height = Height;
                parent.WidthUnits = DimensionUnitType.Absolute;
                parent.HeightUnits = DimensionUnitType.Absolute;
                parent.AddChild(visual);
                root = parent;
            }

            Color[] actual;
            try
            {
                if (path != GumBatchPath.ManagedVisual)
                {
                    visual.EffectiveManagers.ShouldBeNull();
                }
                actual = RenderThroughGumBatch(game.GraphicsDevice, root, path);
            }
            finally
            {
                if (path == GumBatchPath.ManagedVisual)
                {
                    visual.RemoveFromRoot();
                }
            }

            int differing = CountDiffering(expected, actual, out string firstDifference);
            differing.ShouldBe(0, $"{scene} through {path}: first difference {firstDifference}");
        }
        finally
        {
            camera.Zoom = savedZoom;
            camera.X = savedCameraX;
            camera.Y = savedCameraY;
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
            foreach (Texture2D texture in textures)
            {
                texture.Dispose();
            }
        }
    }

    private static void ApplyCamera(Scene scene, Camera camera)
    {
        switch (scene)
        {
            case Scene.OversampledTextAtZoom2:
            case Scene.GrownFontTextAtZoom2:
            case Scene.FilledRectangleWithScreenPixelStrokeAtZoom2:
            case Scene.RectangleWithScreenPixelCornerRadiusAtZoom2:
            case Scene.CameraZoom2:
                camera.Zoom = 2;
                break;
            case Scene.CameraPositionOffset:
                camera.X = -12;
                camera.Y = -7;
                break;
        }
    }

    private static GraphicalUiElement CreateScene(Scene scene, GraphicsDevice device, List<Texture2D> textures)
    {
        switch (scene)
        {
            case Scene.ColoredRectangle:
            case Scene.CameraPositionOffset:
            case Scene.CameraZoom2:
                return Rect(10, 10, 40, 30, Color.Red);

            case Scene.DefaultFontText:
                return new TextRuntime { X = 5, Y = 5, Text = "Hello" };

            case Scene.BbCodeText:
                return new TextRuntime { X = 5, Y = 5, Text = "[Color=Red]Red[/Color] plain" };

            case Scene.OversampledTextAtZoom2:
                {
                    TextRuntime text = new();
                    text.UseCustomFont = true;
                    text.CustomFontFile = TestFontPath;
                    text.FontSize = 12;
                    text.WidthUnits = DimensionUnitType.RelativeToChildren;
                    text.HeightUnits = DimensionUnitType.RelativeToChildren;
                    text.X = 4;
                    text.Y = 4;
                    text.Text = "Ag";
                    return text;
                }

            case Scene.GrownFontTextAtZoom2:
                {
                    TextRuntime text = new();
                    text.Font = "TestFont";
                    text.FontSize = 12;
                    text.WidthUnits = DimensionUnitType.RelativeToChildren;
                    text.HeightUnits = DimensionUnitType.RelativeToChildren;
                    text.X = 4;
                    text.Y = 4;
                    text.Text = "Ag";
                    return text;
                }

            case Scene.FilledRectangleWithScreenPixelStrokeAtZoom2:
                return new RectangleRuntime
                {
                    X = 10, Y = 10, Width = 40, Height = 30,
                    IsFilled = true,
                    Color = Color.Blue,
                    StrokeWidth = 4,
                    StrokeWidthUnits = DimensionUnitType.ScreenPixel,
                    IsAntialiased = false,
                };

            case Scene.RectangleWithScreenPixelCornerRadiusAtZoom2:
                return new RectangleRuntime
                {
                    X = 10, Y = 10, Width = 40, Height = 30,
                    IsFilled = true,
                    Color = Color.Green,
                    CornerRadius = 12,
                    CornerRadiusUnits = DimensionUnitType.ScreenPixel,
                    IsAntialiased = false,
                };

            case Scene.CircleWithStroke:
                return new CircleRuntime { X = 10, Y = 10, Width = 40, Height = 40, IsFilled = false, StrokeWidth = 3, IsAntialiased = false };

            case Scene.Polygon:
                {
                    PolygonRuntime polygon = new() { X = 10, Y = 10, StrokeWidth = 2 };
                    polygon.SetPoints(new[] { new System.Numerics.Vector2(0, 0), new System.Numerics.Vector2(40, 0), new System.Numerics.Vector2(40, 40) });
                    return polygon;
                }

            case Scene.SpriteWithTexture:
                {
                    SpriteRuntime sprite = new();
                    sprite.Texture = CreateCheckerTexture(device, textures);
                    sprite.X = 10;
                    sprite.Y = 10;
                    sprite.Width = 32;
                    sprite.Height = 32;
                    sprite.WidthUnits = DimensionUnitType.Absolute;
                    sprite.HeightUnits = DimensionUnitType.Absolute;
                    return sprite;
                }

            case Scene.NineSliceWithTexture:
                {
                    NineSliceRuntime nineSlice = new();
                    nineSlice.Texture = CreateCheckerTexture(device, textures);
                    nineSlice.X = 10;
                    nineSlice.Y = 10;
                    nineSlice.Width = 60;
                    nineSlice.Height = 40;
                    nineSlice.WidthUnits = DimensionUnitType.Absolute;
                    nineSlice.HeightUnits = DimensionUnitType.Absolute;
                    return nineSlice;
                }

            case Scene.ClipsChildren:
                {
                    ContainerRuntime container = Container(10, 10, 30, 30);
                    container.ClipsChildren = true;
                    container.AddChild(Rect(-10, -10, 80, 80, Color.Red));
                    return container;
                }

            case Scene.ContainerAlpha:
                {
                    ContainerRuntime container = Container(10, 10, 40, 40);
                    container.Alpha = 128;
                    container.AddChild(Rect(0, 0, 40, 40, Color.White));
                    return container;
                }

            case Scene.InvisibleChild:
                {
                    ContainerRuntime container = Container(10, 10, 80, 40);
                    container.AddChild(Rect(0, 0, 30, 30, Color.Red));
                    var hidden = Rect(40, 0, 30, 30, Color.Lime);
                    hidden.Visible = false;
                    container.AddChild(hidden);
                    return container;
                }

            case Scene.AdditiveBlend:
                {
                    ContainerRuntime container = Container(0, 0, 100, 60);
                    container.AddChild(Rect(10, 10, 40, 30, Color.Red));
                    var added = Rect(30, 20, 40, 30, new Color(0, 0, 200));
                    added.Blend = Gum.RenderingLibrary.Blend.Additive;
                    container.AddChild(added);
                    return container;
                }

            case Scene.RotatedWrappedText:
                {
                    TextRuntime text = new();
                    text.X = 60;
                    text.Y = 10;
                    text.Width = 70;
                    text.WidthUnits = DimensionUnitType.Absolute;
                    text.Rotation = 30;
                    text.Text = "Wrapped text that spans lines";
                    return text;
                }

            case Scene.TextMaxLettersToShow:
                return new TextRuntime { X = 5, Y = 5, Text = "Typewriter", MaxLettersToShow = 4 };

            case Scene.StackedChildren:
                {
                    ContainerRuntime container = Container(5, 5, 120, 100);
                    container.ChildrenLayout = Gum.Managers.ChildrenLayout.TopToBottomStack;
                    container.StackSpacing = 3;
                    container.AddChild(Rect(0, 0, 40, 15, Color.Red));
                    container.AddChild(Rect(0, 0, 60, 15, Color.Lime));
                    container.AddChild(Rect(0, 0, 30, 15, Color.Blue));
                    return container;
                }

            case Scene.CheckBox:
                {
                    CheckBox checkBox = new();
                    checkBox.Text = "Check";
                    checkBox.IsChecked = true;
                    checkBox.Visual.X = 5;
                    checkBox.Visual.Y = 5;
                    return checkBox.Visual;
                }

            case Scene.Slider:
                {
                    Slider slider = new();
                    slider.Minimum = 0;
                    slider.Maximum = 10;
                    slider.Value = 7;
                    slider.Visual.X = 5;
                    slider.Visual.Y = 5;
                    return slider.Visual;
                }

            case Scene.Button:
                {
                    Button button = new();
                    button.Text = "Click";
                    button.Visual.X = 5;
                    button.Visual.Y = 5;
                    return button.Visual;
                }

            case Scene.Label:
                {
                    Label label = new();
                    label.Text = "Label text";
                    label.Visual.X = 5;
                    label.Visual.Y = 5;
                    return label.Visual;
                }

            case Scene.TextBoxWithSelection:
                {
                    TextBox textBox = new();
                    textBox.Text = "Selected text";
                    textBox.Visual.X = 5;
                    textBox.Visual.Y = 5;
                    textBox.SelectionStart = 0;
                    textBox.SelectionLength = 8;
                    return textBox.Visual;
                }

            case Scene.ListBoxScrolled:
                {
                    ListBox listBox = new();
                    for (int i = 0; i < 10; i++)
                    {
                        listBox.Items.Add("Item " + i);
                    }
                    listBox.Visual.X = 5;
                    listBox.Visual.Y = 5;
                    listBox.Visual.Width = 120;
                    listBox.Visual.Height = 90;
                    listBox.Visual.WidthUnits = DimensionUnitType.Absolute;
                    listBox.Visual.HeightUnits = DimensionUnitType.Absolute;
                    listBox.Visual.UpdateLayout();
                    listBox.VerticalScrollBarValue = listBox.ListBoxItems[0].Visual.AbsoluteHeight * 1.5;
                    return listBox.Visual;
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(scene));
        }
    }

    private static ContainerRuntime Container(float x, float y, float width, float height)
    {
        ContainerRuntime container = new();
        container.X = x;
        container.Y = y;
        container.Width = width;
        container.Height = height;
        container.WidthUnits = DimensionUnitType.Absolute;
        container.HeightUnits = DimensionUnitType.Absolute;
        return container;
    }

    private static ColoredRectangleRuntime Rect(float x, float y, float width, float height, Color color)
    {
#pragma warning disable CS0618 // ColoredRectangleRuntime is the solid-color visual drawn by the SpriteBatch path.
        ColoredRectangleRuntime rect = new();
#pragma warning restore CS0618
        rect.X = x;
        rect.Y = y;
        rect.Width = width;
        rect.Height = height;
        rect.WidthUnits = DimensionUnitType.Absolute;
        rect.HeightUnits = DimensionUnitType.Absolute;
        rect.Color = color;
        return rect;
    }

    private static Texture2D CreateCheckerTexture(GraphicsDevice device, List<Texture2D> textures)
    {
        const int size = 16;
        Texture2D texture = new(device, size, size);
        Color[] data = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                data[y * size + x] = ((x / 4) + (y / 4)) % 2 == 0 ? Color.Yellow : Color.Magenta;
            }
        }
        texture.SetData(data);
        textures.Add(texture);
        return texture;
    }

    private static Color[] RenderThroughRoot(GraphicsDevice device)
    {
        return Capture(device, () => global::Gum.GumService.Default.Draw());
    }

    private static Color[] RenderThroughGumBatch(GraphicsDevice device, GraphicalUiElement root, GumBatchPath path)
    {
        GumBatch batch = new(SystemManagers.Default);
        return Capture(device, () =>
        {
            switch (path)
            {
                case GumBatchPath.Deferred:
                    batch.Begin(mode: Renderer.GumBatchDrawMode.Deferred);
                    break;
                case GumBatchPath.IdentityMatrix:
                    batch.Begin(Matrix.Identity);
                    break;
                default:
                    batch.Begin();
                    break;
            }
            batch.Draw(root);
            batch.End();
        });
    }

    // Draws two frames so per-frame work (font regeneration, stroke resolution) done in the first frame's
    // PreRender shows in the second, then reads the second.
    private static Color[] Capture(GraphicsDevice device, Action draw)
    {
        Color[] pixels = new Color[Width * Height];
        using RenderTarget2D target = new(device, Width, Height, false, SurfaceFormat.Color, DepthFormat.Depth24Stencil8, 0,
            RenderTargetUsage.PreserveContents);
        for (int frame = 0; frame < 2; frame++)
        {
            device.SetRenderTarget(target);
            device.Clear(Color.Black);
            draw();
            device.SetRenderTarget(null);
        }
        target.GetData(pixels);
        return pixels;
    }

    private static int CountNonBlack(Color[] pixels)
    {
        int count = 0;
        foreach (Color pixel in pixels)
        {
            if (pixel.R > 8 || pixel.G > 8 || pixel.B > 8)
            {
                count++;
            }
        }
        return count;
    }

    private static int CountDiffering(Color[] expected, Color[] actual, out string firstDifference)
    {
        int count = 0;
        firstDifference = "none";
        for (int i = 0; i < expected.Length; i++)
        {
            Color e = expected[i];
            Color a = actual[i];
            if (Math.Abs(e.R - a.R) > MaxChannelDifference || Math.Abs(e.G - a.G) > MaxChannelDifference
                || Math.Abs(e.B - a.B) > MaxChannelDifference || Math.Abs(e.A - a.A) > MaxChannelDifference)
            {
                if (count == 0)
                {
                    firstDifference = $"({i % Width},{i / Width}) expected {e} actual {a}";
                }
                count++;
            }
        }
        return count;
    }
}
