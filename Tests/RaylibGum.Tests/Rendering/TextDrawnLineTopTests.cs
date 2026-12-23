using Gum.GueDeriving;
using Gum.Wireframe;
using KernSmith.Gum;
using Raylib_cs;
using RaylibGum.Renderables;
using RaylibGum.Tests.Helpers;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using static Raylib_cs.Raylib;
using Text = Gum.Renderables.Text;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// <see cref="Text.GetDrawnLineTop"/> is where a line is drawn when runs of other sizes make lines taller. Each text
/// has one red E: its first red pixel is compared with the reported top, and a hit test there finds that E.
/// </summary>
public class TextDrawnLineTopTests : BaseTestClass
{
    private const string Mark = "[Color=Red]E[/Color]";
    private const int CanvasSize = 600;

    [Theory]
    [InlineData("H[FontScale=3]H[/FontScale]\n")]
    [InlineData("H\n[FontScale=3]H[/FontScale]\nH\n")]
    [InlineData("H\nH\n[FontScale=2]H[/FontScale]\n")]
    [InlineData("[FontScale=2]H\nH[/FontScale]\n")]
    [InlineData("[FontScale=0.5]H[/FontScale]\n")]
    [InlineData("H[FontSize=50]H[/FontSize]\nH\n")]
    [InlineData("H\n[Font=Courier New][FontSize=40]H[/FontSize][/Font]\n")]
    [InlineData("[Font=Courier New]H[/Font]\n")]
    [InlineData("H\nH\n")]
    public void GetDrawnLineTop_IsWhereTheLineIsDrawn(string textBeforeMark)
    {
        foreach (bool isOversampled in new[] { false, true })
        {
            foreach (float multiplier in new[] { 1f, 1.5f })
            {
                AssertMarkIsDrawnAtItsReportedTop(textBeforeMark + Mark, isOversampled, runtime => runtime.LineHeightMultiplier = multiplier,
                    $"oversampled {isOversampled}, multiplier {multiplier}");
            }
        }
    }

    [Theory]
    [InlineData(VerticalAlignment.Top)]
    [InlineData(VerticalAlignment.Center)]
    [InlineData(VerticalAlignment.Bottom)]
    public void GetDrawnLineTop_WithVerticalAlignment_IsWhereTheLineIsDrawn(VerticalAlignment alignment)
    {
        AssertMarkIsDrawnAtItsReportedTop("H[FontScale=3]H[/FontScale]\n" + Mark, isOversampled: false, runtime =>
        {
            runtime.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
            runtime.Height = 200;
            runtime.VerticalAlignment = alignment;
        }, alignment.ToString());
    }

    [Fact]
    public void GetDrawnLineTop_WithMaxNumberOfLines_IsWhereTheLineIsDrawn()
    {
        AssertMarkIsDrawnAtItsReportedTop("H[FontScale=3]H[/FontScale]\n" + Mark + "\nH\nH", isOversampled: false,
            runtime => runtime.MaxNumberOfLines = 2, "two lines");
    }

    [Fact]
    public void GetDrawnLineTop_OfWrappedLines_IsWhereTheLineIsDrawn()
    {
        Text text = AssertMarkIsDrawnAtItsReportedTop("HHH [FontScale=2]HHH HHH[/FontScale] " + Mark, isOversampled: false, runtime =>
        {
            runtime.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
            runtime.Width = 90;
        }, "wrapped");

        text.WrappedText.Count.ShouldBeGreaterThan(2, "because the text has to wrap for this test to mean anything");
    }

    [Theory]
    [InlineData("a\nb\n[FontScale=3]c[/FontScale]")]
    [InlineData("[FontSize=40]a[/FontSize]\nb")]
    public void GetDrawnLineTop_PastTheLastLine_IsTheTextHeightAndThenStepsByPlainLines(string markup)
    {
        WithCreator(() =>
        {
            TextRuntime plain = new() { Font = "Arial", FontSize = 20, Text = "a" };
            float plainStep = ((Text)plain.RenderableComponent!).GetDrawnLineTop(1);
            TextRuntime runtime = new() { Font = "Arial", FontSize = 20, Text = markup };
            Text text = (Text)runtime.RenderableComponent!;
            int count = text.WrappedText.Count;

            text.GetDrawnLineTop(count).ShouldBe(text.WrappedTextHeight, tolerance: 1);
            (text.GetDrawnLineTop(count + 2) - text.GetDrawnLineTop(count)).ShouldBe(2 * plainStep, tolerance: 0.01f);
        });
    }

    private static Text AssertMarkIsDrawnAtItsReportedTop(string markup, bool isOversampled, Action<TextRuntime> configure, string because)
    {
        Text? result = null;
        WithCreator(() =>
        {
            int zoom = isOversampled ? 2 : 1;
            // The same letter on its own first line: how far below its line's top the E's ink starts.
            (int X, int Y) firstLineMark = FindRed(Create(Mark, zoom, _ => { }), zoom);
            TextRuntime runtime = Create(markup, zoom, configure);
            Text text = (Text)runtime.RenderableComponent!;
            (int X, int Y) mark = FindRed(runtime, zoom);
            int markLine = text.WrappedText.FindIndex(line => line.Contains('E'));

            float textTop = TextHitTesting.GetVerticalAlignmentOffset(
                runtime.VerticalAlignment, text.EffectiveHeight, text.WrappedTextHeight);
            ((mark.Y - firstLineMark.Y) / (float)zoom).ShouldBe(textTop + text.GetDrawnLineTop(markLine), tolerance: 1.01f, because);
            text.GetDrawnLineTop(text.WrappedText.Count).ShouldBe(text.WrappedTextHeight, tolerance: 1, because);

            runtime.GetCharacterIndexAtPosition((mark.X + 0.5f) / zoom, (mark.Y + 0.5f) / zoom, TextHitMode.CharacterUnderPoint)
                .ShouldBe(string.Concat(text.WrappedText).IndexOf('E'), $"{because}: hit test on the drawn E");
            result = text;
        });
        return result!;
    }

    private static TextRuntime Create(string markup, int zoom, Action<TextRuntime> configure)
    {
        TextRuntime runtime = new() { Font = "Arial", FontSize = 20 };
        configure(runtime);
        runtime.Text = markup;
        runtime.UpdateLayout();
        if (zoom > 1)
        {
            runtime.RegenerateOversampledFont(zoom).ShouldBeTrue();
        }
        return runtime;
    }

    // The topmost red pixel, in screen pixels.
    private static (int X, int Y) FindRed(TextRuntime runtime, int zoom)
    {
        RenderTexture2D target = LoadRenderTexture(CanvasSize, CanvasSize);
        try
        {
            BeginTextureMode(target);
            ClearBackground(Color.Blank);
            BeginMode2D(new Camera2D { Zoom = zoom });
            ((Text)runtime.RenderableComponent!).Render(SystemManagers.Default);
            EndMode2D();
            EndTextureMode();

            PixelGrid pixels = RaylibPixelHarness.Read(target, CanvasSize, CanvasSize);
            for (int y = 0; y < CanvasSize; y++)
            {
                for (int x = 0; x < CanvasSize; x++)
                {
                    Color pixel = pixels[x, y];
                    if (pixel.A > 127 && pixel.R > 127 && pixel.G < 64)
                    {
                        return (x, y);
                    }
                }
            }
        }
        finally
        {
            UnloadRenderTexture(target);
        }
        throw new InvalidOperationException("The red E was not drawn.");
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
