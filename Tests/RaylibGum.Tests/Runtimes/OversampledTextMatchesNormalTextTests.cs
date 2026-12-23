using Gum.GueDeriving;
using KernSmith.Gum;
using Raylib_cs;
using RaylibGum.Renderables;
using RaylibGum.Tests.Helpers;
using RenderingLibrary;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using Xunit;
using static Raylib_cs.Raylib;
using Text = Gum.Renderables.Text;

namespace RaylibGum.Tests.Runtimes;

/// <summary>
/// Raylib side of the MonoGame tests of the same name (#9525): text drawn at 300% from a font three times larger
/// covers the same pixels as from its normal font.
/// </summary>
public class OversampledTextMatchesNormalTextTests : BaseTestClass
{
    private const int Zoom = 3;

    [Theory]
    [InlineData("HTE", 0)]
    [InlineData("HTE\nHTE", 0)]
    [InlineData("HTE [FontSize=30]HTE[/FontSize]\nHTE", 0)]
    [InlineData("HTE [FontScale=2]HTE[/FontScale]\nHTE", 0)]
    [InlineData("HTE [Color=White]HTE[/Color]\nHTE", 0)]
    [InlineData("HTE", 2)]
    [InlineData("HTE\nHTE", 2)]
    public void OversampledFont_CoversTheSamePixelsAsTheNormalFont(string text, int outline)
    {
        (int Left, int Top, int Right, int Bottom) normal = GetInkBounds(text, outline, hasShadow: false, isOversampled: false);
        (int Left, int Top, int Right, int Bottom) oversampled = GetInkBounds(text, outline, hasShadow: false, isOversampled: true);

        // The baseline is exact. An outline is rounded to whole atlas pixels, and the font itself may be hinted differently.
        ((float)oversampled.Bottom).ShouldBe(normal.Bottom, tolerance: outline == 0 ? 0 : 2);
        ((float)oversampled.Top).ShouldBe(normal.Top, tolerance: 3);
        ((float)oversampled.Left).ShouldBe(normal.Left, tolerance: 3);
        ((float)oversampled.Right).ShouldBe(normal.Right, tolerance: 9);
    }

    [Theory]
    [InlineData("HTE")]
    [InlineData("HTE [FontSize=30]HTE[/FontSize]")]
    public void OversampledFont_DropsItsShadowWhereTheNormalFontDoes(string text)
    {
        (int Left, int Top, int Right, int Bottom) normal = GetInkBounds(text, outline: 0, hasShadow: true, isOversampled: false);
        (int Left, int Top, int Right, int Bottom) oversampled = GetInkBounds(text, outline: 0, hasShadow: true, isOversampled: true);

        ((float)oversampled.Bottom).ShouldBe(normal.Bottom, tolerance: 1);
    }

    [Fact]
    public void GetLineTopOffsets_FontScaleRunWhileOversampled_StepsLikeTheNormalFont()
    {
        WithCreator(() =>
        {
            TextRuntime text = new() { Font = "Arial", FontSize = 18, Text = "A[FontScale=2]B[/FontScale]\nC" };
            Text contained = (Text)text.RenderableComponent!;
            float normal = contained.GetLineTopOffsets()[1];

            text.RegenerateOversampledFont(3f).ShouldBeTrue();

            contained.GetLineTopOffsets()[1].ShouldBe(normal, tolerance: 0.001f);
        });
    }

    private static (int Left, int Top, int Right, int Bottom) GetInkBounds(string value, int outline, bool hasShadow, bool isOversampled)
    {
        (int Left, int Top, int Right, int Bottom) bounds = (int.MaxValue, int.MaxValue, -1, -1);
        WithCreator(() =>
        {
            TextRuntime text = new() { Font = "Arial", FontSize = 18, X = 5, Y = 5, OutlineThickness = outline };
            text.HasDropshadow = hasShadow;
            text.DropshadowColor = Color.Red;
            text.DropshadowOffsetX = 4;
            text.DropshadowOffsetY = 6;
            text.DropshadowBlur = 0;
            text.Text = value;
            text.UpdateLayout();
            if (isOversampled)
            {
                text.RegenerateOversampledFont(Zoom).ShouldBeTrue();
            }

            const int width = 480;
            const int height = 300;
            RenderTexture2D target = LoadRenderTexture(width, height);
            try
            {
                BeginTextureMode(target);
                ClearBackground(Color.Blank);
                BeginMode2D(new Camera2D { Zoom = Zoom });
                ((Text)text.RenderableComponent!).Render(SystemManagers.Default);
                EndMode2D();
                EndTextureMode();

                PixelGrid pixels = RaylibPixelHarness.Read(target, width, height);
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < width; x++)
                    {
                        if (pixels[x, y].A > 127)
                        {
                            bounds = (System.Math.Min(bounds.Left, x), System.Math.Min(bounds.Top, y),
                                System.Math.Max(bounds.Right, x), System.Math.Max(bounds.Bottom, y));
                        }
                    }
                }
            }
            finally
            {
                UnloadRenderTexture(target);
            }
        });
        return bounds;
    }

    private static void WithCreator(Action action)
    {
        bool savedUseFontOversampling = TextRuntime.UseFontOversampling;
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
            action();
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedUseFontOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }
}
