using System;
using Gum;
using Gum.GueDeriving;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;

namespace NativeAotSmoke.Harness;

/// <summary>
/// Gum.MonoGame.ShadowDusk sets itself up under Native AOT with no UseShadowDusk() call (#9367): its targets compile a module
/// initializer into this exe that hooks GumService.Initialize. Runs after an Uninitialize and a second Initialize, so the hook
/// must fire again. A red square behind Grayscale.fx must draw gray; the same square without the shader stays red.
/// </summary>
internal static class ShadowDuskCheck
{
    public static void Run(Game game, string projectPath)
    {
        GumService.Default.Uninitialize();
        GumService.Default.Initialize(game, projectPath);

        ContainerRuntime shaded = AddRedSquare(x: 0);
        shaded.SourceShaderFile = "Shaders/Grayscale.fx";
        ContainerRuntime plain = AddRedSquare(x: 128);

        GraphicsDevice device = game.GraphicsDevice;
        int width = device.PresentationParameters.BackBufferWidth;
        int height = device.PresentationParameters.BackBufferHeight;
        using RenderTarget2D target = new RenderTarget2D(
            device, width, height, mipMap: false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        device.SetRenderTarget(target);
        device.Clear(Color.Black);
        SystemManagers.Default.Draw();
        device.SetRenderTarget(null);
        Color[] pixels = new Color[width * height];
        target.GetData(pixels);

        Color gray = pixels[64 * width + 64];
        Color red = pixels[64 * width + 192];
        Console.WriteLine($"[native-aot-smoke] ShadowDusk: shaded={gray} plain={red}");
        if (shaded.RenderTargetEffect is not Effect)
        {
            throw new InvalidOperationException("ShadowDusk: the container has no Effect (the package did not set itself up).");
        }
        if (Math.Abs(gray.R - gray.G) >= 10 || gray.R <= 30 || gray.R >= 140)
        {
            throw new InvalidOperationException($"ShadowDusk: expected the red square to draw gray through Grayscale.fx, got {gray}.");
        }
        if (red.R < 200 || red.G > 40)
        {
            throw new InvalidOperationException($"ShadowDusk: expected the square without a shader to stay red, got {red}.");
        }

        shaded.RemoveFromRoot();
        plain.RemoveFromRoot();
    }

    private static ContainerRuntime AddRedSquare(float x)
    {
        ContainerRuntime container = new ContainerRuntime
        {
            X = x,
            Width = 128,
            Height = 128,
            WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute,
            HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute,
            IsRenderTarget = true,
        };
        container.AddChild(new RectangleRuntime { Width = 128, Height = 128, IsFilled = true, FillColor = Color.Red });
        container.AddToRoot();
        return container;
    }
}
