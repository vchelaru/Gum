using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using KernSmith.Gum;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.IO;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// Issue #10040: a text's whole outline lies behind all of its letters, so the letters look the same with and without it.
/// The outline is black, so over a black background only the letters show.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class TextOutlineBehindLettersTests : BaseTestClass
{
    private const int CaptureWidth = 200;
    private const int CaptureHeight = 60;
    private const int TextX = 10;
    private const int TextY = 10;

    private static readonly string FontPath = Path.Combine(
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..")),
        "Integrations", "KernSmith", "KernSmith.GumCommon", "Fonts", "LiberationSans-Regular.ttf");

    private readonly MinimalGame _game;
    private readonly SystemManagers _managers;
    private readonly IInMemoryFontCreator? _savedCreator;
    private int _drawCalls;

    public TextOutlineBehindLettersTests()
    {
        _game = new MinimalGame();
        _game.RunOneFrame();
        _managers = SystemManagers.Default;
        _savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(_game.GraphicsDevice);
    }

    public override void Dispose()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _savedCreator;
        _game.Dispose();
        base.Dispose();
    }

    [Theory]
    [InlineData("Restart", 1, false)]
    [InlineData("Restart", 2, false)]
    [InlineData("Restart", 3, false)]
    [InlineData("Quests", 1, false)]
    [InlineData("Quests", 2, false)]
    [InlineData("Quests", 3, false)]
    [InlineData("Restart", 3, true)]
    public void Letters_AreTheSame_WithAndWithoutOutline(string content, int thickness, bool premultiplied)
    {
        bool savedPremultiplied = Renderer.UsePremultipliedAlpha;
        try
        {
            Renderer.UsePremultipliedAlpha = premultiplied;
            XnaColor[] plain = Render(XnaColor.Black, CreateText(content, 0));
            XnaColor[] outlined = Render(XnaColor.Black, CreateText(content, thickness));

            AssertSameLetters(plain, outlined, thickness);
        }
        finally
        {
            Renderer.UsePremultipliedAlpha = savedPremultiplied;
        }
    }

    [Fact]
    public void ColoredLetters_AreTheSame_WithAndWithoutOutline()
    {
        TextRuntime plain = CreateText("Restart", 0);
        TextRuntime outlined = CreateText("Restart", 3);
        foreach (TextRuntime text in new[] { plain, outlined })
        {
            text.Red = 255;
            text.Green = 200;
            text.Blue = 40;
        }

        AssertSameLetters(Render(XnaColor.Black, plain), Render(XnaColor.Black, outlined), 3);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TranslucentLetters_AddTheirColorTimesAlpha_OverTheOutlines(bool inRenderTarget)
    {
        // Black letters show the outlines alone, so the rest of the white text is what the letters add to them.
        XnaColor[] plain = Render(XnaColor.Black, CreateTranslucent(0, 255, inRenderTarget));
        XnaColor[] white = Render(XnaColor.White, CreateTranslucent(3, 255, inRenderTarget));
        XnaColor[] black = Render(XnaColor.White, CreateTranslucent(3, 0, inRenderTarget));

        XnaColor[] added = new XnaColor[white.Length];
        int coveredByTwo = 0;
        for (int i = 0; i < white.Length; i++)
        {
            added[i] = new XnaColor(white[i].R - black[i].R, white[i].G - black[i].G, white[i].B - black[i].B);
            // One outline at alpha 128 leaves 127 of the white background, a second one 63.
            if (added[i].R == 128 && black[i].R is >= 62 and <= 64)
            {
                coveredByTwo++;
            }
        }

        AssertSameLetters(plain, added, 3);
        coveredByTwo.ShouldBeGreaterThan(0, "letters covering a neighbor's outline");
    }

    [Fact]
    public void InlineRuns_LettersAreTheSame_WithAndWithoutOutline()
    {
        const string content = "Re[Color=Red]st[/Color][Custom=Issue10040]a[/Custom]rt";
        int calls = 0;
        Text.Customizations["Issue10040"] = (index, block) =>
        {
            calls++;
            return new LetterCustomization { Color = System.Drawing.Color.Lime };
        };
        try
        {
            XnaColor[] plain = Render(XnaColor.Black, CreateText(content, 0));
            int plainCalls = calls;
            XnaColor[] outlined = Render(XnaColor.Black, CreateText(content, 3));

            AssertSameLetters(plain, outlined, 3);
            (calls - plainCalls).ShouldBe(plainCalls, "the callback runs once per draw");
        }
        finally
        {
            Text.Customizations.Remove("Issue10040");
        }
    }

    [Fact]
    public void RunWithoutOutline_InOutlinedText_IsNotCoveredByItsNeighbors()
    {
        // The run's font draws straight alpha, so it also proves the blend is right for it.
        long plain = SumRed(Render(XnaColor.Black, CreateText("Restart", 0)));
        long mixed = SumRed(Render(XnaColor.Black, CreateText("Re[OutlineThickness=0]st[/OutlineThickness]art", 3)));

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
        text.DropshadowColor = new XnaColor((byte)255, (byte)0, (byte)0, (byte)128);

        XnaColor[] pixels = Render(XnaColor.Black, text);

        int brightest = 0;
        for (int y = 0; y < CaptureHeight; y++)
        {
            for (int x = TextX + 80; x < CaptureWidth; x++)
            {
                brightest = Math.Max(brightest, pixels[y * CaptureWidth + x].R);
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

        AssertSameLetters(Render(XnaColor.Black, plain), Render(XnaColor.Black, outlined), 3);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void TenTextsInARow_DrawInOneCall(int thickness)
    {
        GraphicalUiElement[] texts = new GraphicalUiElement[10];
        for (int i = 0; i < texts.Length; i++)
        {
            texts[i] = CreateText("Restart", thickness);
        }

        Render(XnaColor.Black, texts);

        _drawCalls.ShouldBe(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AssigningATexture_DecidesAgainHowOutlinesDraw(bool isFromFontCreator)
    {
        using Texture2D black = CreateOverlapAtlas(XnaColor.Black);
        using Texture2D red = CreateOverlapAtlas(XnaColor.Red);
        BitmapFont font = isFromFontCreator
            ? new BitmapFont(new[] { black }, OverlapFnt, ownsTextures: false, isOutlineBlack: true)
            : new BitmapFont(black, OverlapFnt);

        CountWhite(font).ShouldBe(4, "both letters whole");
        font.Texture = red;
        CountWhite(font).ShouldBe(3, "a recolored outline still covers the letter before it");
        font.Texture = null;
        font.IsOutlineMask.ShouldBeFalse();
        font.Texture = black;
        CountWhite(font).ShouldBe(4, "both letters whole again");
    }

    [Fact]
    public void ReplaceTexturePages_KeepsTheFontCreatorsAnswer()
    {
        using Texture2D black = CreateOverlapAtlas(XnaColor.Black);
        BitmapFont font = new(new[] { black }, OverlapFnt, ownsTextures: false, isOutlineBlack: true);

        font.ReplaceTexturePages(new Texture2D?[] { null });

        font.IsOutlineMask.ShouldBeTrue();
    }

    // Two letters of two white pixels each, one outline pixel on both sides. The second starts two pixels after the
    // first, so its outline lies on the first one's last white pixel.
    private const string OverlapFnt =
        "info face=\"Test\" size=16 outline=1\n" +
        "common lineHeight=16 base=12 scaleW=4 scaleH=1 pages=1\n" +
        "page id=0 file=\"test.png\"\n" +
        "chars count=2\n" +
        "char id=65 x=0 y=0 width=4 height=1 xoffset=0 yoffset=0 xadvance=2 page=0 chnl=15\n" +
        "char id=66 x=0 y=0 width=4 height=1 xoffset=0 yoffset=0 xadvance=2 page=0 chnl=15\n";

    private Texture2D CreateOverlapAtlas(XnaColor outline)
    {
        Texture2D texture = new(_game.GraphicsDevice, 4, 1);
        texture.SetData(new[] { outline, XnaColor.White, XnaColor.White, outline });
        return texture;
    }

    private int CountWhite(BitmapFont font)
    {
        TextRuntime text = CreateText("AB", 0);
        text.BitmapFont = font;
        int count = 0;
        foreach (XnaColor pixel in Render(XnaColor.Black, text))
        {
            count += pixel.R == 255 && pixel.G == 255 && pixel.B == 255 ? 1 : 0;
        }
        return count;
    }

    private static TextRuntime CreateText(string content, int thickness)
    {
        TextRuntime text = new();
        text.X = TextX;
        text.Y = TextY;
        text.WidthUnits = DimensionUnitType.RelativeToChildren;
        text.HeightUnits = DimensionUnitType.RelativeToChildren;
        text.Font = FontPath;
        text.FontSize = 16;
        text.OutlineThickness = thickness;
        text.Text = content;
        return text;
    }

    private static GraphicalUiElement CreateTranslucent(int thickness, int gray, bool inRenderTarget)
    {
        TextRuntime text = CreateText("Restart", thickness);
        text.Red = gray;
        text.Green = gray;
        text.Blue = gray;
        text.Alpha = 128;
        if (!inRenderTarget)
        {
            return text;
        }
        ContainerRuntime container = new();
        container.Width = CaptureWidth;
        container.Height = CaptureHeight;
        container.IsRenderTarget = true;
        container.AddChild(text);
        return container;
    }

    private static long SumRed(XnaColor[] pixels)
    {
        long sum = 0;
        foreach (XnaColor pixel in pixels)
        {
            sum += pixel.R;
        }
        return sum;
    }

    // An outlined text's letters start one outline thickness further right.
    private static void AssertSameLetters(XnaColor[] plain, XnaColor[] outlined, int thickness)
    {
        // Where the ink of two letters overlaps, the outlined text adds the two and the plain one blends them.
        const int tolerance = 12;
        int worst = 0;
        int brightest = 0;
        for (int y = 0; y < CaptureHeight; y++)
        {
            for (int x = 0; x < CaptureWidth - thickness; x++)
            {
                XnaColor expected = plain[y * CaptureWidth + x];
                XnaColor actual = outlined[y * CaptureWidth + x + thickness];
                brightest = Math.Max(brightest, expected.R);
                worst = Math.Max(worst, Math.Abs(expected.R - actual.R));
                worst = Math.Max(worst, Math.Abs(expected.G - actual.G));
                worst = Math.Max(worst, Math.Abs(expected.B - actual.B));
            }
        }
        brightest.ShouldBeGreaterThan(100, "the plain text drew");
        worst.ShouldBeLessThanOrEqualTo(tolerance, $"largest channel difference at thickness {thickness}");
    }

    private XnaColor[] Render(XnaColor background, params GraphicalUiElement[] elements)
    {
        using RenderTarget2D capture = new(_game.GraphicsDevice, CaptureWidth, CaptureHeight, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        foreach (GraphicalUiElement element in elements)
        {
            element.AddToManagers(_managers, null);
        }
        try
        {
            _game.GraphicsDevice.SetRenderTarget(capture);
            _game.GraphicsDevice.Clear(background);
            long drawCount = _game.GraphicsDevice.Metrics.DrawCount;
            _managers.Renderer.Draw(_managers);
            _drawCalls = (int)(_game.GraphicsDevice.Metrics.DrawCount - drawCount);
            _game.GraphicsDevice.SetRenderTarget(null);
        }
        finally
        {
            foreach (GraphicalUiElement element in elements)
            {
                element.RemoveFromManagers();
            }
        }
        XnaColor[] data = new XnaColor[CaptureWidth * CaptureHeight];
        capture.GetData(data);
        return data;
    }

    private sealed class MinimalGame : SharedGameLease
    {
        protected override void OnInitialize() => Gum.GumService.Default.Initialize(Game, Gum.Forms.DefaultVisualsVersion.V3);

        protected override void OnDispose()
        {
            if (Gum.GumService.Default.IsInitialized)
            {
                Gum.GumService.Default.Uninitialize();
            }
        }
    }
}
