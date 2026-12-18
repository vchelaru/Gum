using System;
using System.IO;
using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;

namespace NativeAotSmoke.Harness;

/// <summary>
/// Proves the optional packages (Gum.DesignTokens, Gum.MonoGame.ShadowDusk, Gum.Shapes.MonoGame, Gum.Expressions,
/// KernSmith.MonoGameGum) set themselves up under Native AOT with no UseX() call: each package's module initializer is
/// compiled into this exe by its buildTransitive targets, and the packages hook GumServiceEvents. Runs after an
/// Uninitialize + Initialize, so the hooks must fire again on the second Initialize. Every check is a pixel or value read.
/// </summary>
internal static class AddOnChecks
{
    private const int CanvasWidth = 800;
    private const int CanvasHeight = 600;

    public static void Run(Game game, string projectPath)
    {
        GumService.Default.Uninitialize();
        GumProjectSave project = GumService.Default.Initialize(game, projectPath)
            ?? throw new InvalidOperationException("The second Initialize did not return a project.");

        ScreenSave screen = BuildScreen();
        project.Screens.Add(screen);
        GraphicalUiElement visual = screen.ToGraphicalUiElement(SystemManagers.Default, addToManagers: true);

        GraphicalUiElement shape = visual.GetGraphicalUiElementByName("ShapeBox")!;
        GraphicalUiElement exprBox = visual.GetGraphicalUiElementByName("ExprBox")!;
        GraphicalUiElement shaderContainer = visual.GetGraphicalUiElementByName("ShaderContainer")!;
        object? effect = (shaderContainer.RenderableComponent as IRenderTargetRenderable)?.RenderTargetEffect;
        string? fontCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator?.GetType().Name;
        Console.WriteLine($"[native-aot-smoke] add-ons: shape={shape.GetType().Name} effect={effect?.GetType().Name ?? "null"} " +
            $"exprWidth={exprBox.Width} fontCreator={fontCreator ?? "null"}");

        TextRuntime label = new TextRuntime
        {
            X = 10,
            Y = 505,
            Width = 780,
            WidthUnits = DimensionUnitType.Absolute,
            Text = "WINDOWS MonoGame DesktopGL " + (System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported ? "JIT" : "NativeAOT") +
                   " Release - no UseX() calls, after Uninitialize + Initialize.\n" +
                   "Green 300 box = token. Orange = Gum.Shapes. Gray square = ShadowDusk (red without). Blue 175 = Expressions."
        };
        label.AddToManagers(SystemManagers.Default, null);

        Color[] pixels = Draw(game.GraphicsDevice);
        SavePng(game.GraphicsDevice, pixels);

        // A Rectangle draws through the Apos.Shapes renderable only once Gum.Shapes initialized ShapeRenderer; the core
        // fallback ignores CornerRadius, so a corner that is not orange proves the shapes path.
        Expect(!IsColor(At(pixels, 452, 152), 255, 140, 0), $"Gum.Shapes: expected a rounded (not orange) corner, got {At(pixels, 452, 152)} (core square rectangle drew).");
        Expect(IsColor(At(pixels, 550, 200), 255, 140, 0), $"Gum.Shapes: expected orange at the shape, got {At(pixels, 550, 200)} (ShapeRenderer not initialized).");
        Expect(IsColor(At(pixels, 380, 200), 0, 200, 83), $"Gum.DesignTokens: expected token green 280 px into the box, got {At(pixels, 380, 200)} (token width not applied).");
        Expect(exprBox.Width == 175, $"Gum.Expressions: expected ExprBox.Width 175, got {exprBox.Width} (10 = baked, expressions not installed).");
        Expect(effect is Effect, "ShadowDusk: the render-target container has no Effect (resolver not installed or compile failed).");
        Color shaded = At(pixels, 514, 364);
        Expect(Math.Abs(shaded.R - shaded.G) < 10 && shaded.R > 30 && shaded.R < 140,
            $"ShadowDusk: expected the red square to draw gray through Grayscale.fx, got {shaded}.");
        Expect(fontCreator == "KernSmithFontCreator", $"KernSmith: InMemoryFontCreator is {fontCreator ?? "null"}.");
        Expect(CountBrightPixels(pixels, 100, 400, 300, 450) > 50, "KernSmith: the 37px text drew no glyph pixels.");
        // A failed rasterizer falls back to another font that still draws pixels, so check the font is KernSmith's.
        Texture2D? kernTexture = ((TextRuntime)visual.GetGraphicalUiElementByName("KernText")!).Typeface?.Texture;
        bool isKernSmithFont = kernTexture != null
            && CustomSetPropertyOnRenderable.InMemoryFontCreator is KernSmith.Gum.KernSmithFontCreator kernSmith
            && System.Linq.Enumerable.Contains(kernSmith.AtlasPages, kernTexture);
        Expect(isKernSmithFont, "KernSmith: the 37px text did not use a KernSmith atlas font (rasterizer backend missing?).");

        Console.WriteLine("[native-aot-smoke] PASS: tokens, ShadowDusk, Shapes, Expressions and KernSmith set themselves up under Native AOT.");
    }

