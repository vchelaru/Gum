using System;
using System.IO;
using System.Linq;
using KernSmith;
using KernSmith.Font;
using KernSmith.Gum;
using KernSmith.Output;
using KernSmith.Output.Model;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using Xunit;

namespace RaylibGum.Tests.Renderables;

/// <summary>
/// <see cref="GumFontGenerator.BeginIncremental"/> starts a KernSmith session that packs into a shared
/// <see cref="IncrementalAtlas"/>, resolving a family name to font bytes since sessions take bytes only;
/// <see cref="GumFontGenerator.ResumeIncremental"/> resumes one from a generated model (#4535).
/// </summary>
public class GumFontGeneratorIncrementalTests : IDisposable
{
    private const string TestFamily = "GumIncrementalTestFamily";

    private readonly Func<string, string?, FontLoadResult?> _previousLoadSystemFont = GumFontGenerator.LoadSystemFont;

    public void Dispose()
    {
        GumFontGenerator.LoadSystemFont = _previousLoadSystemFont;
        GumFontGenerator.UnregisterFont(TestFamily);
        GumFontGenerator.UnregisterFont(TestFamily, "Bold");
    }

    private static string FixtureFontPath =>
        Path.Combine(AppContext.BaseDirectory, "Content", "Fonts", "Orbitron-Black.ttf");

    private static BmfcSave BuildBmfcSave(string ranges) => new BmfcSave
    {
        FontName = "Orbitron-Black",
        FontFile = FixtureFontPath,
        FontSize = 24,
        UseSmoothing = true,
        Ranges = ranges,
    };

    [Fact]
    public void BeginIncremental_TwoFontsInOneAtlas_PackWithoutOverlapping()
    {
        IncrementalAtlas atlas = new IncrementalAtlas(1024, 1024);
        BmfcSave small = BuildBmfcSave("65");
        BmfcSave large = BuildBmfcSave("65");
        large.FontSize = 40;

        using BmFontIncrementalSession first = GumFontGenerator.BeginIncremental(small, atlas);
        using BmFontIncrementalSession second = GumFontGenerator.BeginIncremental(large, atlas);
        AddedGlyph firstA = first.AddGlyphs("A").Added.Single();
        AddedGlyph secondA = second.AddGlyphs("A").Added.Single();

        atlas.PageCount.ShouldBe(1);
        bool overlaps = firstA.X < secondA.X + secondA.Width && secondA.X < firstA.X + firstA.Width
            && firstA.Y < secondA.Y + secondA.Height && secondA.Y < firstA.Y + firstA.Height;
        overlaps.ShouldBeFalse();
    }

    [Fact]
    public void BeginIncremental_WithNoFontFile_ResolvesTheFamilyName()
    {
        GumFontGenerator.LoadSystemFont = (_, _) => null;
        GumFontGenerator.RegisterFont(TestFamily, File.ReadAllBytes(FixtureFontPath));
        BmfcSave bmfcSave = new BmfcSave { FontName = TestFamily, FontSize = 18, Ranges = "65" };

        using BmFontIncrementalSession session = GumFontGenerator.BeginIncremental(bmfcSave, new IncrementalAtlas(512, 512));

        session.AddGlyphs("A").Added.Select(glyph => glyph.Codepoint).ShouldContain((int)'A');
    }

    [Fact]
    public void ResolveFamilyFont_PrefersARegisteredStyledFace_ThenTheRegisteredRegularFace_ThenTheInstalledFont()
    {
        byte[] installed = { 1 };
        byte[] regular = { 2 };
        byte[] bold = { 3 };
        GumFontGenerator.LoadSystemFont = (_, _) => new FontLoadResult(installed, 0);

        GumFontGenerator.ResolveFamilyFont(TestFamily, isBold: true, isItalic: false).Data.ShouldBe(installed);
        GumFontGenerator.RegisterFont(TestFamily, regular);
        GumFontGenerator.ResolveFamilyFont(TestFamily, isBold: true, isItalic: false).Data.ShouldBe(regular,
            "because a registered family beats an installed one, and its regular face stands in for bold");
        GumFontGenerator.RegisterFont(TestFamily, bold, "Bold");
        GumFontGenerator.ResolveFamilyFont(TestFamily, isBold: true, isItalic: false).Data.ShouldBe(bold);
        GumFontGenerator.ResolveFamilyFont(TestFamily, isBold: false, isItalic: false).Data.ShouldBe(regular);
    }

    [Fact]
    public void ResolveFamilyFont_PrefersAnInstalledStyledFace_OverTheInstalledRegularFace()
    {
        byte[] regular = { 1 };
        byte[] italic = { 2 };
        GumFontGenerator.LoadSystemFont = (_, style) => style switch
        {
            null => new FontLoadResult(regular, 0),
            "Italic" => new FontLoadResult(italic, 3),
            _ => null,
        };

        FontLoadResult result = GumFontGenerator.ResolveFamilyFont(TestFamily, isBold: true, isItalic: true);

        result.Data.ShouldBe(italic, "because bold italic and bold are missing, so italic is the closest styled face");
        result.FaceIndex.ShouldBe(3);
    }

    [Fact]
    public void ResolveFamilyFont_WhenTheFamilyIsNotRegisteredOrInstalled_Throws()
    {
        GumFontGenerator.LoadSystemFont = (_, _) => null;

        Should.Throw<FontParsingException>(() => GumFontGenerator.ResolveFamilyFont(TestFamily, isBold: false, isItalic: false));
    }

    [Fact]
    public void ResumeIncremental_AddsAGlyphNotInTheOriginalGeneration_WithoutMovingExistingGlyphs()
    {
        BmfcSave bmfcSave = BuildBmfcSave("65"); // just 'A'
        BmFontResult generated = GumFontGenerator.Generate(bmfcSave);
        CharEntry originalA = generated.Model.Characters.Single(character => character.Id == (int)'A');

        using BmFontIncrementalSession session = GumFontGenerator.ResumeIncremental(bmfcSave, generated.Model);
        GlyphAdditionResult result = session.AddGlyphs("B");

        result.Added.Select(glyph => glyph.Codepoint).ShouldContain((int)'B');
        session.CurrentModel.Characters.Single(character => character.Id == (int)'A').ShouldBe(originalA,
            "because resuming and adding a new glyph must not move a glyph already placed (stable packing)");
    }

    [Fact]
    public void FormatFntText_ProducesAFontWithTheModelsMetricsAndCharacters()
    {
        using BmFontIncrementalSession session = GumFontGenerator.BeginIncremental(BuildBmfcSave("65"), new IncrementalAtlas(512, 512));
        session.AddGlyphs("AB");
        BmFontModel model = session.CurrentModel;

        ParsedFontFile parsed = new ParsedFontFile(GumFontGenerator.FormatFntText(model));

        parsed.Common!.LineHeight.ShouldBe(model.Common.LineHeight);
        parsed.Common.Base.ShouldBe(model.Common.Base);
        parsed.Chars.Select(c => c.Id).ShouldBe(new[] { (int)'A', (int)'B' }, ignoreOrder: true);
        parsed.Chars.Single(c => c.Id == 'B').X.ShouldBe(model.Characters.Single(c => c.Id == 'B').X);
    }
}
