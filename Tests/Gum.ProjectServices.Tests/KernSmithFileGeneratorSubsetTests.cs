using Gum.ProjectServices.FontGeneration;
using KernSmith.Output;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using Xunit;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// The tool's canvas makes zoomed fonts with only the characters on screen (#9456), so those have to look and be
/// spaced as they are in a font with the project's whole range.
/// </summary>
public class KernSmithFileGeneratorSubsetTests
{
    private const string Letters = "AVTo,Wapfiy.gQ?";

    private static readonly string KernedFontFile =
        Path.Combine(RepoPaths.Root, "Tools", "Gum.ProjectServices", "Templates", "Default", "Fonts", "LiberationSans-Regular.ttf");

    private static BmfcSave CreateFont(float size, string ranges) => new BmfcSave
    {
        FontName = "LiberationSans-Regular.ttf",
        FontFile = KernedFontFile,
        FontSize = size,
        Ranges = ranges,
    };

    private static string RangesOf(string characters) => string.Join(",", characters.Append(' ').Select(letter => (int)letter).Order());

    [Theory]
    [InlineData(24, false, false, 0, false)]
    [InlineData(49.5, false, false, 0, false)]
    [InlineData(72, true, true, 0, false)]
    [InlineData(72, false, false, 6, false)]
    [InlineData(72, false, false, 0, true)]
    public void AFontWithFewerCharacters_HasTheSameLettersSpacingAndKerning(float size, bool isBold, bool isItalic, int outline, bool hasShadow)
    {
        KernSmithFileGenerator generator = new KernSmithFileGenerator();
        BmfcSave[] fonts = new[] { "32-126,160-255", RangesOf(Letters) }.Select(ranges =>
        {
            BmfcSave font = CreateFont(size, ranges);
            font.IsBold = isBold;
            font.IsItalic = isItalic;
            font.OutlineThickness = outline;
            font.HasDropshadow = hasShadow;
            font.DropshadowBlur = hasShadow ? 4 : 0;
            return font;
        }).ToArray();
        BmFontResult full = generator.GenerateInMemory(fonts[0]);
        BmFontResult subset = generator.GenerateInMemory(fonts[1]);

        AssertSame(full, subset, full.FntText, subset.FntText);
        if (hasShadow)
        {
            AssertSame(full, subset, full.GetVariantFntText("shadow"), subset.GetVariantFntText("shadow"));
        }
    }

    [Fact]
    public void MaxPageSize_SplitsALargeFontIntoPages()
    {
        BmFontResult result = new KernSmithFileGenerator().GenerateInMemory(CreateFont(192, "32-126,160-255,256-383"), maxPageSize: 1024);

        result.Pages.Count.ShouldBeGreaterThan(1);
        result.Pages.ShouldAllBe(page => page.Width <= 1024 && page.Height <= 1024);
        new ParsedFontFile(result.FntText).Chars.Count.ShouldBeGreaterThan(300);
    }

    private static void AssertSame(BmFontResult full, BmFontResult subset, string fullText, string subsetText)
    {
        ParsedFontFile fullFont = new ParsedFontFile(fullText);
        ParsedFontFile subsetFont = new ParsedFontFile(subsetText);
        subsetFont.Common!.LineHeight.ShouldBe(fullFont.Common!.LineHeight);
        subsetFont.Common.Base.ShouldBe(fullFont.Common.Base);

        foreach (char letter in Letters.Append(' '))
        {
            FontFileCharLine expected = fullFont.Chars.Single(line => line.Id == letter);
            FontFileCharLine actual = subsetFont.Chars.Single(line => line.Id == letter);
            (actual.Width, actual.Height, actual.XOffset, actual.YOffset, actual.XAdvance)
                .ShouldBe((expected.Width, expected.Height, expected.XOffset, expected.YOffset, expected.XAdvance), $"'{letter}'");
            PixelsOf(subset, actual).SequenceEqual(PixelsOf(full, expected)).ShouldBeTrue($"the pixels of '{letter}'");
        }

        List<(int, int, int)> kernings = KerningsOf(fullFont);
        kernings.ShouldNotBeEmpty();
        KerningsOf(subsetFont).ShouldBe(kernings);
    }

    private static List<(int, int, int)> KerningsOf(ParsedFontFile font) => font.Kernings
        .Where(pair => Letters.Contains((char)pair.First) && Letters.Contains((char)pair.Second))
        .Select(pair => (pair.First, pair.Second, pair.Amount)).Order().ToList();

    private static byte[] PixelsOf(BmFontResult font, FontFileCharLine letter)
    {
        byte[] page = font.Pages[letter.Page].GetRgbaPixelData();
        int stride = font.Pages[letter.Page].Width * 4;
        return Enumerable.Range(letter.Y, letter.Height)
            .SelectMany(row => page.Skip(row * stride + letter.X * 4).Take(letter.Width * 4)).ToArray();
    }
}
