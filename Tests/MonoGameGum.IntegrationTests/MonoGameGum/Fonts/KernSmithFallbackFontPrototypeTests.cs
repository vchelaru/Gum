using Gum.GueDeriving;
using Gum.Wireframe;
using KernSmith.Gum;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Fonts;

/// <summary>
/// WIP prototype for #10037. Uses a Japanese font installed on macOS, so it does not run anywhere else.
/// Set GUM_FALLBACK_OUT to a folder to get the images and the measurements.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class KernSmithFallbackFontPrototypeTests : BaseTestClass
{
    private const string Sentence = "The sesame ones are 最高.";
    private const string Japanese = "/System/Library/Fonts/ヒラギノ角ゴシック W3.ttc";
    private static readonly string Liberation = FindInRepo("Integrations/KernSmith/KernSmith.GumCommon/Fonts/LiberationSans-Regular.ttf");
    private static readonly string? Output = System.Environment.GetEnvironmentVariable("GUM_FALLBACK_OUT");

    public static IEnumerable<object[]> Styles() => new[]
    {
        new object[] { "plain", 18f }, new object[] { "plain", 32f }, new object[] { "outline", 18f }, new object[] { "outline", 32f },
        new object[] { "shadow", 32f }, new object[] { "bold", 32f }, new object[] { "italic", 32f }, new object[] { "fraction", 21.5f },
    };

    [Theory]
    [MemberData(nameof(Styles))]
    public void FallbackGlyph_SitsOnTheMainBaseline(string style, float size)
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        KernSmithFontCreator creator = new(game.GraphicsDevice);
        BitmapFont alone = creator.TryCreateFont(Save(Liberation, style, size, "32-126"))!;
        BitmapFont direct = new KernSmithFontCreator(game.GraphicsDevice).TryCreateFont(Save(Japanese, style, size, "32,26368,39640"))!;

        creator.FallbackFonts.Add(Japanese);
        BmfcSave save = Save(Liberation, style, size, "32-126,26368");
        BitmapFont font = creator.TryCreateFont(save)!;
        ((IGrowableFontCreator)creator).TryAddGlyphs(font, save, "高").ShouldBeEmpty();

        font.LineHeightInPixels.ShouldBe(alone.LineHeightInPixels);
        font.BaselineY.ShouldBe(alone.BaselineY);
        foreach (char letter in "最高")
        {
            font.HasCharacter(letter).ShouldBeTrue();
            alone.HasCharacter(letter).ShouldBeTrue("because both fonts are views of one entry");
            (Top(font, letter) - font.BaselineY).ShouldBe(Top(direct, letter) - direct.BaselineY);
            Width(font, letter).ShouldBe(Width(direct, letter));
            Log($"{style} {size}: {letter} top {Top(font, letter)} bottom {Top(font, letter) + Height(font, letter)}, 'T' top {Top(font, 'T')} bottom {Top(font, 'T') + Height(font, 'T')}, base {font.BaselineY} (fallback {direct.BaselineY}), line {font.LineHeightInPixels} (fallback {direct.LineHeightInPixels})");
        }
        if (style == "shadow")
        {
            font.ShadowFont!.HasCharacter('最').ShouldBeTrue();
            font.ShadowFont.HasCharacter('高').ShouldBeTrue();
            (Top(font.ShadowFont, '高') - font.BaselineY).ShouldBe(Top(direct.ShadowFont!, '高') - direct.BaselineY);
        }
        creator.AtlasPages.Count.ShouldBe(1);
    }

    [Fact]
    public void Text_LetterNoFontHas_IsReportedOnceForTheMainFont()
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        List<string> messages = new();
        System.Action<string> handler = messages.Add;
        WithCreator(game, () =>
        {
            CustomSetPropertyOnRenderable.PropertyAssignmentError += handler;
            try
            {
                TextRuntime text = new() { Font = Liberation, FontSize = 24 };
                text.Text = "A最\U00012000";
                text.Text = "A最\U00012000!";
                messages.ForEach(Log);
                messages.ShouldHaveSingleItem().ShouldContain("LiberationSans");
                messages[0].ShouldNotContain("最");
                text.CanShowCharacter('最').ShouldBeTrue();
                text.CanShowCharacter(0x12000).ShouldBeFalse();
            }
            finally
            {
                CustomSetPropertyOnRenderable.PropertyAssignmentError -= handler;
            }
        });
    }

    [Theory]
    [InlineData(1.5f)]
    [InlineData(2f)]
    public void OversampledText_DrawsTheFallbackFromTheZoomAtlas(float zoom)
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        WithCreator(game, () =>
        {
            TextRuntime.UseFontOversampling = true;
            TextRuntime text = new() { Font = Liberation, FontSize = 18, Text = Sentence };
            Gum.GumService.Default.Root.Children.Add(text);
            text.RegenerateOversampledFont(zoom).ShouldBeTrue();
            Text renderable = (Text)text.RenderableComponent;
            BitmapFont display = renderable.BitmapFont;
            display.ShouldNotBeSameAs(renderable.MeasurementFont);
            display.HasCharacter('最').ShouldBeTrue();
            renderable.MeasurementFont!.HasCharacter('最').ShouldBeTrue();
            text.Text = "山";
            display.HasCharacter('山').ShouldBeTrue("because growth adds the letter to both fonts");
            Log($"zoom {zoom}: display base {display.BaselineY}, 最 height {Height(display, '最')} vs normal {Height(renderable.MeasurementFont!, '最')}");
        });
    }

    [Fact]
    public void PremultipliedAlpha_LooksTheSame()
    {
        XnaColor[] straight = Capture(premultiplied: false, useFallback: true);
        XnaColor[] premultiplied = Capture(premultiplied: true, useFallback: true);
        int difference = straight.Zip(premultiplied, (a, b) => System.Math.Max(System.Math.Abs(a.R - b.R), System.Math.Max(System.Math.Abs(a.G - b.G), System.Math.Abs(a.B - b.B)))).Max();
        Log($"premultiplied vs straight, biggest channel difference: {difference}");
        difference.ShouldBeLessThanOrEqualTo(3);
    }

    [Fact]
    public void Images()
    {
        if (Output == null)
        {
            return;
        }
        Capture(premultiplied: false, useFallback: false, Path.Combine(Output, "before.png"));
        Capture(premultiplied: false, useFallback: true, Path.Combine(Output, "after.png"));
    }

    // Observations rather than assertions: what happens at the edges of the design.
    [Fact]
    public void Edges()
    {
        if (Output == null)
        {
            return;
        }
        using MinimalGame game = new();
        game.RunOneFrame();

        // Taller than the line.
        KernSmithFontCreator creator = new(game.GraphicsDevice);
        creator.FallbackFonts.Add("/System/Library/Fonts/NotoNastaliq.ttc");
        BmfcSave save = Save(Liberation, "plain", 32, "32-126,65018,1593");
        BitmapFont font = creator.TryCreateFont(save)!;
        foreach (char letter in "\uFDFA\u0639")
        {
            Log($"tall U+{(int)letter:X4}: has {font.HasCharacter(letter)}, top {Top(font, letter)} bottom {Top(font, letter) + Height(font, letter)}, line {font.LineHeightInPixels}");
        }

        // Kerning.
        creator = new(game.GraphicsDevice);
        creator.FallbackFonts.Add(Liberation);
        save = Save(Path.Combine(System.AppContext.BaseDirectory, "Content", "Fonts", "Orbitron-Black.ttf"), "plain", 48, "32-126");
        font = creator.TryCreateFont(save)!;
        ((IGrowableFontCreator)creator).TryAddGlyphs(font, save, "ΑΤ").ShouldBeEmpty();
        BitmapFont direct = creator.TryCreateFont(Save(Liberation, "plain", 48, "32-126,913,932"))!;
        Log($"kerning in the fallback, Alpha Tau: {Kerning(font, 'Α', 'Τ')} (direct {Kerning(direct, 'Α', 'Τ')}); T to Alpha across fonts: {Kerning(font, 'T', 'Α')}; main T to o {Kerning(font, 'T', 'o')}");

        // Page growth: the borrowed letter keeps pointing at the same pixels.
        BitmapCharacterInfo borrowed = font.GetCharacterInfo('Α');
        (int left, int width) = (borrowed.PixelLeft, creator.AtlasPages[0].Width);
        creator.TryCreateFont(Save(Liberation, "plain", 120, "32-126"));
        BitmapCharacterInfo after = font.GetCharacterInfo('Α');
        Log($"page {width} to {creator.AtlasPages[0].Width}: pixel left {left} to {after.PixelLeft}, coordinate {after.TULeft * creator.AtlasPages[0].Width:0.00}, same page {ReferenceEquals(font.Textures[0], creator.AtlasPages[0])}");

        // A font asked for only letters it does not have.
        creator = new(game.GraphicsDevice);
        creator.FallbackFonts.Add(Japanese);
        font = creator.TryCreateFont(Save(Liberation, "plain", 32, "26368"))!;
        Log($"only Japanese asked for: line {font.LineHeightInPixels}, base {font.BaselineY}, 最 top {Top(font, '最')}");

        // The rasterizer the browser uses.
        creator = new(game.GraphicsDevice, KernSmith.RasterizerBackend.StbTrueType);
        creator.FallbackFonts.Add(Japanese);
        font = creator.TryCreateFont(Save(Liberation, "plain", 32, "32-126,26368"))!;
        Log($"StbTrueType: has 最 {font.HasCharacter('最')}, top {Top(font, '最')} bottom {Top(font, '最') + Height(font, '最')}, base {font.BaselineY}, line {font.LineHeightInPixels}");

        List<string> messages = new();
        System.Action<string> handler = messages.Add;
        WithCreator(game, () =>
        {
            CustomSetPropertyOnRenderable.PropertyAssignmentError += handler;
            try
            {
                KernSmithFontCreator current = (KernSmithFontCreator)CustomSetPropertyOnRenderable.InMemoryFontCreator!;
                TextRuntime text = new() { Font = Liberation, FontSize = 24, Text = "A最" };
                Log($"no list yet: has 最 {((Text)text.RenderableComponent).BitmapFont.HasCharacter('最')}, reports {messages.Count}");
                current.FallbackFonts.Add(Japanese);
                text.Text = "A最!";
                Log($"list set later, same text: has 最 {((Text)text.RenderableComponent).BitmapFont.HasCharacter('最')}");
                TextRuntime other = new() { Font = Liberation, FontSize = 24, Text = "A最" };
                Log($"list set later, new text: has 最 {((Text)other.RenderableComponent).BitmapFont.HasCharacter('最')}");

                messages.Clear();
                current.FallbackFonts[0] = "No Such Family";
                TextRuntime broken = new() { Font = Liberation, FontSize = 25, Text = "A山" };
                broken.Text = "A山!";
                Log($"fallback not installed: has A {((Text)broken.RenderableComponent).BitmapFont.HasCharacter('A')}, size {((Text)broken.RenderableComponent).BitmapFont.LineHeightInPixels}, reports {messages.Count}: {string.Join(" / ", messages.Select(message => message.Split('\n')[0] + " " + message.Split('\n').ElementAtOrDefault(1)))}");
            }
            finally
            {
                CustomSetPropertyOnRenderable.PropertyAssignmentError -= handler;
            }
        }, useFallback: false);

        // Memory of registered bytes, which every size can share.
        KernSmithFontCreator.RegisterFont("Prototype Japanese", File.ReadAllBytes(Japanese));
        try
        {
            creator = new(game.GraphicsDevice);
            creator.FallbackFonts.Add("Prototype Japanese");
            foreach (float size in new[] { 24f, 25f, 26f })
            {
                save = Save(Liberation, "plain", size, "32-126");
                font = creator.TryCreateFont(save)!;
                long before = System.GC.GetTotalMemory(forceFullCollection: true);
                ((IGrowableFontCreator)creator).TryAddGlyphs(font, save, "最");
                Log($"registered bytes, size {size}: managed memory kept {(System.GC.GetTotalMemory(forceFullCollection: true) - before) / 1024.0 / 1024.0:0.0} MB");
            }
            long table = System.GC.GetTotalMemory(forceFullCollection: true);
            ((IGrowableFontCreator)creator).TryAddGlyphs(font, save, "高山川日本語");
            Log($"six more letters at that size: {(System.GC.GetTotalMemory(forceFullCollection: true) - table) / 1024.0:0} KB");
        }
        finally
        {
            KernSmithFontCreator.UnregisterFont("Prototype Japanese");
        }
    }

    private static int Kerning(BitmapFont font, char first, char second) =>
        font.GetCharacterInfo(first).SecondLetterKearning.TryGetValue(second, out int amount) ? amount : 0;

    [Fact]
    public void Costs()
    {
        if (Output == null)
        {
            return;
        }
        using MinimalGame game = new();
        game.RunOneFrame();
        for (int pass = 0; pass < 3; pass++)
        {
            foreach (bool useFallback in new[] { false, true })
            {
                KernSmithFontCreator creator = new(game.GraphicsDevice);
                if (useFallback) creator.FallbackFonts.Add(Japanese);
                double create = Time(() => { for (int i = 0; i < 20; i++) creator.TryCreateFont(Save(Liberation, "plain", 12 + i, BmfcSave.DefaultRanges)); });
                BmfcSave save = Save(Liberation, "plain", 12, BmfcSave.DefaultRanges);
                BitmapFont font = creator.TryCreateFont(save)!;
                double grow = Time(() => ((IGrowableFontCreator)creator).TryAddGlyphs(font, save, "Łłőű"));
                Log($"pass {pass} fallback list {(useFallback ? "set" : "empty")}: 20 Latin fonts {create:0.0} ms, grow 4 Latin letters {grow:0.00} ms");
            }
        }

        KernSmithFontCreator japanese = new(game.GraphicsDevice);
        BmfcSave main = Save(Liberation, "plain", 24, BmfcSave.DefaultRanges);
        IReadOnlyList<int> failed = japanese.TryAddGlyphs(japanese.TryCreateFont(main)!, main,
            string.Concat(BmfcSave.ParseCharRanges(BmfcSave.DefaultRanges).Select(char.ConvertFromUtf32)))!.FailedCodepoints;
        Log($"default ranges Liberation lacks: {failed.Count}");
        japanese.FallbackFonts.Add(Japanese);
        foreach (float size in new[] { 24f, 25f, 26f })
        {
            BmfcSave save = Save(Liberation, "plain", size, BmfcSave.DefaultRanges);
            BitmapFont font = japanese.TryCreateFont(save)!;
            long before = System.GC.GetTotalMemory(forceFullCollection: true);
            double first = Time(() => ((IGrowableFontCreator)japanese).TryAddGlyphs(font, save, "最"));
            long held = System.GC.GetTotalMemory(forceFullCollection: true) - before;
            double next = Time(() => ((IGrowableFontCreator)japanese).TryAddGlyphs(font, save, "高"));
            Log($"size {size}: first Japanese letter {first:0.0} ms, next {next:0.00} ms, managed memory kept {held / 1024.0 / 1024.0:0.0} MB, character table {font.Characters.Length} slots");
        }
    }

    private static double Time(System.Action action)
    {
        Stopwatch watch = Stopwatch.StartNew();
        action();
        return watch.Elapsed.TotalMilliseconds;
    }

    private const int ImageWidth = 440;
    private const int ImageHeight = 300;

    private static XnaColor[] Capture(bool premultiplied, bool useFallback, string? file = null)
    {
        using MinimalGame game = new(premultiplied);
        game.RunOneFrame();
        XnaColor[] pixels = new XnaColor[ImageWidth * ImageHeight];
        WithCreator(game, () =>
        {
            ((KernSmithFontCreator)CustomSetPropertyOnRenderable.InMemoryFontCreator!).PremultiplyAlpha.ShouldBe(premultiplied);
            GraphicsDevice device = game.GraphicsDevice;
            ContainerRuntime root = new() { Width = ImageWidth, Height = ImageHeight };
            root.AddChild(new TextRuntime { Font = Liberation, FontSize = 14, X = 8, Y = 6, Text = useFallback ? "AFTER: Liberation Sans, fallback Hiragino" : "BEFORE: Liberation Sans only" });
            List<TextRuntime> texts = new();
            float y = 34;
            foreach (int size in new[] { 18, 32 })
            {
                foreach (string style in new[] { "plain", "outline", "shadow" })
                {
                    TextRuntime text = new() { Font = Liberation, FontSize = size, X = 10, Y = y };
                    if (style == "outline") text.OutlineThickness = 2;
                    if (style == "shadow")
                    {
                        text.HasDropshadow = true;
                        text.DropshadowOffsetX = 2;
                        text.DropshadowOffsetY = 2;
                        text.DropshadowBlur = 2;
                    }
                    text.Text = Sentence;
                    texts.Add(text);
                    root.AddChild(text);
                    y += size == 18 ? 32 : 52;
                }
            }
            root.AddToManagers(SystemManagers.Default, null);
            root.UpdateLayout();

            using RenderTarget2D target = new(device, ImageWidth, ImageHeight, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
            for (int i = 0; i < 2; i++)
            {
                device.SetRenderTarget(target);
                device.Clear(new XnaColor(90, 110, 140));
                SystemManagers.Default.Renderer.Draw(SystemManagers.Default);
            }
            device.SetRenderTarget(null);
            target.GetData(pixels);
            root.RemoveFromManagers();

            if (file != null)
            {
                Save(device, pixels, texts, file);
            }
        }, useFallback);
        return pixels;
    }

    // Three times the size, with the line box in yellow and the baseline in red, each two thirds of a pixel thick.
    private static void Save(GraphicsDevice device, XnaColor[] pixels, List<TextRuntime> texts, string file)
    {
        const int scale = 3;
        XnaColor[] big = new XnaColor[ImageWidth * scale * ImageHeight * scale];
        for (int i = 0; i < big.Length; i++)
        {
            big[i] = pixels[i / (ImageWidth * scale) / scale * ImageWidth + i % (ImageWidth * scale) / scale];
        }
        foreach (TextRuntime text in texts)
        {
            BitmapFont font = ((Text)text.RenderableComponent).BitmapFont;
            int top = (int)text.AbsoluteTop;
            DrawLine(top, XnaColor.Yellow);
            DrawLine(top + font.LineHeightInPixels, XnaColor.Yellow);
            DrawLine(top + font.BaselineY, XnaColor.Red);
        }
        using Texture2D texture = new(device, ImageWidth * scale, ImageHeight * scale);
        texture.SetData(big);
        using FileStream stream = File.Create(file);
        texture.SaveAsPng(stream, texture.Width, texture.Height);

        void DrawLine(int row, XnaColor color)
        {
            for (int i = 0; i < ImageWidth * scale * 2; i++)
            {
                big[row * scale * ImageWidth * scale + i] = color;
            }
        }
    }

    private static void WithCreator(MinimalGame game, System.Action body, bool useFallback = true)
    {
        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        bool savedGrowth = TextRuntime.UseAutomaticFontGrowth;
        bool? savedOversampling = TextRuntime.UseFontOversamplingFromCode;
        try
        {
            KernSmithFontCreator creator = new(game.GraphicsDevice);
            if (useFallback) creator.FallbackFonts.Add(Japanese);
            CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
            TextRuntime.UseAutomaticFontGrowth = true;
            body();
        }
        finally
        {
            TextRuntime.UseFontOversamplingFromCode = savedOversampling;
            TextRuntime.UseAutomaticFontGrowth = savedGrowth;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    private static BmfcSave Save(string font, string style, float size, string ranges) => new()
    {
        FontName = font,
        FontFile = font,
        FontSize = size,
        Ranges = ranges,
        OutlineThickness = style == "outline" ? 2 : 0,
        HasDropshadow = style == "shadow",
        DropshadowBlur = style == "shadow" ? 2 : 0,
        IsBold = style == "bold",
        IsItalic = style == "italic",
    };

    private static int Top(BitmapFont font, char letter) => font.GetCharacterInfo(letter).GetPixelDistanceFromTop(font.LineHeightInPixels);
    private static int Height(BitmapFont font, char letter) => font.GetCharacterInfo(letter).PixelBottom - font.GetCharacterInfo(letter).PixelTop;
    private static int Width(BitmapFont font, char letter) => font.GetCharacterInfo(letter).PixelRight - font.GetCharacterInfo(letter).PixelLeft;

    private static void Log(string line)
    {
        if (Output != null)
        {
            File.AppendAllText(Path.Combine(Output, "log.txt"), line + "\n");
        }
    }

    private static string FindInRepo(string relative)
    {
        string? folder = System.AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder!, relative)))
        {
            folder = Path.GetDirectoryName(folder);
        }
        return Path.Combine(folder!, relative);
    }

    private sealed class MinimalGame : SharedGameLease
    {
        private readonly bool _premultiplied;

        public MinimalGame(bool premultiplied = false) => _premultiplied = premultiplied;

        protected override void OnInitialize()
        {
            Renderer.UsePremultipliedAlpha = _premultiplied;
            Gum.GumService.Default.Initialize(Game, Gum.Forms.DefaultVisualsVersion.V3);
        }

        protected override void OnDispose()
        {
            if (Gum.GumService.Default.IsInitialized)
            {
                Gum.GumService.Default.Uninitialize();
            }
            Renderer.UsePremultipliedAlpha = false;
        }
    }
}
