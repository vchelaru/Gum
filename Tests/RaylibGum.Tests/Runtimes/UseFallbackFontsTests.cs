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
using MonoGameGum.TestsCommon;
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
    private readonly bool? _savedOversampling;
    private readonly Func<DateTime> _savedClock;
    private readonly List<string> _errors;
    private DateTime _now;

    public UseFallbackFontsTests()
    {
        _savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        _savedGrowth = TextRuntime.UseAutomaticFontGrowth;
        _savedOversampling = TextRuntime.UseFontOversamplingFromCode;
        _savedClock = TextRuntime.OversamplingClock;
        _errors = new List<string>();
        _now = DateTime.UtcNow;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
        TextRuntime.UseAutomaticFontGrowth = true;
        KernSmithRaylibFontCreator.RegisterFont(Fallback, Liberation);
        CustomSetPropertyOnRenderable.PropertyAssignmentError += _errors.Add;
    }

    public override void Dispose()
    {
        CustomSetPropertyOnRenderable.PropertyAssignmentError -= _errors.Add;
        KernSmithRaylibFontCreator.ClearRegisteredFonts();
        KernSmithRaylibFontCreator.GetMaxTextureSize = GraphicsContextGuard.GetMaxTextureSize;
        TextRuntime.MaxInMemoryFontAtlasSize = 4096;
        Renderer.Self.Camera.Zoom = 1;
        TextRuntime.OversamplingClock = _savedClock;
        TextRuntime.UseFontOversamplingFromCode = _savedOversampling;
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
    public void LetterNoFontHas_OutsideTheRunOfATaggedText_IsReportedOnce()
    {
        KernSmithRaylibFontCreator.RegisterFont("Test Run", File.ReadAllBytes(Orbitron));

        _ = new TextRuntime { Font = Fallback, FontSize = 24, Text = $"A[Font=Test Run]B[/Font]€{InNeitherFont}" };

        _errors.ShouldHaveSingleItem().ShouldContain(InNeitherFont);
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

    [Fact]
    public void CheckForLettersARunLacks_AllocatesNothing_WhenNoneIsMissing()
    {
        TextRuntime text = CreateText("ab[FontSize=20]cd[/FontSize]ef");
        RunFontOf(text).BaseSize.ShouldBe(20);
        Text renderable = (Text)text.RenderableComponent;

        // Runs on every wrap. A whole wrap is not measured, because raylib's own measuring allocates.
        AllocationResult result = AllocationMeasurer.Measure(
            renderable.OnGlyphGrowthCheck!, warmupIterations: 50, measuredIterations: 200);

        result.TotalBytes.ShouldBe(0, $"allocated {result.BytesPerIteration} bytes/iteration");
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

    [Fact]
    public void TextOfAnEarlierTest_IsNotReportedInTheNext()
    {
        UseFallbackFontsTests earlier = new UseFallbackFontsTests();
        // Kept alive here, as one the garbage collector has not collected yet is. No other test uses this size, because
        // a missing letter is reported once per font and size.
        TextRuntime old = new TextRuntime { Font = Fallback, FontSize = 37, Text = "A" + InNeitherFont };
        earlier.Dispose();

        using UseFallbackFontsTests next = new UseFallbackFontsTests();
        next.DefaultControl_DrawsLettersItsFontLacks_AndKeepsTheOthers("Label");

        GC.KeepAlive(old);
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

    // ---- Growth of every kind of font ----

    [Theory]
    [InlineData("system", false)]
    [InlineData("shadow", false)]
    [InlineData("pages", false)]
    [InlineData("system", true)]
    [InlineData("shadow", true)]
    [InlineData("pages", true)]
    public void TryAddGlyphs_Grows(string kind, bool withFallbacks)
    {
        if (withFallbacks)
        {
            KernSmithRaylibFontCreator.RegisterFont("Test Japanese", TestFontFile.WithCharacters(Liberation, "最"));
            Service.UseFallbackFonts("Test Japanese");
        }
        TextRuntime.MaxInMemoryFontAtlasSize = kind == "pages" ? 256 : 4096;
        BmfcSave save = Save(kind == "system" ? Fallback : Orbitron, 48, "65-90,97-122", kind == "shadow" ? "shadow" : "plain");
        Font created = Creator.TryCreateFont(save)!.Value;
        (created.Texture.Height > 256 && created.Texture.Width == 256).ShouldBe(kind == "pages");
        (int, int) metrics = Metrics(created);
        string letters = "ABCXYZabcxyz";
        List<GlyphLook> before = letters.Select(letter => Describe(created, letter)).ToList();
        List<GlyphLook> shadowBefore = DescribeShadow(created, letters);

        Font font = created;
        string added = withFallbacks ? "€最" : "€";
        Creator.TryAddGlyphs(ref font, save, added).ShouldBeEmpty();

        Metrics(font).ShouldBe(metrics);
        added.ShouldAllBe(letter => Describe(font, letter).Pixels.Any(value => value > 0));
        for (int i = 0; i < letters.Length; i++)
        {
            ShouldMatch(Describe(font, letters[i]), before[i]);
        }
        List<GlyphLook> shadowAfter = DescribeShadow(font, letters);
        shadowAfter.Count.ShouldBe(kind == "shadow" ? letters.Length : 0);
        for (int i = 0; i < shadowAfter.Count; i++)
        {
            ShouldMatch(shadowAfter[i], shadowBefore[i]);
        }
        DescribeShadow(font, added).ShouldAllBe(look => look.Pixels.Any(value => value > 0));
    }

    [Fact]
    public void BbCodeFontRun_GrowsWithoutFallbacks()
    {
        KernSmithRaylibFontCreator.RegisterFont("Test Run", File.ReadAllBytes(Orbitron));

        TextRuntime text = new TextRuntime { Font = Fallback, FontSize = 24, Text = "A[Font=Test Run]B€[/Font]C" };

        RunFontOf(text).HasCharacter('€').ShouldBeTrue();
        _errors.ShouldBeEmpty();
    }

    // ---- What growth replaces is freed ----

    [Theory]
    [InlineData("system")]
    [InlineData("shadow")]
    [InlineData("fallback")]
    public void OversampledTextWithAGrownLetter_KeepsNoTextureOfAnEarlierZoom(string kind)
    {
        if (kind == "fallback")
        {
            Service.UseFallbackFonts(Fallback);
        }
        TextRuntime.UseFontOversampling = true;
        TextRuntime text = new TextRuntime { Font = kind == "system" ? Fallback : Orbitron, FontSize = 24, HasDropshadow = kind == "shadow" };
        text.Text = kind == "fallback" ? "AЖ" : "A€";
        Service.Root.Children!.Add(text);
        char letter = text.Text[1];
        int before = CountTextures();

        foreach (float zoom in new[] { 1.5f, 2f, 2.5f, 3f })
        {
            text.RegenerateOversampledFont(zoom).ShouldBeTrue();

            FontOf(text).HasCharacter(letter).ShouldBeTrue();
            CountTextures().ShouldBe(before + (kind == "shadow" ? 2 : 1), $"at zoom {zoom}");
        }
    }

    [Theory]
    [InlineData("system")]
    [InlineData("shadow")]
    [InlineData("file")]
    [InlineData("fallback")]
    public void FontCache_FreesEveryTextureOfAGrownFont(string kind)
    {
        ClearCache();
        int before = CountTextures();
        if (kind == "fallback")
        {
            Service.UseFallbackFonts(Fallback);
        }
        TextRuntime text = new TextRuntime { Font = kind == "system" ? Fallback : Orbitron, FontSize = 40, HasDropshadow = kind == "shadow" };
        text.Text = "A€" + (kind == "fallback" ? new string(Enumerable.Range('А', 64).Select(id => (char)id).ToArray()) : "ŒœŠšŽž–—‘’“”");
        FontOf(text).HasCharacter('€').ShouldBeTrue();
        CountTextures().ShouldBeGreaterThan(before);

        ClearCache();

        CountTextures().ShouldBe(before);
    }

    [Fact]
    public void ManagedFont_FreesTheShadowOfEveryGeneration()
    {
        BmfcSave save = Save(Fallback, 24, "65", "shadow");
        int before = CountTextures();
        Font created = Creator.TryCreateFont(save)!.Value;
        Font font = created;
        uint firstGrown = 0;
        // Letters go into the texture in place until it is full, and then a larger one replaces it.
        foreach (char letter in Enumerable.Range('А', 64).Select(id => (char)id))
        {
            Creator.TryAddGlyphs(ref font, save, letter.ToString()).ShouldBeEmpty();
            firstGrown = firstGrown == 0 ? font.Texture.Id : firstGrown;
        }
        font.Texture.Id.ShouldNotBe(firstGrown);

        new ManagedFont(created).Dispose();

        CountTextures().ShouldBe(before);
        RaylibFontShadowRegistry.TryGet(font.Texture.Id, out _).ShouldBeFalse();
        RaylibFontShadowRegistry.TryGet(firstGrown, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LetterGrownWhileZoomed_TextIsOnItsNormalFontAfterTheZoom(bool isShared)
    {
        TextRuntime.UseFontOversampling = true;
        TextRuntime text = CreateRootText();
        TextRuntime other = CreateRootText();
        other.Visible = isShared;
        DrawAtZoom(2);
        FontOf(text).BaseSize.ShouldBe(48);
        uint zoomedTexture = FontOf(text).Texture.Id;

        text.Text = "AŁ";
        FontOf(text).Texture.Id.ShouldNotBe(zoomedTexture);
        FontOf(text).BaseSize.ShouldBe(48);
        if (isShared)
        {
            // Joins the font after it moved, while other still has the copy from before.
            CreateRootText().Text = "AŁ";
            DrawAtZoom(2);
            FontOf(other).Texture.Id.ShouldBe(zoomedTexture);
        }
        DrawAtZoom(1);

        foreach (TextRuntime shown in new[] { text, other })
        {
            FontOf(shown).BaseSize.ShouldBe(24);
            IsTexture(FontOf(shown).Texture.Id).ShouldBeTrue();
        }
        FontOf(text).HasCharacter('Ł').ShouldBeTrue();
    }

    [Fact]
    public void CloneOfATextWithALetterGrownWhileZoomed_OutlivesTheSource()
    {
        TextRuntime.UseFontOversampling = true;
        TextRuntime text = CreateRootText();
        DrawAtZoom(2);
        text.Text = "AŁ";

        TextRuntime clone = (TextRuntime)text.Clone();
        DrawAtZoom(1);

        FontOf(clone).BaseSize.ShouldBe(24);
        IsTexture(FontOf(clone).Texture.Id).ShouldBeTrue();
    }

    // ---- The largest texture ----

    // At 10 all the letters together are too large, at 60 each of them is.
    [Theory]
    [InlineData(10f)]
    [InlineData(60f)]
    public void ZoomTooLargeForTheGpu_LeavesSmallerZoomsWorking(float zoom)
    {
        KernSmithRaylibFontCreator.GetMaxTextureSize = () => 1024;
        TextRuntime.UseFontOversampling = true;
        TextRuntime text = CreateText("AB");

        text.RegenerateOversampledFont(zoom).ShouldBeFalse();
        text.RegenerateOversampledFont(zoom).ShouldBeFalse();

        _errors.ShouldHaveSingleItem().ShouldContain("than this GPU allows (1024)");
        text.RegenerateOversampledFont(2).ShouldBeTrue();
        FontOf(text).BaseSize.ShouldBe(48);
    }

    // At 128 the pages stack too tall for the GPU, at 32 a letter does not fit a page.
    [Theory]
    [InlineData(128)]
    [InlineData(32)]
    public void RangesTooLargeForTheSetting_LoadAndGrowWithinTheGpuLimit(int maxAtlasSize)
    {
        KernSmithRaylibFontCreator.GetMaxTextureSize = () => 512;
        TextRuntime.MaxInMemoryFontAtlasSize = maxAtlasSize;
        BmfcSave save = Save(Orbitron, 48, "32-126");

        Font font = Creator.TryCreateFont(save)!.Value;

        (font.Texture.Width <= 512 && font.Texture.Height <= 512).ShouldBeTrue();
        GlyphLook letter = Describe(font, 'A');
        letter.Pixels.ShouldContain(value => value > 0);
        save.OutputWidth.ShouldBe(maxAtlasSize);
        Creator.TryAddGlyphs(ref font, save, "€").ShouldBeEmpty();
        font.HasCharacter('€').ShouldBeTrue();
        ShouldMatch(Describe(font, 'A'), letter);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FullFont_ReportsTheLetters_AndKeepsDrawing(bool limitedByTheGpu)
    {
        if (limitedByTheGpu)
        {
            KernSmithRaylibFontCreator.GetMaxTextureSize = () => 512;
        }
        else
        {
            TextRuntime.MaxInMemoryFontAtlasSize = 512;
        }
        Service.UseFallbackFonts(Fallback);
        TextRuntime text = CreateText("AB", fontSize: 48);
        byte[,] before = Draw(text);
        Font font = FontOf(text);

        text.Text = "AB" + new string(Enumerable.Range('А', 256).Select(id => (char)id).ToArray());
        text.Text = "AB";

        FontOf(text).Texture.Width.ShouldBeLessThanOrEqualTo(512);
        FontOf(text).Texture.Height.ShouldBeLessThanOrEqualTo(512);
        _errors.ShouldHaveSingleItem().ShouldContain("Error growing font");
        Columns(Draw(text), 0, 200).ShouldBe(Columns(before, 0, 200));
        font.HasCharacter('A').ShouldBeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FallbackLettersOfTheRanges_StayWithinTheMaximum(bool limitedByTheGpu)
    {
        if (limitedByTheGpu)
        {
            KernSmithRaylibFontCreator.GetMaxTextureSize = () => 256;
        }
        else
        {
            TextRuntime.MaxInMemoryFontAtlasSize = 256;
        }
        Service.UseFallbackFonts(Fallback);

        Font font = Create(Orbitron, 48, "65-70,1040-1279");

        (font.Texture.Width <= 256 && font.Texture.Height <= 256).ShouldBeTrue();
        font.HasCharacter('A').ShouldBeTrue();
    }

    [Fact]
    public void RangesTooLargeForTheGpu_ThrowNamingTheFont()
    {
        KernSmithRaylibFontCreator.GetMaxTextureSize = () => 128;

        Should.Throw<InvalidOperationException>(() => Create(Orbitron, 48, "32-126")).Message.ShouldContain("Orbitron");
    }

    [Fact]
    public void GetMaxTextureSize_AsksTheGpu()
    {
        GraphicsContextGuard.GetMaxTextureSize().ShouldNotBeNull().ShouldBeGreaterThanOrEqualTo(2048);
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

    // A system font, which moves to a new texture on its first growth.
    private static TextRuntime CreateRootText()
    {
        TextRuntime text = new TextRuntime { Font = Fallback, FontSize = 24, Text = "A" };
        Service.Root.Children!.Add(text);
        return text;
    }

    // Draws again after the delay for which a zoom has to hold still.
    private void DrawAtZoom(float zoom)
    {
        Renderer.Self.Camera.Zoom = zoom;
        TextRuntime.OversamplingClock = () => _now;
        for (int i = 0; i < 2; i++)
        {
            Raylib.BeginDrawing();
            Service.Draw();
            Raylib.EndDrawing();
            _now += TimeSpan.FromSeconds(0.5);
        }
    }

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

    private static List<GlyphLook> DescribeShadow(Font font, string letters) =>
        RaylibFontShadowRegistry.TryGet(font.Texture.Id, out Font shadow)
            ? letters.Select(letter => Describe(shadow, letter)).ToList()
            : new List<GlyphLook>();

    private static void ClearCache()
    {
        LoaderManager.Self.CacheTextures = false;
        LoaderManager.Self.CacheTextures = true;
    }

    // How many textures OpenGL has, which raylib does not count.
    private static int CountTextures() => Enumerable.Range(1, 2000).Count(id => IsTexture((uint)id));

    private static unsafe bool IsTexture(uint id)
    {
        fixed (byte* name = "glIsTexture\0"u8)
        {
            delegate* unmanaged<uint, byte> isTexture = (delegate* unmanaged<uint, byte>)Rlgl.GetProcAddress((sbyte*)name);
            return isTexture(id) != 0;
        }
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
