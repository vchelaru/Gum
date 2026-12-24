using Avalonia;
using Avalonia.Media;
using Gum.DataTypes;
using Gum.Plugins.PropertiesWindowPlugin;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// The Editor canvas draws with the project's texture filter: Point keeps pixel art crisp when zoomed in, both on
/// load and after the setting changes in the Project Properties tab.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class CanvasTextureFilterScenarioTests
{
    [Theory]
    [InlineData(200)]
    [InlineData(300)]
    [InlineData(500)]
    public void ProjectLoadedWithPointFilter_ZoomedCanvas_DrawsEachTexelAsABlock(int percentZoom)
    {
        OnCanvas(canvas =>
        {
            // A Linear project was open before.
            canvas.Project.Project.TextureFilter = nameof(TextureFilter.Linear);
            canvas.Plugin.CallProjectLoad(canvas.Project.Project);
            ComponentSave card = ShowRedBlueSprite(canvas, percentZoom);
            int zoom = percentZoom / 100;
            ShouldBlendColumn(SpritePixels(canvas, zoom), zoom - 1);

            canvas.Project.Project.TextureFilter = nameof(TextureFilter.Point);
            canvas.Tree.SaveAll();
            canvas.Plugin.CallProjectLoad(canvas.Project.Project);
            ShowZoomed(canvas, card, percentZoom);

            ShouldDrawBlocks(canvas, zoom);

            canvas.AssertOracles();
        });
    }

    [Fact]
    public void TextureFilterChangedToLinear_ThenBackToPoint_CanvasFollows()
    {
        OnCanvas(canvas =>
        {
            ShowRedBlueSprite(canvas, percentZoom: 300);
            using DisplayPropertiesScenarioTests.ProjectPropertiesTab properties = new(canvas.Tree);

            properties.PickComboItem("TextureFilter", nameof(TextureFilter.Linear));
            Color[,] linear = SpritePixels(canvas, zoom: 3);
            // The two columns where the texels meet hold some of both colors.
            ShouldBlendColumn(linear, 2);
            ShouldBlendColumn(linear, 3);

            properties.PickComboItem("TextureFilter", nameof(TextureFilter.Point));
            ShouldDrawBlocks(canvas, zoom: 3);

            canvas.AssertOracles();
        });
    }

    // A component holding a 2x1 sprite, red then blue, away from the canvas outline.
    private static ComponentSave ShowRedBlueSprite(CanvasHarness canvas, int percentZoom)
    {
        using (SkiaSharp.SKBitmap bitmap = new SkiaSharp.SKBitmap(2, 1))
        {
            bitmap.SetPixel(0, 0, SkiaSharp.SKColors.Red);
            bitmap.SetPixel(1, 0, SkiaSharp.SKColors.Blue);
            using FileStream stream = File.Create(Path.Combine(canvas.Project.ProjectFolder, "pixels.png"));
            bitmap.Encode(stream, SkiaSharp.SKEncodedImageFormat.Png, 100).ShouldBeTrue();
        }
        ComponentSave card = canvas.Project.AddComponent("Card");
        canvas.AddInstance(card, "Pixels", "Sprite", x: 20, y: 20);
        card.DefaultState!.SetValue("Pixels.SourceFile", "pixels.png", "string");
        canvas.Tree.SaveAll();
        ShowZoomed(canvas, card, percentZoom);
        return card;
    }

    private static void ShowZoomed(CanvasHarness canvas, ComponentSave card, int percentZoom)
    {
        canvas.Tree.Click(canvas.Tree.NodeFor(card));
        canvas.Wireframe.RefreshAll(forceLayout: true);
        canvas.Editor.PercentZoom = percentZoom;
        canvas.CenterCameraOn(20, 20);
        canvas.Frame();
    }

    private static Color[,] SpritePixels(CanvasHarness canvas, int zoom)
    {
        Point topLeft = canvas.WindowPointOf(20, 20);
        return canvas.PixelsIn(new Point(Math.Round(topLeft.X), Math.Round(topLeft.Y)), 2 * zoom, zoom);
    }

    private static void ShouldBlendColumn(Color[,] pixels, int x)
    {
        pixels[x, 0].R.ShouldBeInRange((byte)20, (byte)235, $"column {x}");
        pixels[x, 0].B.ShouldBeInRange((byte)20, (byte)235, $"column {x}");
    }

    private static void ShouldDrawBlocks(CanvasHarness canvas, int zoom)
    {
        Color[,] pixels = SpritePixels(canvas, zoom);
        for (int x = 0; x < 2 * zoom; x++)
        {
            for (int y = 0; y < zoom; y++)
            {
                pixels[x, y].ShouldBe(x < zoom ? Colors.Red : Colors.Blue, $"at ({x}, {y}), {canvas.Describe()}");
            }
        }
    }

    private static void OnCanvas(Action<CanvasHarness> scenario)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            scenario(canvas);
        });
    }
}
