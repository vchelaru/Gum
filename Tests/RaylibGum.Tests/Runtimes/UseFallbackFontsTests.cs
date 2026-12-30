using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Tests.Shared;
using KernSmith;
using KernSmith.Gum;
using Raylib_cs;
using RaylibGum.Helpers;
using RaylibGum.Renderables;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using Xunit;
using Text = Gum.Renderables.Text;

namespace RaylibGum.Tests.Runtimes;

/// <summary>
/// <c>GumUI.UseFallbackFonts</c> on raylib (#10037), the same behavior as the MonoGame UseFallbackFontsTests. The main
/// font is Orbitron, which has no Cyrillic, and the fallback is the bundled Liberation Sans, which does.
/// </summary>
public class UseFallbackFontsTests : BaseTestClass
{
    private const string Fallback = "Test Fallback";
    private const string InNeitherFont = "\U00012000";
    private static readonly string Orbitron = Path.Combine(AppContext.BaseDirectory, "Content", "Fonts", "Orbitron-Black.ttf");
    private static readonly byte[] Liberation = File.ReadAllBytes(Path.Combine(
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..")),
        "Integrations", "KernSmith", "KernSmith.GumCommon", "Fonts", "LiberationSans-Regular.ttf"));

    private readonly IRaylibFontCreator? _savedCreator;
    private readonly bool _savedGrowth;
    private readonly List<string> _errors;

    public UseFallbackFontsTests()
    {
        _savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        _savedGrowth = TextRuntime.UseAutomaticFontGrowth;
        _errors = new List<string>();
        LoaderManager.Self.DisposeAndClear();
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
        TextRuntime.UseAutomaticFontGrowth = true;
        KernSmithRaylibFontCreator.RegisterFont(Fallback, Liberation);
        CustomSetPropertyOnRenderable.PropertyAssignmentError += _errors.Add;
    }

    public override void Dispose()
    {
        CustomSetPropertyOnRenderable.PropertyAssignmentError -= _errors.Add;
        KernSmithRaylibFontCreator.ClearRegisteredFonts();
        GumServiceKernSmithExtensions.UnregisterForTests();
        TextRuntime.UseAutomaticFontGrowth = _savedGrowth;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _savedCreator;
        base.Dispose();
    }

    private static Gum.GumService Service => Gum.GumService.Default;

    private static KernSmithRaylibFontCreator Creator => (KernSmithRaylibFontCreator)CustomSetPropertyOnRenderable.InMemoryFontCreator!;

    // ---- The call itself ----

    [Fact]
    public void Call_Chains_AndTurnsOnGrowth()
    {
        TextRuntime.UseAutomaticFontGrowth = false;

        Service.UseFallbackFonts(Fallback).ShouldBeSameAs(Service);

        TextRuntime.UseAutomaticFontGrowth.ShouldBeTrue();
    }

    [Fact]
    public void Call_WithNoFontCreator_InstallsOne()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = null;

        Service.UseFallbackFonts(Fallback);

