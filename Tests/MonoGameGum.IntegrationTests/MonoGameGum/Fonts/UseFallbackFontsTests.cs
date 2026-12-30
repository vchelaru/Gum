using Gum;
using Gum.GueDeriving;
using Gum.Wireframe;
using KernSmith;
using KernSmith.Gum;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Fonts;

/// <summary>
/// <c>GumUI.UseFallbackFonts</c> (#10037): a letter the text's font lacks is drawn from the first font of the list that
/// has it. The main font is Orbitron, which has no Cyrillic, and the fallback is the bundled Liberation Sans, which does.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class UseFallbackFontsTests : BaseTestClass
{
    private const string Fallback = "Test Fallback";
    private const string InNeitherFont = "\U00012000";
    private static readonly string Orbitron = Path.Combine(AppContext.BaseDirectory, "Content", "Fonts", "Orbitron-Black.ttf");
    private static readonly byte[] Liberation = File.ReadAllBytes(Path.Combine(
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..")),
        "Integrations", "KernSmith", "KernSmith.GumCommon", "Fonts", "LiberationSans-Regular.ttf"));

    private readonly MinimalGame _game;
    private readonly IInMemoryFontCreator? _savedCreator;
    private readonly bool _savedGrowth;
    private readonly bool? _savedOversampling;
    private readonly List<string> _errors;

    public UseFallbackFontsTests()
    {
        _savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        _savedGrowth = TextRuntime.UseAutomaticFontGrowth;
        _savedOversampling = TextRuntime.UseFontOversamplingFromCode;
        _errors = new List<string>();
        _game = new MinimalGame();
        _game.RunOneFrame();
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(_game.GraphicsDevice);
        TextRuntime.UseAutomaticFontGrowth = true;
        KernSmithFontCreator.RegisterFont(Fallback, Liberation);
        CustomSetPropertyOnRenderable.PropertyAssignmentError += _errors.Add;
    }

    public override void Dispose()
    {
        CustomSetPropertyOnRenderable.PropertyAssignmentError -= _errors.Add;
        KernSmithFontCreator.ClearRegisteredFonts();
        TextRuntime.UseFontOversamplingFromCode = _savedOversampling;
        TextRuntime.UseAutomaticFontGrowth = _savedGrowth;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _savedCreator;
        Renderer.UsePremultipliedAlpha = false;
        _game.Dispose();
        base.Dispose();
    }

    private static Gum.GumService Service => Gum.GumService.Default;

    private static KernSmithFontCreator Creator => (KernSmithFontCreator)CustomSetPropertyOnRenderable.InMemoryFontCreator!;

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
    public void Call_UnknownFamily_ThrowsWhatFontReports_AndKeepsTheOldList()
    {
        Service.UseFallbackFonts(Fallback);

        FontParsingException exception = Should.Throw<FontParsingException>(() => Service.UseFallbackFonts(Fallback, "No Such Family 10037"));

        _ = new TextRuntime { Font = "No Such Family 10037", FontSize = 23, Text = "A" };
        _errors.ShouldContain(error => error.Contains(exception.Message));
        FontOf(CreateText("AЖ")).HasCharacter('Ж').ShouldBeTrue();
    }

    [Fact]
    public void SecondCall_ReplacesTheList()
    {
        Service.UseFallbackFonts(Fallback);
        Service.UseFallbackFonts();

        CreateText("A").CanShowCharacter('Ж').ShouldBeFalse();
    }

    [Fact]
    public void UseKernSmith_Later_KeepsTheList()
    {
        KernSmithFontCreator before = Creator;
        Service.UseFallbackFonts(Fallback);

        Service.UseKernSmith(RasterizerBackend.StbTrueType);

        Creator.ShouldNotBeSameAs(before);
        FontOf(CreateText("AЖ", fontSize: 27)).HasCharacter('Ж').ShouldBeTrue();
        Service.UseKernSmith(new IncrementalAtlas(1024, 1024));
        FontOf(CreateText("AЖ", fontSize: 28)).HasCharacter('Ж').ShouldBeTrue();
    }

    [Fact]
    public void Letter_ComesFromTheFirstFontThatHasIt()
    {
        KernSmithFontCreator.RegisterFont("Test Only A", WithCharacters(Liberation, "A"));
        KernSmithFontCreator.RegisterFont("Test Only Zhe", WithCharacters(Liberation, "Ж"));

        Service.UseFallbackFonts("Test Only A", "Test Only Zhe", Fallback);

        // WithCharacters gives Ж the shape of another letter, so its pixels tell the two fonts apart.
        XnaColor[] fromZhe = GlyphPixels(Create("Test Only Zhe", 24, "1046"), 'Ж');
        fromZhe.ShouldNotBe(GlyphPixels(Create(Fallback, 24, "1046"), 'Ж'));
        BitmapFont font = FontOf(CreateText("AЖД"));
        GlyphPixels(font, 'Ж').ShouldBe(fromZhe);
        font.HasCharacter('Д').ShouldBeTrue("because the last font has it");
    }

    [Fact]
    public void FontFile_CanBeAFallback()
    {
        string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".ttf");
        File.WriteAllBytes(path, Liberation);
        try
        {
            Service.UseFallbackFonts(path);
            FontOf(CreateText("AЖ")).HasCharacter('Ж').ShouldBeTrue();
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---- Texts that already exist ----

    [Fact]
    public void TextThatFailed_ShowsTheLetterAndLaysOutAgain_AfterTheCall()
    {
        TextRuntime text = CreateText("AЖЖЖ");
        TextRuntime half = CreateText("AЖ" + InNeitherFont);
        FontOf(text).HasCharacter('Ж').ShouldBeFalse();
        float widthBefore = text.GetAbsoluteWidth();
        _errors.Clear();

        Service.UseFallbackFonts(Fallback);

        FontOf(text).HasCharacter('Ж').ShouldBeTrue();
        text.GetAbsoluteWidth().ShouldNotBe(widthBefore, "because the letter is not as wide as the '?'");
        text.GetAbsoluteWidth().ShouldBe(CreateText("AЖЖЖ").GetAbsoluteWidth());
        _errors.ShouldHaveSingleItem().ShouldNotContain("Ж");
        half.CanShowCharacter('Ж').ShouldBeTrue();
    }

    [Theory]
    [InlineData("AЖЖ")]
    [InlineData("AШШ")]
    public void CloneOfATextThatFailed_ShowsItsLetterAndLaysOutAgain_AfterTheCall(string cloneContent)
    {
        TextRuntime clone = (TextRuntime)CreateText("AЖЖ").Clone();
        clone.Text = cloneContent;
        float width = clone.GetAbsoluteWidth();

        Service.UseFallbackFonts(Fallback);

        FontOf(clone).HasCharacter(cloneContent[1]).ShouldBeTrue();
        clone.GetAbsoluteWidth().ShouldNotBe(width);
        clone.GetAbsoluteWidth().ShouldBe(CreateText(cloneContent).GetAbsoluteWidth());
    }

    [Fact]
    public void OnlyATextThatLacksALetter_IsKeptForTheCall()
    {
        TextRuntime.IsWaitingForRetry(CreateText("AB")).ShouldBeFalse();
        TextRuntime text = CreateText("AЖ");
        TextRuntime.IsWaitingForRetry(text).ShouldBeTrue();

        Service.UseFallbackFonts(Fallback);

        TextRuntime.IsWaitingForRetry(text).ShouldBeFalse();
    }

    [Fact]
    public void TextReportedWithGrowthOff_ShowsTheLetter_AfterTheCall()
    {
        TextRuntime.UseAutomaticFontGrowth = false;
        TextRuntime text = CreateText("AЖ", fontSize: 31);

        Service.UseFallbackFonts(Fallback);

        FontOf(text).HasCharacter('Ж').ShouldBeTrue();
    }

    [Theory]
    [InlineData("AЖ")]
    [InlineData("A[Font=Test Run]BЖ[/Font]C")]
    public void TextMadeWithGrowthOffAndNoReport_ShowsTheLetter_AfterTheCall(string content)
    {
        KernSmithFontCreator.RegisterFont("Test Run", File.ReadAllBytes(Orbitron));
        TextRuntime.UseAutomaticFontGrowth = false;
        MissingCharacterBehavior saved = TextRuntime.MissingCharacterBehavior;
        TextRuntime.MissingCharacterBehavior = MissingCharacterBehavior.ConsumeSilently;
        try
        {
            TextRuntime text = CreateText(content);
            BitmapFont font = content.Contains('[') ? (BitmapFont)RunOf(text).Value! : FontOf(text);
            font.HasCharacter('Ж').ShouldBeFalse();
            float width = text.GetAbsoluteWidth();

            Service.UseFallbackFonts(Fallback);

            font.HasCharacter('Ж').ShouldBeTrue();
            text.GetAbsoluteWidth().ShouldNotBe(width);
        }
        finally
        {
            TextRuntime.MissingCharacterBehavior = saved;
        }
    }

    [Fact]
    public void FontCreatedBeforeTheCall_DrawsLikeOneCreatedAfter()
    {
        TextRuntime before = CreateText("A");
        Service.UseFallbackFonts(Fallback);
        before.Text = "AЖ";
        XnaColor[] drawnBefore = Draw(before);

        Service.UseKernSmith(new IncrementalAtlas(1024, 1024));
        RenderingLibrary.Content.LoaderManager.Self.DisposeAndClear();
        XnaColor[] drawnAfter = Draw(CreateText("AЖ"));

        drawnBefore.ShouldBe(drawnAfter);
        FontOf(before).HasCharacter('Ж').ShouldBeTrue();
    }

    // ---- Every way a letter is added ----

    [Fact]
    public void RangesAndPublicTryAddGlyphs_UseTheFallback()
    {
        Service.UseFallbackFonts(Fallback);
        BmfcSave save = Save(Orbitron, 24, "32-126,1046");

        BitmapFont font = Creator.TryCreateFont(save)!;
        Creator.TryAddGlyphs(font, save, "Д").ShouldNotBeNull();

        font.HasCharacter('Ж').ShouldBeTrue();
        font.HasCharacter('Д').ShouldBeTrue();
        Creator.TryCreateFont(save)!.HasCharacter('Д').ShouldBeTrue("because making the font again keeps what was added");
    }

    [Fact]
    public void ContainsGlyphAndCanShowCharacters_AskTheFallback()
    {
        Service.UseFallbackFonts(Fallback);
        TextRuntime text = CreateText("A");

        Creator.ContainsGlyph(FontOf(text), 'Ж').ShouldBe(true);
        text.CanShowCharacters("AЖ").ShouldBeTrue();
        text.CanShowCharacters("AЖ" + InNeitherFont).ShouldBeFalse();
    }

    [Fact]
    public void RangesWithNoLetterOfTheMainFont_KeepItsLineHeight()
    {
        Service.UseFallbackFonts(Fallback);
        BitmapFont font = Create(Orbitron, 24, "1046");
        BitmapFont latin = Create(Orbitron, 24, "65");

        font.HasCharacter('Ж').ShouldBeTrue();
        font.LineHeightInPixels.ShouldBe(latin.LineHeightInPixels);
        font.BaselineY.ShouldBe(latin.BaselineY);
    }

    [Fact]
    public void LetterNoFontHas_IsReportedOnce_NamingTheMainFont()
    {
        Service.UseFallbackFonts(Fallback);

        TextRuntime text = CreateText("AЖ" + InNeitherFont);
        text.Text += "!";

        string error = _errors.ShouldHaveSingleItem();
        error.ShouldContain("Orbitron");
        error.ShouldNotContain("Ж");
        error.ShouldNotContain(Fallback);
    }

    [Fact]
    public void Ellipsis_WithAPeriodOnlyAFallbackHas_DrawsIt()
    {
        KernSmithFontCreator.RegisterFont("Test No Period", WithCharacters(Liberation, " ?ABCDEFGH"));
        TextRuntime text = new TextRuntime { Font = "Test No Period", FontSize = 24 };
        text.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        text.Width = 90;
        text.HeightUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        text.Height = 30;
        text.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;
        text.TextOverflowHorizontalMode = TextOverflowHorizontalMode.EllipsisLetter;
        text.Text = "ABCDEFGHABCDEFGH";
        FontOf(text).HasCharacter('.').ShouldBeFalse();

        Service.UseFallbackFonts(Fallback);

        text.WrappedText[0].ShouldEndWith("...");
        FontOf(text).HasCharacter('.').ShouldBeTrue();
    }

    [Fact]
    public void BbCodeFontRun_UsesTheFallbackForItsOwnFont()
    {
        KernSmithFontCreator.RegisterFont("Test Run", File.ReadAllBytes(Orbitron));
        Service.UseFallbackFonts(Fallback);
        TextRuntime text = new TextRuntime { Font = Fallback, FontSize = 24, Text = "A[Font=Test Run]BЖ[/Font]C" };

        InlineVariable run = RunOf(text);
        ((BitmapFont)run.Value!).HasCharacter('Ж').ShouldBeTrue();
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void BbCodeFontRun_ThatFailed_ShowsTheLetterAfterTheCall()
    {
        KernSmithFontCreator.RegisterFont("Test Run", File.ReadAllBytes(Orbitron));
        TextRuntime text = new TextRuntime { Font = Fallback, FontSize = 24, Text = "A[Font=Test Run]BЖ[/Font]C" };

        Service.UseFallbackFonts(Fallback);

        InlineVariable run = RunOf(text);
        ((BitmapFont)run.Value!).HasCharacter('Ж').ShouldBeTrue();
    }

    [Fact]
    public void BbCodeFontRun_WhoseFontCannotGrow_IsReportedOnce()
    {
        KernSmithFontCreator.RegisterFont("Test Run", File.ReadAllBytes(Orbitron));
        ThrowingCreator creator = new ThrowingCreator(Creator);
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;

        TextRuntime text = new TextRuntime { Font = Fallback, FontSize = 24, Text = "A" };
        creator.IsThrowing = true;
        text.Text = "A[Font=Test Run]BЖ[/Font]C";
        ((Text)text.RenderableComponent).UpdateWrappedText();
        ((Text)text.RenderableComponent).UpdateWrappedText();

        int runReports = _errors.Count(error => error.Contains("run font is full"));
        runReports.ShouldBe(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BbCodeFontRun_SetWhileSuspended_GetsItsLetterOnResume(bool afterTheCall)
    {
        KernSmithFontCreator.RegisterFont("Test Run", File.ReadAllBytes(Orbitron));
        if (afterTheCall)
        {
            Service.UseFallbackFonts(Fallback);
        }
        TextRuntime text = new TextRuntime { Font = Fallback, FontSize = 24, WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute, Width = 300, Text = "AЖ" };
        FontOf(text).HasCharacter('Ж').ShouldBeTrue("because then only the run's font lacks it");

        text.SuspendLayout();
        text.Text = "A[Font=Test Run]BЖ[/Font]C";
        text.ResumeLayout();
        if (!afterTheCall)
        {
            Service.UseFallbackFonts(Fallback);
        }

        ((BitmapFont)RunOf(text).Value!).HasCharacter('Ж').ShouldBeTrue();
    }

    [Fact]
    public void BbCodeFontRun_LetterNoFontHas_IsTriedAndReportedOnce()
    {
        KernSmithFontCreator.RegisterFont("Test Run", File.ReadAllBytes(Orbitron));
        ThrowingCreator creator = new ThrowingCreator(Creator);
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime text = new TextRuntime { Font = Fallback, FontSize = 24, Text = "A[Font=Test Run]BЖ[/Font]Ж" };

        int calls = creator.AddCalls;
        text.Width = 200;
        text.Width = 100;

        creator.AddCalls.ShouldBe(calls);
        _errors.ShouldHaveSingleItem().ShouldContain("Font 'Test Run' cannot render character(s) \"Ж\"");
        FontOf(text).HasCharacter('Ж').ShouldBeTrue();
    }

    [Fact]
    public void LetterNoFontHas_OutsideTheRunOfATaggedText_IsReportedOnce()
    {
        KernSmithFontCreator.RegisterFont("Test Run", File.ReadAllBytes(Orbitron));

        _ = new TextRuntime { Font = Fallback, FontSize = 24, Text = $"A[Font=Test Run]B[/Font]{InNeitherFont}" };

        _errors.ShouldHaveSingleItem().ShouldContain(InNeitherFont);
    }

    [Fact]
    public void BbCodeFontRun_WhileOversampled_HasTheLetterInItsLargerFont()
    {
        KernSmithFontCreator.RegisterFont("Test Run", File.ReadAllBytes(Orbitron));
        Service.UseFallbackFonts(Fallback);
        TextRuntime.UseFontOversampling = true;
        TextRuntime text = new TextRuntime { Font = Fallback, FontSize = 24, Text = "A[Font=Test Run]B[/Font]C" };
        Service.Root.Children.Add(text);
        text.RegenerateOversampledFont(2).ShouldBeTrue();

        text.Text = "A[Font=Test Run]BЖ[/Font]C";
        text.RegenerateOversampledFont(2).ShouldBeTrue();

        InlineVariable run = RunOf(text);
        ((BitmapFont)run.Value!).HasCharacter('Ж').ShouldBeTrue();
        BitmapFont larger = run.OversampledFont.ShouldBeOfType<BitmapFont>();
        larger.HasCharacter('Ж').ShouldBeTrue();
        Height(larger, 'Ж').ShouldBeGreaterThan(Height((BitmapFont)run.Value!, 'Ж') * 3 / 2);
    }

    // ---- The default font, which is embedded in Gum and has no KernSmith session ----

    [Theory]
    [InlineData("Label", '最')]
    [InlineData("Label", 'Ł')]
    [InlineData("Button", '最')]
    [InlineData("Button", 'Ł')]
    [InlineData("TextBox", '最')]
    [InlineData("TextBox", 'Ł')]
    public void DefaultControl_DrawsLettersItsFontLacks_AndKeepsTheOthers(string control, char letter)
    {
        UseJapaneseFallback();
        (TextRuntime text, Action<string> setText) = CreateControl(control);
        setText("A");
        BitmapFont font = FontOf(text);
        font.EmbeddedSource.ShouldNotBeNull();
        font.HasCharacter(letter).ShouldBeFalse();
        Dictionary<char, (int Advance, int Offset, int Top, XnaColor[] Pixels)> before = Describe(font);
        (int lineHeight, int baseline) = (font.LineHeightInPixels, font.BaselineY);
        BitmapFont own = Create(letter == '最' ? "Test Japanese" : "Liberation Sans", 18, ((int)letter).ToString(),
            font.EmbeddedSource.IsBold ? "bold" : "plain");

        setText($"A{letter}g");

        FontOf(text).ShouldBeSameAs(font);
        GlyphPixels(font, letter).ShouldBe(GlyphPixels(own, letter));
        GlyphPixels(font, letter).ShouldContain(pixel => pixel.A > 0);
        (Top(font, letter) - font.BaselineY).ShouldBe(Top(own, letter) - own.BaselineY);
        (font.LineHeightInPixels, font.BaselineY).ShouldBe((lineHeight, baseline));
        Dictionary<char, (int Advance, int Offset, int Top, XnaColor[] Pixels)> after = Describe(font);
        foreach (char other in before.Keys)
        {
            (after[other].Advance, after[other].Offset, after[other].Top).ShouldBe((before[other].Advance, before[other].Offset, before[other].Top));
            after[other].Pixels.ShouldBe(before[other].Pixels);
        }
        _errors.ShouldBeEmpty();
    }

    [Fact]
    public void DefaultText_LetterOfAFontWithAnotherBaseline_SitsOnItsBaseline()
    {
        KernSmithFontCreator.RegisterFont("Test Japanese", WithCharacters(File.ReadAllBytes(Orbitron), "最"));
        Service.UseFallbackFonts("Test Japanese");
        BitmapFont own = Create("Test Japanese", 18, "26368");

        BitmapFont font = FontOf(new TextRuntime { Text = "A最" });

        font.BaselineY.ShouldNotBe(own.BaselineY);
        (Top(font, '最') - font.BaselineY).ShouldBe(Top(own, '最') - own.BaselineY);
    }

    [Fact]
    public void DefaultText_WithALetterOnTheAtlas_DrawsBothTextures()
    {
        UseJapaneseFallback();
        XnaColor[] latin = Draw(new TextRuntime { Text = "A" });
        TextRuntime text = new TextRuntime { Text = "A最A" };
        BitmapFont font = FontOf(text);

        XnaColor[] pixels = Draw(text);

        int advance = font.GetCharacterInfo('A').XAdvance;
        int letterAdvance = font.GetCharacterInfo('最').XAdvance;
        Column(pixels, 10, advance).ShouldBe(Column(latin, 10, advance));
        Column(pixels, 10 + advance, letterAdvance).ShouldContain(pixel => pixel.R > 0);
        Column(pixels, 10 + advance + letterAdvance, advance).ShouldBe(Column(latin, 10, advance));
        SystemManagers.Default.Renderer.RenderStateChangeStatistics.DrawCallCount.ShouldBeGreaterThan(1);
    }

    [Fact]
    public void DefaultText_ThatLacksNothing_MakesNoSession()
    {
        UseJapaneseFallback();
        (TextRuntime text, Action<string> setText) = CreateControl("Button");
        setText("Hello é");
        BitmapFont font = FontOf(text);

        text.CanShowCharacters("最Ł").ShouldBeTrue();

        Creator.AtlasPages.ShouldBeEmpty();
        font.Textures.Length.ShouldBe(1);
        setText("Ł");
        Creator.AtlasPages.ShouldNotBeEmpty("because the first missing letter makes the session");
    }

    [Fact]
    public void ControlCharacters_AreNeitherGrownNorReported()
    {
        BitmapFont font = FontOf(new TextRuntime { Text = "A\r\nB\u0001" });

        _errors.ShouldNotContain(error => error.Contains("cannot render"));
        font.Textures.Length.ShouldBe(1);
        Creator.AtlasPages.ShouldBeEmpty();

        CreateText("A\r\nB");
        _errors.ShouldNotContain(error => error.Contains("cannot render"));
    }

    [Fact]
    public void DefaultText_WhileOversampled_HasTheLetterInBothFonts()
    {
        UseJapaneseFallback();
        TextRuntime.UseFontOversampling = true;
        TextRuntime text = new TextRuntime { Text = "A" };
        Service.Root.Children.Add(text);
        text.RegenerateOversampledFont(2).ShouldBeTrue();

        text.Text = "A最";

        Text renderable = (Text)text.RenderableComponent;
        BitmapFont normal = renderable.MeasurementFont.ShouldNotBeNull();
        normal.EmbeddedSource.ShouldNotBeNull();
        normal.HasCharacter('最').ShouldBeTrue();
        renderable.BitmapFont.HasCharacter('最').ShouldBeTrue();
        Height(renderable.BitmapFont, '最').ShouldBeGreaterThan(Height(normal, '最') * 3 / 2);
    }

    [Fact]
    public void DefaultText_AfterPageGrowth_KeepsItsLetters()
    {
        UseJapaneseFallback();
        BitmapFont font = FontOf(new TextRuntime { Text = "A最" });
        XnaColor[] expected = GlyphPixels(font, '最');
        XnaColor[] latin = GlyphPixels(font, 'A');
        BitmapCharacterInfo latinInfo = font.GetCharacterInfo('A');
        (float, float, float, float) latinCoordinates = (latinInfo.TULeft, latinInfo.TVTop, latinInfo.TURight, latinInfo.TVBottom);
        int width = Creator.AtlasPages[0].Width;

        Create(Fallback, 120, "32-126");

        Creator.AtlasPages[0].Width.ShouldBeGreaterThan(width);
        font.Textures[1].ShouldBeSameAs(Creator.AtlasPages[0]);
        GlyphPixels(font, '最').ShouldBe(expected);
        BitmapCharacterInfo info = font.GetCharacterInfo('最');
        info.TULeft.ShouldBe(info.PixelLeft / (float)Creator.AtlasPages[0].Width);
        GlyphPixels(font, 'A').ShouldBe(latin);
        (font.Textures[0]!.Width, font.Textures[0]!.Height).ShouldNotBe((Creator.AtlasPages[0].Width, Creator.AtlasPages[0].Height));
        (latinInfo.TULeft, latinInfo.TVTop, latinInfo.TURight, latinInfo.TVBottom).ShouldBe(latinCoordinates);
    }

    [Fact]
    public void DefaultText_AfterAnotherCreator_KeepsItsLettersAndGetsNewOnes()
    {
        UseJapaneseFallback();
        BitmapFont font = FontOf(new TextRuntime { Text = "最" });
        XnaColor[] expected = GlyphPixels(font, '最');

        Service.UseKernSmith(new IncrementalAtlas(1024, 1024));
        _ = new TextRuntime { Text = "Ł" };

        GlyphPixels(font, '最').ShouldBe(expected);
        GlyphPixels(font, 'Ł').ShouldBe(GlyphPixels(Create("Liberation Sans", 18, "321"), 'Ł'));
    }

    [Fact]
    public void DefaultText_AfterUninitializeAndInitialize_StartsOver()
    {
        KernSmithFontCreator creator = Creator;
        UseJapaneseFallback();
        BitmapFont old = FontOf(new TextRuntime { Text = "最" });

        Service.Uninitialize();
        Service.Initialize(_game.Game, Gum.Forms.DefaultVisualsVersion.V3);
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime.UseAutomaticFontGrowth = true;

        BitmapFont font = FontOf(new TextRuntime { Text = "A" });
        font.ShouldNotBeSameAs(old);
        font.Textures.Length.ShouldBe(1);
        _ = new TextRuntime { Text = "最" };
        GlyphPixels(font, '最').ShouldBe(GlyphPixels(old, '最'));
        font.Textures.ShouldAllBe(texture => !texture!.IsDisposed);
    }

    // ---- How the letter is drawn ----

    [Theory]
    [InlineData("plain", 24f)]
    [InlineData("plain", 21.5f)]
    [InlineData("outline", 24f)]
    [InlineData("shadow", 24f)]
    [InlineData("bold", 24f)]
    [InlineData("italic", 24f)]
    public void Letter_LooksAsInItsOwnFont_OnTheMainBaseline(string style, float size)
    {
        BitmapFont main = Create(Orbitron, size, "32-126", style);
        BitmapFont own = Create(Fallback, size, "1046", style);
        XnaColor[] expected = GlyphPixels(own, 'Ж');
        (int lineHeight, int baseline) = (main.LineHeightInPixels, main.BaselineY);

        Service.UseKernSmith(new IncrementalAtlas(1024, 1024));
        Service.UseFallbackFonts(Fallback);
        BitmapFont font = Create(Orbitron, size, "32-126,1046", style);

        font.LineHeightInPixels.ShouldBe(lineHeight);
        font.BaselineY.ShouldBe(baseline);
        (Top(font, 'Ж') - font.BaselineY).ShouldBe(Top(own, 'Ж') - own.BaselineY);
        GlyphPixels(font, 'Ж').ShouldBe(expected);
        expected.ShouldContain(pixel => pixel.A > 0);
        if (style == "shadow")
        {
            (Top(font.ShadowFont!, 'Ж') - font.BaselineY).ShouldBe(Top(own.ShadowFont!, 'Ж') - own.BaselineY);
            GlyphPixels(font.ShadowFont!, 'Ж').ShouldBe(GlyphPixels(own.ShadowFont!, 'Ж'));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OutlinedText_KeepsItsLettersInFrontOfTheOutlines(bool premultiplied)
    {
        Renderer.UsePremultipliedAlpha = premultiplied;
        Service.UseFallbackFonts(Fallback);
        TextRuntime plain = CreateText("AЖЖA");
        TextRuntime outlined = new TextRuntime { Font = Orbitron, FontSize = 24, OutlineThickness = 3, Text = "AЖЖA" };

        // The outline is black, so over black only the letters show (#10040).
        XnaColor[] expected = Draw(plain);
        XnaColor[] actual = Draw(outlined);

        FontOf(plain).HasCharacter('Ж').ShouldBeTrue();
        FontOf(outlined).HasCharacter('Ж').ShouldBeTrue();
        double sum = actual.Sum(pixel => (double)pixel.R) / expected.Sum(pixel => (double)pixel.R);
        sum.ShouldBe(1, 0.01);
    }

    [Fact]
    public void PremultipliedAlpha_DrawsTheSamePixels()
    {
        Service.UseFallbackFonts(Fallback);
        XnaColor[] straight = Draw(CreateText("AЖ"));
        // Fonts already made keep the alpha they were made with.
        RenderingLibrary.Content.LoaderManager.Self.DisposeAndClear();
        Renderer.UsePremultipliedAlpha = true;
        TextRuntime text = CreateText("AЖ");
        XnaColor[] premultiplied = Draw(text);

        FontOf(text).HasCharacter('Ж').ShouldBeTrue();

        straight.Zip(premultiplied, (a, b) => Math.Abs(a.R - b.R)).Max().ShouldBeLessThanOrEqualTo(3);
    }

    [Fact]
    public void OversampledText_HasTheLetterInBothFonts()
    {
        Service.UseFallbackFonts(Fallback);
        TextRuntime.UseFontOversampling = true;
        TextRuntime text = CreateText("AЖ");
        Service.Root.Children.Add(text);

        text.RegenerateOversampledFont(2).ShouldBeTrue();
        text.Text = "AЖД";

        Text renderable = (Text)text.RenderableComponent;
        renderable.BitmapFont.ShouldNotBeSameAs(renderable.MeasurementFont);
        foreach (char letter in "ЖД")
        {
            renderable.BitmapFont.HasCharacter(letter).ShouldBeTrue();
            renderable.MeasurementFont!.HasCharacter(letter).ShouldBeTrue();
        }
        Height(renderable.BitmapFont, 'Ж').ShouldBeGreaterThan(Height(renderable.MeasurementFont!, 'Ж') * 3 / 2);
    }

    [Fact]
    public void LetterSpacing_AppliesToTheLetter()
    {
        Service.UseFallbackFonts(Fallback);
        TextRuntime text = CreateText("AЖЖA");
        float width = text.GetAbsoluteWidth();
        TextRuntime latin = CreateText("AAAA");
        float latinWidth = latin.GetAbsoluteWidth();

        FontOf(text).HasCharacter('Ж').ShouldBeTrue();
        text.LetterSpacing = 5;
        latin.LetterSpacing = 5;

        (text.GetAbsoluteWidth() - width).ShouldBe(latin.GetAbsoluteWidth() - latinWidth);
        text.GetAbsoluteWidth().ShouldBeGreaterThan(width);
    }

    [Fact]
    public void Kerning_BetweenFallbackLetters_IsKept()
    {
        Service.UseFallbackFonts(Fallback);
        BmfcSave save = Save(Orbitron, 48, "65,1040");
        BitmapFont font = Creator.TryCreateFont(save)!;
        Creator.TryAddGlyphs(font, save, "Т");
        BitmapFont own = Create(Fallback, 48, "1040,1058");

        int expected = own.GetCharacterInfo('А').SecondLetterKearning['Т'];
        expected.ShouldBeLessThan(0);
        font.GetCharacterInfo('А').SecondLetterKearning['Т'].ShouldBe(expected);
    }

    [Fact]
    public void PageGrowth_KeepsTheLetter()
    {
        Service.UseFallbackFonts(Fallback);
        BitmapFont font = Create(Orbitron, 24, "65,1046");
        XnaColor[] before = GlyphPixels(font, 'Ж');
        int width = Creator.AtlasPages[0].Width;

        Create(Fallback, 120, "32-126");

        Creator.AtlasPages[0].Width.ShouldBeGreaterThan(width);
        GlyphPixels(font, 'Ж').ShouldBe(before);
    }

    [Fact]
    public void TextThatNeedsNoFallback_DrawsTheSame_AndAddsNothingToTheAtlas()
    {
        (XnaColor[] Pixels, int DrawCalls, XnaColor[] Atlas) Run(params string[] fallbacks)
        {
            RenderingLibrary.Content.LoaderManager.Self.DisposeAndClear();
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithFontCreator(_game.GraphicsDevice);
            Service.UseFallbackFonts(fallbacks);
            TextRuntime text = new TextRuntime { Font = Fallback, FontSize = 24, Text = "Hello" };
            text.Text = "Hello €";
            XnaColor[] pixels = Draw(text);
            int drawCalls = SystemManagers.Default.Renderer.RenderStateChangeStatistics.DrawCallCount;
            Texture2D page = Creator.AtlasPages.ShouldHaveSingleItem();
            XnaColor[] atlas = new XnaColor[page.Width * page.Height];
            page.GetData(atlas);
            return (pixels, drawCalls, atlas);
        }
        KernSmithFontCreator.RegisterFont("Test Other", File.ReadAllBytes(Orbitron));

        (XnaColor[] Pixels, int DrawCalls, XnaColor[] Atlas) without = Run();
        (XnaColor[] Pixels, int DrawCalls, XnaColor[] Atlas) with = Run("Test Other");

        with.Pixels.ShouldBe(without.Pixels);
        with.DrawCalls.ShouldBe(without.DrawCalls);
        with.Atlas.ShouldBe(without.Atlas, "because a fallback only gets a session along with its first letter");
    }

    [Fact]
    public void TextWithAFallbackLetter_DrawsInOneCall()
    {
        Service.UseFallbackFonts(Fallback);
        Draw(CreateText("AAA"));
        int latinCalls = SystemManagers.Default.Renderer.RenderStateChangeStatistics.DrawCallCount;

        TextRuntime text = CreateText("AЖA");
        Draw(text);

        FontOf(text).HasCharacter('Ж').ShouldBeTrue();
        SystemManagers.Default.Renderer.RenderStateChangeStatistics.DrawCallCount.ShouldBe(latinCalls);
    }

    private void UseJapaneseFallback()
    {
        KernSmithFontCreator.RegisterFont("Test Japanese", WithCharacters(Liberation, "最"));
        Service.UseFallbackFonts("Test Japanese");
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

    private static Dictionary<char, (int Advance, int Offset, int Top, XnaColor[] Pixels)> Describe(BitmapFont font) =>
        Enumerable.Range('!', 0xFF - '!').Select(id => (char)id).Where(id => font.HasCharacter(id) && Width(font, id) > 0).ToDictionary(id => id, id =>
            (font.GetCharacterInfo(id).XAdvance, font.GetCharacterInfo(id).XOffsetInPixels, Top(font, id), GlyphPixels(font, id)));

    // The columns of a Draw result from left on.
    private static XnaColor[] Column(XnaColor[] pixels, int left, int width) =>
        pixels.Where((_, index) => index % 200 >= left && index % 200 < left + width).ToArray();

    private static TextRuntime CreateText(string content, int fontSize = 24) =>
        new TextRuntime { Font = Orbitron, FontSize = fontSize, Text = content };

    private static BitmapFont FontOf(TextRuntime text) => ((Text)text.RenderableComponent).BitmapFont;

    // The run whose font is not the text's own.
    private static InlineVariable RunOf(TextRuntime text)
    {
        Text renderable = (Text)text.RenderableComponent;
        BitmapFont normalFont = renderable.MeasurementFont ?? renderable.BitmapFont;
        return renderable.InlineVariables.First(variable => variable.Value is BitmapFont font && font != normalFont);
    }

    private static BitmapFont Create(string font, float size, string ranges, string style = "plain") =>
        Creator.TryCreateFont(Save(font, size, ranges, style))!;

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

    private static int Top(BitmapFont font, char letter) => font.GetCharacterInfo(letter).GetPixelDistanceFromTop(font.LineHeightInPixels);

    private static int Height(BitmapFont font, char letter) => font.GetCharacterInfo(letter).PixelBottom - font.GetCharacterInfo(letter).PixelTop;

    private static int Width(BitmapFont font, char letter) => font.GetCharacterInfo(letter).PixelRight - font.GetCharacterInfo(letter).PixelLeft;

    private static XnaColor[] GlyphPixels(BitmapFont font, char letter)
    {
        BitmapCharacterInfo info = font.GetCharacterInfo(letter);
        Microsoft.Xna.Framework.Rectangle area = new(info.PixelLeft, info.PixelTop, Width(font, letter), Height(font, letter));
        XnaColor[] pixels = new XnaColor[area.Width * area.Height];
        font.Textures[info.PageNumber].GetData(0, area, pixels, 0, pixels.Length);
        return pixels;
    }

    private XnaColor[] Draw(TextRuntime text)
    {
        const int width = 200;
        const int height = 60;
        text.X = 10;
        text.Y = 10;
        text.AddToManagers(SystemManagers.Default, null);
        using RenderTarget2D target = new RenderTarget2D(_game.GraphicsDevice, width, height, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        _game.GraphicsDevice.SetRenderTarget(target);
        _game.GraphicsDevice.Clear(XnaColor.Black);
        SystemManagers.Default.Renderer.Draw(SystemManagers.Default);
        _game.GraphicsDevice.SetRenderTarget(null);
        text.RemoveFromManagers();
        XnaColor[] pixels = new XnaColor[width * height];
        target.GetData(pixels);
        return pixels;
    }

    /// <summary>
    /// A copy of <paramref name="font"/> that has only <paramref name="characters"/>, each with the shape of some other
    /// letter: its cmap table is replaced by a format 12 one that maps them to glyphs 36 and up.
    /// </summary>
    private static byte[] WithCharacters(byte[] font, string characters)
    {
        char[] sorted = characters.Order().ToArray();
        byte[] cmap = new byte[12 + 16 + sorted.Length * 12];
        Write16(cmap, 2, 1); // One subtable: platform 3, encoding 10, at offset 12.
        Write16(cmap, 4, 3);
        Write16(cmap, 6, 10);
        Write32(cmap, 8, 12);
        Write16(cmap, 12, 12);
        Write32(cmap, 16, (uint)(16 + sorted.Length * 12));
        Write32(cmap, 24, (uint)sorted.Length);
        for (int i = 0; i < sorted.Length; i++)
        {
            Write32(cmap, 28 + i * 12, sorted[i]);
            Write32(cmap, 32 + i * 12, sorted[i]);
            Write32(cmap, 36 + i * 12, (uint)(36 + i));
        }

        int start = (font.Length + 3) / 4 * 4;
        byte[] result = new byte[start + cmap.Length];
        font.CopyTo(result, 0);
        cmap.CopyTo(result, start);
        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(result.AsSpan(4));
        for (int entry = 12; entry < 12 + tableCount * 16; entry += 16)
        {
            if (result.AsSpan(entry, 4).SequenceEqual("cmap"u8))
            {
                Write32(result, entry + 8, (uint)start);
                Write32(result, entry + 12, (uint)cmap.Length);
            }
        }
        return result;

        static void Write16(byte[] data, int offset, ushort value) => BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(offset), value);
        static void Write32(byte[] data, int offset, uint value) => BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(offset), value);
    }

    private sealed class OtherCreator : IInMemoryFontCreator
    {
        public BitmapFont? TryCreateFont(BmfcSave bmfcSave) => null;
    }

    private sealed class ThrowingCreator : IInMemoryFontCreator, IGrowableFontCreator
    {
        private readonly KernSmithFontCreator _inner;

        public ThrowingCreator(KernSmithFontCreator inner) => _inner = inner;

        public bool IsThrowing { get; set; }

        public BitmapFont? TryCreateFont(BmfcSave bmfcSave) => _inner.TryCreateFont(bmfcSave);

        public int AddCalls { get; private set; }

        public IReadOnlyList<int>? TryAddGlyphs(BitmapFont font, BmfcSave bmfcSave, string characters)
        {
            AddCalls++;
            return IsThrowing && bmfcSave.FontName == "Test Run"
                ? throw new InvalidOperationException("run font is full")
                : ((IGrowableFontCreator)_inner).TryAddGlyphs(font, bmfcSave, characters);
        }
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
