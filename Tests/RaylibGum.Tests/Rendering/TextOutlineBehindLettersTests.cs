using Gum;
using Gum.GueDeriving;
using Gum.Wireframe;
using KernSmith.Gum;
using Raylib_cs;
using RaylibGum.Renderables;
using RaylibGum.Tests.Helpers;
using RenderingLibrary.Graphics;
using Shouldly;
using static Raylib_cs.Raylib;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// Issue #10040: a text's whole outline lies behind all of its letters, so the letters look the same with and without it.
/// The outline is black, so over a black background only the letters show.
/// </summary>
public class TextOutlineBehindLettersTests : BaseTestClass
{
    private const int CaptureWidth = 200;
    private const int CaptureHeight = 60;

    private static readonly string FontPath = Path.Combine(
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..")),
        "Integrations", "KernSmith", "KernSmith.GumCommon", "Fonts", "LiberationSans-Regular.ttf");

    private readonly IRaylibFontCreator? _savedCreator;

    public TextOutlineBehindLettersTests()
    {
        _savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
    }

    public override void Dispose()
    {
        TextRuntime.UseAutomaticFontGrowth = false;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _savedCreator;
        base.Dispose();
    }

    [Theory]
    [InlineData("Restart", 1)]
    [InlineData("Restart", 2)]
    [InlineData("Restart", 3)]
    [InlineData("Quests", 3)]
    // Every run is drawn on its own, so these also cover an outline over the run before it.
    [InlineData("Re[Color=Red]st[/Color]art", 3)]
    [InlineData("Re[FontSize=24]st[/FontSize]art", 3)]
    public void Letters_AreTheSame_WithAndWithoutOutline(string content, int thickness)
    {
        AssertSameLetters(Render(Color.Black, CreateText(content, 0)), Render(Color.Black, CreateText(content, thickness)));
    }

    [Fact]
    public void LettersOfEveryRun_AreTheSame_WithAndWithoutOutline_WhenNoCreatorBakesTheOutline()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = null;
        const string content = "Re[Color=Red]st[/Color]art";