    private static ScreenSave BuildScreen()
    {
        ScreenSave screen = new ScreenSave { Name = "AotAddOnScreen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);

        void Instance(string name, string baseType) =>
            screen.Instances.Add(new InstanceSave { Name = name, BaseType = baseType, ParentContainer = screen });
        void Set(string name, string type, object value) =>
            state.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });
        void Rows(string name, params string[] rows)
        {
            VariableListSave<string> list = new VariableListSave<string> { Name = name, Type = "string" };
            list.Value.AddRange(rows);
            state.VariableLists.Add(list);
        }
        void Box(string name, float x, float y, float width, float height)
        {
            Set(name + ".X", "float", x);
            Set(name + ".Y", "float", y);
            Set(name + ".Width", "float", width);
            Set(name + ".Height", "float", height);
        }

        Instance("TokenBox", "Rectangle");
        Set("TokenBox.IsFilled", "bool", true);
        Box("TokenBox", 100, 150, 50, 100);
        Set("TokenBox.FillGreen", "int", 0);
        Set("TokenBox.FillBlue", "int", 0);
        Rows("TokenBox.VariableReferences", "FillColor = {Brand:color.primary}", "Width = {Brand:size.box}");

        Instance("ShapeBox", "Rectangle");
        Set("ShapeBox.IsFilled", "bool", true);
        Set("ShapeBox.CornerRadius", "float", 30f);
        Box("ShapeBox", 450, 150, 200, 100);
        Set("ShapeBox.FillRed", "int", 255);
        Set("ShapeBox.FillGreen", "int", 140);
        Set("ShapeBox.FillBlue", "int", 0);

        Instance("ShaderContainer", "Container");
        Box("ShaderContainer", 450, 300, 128, 128);
        Set("ShaderContainer.IsRenderTarget", "bool", true);
        Set("ShaderContainer.SourceShaderFile", "string", "Shaders/Grayscale.fx");
        Instance("RedBox", "Rectangle");
        Set("RedBox.IsFilled", "bool", true);
        Box("RedBox", 0, 0, 128, 128);
        Set("RedBox.Parent", "string", "ShaderContainer");
        Set("RedBox.FillGreen", "int", 0);
        Set("RedBox.FillBlue", "int", 0);

        Instance("ExprBox", "Rectangle");
        Set("ExprBox.IsFilled", "bool", true);
        Box("ExprBox", 100, 300, 10, 40);
        Set("ExprBox.FillRed", "int", 0);
        Set("ExprBox.FillGreen", "int", 0);
        Rows("ExprBox.VariableReferences", "Width = TokenBox.Width / 2 + 25");

        Instance("KernText", "Text");
        Set("KernText.X", "float", 100f);
        Set("KernText.Y", "float", 400f);
        Set("KernText.FontSize", "int", 37);
        Set("KernText.Text", "string", "Kern 37");
        return screen;
    }

    private static Color[] Draw(GraphicsDevice device)
    {
        device.Clear(Color.CornflowerBlue);
        SystemManagers.Default.Draw();
        Color[] pixels = new Color[device.PresentationParameters.BackBufferWidth * device.PresentationParameters.BackBufferHeight];
        device.GetBackBufferData(pixels);
        return pixels;
    }

    private static void SavePng(GraphicsDevice device, Color[] pixels)
    {
        int width = device.PresentationParameters.BackBufferWidth;
        int height = device.PresentationParameters.BackBufferHeight;
        using Texture2D texture = new Texture2D(device, width, height);
        texture.SetData(pixels);
        string path = Path.Combine(AppContext.BaseDirectory, "addons-nativeaot.png");
        using FileStream stream = File.Create(path);
        texture.SaveAsPng(stream, width, height);
        Console.WriteLine($"[native-aot-smoke] screenshot: {path}");
    }

    private static Color At(Color[] pixels, int x, int y) => pixels[y * CanvasWidth + x];

    private static bool IsColor(Color color, int r, int g, int b) =>
        Math.Abs(color.R - r) < 12 && Math.Abs(color.G - g) < 12 && Math.Abs(color.B - b) < 12;

    private static int CountBrightPixels(Color[] pixels, int left, int top, int right, int bottom)
    {
        int count = 0;
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                Color color = At(pixels, x, y);
                if (color.R > 200 && color.G > 200 && color.B > 200)
                {
                    count++;
                }
            }
        }
        return count;
    }

    private static void Expect(bool condition, string failure)
    {
        if (!condition)
        {
            throw new InvalidOperationException(failure);
        }
    }

    public const int Width = CanvasWidth;
    public const int Height = CanvasHeight;
}
