using Gum.GueDeriving;
using Raylib_cs;
using Shouldly;
using System.Numerics;
using static Raylib_cs.Raylib;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// #8605: a filled PolygonRuntime paints its inside with FillColor under the outline, concave notches
/// included, as on MonoGame and Skia. The shape is symmetric top to bottom so the render texture's
/// vertical flip does not matter.
/// </summary>
public class PolygonFillRenderTests : BaseTestClass
{
    private const int CanvasSize = 200;
    private const int Left = 50;
    private const int Top = 50;

    private static Image Render(bool isFilled)
    {
        PolygonRuntime polygon = new();
        polygon.X = Left;
        polygon.Y = Top;
        // A "C" opening to the right: the notch spans x 40..100, y 30..70.
        polygon.SetPoints(new[]
        {
            new Vector2(0, 0), new Vector2(100, 0), new Vector2(100, 30), new Vector2(40, 30),
            new Vector2(40, 70), new Vector2(100, 70), new Vector2(100, 100), new Vector2(0, 100),
        });
        polygon.Color = new Color(0, 0, 255, 255);
        polygon.FillColor = new Color(255, 0, 0, 255);
        polygon.StrokeWidth = 4;
        polygon.IsFilled = isFilled;
        GumService.Default.Root.Children.Add(polygon);
        GumService.Default.Root.UpdateLayout();

        RenderTexture2D host = LoadRenderTexture(CanvasSize, CanvasSize);
        try
        {
            BeginDrawing();
            BeginTextureMode(host);
            ClearBackground(Color.Black);
            GumService.Default.Draw();
            EndTextureMode();
            EndDrawing();
            return LoadImageFromTexture(host.Texture);
        }
        finally
        {
            UnloadRenderTexture(host);
            GumService.Default.Root.Children.Clear();
        }
    }

    [Fact]
    public void Draw_FilledConcavePolygon_FillsInsideButNotTheNotch()
    {
        Image image = Render(isFilled: true);
        try
        {
            GetImageColor(image, Left + 20, Top + 50).ShouldBe(new Color(255, 0, 0, 255), "inside the solid part");
            GetImageColor(image, Left + 70, Top + 15).ShouldBe(new Color(255, 0, 0, 255), "inside the upper arm");
            GetImageColor(image, Left + 70, Top + 50).R.ShouldBe((byte)0, "inside the notch");
            GetImageColor(image, Left + 150, Top + 50).R.ShouldBe((byte)0, "outside the polygon");
            GetImageColor(image, Left + 1, Top + 50).ShouldBe(new Color(0, 0, 255, 255), "outline drawn over the fill");
        }
        finally
        {
            UnloadImage(image);
        }
    }

    [Fact]
    public void Draw_UnfilledPolygon_LeavesTheInsideEmpty()
    {
        Image image = Render(isFilled: false);
        try
        {
            GetImageColor(image, Left + 20, Top + 50).R.ShouldBe((byte)0);
        }
        finally
        {
            UnloadImage(image);
        }
    }
}