        FontOf(CreateText("AЖ")).HasCharacter('Ж').ShouldBeTrue();
    }

    [Fact]
    public void Call_WithAnotherKindOfFontCreator_Throws()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new OtherCreator();

        Should.Throw<InvalidOperationException>(() => Service.UseFallbackFonts(Fallback)).Message.ShouldContain(nameof(OtherCreator));
    }

    [Fact]
    public void Call_BeforeInitialize_Throws_NamingTheCall()
    {
        Should.Throw<InvalidOperationException>(() => new Gum.GumService().UseFallbackFonts(Fallback)).Message.ShouldContain("UseFallbackFonts");
    }

    [Fact]
    public void Call_UnknownFamily_Throws_AndKeepsTheOldList()
    {
        Service.UseFallbackFonts(Fallback);

        Should.Throw<FontParsingException>(() => Service.UseFallbackFonts(Fallback, "No Such Family 10037"));

        FontOf(CreateText("AЖ")).HasCharacter('Ж').ShouldBeTrue();
    }

    [Fact]
    public void SecondCall_ReplacesTheList()
    {
        Service.UseFallbackFonts(Fallback);
        CreateText("A").CanShowCharacter('Ж').ShouldBeTrue();

        Service.UseFallbackFonts();

        CreateText("A").CanShowCharacter('Ж').ShouldBeFalse();
    }

    [Fact]
    public void UseKernSmith_Later_KeepsTheList()
    {
        KernSmithRaylibFontCreator before = Creator;
        Service.UseFallbackFonts(Fallback);

        Service.UseKernSmith(RasterizerBackend.StbTrueType);

        Creator.ShouldNotBeSameAs(before);
        FontOf(CreateText("AЖ", fontSize: 27)).HasCharacter('Ж').ShouldBeTrue();
    }

    [Fact]
    public void UseKernSmith_LeavesGrowthAsItWas()
    {
        TextRuntime.UseAutomaticFontGrowth = false;

        Service.UseKernSmith(RasterizerBackend.StbTrueType);

        TextRuntime.UseAutomaticFontGrowth.ShouldBeFalse();
    }

    [Fact]
    public void Letter_ComesFromTheFirstFontThatHasIt()
    {
        KernSmithRaylibFontCreator.RegisterFont("Test Only A", TestFontFile.WithCharacters(Liberation, "A"));
        KernSmithRaylibFontCreator.RegisterFont("Test Only Zhe", TestFontFile.WithCharacters(Liberation, "Ж"));

        Service.UseFallbackFonts("Test Only A", "Test Only Zhe", Fallback);

        // WithCharacters gives Ж the shape of another letter, so its pixels tell the two fonts apart.
        byte[] fromZhe = Describe(Create("Test Only Zhe", 24, "1046"), 'Ж').Pixels;
        fromZhe.ShouldNotBe(Describe(Create(Fallback, 24, "1046"), 'Ж').Pixels);
        Font font = FontOf(CreateText("AЖД"));
        Describe(font, 'Ж').Pixels.ShouldBe(fromZhe);
        font.HasCharacter('Д').ShouldBeTrue("because the last font has it");
    }

    // ---- Texts that already exist ----

    [Fact]
    public void TextThatFailed_ShowsTheLetterAndLaysOutAgain_AfterTheCall()
    {
        TextRuntime text = CreateText("AЖЖЖ");
        FontOf(text).HasCharacter('Ж').ShouldBeFalse();
        float widthBefore = text.GetAbsoluteWidth();

        Service.UseFallbackFonts(Fallback);

        FontOf(text).HasCharacter('Ж').ShouldBeTrue();
        text.GetAbsoluteWidth().ShouldNotBe(widthBefore, "because the letter is not as wide as the '?'");
        text.GetAbsoluteWidth().ShouldBe(CreateText("AЖЖЖ").GetAbsoluteWidth());
    }

    [Theory]
    [InlineData("AЖЖ")]
    [InlineData("AШШ")]
    public void CloneOfATextThatFailed_ShowsItsLetter_AfterTheCall(string cloneContent)
    {
        TextRuntime clone = (TextRuntime)CreateText("AЖЖ").Clone();
        clone.Text = cloneContent;

        Service.UseFallbackFonts(Fallback);

        FontOf(clone).HasCharacter(cloneContent[1]).ShouldBeTrue();
        clone.GetAbsoluteWidth().ShouldBe(CreateText(cloneContent).GetAbsoluteWidth());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SuspendedText_GetsItsLettersOnResume(bool afterTheCall)
    {
        KernSmithRaylibFontCreator.RegisterFont("Test Run", File.ReadAllBytes(Orbitron));
        if (afterTheCall)
        {
            Service.UseFallbackFonts(Fallback);
        }
        TextRuntime text = CreateText("A");

        text.SuspendLayout();
        text.Text = "Ж[Font=Test Run]Ш[/Font]";
        text.ResumeLayout();
        if (!afterTheCall)
        {
            Service.UseFallbackFonts(Fallback);
        }

        FontOf(text).HasCharacter('Ж').ShouldBeTrue();
        RunFontOf(text).HasCharacter('Ш').ShouldBeTrue();
    }

    // ---- Every way a letter is added ----

    [Fact]
    public void RangesAndPublicTryAddGlyphs_UseTheFallback()
    {
        Service.UseFallbackFonts(Fallback);
        BmfcSave save = Save(Orbitron, 24, "32-126,1046");

        Font font = Creator.TryCreateFont(save)!.Value;
        IReadOnlyList<int>? failed = Creator.TryAddGlyphs(ref font, save, "Д" + InNeitherFont);

        failed.ShouldBe(new[] { 0x12000 });
        font.HasCharacter('Ж').ShouldBeTrue();
        font.HasCharacter('Д').ShouldBeTrue();
        Creator.ContainsGlyph(font, 'Ш').ShouldBe(true);
        Creator.ContainsGlyph(font, 0x12000).ShouldBe(false);
    }

    [Fact]
    public void FontGrownBeforeTheCall_StillGetsFallbackAndOwnLetters()
    {
        BmfcSave save = Save(Orbitron, 24, "65");
        Font font = Creator.TryCreateFont(save)!.Value;
        Creator.TryAddGlyphs(ref font, save, "B").ShouldBeEmpty();
        GlyphLook before = Describe(font, 'B');

        Service.UseFallbackFonts(Fallback);
        Creator.TryAddGlyphs(ref font, save, "CЖ").ShouldBeEmpty();

        ShouldMatch(Describe(font, 'B'), before);
        "ABCЖ".ShouldAllBe(letter => font.HasCharacter(letter));
    }

    [Fact]
    public void LetterNoFontHas_IsReportedOnce_NamingTheMainFont()
    {
        Service.UseFallbackFonts(Fallback);

        TextRuntime text = CreateText("AЖ" + InNeitherFont);
        text.Text += "!";
        text.Width = 200;
        text.Width = 100;

        string error = _errors.ShouldHaveSingleItem();
        error.ShouldContain("Orbitron");
        error.ShouldNotContain("Ж");
        error.ShouldNotContain(Fallback);
    }

    [Fact]
    public void LetterNoFontHas_IsTriedOnce_InATextAndInARun()
    {
        KernSmithRaylibFontCreator.RegisterFont("Test Run", File.ReadAllBytes(Orbitron));
        CountingCreator creator = new CountingCreator(Creator);
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime text = CreateText("AЖ[Font=Test Run]BЖ[/Font]");
        int calls = creator.AddCalls;
        calls.ShouldBe(2);

        text.Width = 200;
        text.Width = 100;

        creator.AddCalls.ShouldBe(calls);
    }

    [Fact]
    public void ControlCharacters_AreNeitherGrownNorReported()
    {
        CountingCreator creator = new CountingCreator(Creator);
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;

        CreateText("A\r\nB\u0001[FontSize=30]C\r\nD[/FontSize]");

        creator.AddCalls.ShouldBe(0);
        _errors.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BbCodeFontRun_UsesTheFallbackForItsOwnFont(bool afterTheText)
    {
        KernSmithRaylibFontCreator.RegisterFont("Test Run", File.ReadAllBytes(Orbitron));
        if (!afterTheText)
        {
            Service.UseFallbackFonts(Fallback);
        }
        TextRuntime text = new TextRuntime { Font = Fallback, FontSize = 24, Text = "A[Font=Test Run]BЖ[/Font]C" };
        if (afterTheText)
        {
            Service.UseFallbackFonts(Fallback);
        }

        RunFontOf(text).HasCharacter('Ж').ShouldBeTrue();
    }

    // ---- The default controls ----

    [Theory]
    [InlineData("Label")]
    [InlineData("Button")]
    [InlineData("TextBox")]
    public void DefaultControl_DrawsLettersItsFontLacks_AndKeepsTheOthers(string control)
    {
        KernSmithRaylibFontCreator.RegisterFont("Test Japanese", TestFontFile.WithCharacters(Liberation, "最"));
        Service.UseFallbackFonts("Test Japanese");
        (TextRuntime text, Action<string> setText) = CreateControl(control);
        setText("A");
        Font before = FontOf(text);
        before.HasCharacter('最').ShouldBeFalse();

        setText("A最Łg");

        Font font = FontOf(text);
        Describe(font, '最').Pixels.ShouldContain(value => value > 0);
        font.HasCharacter('Ł').ShouldBeTrue();
        foreach (char letter in "Ag")
        {
            ShouldMatch(Describe(font, letter), Describe(before, letter));
        }
        _errors.ShouldBeEmpty();
    }

    // ---- How the letter is drawn ----

    [Theory]
    [InlineData("plain", 24f)]
    [InlineData("plain", 21.5f)]
    [InlineData("outline", 24f)]
    [InlineData("shadow", 24f)]
    [InlineData("bold", 24f)]
    [InlineData("italic", 24f)]
    public void Letter_LooksAsInItsOwnFont_AndTheMainFontKeepsItsLook(string style, float size)
    {
        Font main = Create(Orbitron, size, "32-126", style);
        Font own = Create(Fallback, size, "1046", style);
        Service.UseFallbackFonts(Fallback);

        Font atCreation = Create(Orbitron, size, "32-126,1046", style);
        BmfcSave save = Save(Orbitron, size, "32-126", style);
        Font grown = Creator.TryCreateFont(save)!.Value;
        Creator.TryAddGlyphs(ref grown, save, "Ж").ShouldBeEmpty();

        foreach (Font font in new[] { atCreation, grown })
        {
            Metrics(font).ShouldBe(Metrics(main));
            ShouldMatch(Describe(font, 'Ж'), Describe(own, 'Ж'));
            Describe(font, 'Ж').Pixels.ShouldContain(value => value > 0);
            foreach (char letter in "Ag?")
            {
                ShouldMatch(Describe(font, letter), Describe(main, letter));
            }
            RaylibFontOutlineRegistry.IsOutlineMask(font.Texture.Id).ShouldBe(style == "outline");
            RaylibFontShadowRegistry.TryGet(font.Texture.Id, out Font shadow).ShouldBe(style == "shadow");
            if (style == "shadow")
            {
                RaylibFontShadowRegistry.TryGet(own.Texture.Id, out Font ownShadow).ShouldBeTrue();
                RaylibFontShadowRegistry.TryGet(main.Texture.Id, out Font mainShadow).ShouldBeTrue();
                ShouldMatch(Describe(shadow, 'Ж', Metrics(font).BaselineY), Describe(ownShadow, 'Ж', Metrics(own).BaselineY));
                ShouldMatch(Describe(shadow, 'A', Metrics(font).BaselineY), Describe(mainShadow, 'A', Metrics(main).BaselineY));
            }
        }
    }

    [Fact]
    public void RangesWithNoLetterOfTheMainFont_KeepItsLineHeight()
    {
        Service.UseFallbackFonts(Fallback);

        Font font = Create(Orbitron, 24, "1046");

        font.HasCharacter('Ж').ShouldBeTrue();
        Metrics(font).ShouldBe(Metrics(Create(Orbitron, 24, "65")));
    }

    [Fact]
    public void TextWithAFallbackLetter_DrawsItAsItsOwnFontDoes()
    {
        Service.UseFallbackFonts(Fallback);
        TextRuntime text = CreateText("AЖA");
        TextRuntime own = new TextRuntime { Font = Fallback, FontSize = 24, Text = "Ж" };
        TextRuntime latin = CreateText("A");
        int advance = Describe(FontOf(text), 'A').Advance;
        int letterAdvance = Describe(FontOf(text), 'Ж').Advance;
        int baselineShift = Metrics(FontOf(text)).BaselineY - Metrics(FontOf(own)).BaselineY;

        byte[,] drawn = Draw(text);
        byte[,] drawnOwn = Draw(own);
        byte[,] drawnLatin = Draw(latin);

        Columns(drawn, advance, letterAdvance).ShouldContain(value => value > 0);
        Columns(drawn, advance, letterAdvance, baselineShift).ShouldBe(Columns(drawnOwn, 0, letterAdvance));
        Columns(drawn, 0, advance).ShouldBe(Columns(drawnLatin, 0, advance));
        Columns(drawn, advance + letterAdvance, advance).ShouldBe(Columns(drawnLatin, 0, advance));
    }

    [Fact]
    public void AtlasWithSeveralPages_KeepsEveryLetter()
    {
        Service.UseFallbackFonts(Fallback);
        BmfcSave save = Save(Orbitron, 48, "65-70");
        Font font = Creator.TryCreateFont(save)!.Value;
        save.OutputWidth = 256;
        save.OutputHeight = 256;
        Dictionary<char, GlyphLook> before = "ABCDEF".ToDictionary(letter => letter, letter => Describe(font, letter));
        string cyrillic = new string(Enumerable.Range('А', 64).Select(id => (char)id).ToArray());

        Creator.TryAddGlyphs(ref font, save, cyrillic).ShouldBeEmpty();

        font.Texture.Height.ShouldBeGreaterThan(256, "because the letters need more than one page");
        Font own = Create(Fallback, 48, "1040-1103");
        foreach (char letter in cyrillic)
        {
            ShouldMatch(Describe(font, letter), Describe(own, letter));
        }
        foreach ((char letter, GlyphLook look) in before)
        {
            ShouldMatch(Describe(font, letter), look);
        }
    }

    [Fact]
    public void CopyOfTheFontFromBeforeTheLetter_StillDraws()
    {
        TextRuntime old = CreateText("AB");
        byte[,] before = Draw(old);
        Service.UseFallbackFonts(Fallback);

        CreateText("AЖ");
        FontOf(old).HasCharacter('Ж').ShouldBeFalse("because this text still has the older copy");

        Columns(Draw(old), 0, 200).ShouldBe(Columns(before, 0, 200));
    }

    [Fact]
    public void FontThatNeedsNoFallback_IsTheSameAsWithoutAList()
    {
        Font without = Create(Orbitron, 24, "65-90,97-122");
        Service.UseFallbackFonts(Fallback);
        Font with = Create(Orbitron, 24, "65-90,97-122");

        (with.Texture.Width, with.Texture.Height, with.GlyphCount).ShouldBe((without.Texture.Width, without.Texture.Height, without.GlyphCount));
        foreach (char letter in "AZag")
        {
            with.TryGetGlyphRectangle(letter).ShouldBe(without.TryGetGlyphRectangle(letter));
            ShouldMatch(Describe(with, letter), Describe(without, letter));
        }
    }

    private static TextRuntime CreateText(string content, int fontSize = 24) =>
        new TextRuntime { Font = Orbitron, FontSize = fontSize, Text = content };

    private static (TextRuntime Text, Action<string> SetText) CreateControl(string control)
    {
        switch (control)
        {
            case "Label":
                Gum.Forms.Controls.Label label = new Gum.Forms.Controls.Label();
                return (InnerText(label), value => label.Text = value);
            case "Button":
                Gum.Forms.Controls.Button button = new Gum.Forms.Controls.Button();
                return (InnerText(button), value => button.Text = value);
            default:
                Gum.Forms.Controls.TextBox textBox = new Gum.Forms.Controls.TextBox();
                return (InnerText(textBox), value => textBox.Text = value);
        }

        static TextRuntime InnerText(Gum.Forms.Controls.FrameworkElement element) =>
            element.Visual as TextRuntime ?? (TextRuntime)element.Visual.GetGraphicalUiElementByName("TextInstance")!;
    }

    private static Font FontOf(TextRuntime text) => ((Text)text.RenderableComponent).Font;

    // The font of the run whose font is not the text's own.
    private static Font RunFontOf(TextRuntime text) => ((Text)text.RenderableComponent).InlineVariables
        .Select(run => run.Value).OfType<Font>().First(font => font.Texture.Id != FontOf(text).Texture.Id);

    private static Font Create(string font, float size, string ranges, string style = "plain") =>
        Creator.TryCreateFont(Save(font, size, ranges, style))!.Value;

    private static BmfcSave Save(string font, float size, string ranges, string style = "plain") => new BmfcSave
    {
        FontName = font,
        FontFile = BmfcSave.ResolveTtfSourcePath(false, null, font),
        FontSize = size,
        Ranges = ranges,
        OutlineThickness = style == "outline" ? 2 : 0,
        HasDropshadow = style == "shadow",
        DropshadowBlur = style == "shadow" ? 2 : 0,
        IsBold = style == "bold",
        IsItalic = style == "italic",
    };

    private static (int LineHeight, int BaselineY) Metrics(Font font)
    {
        RaylibFontMetricsRegistry.TryGet(font, out RaylibFontMetricsRegistry.FontLineMetrics metrics).ShouldBeTrue();
        return (metrics.LineHeight, metrics.BaselineY);
    }

    private sealed record GlyphLook(int Width, int Height, int OffsetX, int TopFromBaseline, int Advance, byte[] Pixels);

    private static void ShouldMatch(GlyphLook actual, GlyphLook expected)
    {
        (actual with { Pixels = expected.Pixels }).ShouldBe(expected);
        actual.Pixels.ShouldBe(expected.Pixels);
    }

    private static GlyphLook Describe(Font font, char letter) => Describe(font, letter, Metrics(font).BaselineY);

    private static unsafe GlyphLook Describe(Font font, char letter, int baselineY)
    {
        int index = Enumerable.Range(0, font.GlyphCount).First(i => font.Glyphs[i].Value == letter);
        GlyphInfo glyph = font.Glyphs[index];
        Rectangle area = font.Recs[index];
        Image image = Raylib.LoadImageFromTexture(font.Texture);
        List<byte> pixels = new List<byte>();
        for (int y = (int)area.Y; y < area.Y + area.Height; y++)
        {
            for (int x = (int)area.X; x < area.X + area.Width; x++)
            {
                Color color = Raylib.GetImageColor(image, x, y);
                pixels.AddRange(new[] { color.R, color.G, color.B, color.A });
            }
        }
        Raylib.UnloadImage(image);
        return new GlyphLook((int)area.Width, (int)area.Height, glyph.OffsetX, glyph.OffsetY - baselineY, glyph.AdvanceX, pixels.ToArray());
    }

    // The alpha of each pixel, by column and row.
    private static byte[,] Draw(TextRuntime text)
    {
        const int width = 200;
        const int height = 60;
        ContainerRuntime container = new ContainerRuntime { Width = width, Height = height, IsRenderTarget = true };
        container.Children.Add(text);
        Service.Root.Children!.Add(container);
        Service.Root.UpdateLayout();
        Raylib.BeginDrawing();
        Service.Draw();
        Raylib.EndDrawing();
        Image image = Raylib.LoadImageFromTexture(Renderer.Self.TryGetBakedRenderTargetFor(container)!.Value.Texture);
        byte[,] pixels = new byte[width, height];
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                pixels[x, y] = Raylib.GetImageColor(image, x, height - 1 - y).A;
            }
        }
        Raylib.UnloadImage(image);
        Service.Root.Children.Remove(container);
        container.Children.Remove(text);
        return pixels;
    }

    // The columns of a Draw result from left on, read rowShift rows lower.
    private static byte[] Columns(byte[,] pixels, int left, int width, int rowShift = 0) =>
        Enumerable.Range(left, width).SelectMany(x => Enumerable.Range(0, 50).Select(y => y + rowShift)
            .Select(y => y < 0 ? (byte)0 : pixels[x, y])).ToArray();

    private sealed class OtherCreator : IRaylibFontCreator
    {
        public Font? TryCreateFont(BmfcSave bmfcSave) => null;
    }

    private sealed class CountingCreator : IRaylibFontCreator, IGrowableRaylibFontCreator
    {
        private readonly KernSmithRaylibFontCreator _inner;

        public CountingCreator(KernSmithRaylibFontCreator inner) => _inner = inner;

        public int AddCalls { get; private set; }

        public Font? TryCreateFont(BmfcSave bmfcSave) => _inner.TryCreateFont(bmfcSave);

        public IReadOnlyList<int>? TryAddGlyphs(ref Font font, BmfcSave bmfcSave, string characters)
        {
            AddCalls++;
            return _inner.TryAddGlyphs(ref font, bmfcSave, characters);
        }
    }
}