        AssertSameLetters(Render(Color.Black, CreateText(content, 0)), Render(Color.Black, CreateText(content, 3)));
    }

    [Fact]
    public void TranslucentLetters_AddTheirColorTimesAlpha_OverTheOutlines()
    {
        // Black letters show the outlines alone, so the rest of the white text is what the letters add to them.
        PixelGrid plain = Render(Color.Black, CreateTranslucent(0, 255));
        PixelGrid white = Render(Color.White, CreateTranslucent(3, 255));
        PixelGrid black = Render(Color.White, CreateTranslucent(3, 0));

        Color[] added = new Color[white.Pixels.Length];
        int coveredByTwo = 0;
        for (int i = 0; i < added.Length; i++)
        {
            byte difference = (byte)(white.Pixels[i].R - black.Pixels[i].R);
            added[i] = new Color(difference, difference, difference, (byte)255);
            // One outline at alpha 128 leaves 127 of the white background, a second one 63.
            if (difference == 128 && black.Pixels[i].R is >= 62 and <= 64)
            {
                coveredByTwo++;
            }
        }

        AssertSameLetters(plain, new PixelGrid(CaptureWidth, CaptureHeight, added));
        coveredByTwo.ShouldBeGreaterThan(0, "letters covering a neighbor's outline");
    }

    [Fact]
    public void RunWithoutOutline_InOutlinedText_IsNotCoveredByItsNeighbors()
    {
        // The run's font draws straight alpha, so it also proves the blend is right for it.
        long plain = Render(Color.Black, CreateText("Restart", 0)).Pixels.Sum(pixel => (long)pixel.R);
        long mixed = Render(Color.Black, CreateText("Re[OutlineThickness=0]st[/OutlineThickness]art", 3)).Pixels.Sum(pixel => (long)pixel.R);

        ((double)mixed / plain).ShouldBe(1, 0.01);
    }

    [Fact]
    public void ColoredShadow_OfOutlinedText_KeepsItsAlpha()
    {
        TextRuntime text = CreateText("Restart", 2);
        text.HasDropshadow = true;
        text.DropshadowOffsetX = 80;
        text.DropshadowOffsetY = 0;
        text.DropshadowBlur = 0;
        text.DropshadowColor = new Color((byte)255, (byte)0, (byte)0, (byte)128);

        PixelGrid pixels = Render(Color.Black, text);

        int brightest = 0;
        for (int y = 0; y < CaptureHeight; y++)
        {
            for (int x = 90; x < CaptureWidth; x++)
            {
                brightest = Math.Max(brightest, pixels[x, y].R);
            }
        }
        // Overlapping glyphs of the shadow add up, but never reach the 255 an unmultiplied tint gives.
        brightest.ShouldBeInRange(100, 235);
    }

    [Fact]
    public void GrownFont_LettersAreTheSame_WithAndWithoutOutline()
    {
        TextRuntime.UseAutomaticFontGrowth = true;
        TextRuntime plain = CreateText("Re", 0);
        TextRuntime outlined = CreateText("Re", 3);
        plain.Text = "Re\u0161tart";
        outlined.Text = "Re\u0161tart";

        AssertSameLetters(Render(Color.Black, plain), Render(Color.Black, outlined));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void TenTextsInARow_AddOneDrawCall(int thickness)
    {
        int baseline = DrawAndCountDrawCalls();
        for (int i = 0; i < 10; i++)
        {
            GumService.Default.Root.Children.Add(CreateText("Restart", thickness));
        }
        GumService.Default.Root.UpdateLayout();

        int withTexts = DrawAndCountDrawCalls();
        GumService.Default.Root.Children.Clear();

        (withTexts - baseline).ShouldBe(1);
    }

    [Fact]
    public void SpriteAfterOutlinedText_DrawsInItsOwnBlend()
    {
        // A translucent rectangle drawn in the outlined text's premultiplied blend would come out at full color.
        PixelGrid pixels = RaylibPixelHarness.Render(CaptureWidth, CaptureHeight, Color.Black, container =>
        {
            container.Children.Add(CreateText("Restart", 2));
            ColoredRectangleRuntime rectangle = new();
            rectangle.X = 150;
            rectangle.Width = 40;
            rectangle.Height = 40;
            rectangle.Color = new Color((byte)255, (byte)255, (byte)255, (byte)128);
            container.Children.Add(rectangle);
        });

        ((int)pixels[170, 20].R).ShouldBeInRange(127, 129);
    }

    [Theory]
    [InlineData(255)]
    [InlineData(0)]
    public void TranslucentSiblingAfterOutlinedText_KeepsItsAlphaInARenderTarget(int backdropAlpha)
    {
        // The bake blend adds alpha as coverage; plain straight alpha would leave 64 over a transparent backdrop.
        Color backdrop = new((byte)0, (byte)0, (byte)0, (byte)backdropAlpha);
        PixelGrid pixels = RaylibPixelHarness.Render(CaptureWidth, CaptureHeight, backdrop, container =>
        {
            container.Children.Add(CreateText("Restart", 2));
            ColoredRectangleRuntime rectangle = new();
            rectangle.X = 150;
            rectangle.Width = 40;
            rectangle.Height = 40;
            rectangle.Color = new Color((byte)255, (byte)255, (byte)255, (byte)128);
            container.Children.Add(rectangle);
        });

        ((int)pixels[170, 20].R).ShouldBeInRange(127, 129);
        ((int)pixels[170, 20].A).ShouldBe(backdropAlpha == 255 ? 255 : 128);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void FntFromDisk_LettersAreTheSame_WithAndWithoutOutline(int pageCount)
    {
        PixelGrid plain = RenderOverlapFnt(pageCount, Color.Blank, outline: 0);
        PixelGrid outlined = RenderOverlapFnt(pageCount, Color.Black, outline: 1);

        CountWhite(plain).ShouldBe(4);
        plain.CountDifferences(outlined).ShouldBe(0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void FntFromDisk_WithARecoloredOutline_StillCoversTheLetterBefore(int pageCount)
    {
        CountWhite(RenderOverlapFnt(pageCount, Color.Red, outline: 1)).ShouldBe(3);
    }

    // Two letters of two white pixels each, one outline pixel on both sides. The second starts two pixels after the
    // first, so its outline lies on the first one's last white pixel. With two pages each letter has its own, and only
    // the last page has the given outline color.
    private static PixelGrid RenderOverlapFnt(int pageCount, Color outlineColor, int outline)
    {
        string directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(directory);
        try
        {
            string pages = string.Empty;
            for (int i = 0; i < pageCount; i++)
            {
                pages += $"page id={i} file=\"Page{i}.png\"\n";
                Color edge = i == pageCount - 1 || outline == 0 ? outlineColor : Color.Black;
                Image image = GenImageColor(4, 1, Color.White);
                ImageDrawPixel(ref image, 0, 0, edge);
                ImageDrawPixel(ref image, 3, 0, edge);
                ExportImage(image, Path.Combine(directory, $"Page{i}.png"));
                UnloadImage(image);
            }
            string fntPath = Path.Combine(directory, "Overlap.fnt");
            File.WriteAllText(fntPath,
                $"info face=\"Test\" size=16 outline={outline}\n" +
                $"common lineHeight=16 base=12 scaleW=4 scaleH=1 pages={pageCount}\n" +
                pages +
                "chars count=2\n" +
                "char id=65 x=0 y=0 width=4 height=1 xoffset=0 yoffset=0 xadvance=2 page=0 chnl=15\n" +
                $"char id=66 x=0 y=0 width=4 height=1 xoffset=0 yoffset=0 xadvance=2 page={pageCount - 1} chnl=15\n");

            TextRuntime text = CreateText("AB", 0);
            text.UseCustomFont = true;
            text.CustomFontFile = fntPath;
            return Render(Color.Black, text);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static int CountWhite(PixelGrid pixels) =>
        pixels.Pixels.Count(pixel => pixel.R == 255 && pixel.G == 255 && pixel.B == 255);

    private static int DrawAndCountDrawCalls()
    {
        BeginDrawing();
        GumService.Default.Draw();
        EndDrawing();
        return Renderer.Self.RenderStateChangeStatistics.DrawCallCount;
    }

    private static TextRuntime CreateText(string content, int thickness)
    {
        TextRuntime text = new();
        text.X = 10;
        text.Y = 10;
        text.Width = 180;
        text.Height = 40;
        text.Font = FontPath;
        text.FontSize = 16;
        text.OutlineThickness = thickness;
        text.Text = content;
        return text;
    }

    private static TextRuntime CreateTranslucent(int thickness, int gray)
    {
        TextRuntime text = CreateText("Restart", thickness);
        text.Red = gray;
        text.Green = gray;
        text.Blue = gray;
        text.Alpha = 128;
        return text;
    }

    private static PixelGrid Render(Color background, TextRuntime text) =>
        RaylibPixelHarness.Render(CaptureWidth, CaptureHeight, background, container => container.Children.Add(text));

    private static void AssertSameLetters(PixelGrid plain, PixelGrid outlined)
    {
        // Where the ink of two letters overlaps, the outlined text adds the two and the plain one blends them.
        const int tolerance = 12;
        plain.Pixels.Max(pixel => pixel.R).ShouldBeGreaterThan((byte)100, "the plain text drew");
        plain.CountDifferences(outlined, tolerance).ShouldBe(0);
    }
}
