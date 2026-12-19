using System;
using System.IO;
using System.Linq;
using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;

namespace NativeAotSmoke.Harness;

/// <summary>
/// Gum.Shapes, KernSmith and Gum.Expressions set themselves up under Native AOT with no UseX() call (#9366): each package's
/// targets compile a module initializer into this exe that hooks GumServiceEvents. Runs after ShadowDuskCheck's Uninitialize
/// and second Initialize, so every hook must fire again. Each check is a pixel or value read.
/// </summary>
internal static class AddOnChecks
{
    public const int Width = 800;
    public const int Height = 600;

    public static void Run(Game game, GumProjectSave project)
    {
        ScreenSave screen = BuildScreen();
        project.Screens.Add(screen);
        GraphicalUiElement visual = screen.ToGraphicalUiElement(SystemManagers.Default, addToManagers: true);

        GraphicalUiElement shape = visual.GetGraphicalUiElementByName("ShapeBox")!;
        GraphicalUiElement exprBox = visual.GetGraphicalUiElementByName("ExprBox")!;
        TextRuntime kernText = (TextRuntime)visual.GetGraphicalUiElementByName("KernText")!;
        string? fontCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator?.GetType().Name;
        Console.WriteLine($"[native-aot-smoke] add-ons: shape={shape.GetType().Name} exprWidth={exprBox.Width} fontCreator={fontCreator ?? "null"}");

        TextRuntime label = new TextRuntime
        {
            X = 10,
            Y = 470,
            Width = 780,
            WidthUnits = DimensionUnitType.Absolute,
            Text = (System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported ? "JIT" : "NativeAOT") +
                   " MonoGame DesktopGL - no UseShapes/UseKernSmith/UseExpressions calls, after Uninitialize + Initialize.\n" +
                   "Orange rounded box = Gum.Shapes. Blue bar 175 wide = Gum.Expressions. This text and 'Kern 37' = KernSmith."
        };
        label.AddToManagers(SystemManagers.Default, null);

        Color[] pixels = Draw(game.GraphicsDevice);
        SavePng(game.GraphicsDevice, pixels);

        // A Rectangle draws through the Apos.Shapes renderable only when Gum.Shapes registered its renderable factories and
        // initialized ShapeRenderer; the core rectangle ignores CornerRadius, so an orange corner means the core path drew.
        Expect(!IsColor(At(pixels, 452, 152), 255, 140, 0), $"Gum.Shapes: expected a rounded (not orange) corner, got {At(pixels, 452, 152)}.");
        Expect(IsColor(At(pixels, 550, 200), 255, 140, 0), $"Gum.Shapes: expected orange inside the shape, got {At(pixels, 550, 200)} (ShapeRenderer not initialized?).");
        Expect(exprBox.Width == 175, $"Gum.Expressions: expected ExprBox.Width 175, got {exprBox.Width} (10 = stored value, expressions not installed).");
        Expect(fontCreator == "KernSmithFontCreator", $"KernSmith: InMemoryFontCreator is {fontCreator ?? "null"}.");
        // A failed rasterizer falls back to another font that still draws, so check the font is from KernSmith's atlas.
        Texture2D? kernTexture = kernText.Typeface?.Texture;
        bool isKernSmithFont = kernTexture != null
            && CustomSetPropertyOnRenderable.InMemoryFontCreator is KernSmith.Gum.KernSmithFontCreator kernSmith
            && kernSmith.AtlasPages.Contains(kernTexture);
        Expect(isKernSmithFont, "KernSmith: the 37px text did not use a KernSmith atlas font (rasterizer backend missing?).");

        visual.RemoveFromManagers();
        label.RemoveFromManagers();
        Console.WriteLine("[native-aot-smoke] PASS: Gum.Shapes, KernSmith and Gum.Expressions set themselves up under Native AOT.");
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
        void Box(string name, float x, float y, float width, float height)
        {
            Set(name + ".X", "float", x);
            Set(name + ".Y", "float", y);
            Set(name + ".Width", "float", width);
            Set(name + ".Height", "float", height);
        }

        Instance("ShapeBox", "Rectangle");
        Set("ShapeBox.IsFilled", "bool", true);
        Set("ShapeBox.CornerRadius", "float", 30f);
        Box("ShapeBox", 450, 150, 200, 100);
        Set("ShapeBox.FillRed", "int", 255);
        Set("ShapeBox.FillGreen", "int", 140);
        Set("ShapeBox.FillBlue", "int", 0);

        Instance("ExprBox", "Rectangle");
        Set("ExprBox.IsFilled", "bool", true);
        Box("ExprBox", 100, 300, 10, 40);
        Set("ExprBox.FillRed", "int", 0);
        Set("ExprBox.FillGreen", "int", 0);
        VariableListSave<string> rows = new VariableListSave<string> { Name = "ExprBox.VariableReferences", Type = "string" };
        rows.Value.Add("Width = ShapeBox.Width - 25");
        state.VariableLists.Add(rows);

        Instance("KernText", "Text");
        Set("KernText.X", "float", 100f);
        Set("KernText.Y", "float", 400f);
        Set("KernText.FontSize", "int", 37);
        Set("KernText.Text", "string", "Kern 37");
        Set("KernText.WidthUnits", "DimensionUnitType", DimensionUnitType.RelativeToChildren);
        Set("KernText.Width", "float", 0f);
        return screen;
    }

    private static Color[] Draw(GraphicsDevice device)
    {
        using RenderTarget2D target = new RenderTarget2D(
            device, Width, Height, mipMap: false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        device.SetRenderTarget(target);
        device.Clear(Color.CornflowerBlue);
        SystemManagers.Default.Draw();
        device.SetRenderTarget(null);
        Color[] pixels = new Color[Width * Height];
        target.GetData(pixels);
        return pixels;
    }

    private static void SavePng(GraphicsDevice device, Color[] pixels)
    {
        using Texture2D texture = new Texture2D(device, Width, Height);
        texture.SetData(pixels);
        string path = Path.Combine(AppContext.BaseDirectory, "addons-nativeaot.png");
        using FileStream stream = File.Create(path);
        texture.SaveAsPng(stream, Width, Height);
        Console.WriteLine($"[native-aot-smoke] screenshot: {path}");
    }

    private static Color At(Color[] pixels, int x, int y) => pixels[y * Width + x];

    private static bool IsColor(Color color, int r, int g, int b) =>
        Math.Abs(color.R - r) < 12 && Math.Abs(color.G - g) < 12 && Math.Abs(color.B - b) < 12;

    private static void Expect(bool condition, string failure)
    {
        if (!condition)
        {
            throw new InvalidOperationException(failure);
        }
    }
}
