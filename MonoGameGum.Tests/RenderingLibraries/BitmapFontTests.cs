using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ToolsUtilities;
using Xunit;

namespace MonoGameGum.Tests.RenderingLibraries;
public class BitmapFontTests
{
    const string basicBMFontFileData =
@"info face=""Arial"" size=-18 bold=0 italic=0 charset="""" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0
common lineHeight=21 base=17 scaleW=256 scaleH=256 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4
page id=0 file=""Font18Arial_0.png""
chars count=5
char id=32   x=206   y=102   width=3     height=1     xoffset=-1    yoffset=20    xadvance=5     page=0  chnl=15
char id=33   x=247   y=74    width=4     height=13    xoffset=1     yoffset=4     xadvance=6     page=0  chnl=15
char id=34   x=113   y=103   width=6     height=5     xoffset=0     yoffset=4     xadvance=6     page=0  chnl=15
char id=35   x=200   y=48    width=11    height=13    xoffset=-1    yoffset=4     xadvance=10    page=0  chnl=15
char id=36   x=165   y=18    width=10    height=16    xoffset=0     yoffset=3     xadvance=10    page=0  chnl=15
char id=37   x=161   y=0     width=22    height=20    xoffset=1     yoffset=6     xadvance=24    page=0  chnl=15
";

    const string basicBMFontXMLData = @"<?xml version=""1.0""?>
<font>
  <info face=""Arial"" size=""-18"" bold=""0"" italic=""0"" charset="""" unicode=""1"" stretchH=""100"" smooth=""1"" aa=""1"" padding=""0,0,0,0"" spacing=""1,1"" outline=""0""/>
  <common lineHeight=""21"" base=""17"" scaleW=""256"" scaleH=""256"" pages=""1"" packed=""0"" alphaChnl=""0"" redChnl=""4"" greenChnl=""4"" blueChnl=""4""/>
  <pages>
    <page id=""0"" file=""Font18Arial_0.png""/>
  </pages>
  <chars count=""5"">
    <char id=""32"" x=""206"" y=""102"" width=""3"" height=""1"" xoffset=""-1"" yoffset=""20"" xadvance=""5"" page=""0"" chnl=""15""/>
    <char id=""33"" x=""247"" y=""74"" width=""4"" height=""13"" xoffset=""1"" yoffset=""4"" xadvance=""6"" page=""0"" chnl=""15""/>
    <char id=""34"" x=""113"" y=""103"" width=""6"" height=""5"" xoffset=""0"" yoffset=""4"" xadvance=""6"" page=""0"" chnl=""15""/>
    <char id=""35"" x=""200"" y=""48"" width=""11"" height=""13"" xoffset=""-1"" yoffset=""4"" xadvance=""10"" page=""0"" chnl=""15""/>
    <char id=""36"" x=""165"" y=""18"" width=""10"" height=""16"" xoffset=""0"" yoffset=""3"" xadvance=""10"" page=""0"" chnl=""15""/>
    <char id=""37"" x=""161"" y=""0"" width=""22"" height=""20"" xoffset=""1"" yoffset=""6"" xadvance=""24"" page=""0"" chnl=""15""/>
  </chars>
</font>";

    // Game code that draws a font with its own SpriteBatch calls this once per character.
    [Fact]
    public void GetCharacterRect_AdvancesPositionByXAdvance_AndPlacesDestinationAtXOffsetAndTop()
    {
        const string fnt =
            "info face=\"Stub\" size=-12 bold=0 italic=0 charset=\"\" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0\n" +
            "common lineHeight=14 base=11 scaleW=64 scaleH=64 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4\n" +
            "page id=0 file=\"x.png\"\nchars count=2\n" +
            "char id=63 x=30 y=40 width=4 height=6 xoffset=0 yoffset=2 xadvance=5 page=0 chnl=15\n" +
            "char id=65 x=10 y=20 width=5 height=7 xoffset=1 yoffset=3 xadvance=6 page=0 chnl=15\n";
        Texture2D texture = (Texture2D)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Texture2D));
        BitmapFont font = new(new Texture2D?[] { texture }, fnt);
        font.SetFontPattern(64, 64);
        System.Numerics.Vector2 position = new(100, 0);

        System.Drawing.Rectangle source = font.GetCharacterRect('A', 0, ref position, out RenderingLibrary.Math.FloatRectangle destination, out int page);

        source.ShouldBe(new System.Drawing.Rectangle(10, 20, 5, 7));
        destination.X.ShouldBe(101);
        destination.Y.ShouldBe(3);
        destination.Width.ShouldBe(5);
        destination.Height.ShouldBe(7);
        position.X.ShouldBe(106);
        page.ShouldBe(0);
        font.GetCharacterInfo('A')!.GetXAdvanceInPixels(14).ShouldBe(6);

        // A character the font lacks draws as its '?'.
        font.GetCharacterRect('B', 0, ref position, out _, out _).ShouldBe(new System.Drawing.Rectangle(30, 40, 4, 6));
        position.X.ShouldBe(111);
    }

    [Theory]
    [InlineData(basicBMFontFileData)]
    [InlineData(basicBMFontXMLData)]
    public void Constructor_ShouldParseFile(string bmFontData)
    {
        BitmapFont font = new BitmapFont((Texture2D)null!, bmFontData);

        // We have to explicitly set the font pattern because the
        // font doesn't know its own texture size:

        font.SetFontPattern(256, 256);

        font.Characters.Length.ShouldBe(38, 
            "because BitmapFonts always contain characters up to the last index, which in this case is 36. We start counting at 0, so that's 38");

        font.Characters[32].TULeft.ShouldBe(206f / 256f);
        font.Characters[32].TVTop.ShouldBe(102f / 256f);
        font.Characters[32].TURight.ShouldBe(209f / 256f);
        font.Characters[32].TVBottom.ShouldBe(103f / 256f);
        font.Characters[32].XAdvance.ShouldBe(5);
        font.Characters[32].XOffsetInPixels.ShouldBe(-1);
        font.Characters[32].PageNumber.ShouldBe(0);
    }

    [Theory]
    [InlineData("Fake invalid data")]
    [InlineData("BMF binary not yet supported")]
    public void Constructor_ShouldErrorWhenInvalidFileFormat(string bmFontData)
    {
        Assert.Throws<InvalidOperationException>(() => new BitmapFont((Texture2D)null!, bmFontData));
    }

    const string bmfontTextDataMissingCommon =
@"info face=""Arial"" size=-18 bold=0 italic=0 charset="""" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0
page id=0 file=""Font18Arial_0.png""
chars count=5
char id=32   x=206   y=102   width=3     height=1     xoffset=-1    yoffset=20    xadvance=5     page=0  chnl=15
char id=33   x=247   y=74    width=4     height=13    xoffset=1     yoffset=4     xadvance=6     page=0  chnl=15
char id=34   x=113   y=103   width=6     height=5     xoffset=0     yoffset=4     xadvance=6     page=0  chnl=15
char id=35   x=200   y=48    width=11    height=13    xoffset=-1    yoffset=4     xadvance=10    page=0  chnl=15
char id=36   x=165   y=18    width=10    height=16    xoffset=0     yoffset=3     xadvance=10    page=0  chnl=15
char id=37   x=161   y=0     width=22    height=20    xoffset=1     yoffset=6     xadvance=24    page=0  chnl=15
";

    const string bmfontXMLDataMissingInfo = @"<?xml version=""1.0""?>
<font>
  <common lineHeight=""21"" base=""17"" scaleW=""256"" scaleH=""256"" pages=""1"" packed=""0"" alphaChnl=""0"" redChnl=""4"" greenChnl=""4"" blueChnl=""4""/>
  <pages>
    <page id=""0"" file=""Font18Arial_0.png""/>
  </pages>
  <chars count=""5"">
    <char id=""32"" x=""206"" y=""102"" width=""3"" height=""1"" xoffset=""-1"" yoffset=""20"" xadvance=""5"" page=""0"" chnl=""15""/>
    <char id=""33"" x=""247"" y=""74"" width=""4"" height=""13"" xoffset=""1"" yoffset=""4"" xadvance=""6"" page=""0"" chnl=""15""/>
    <char id=""34"" x=""113"" y=""103"" width=""6"" height=""5"" xoffset=""0"" yoffset=""4"" xadvance=""6"" page=""0"" chnl=""15""/>
    <char id=""35"" x=""200"" y=""48"" width=""11"" height=""13"" xoffset=""-1"" yoffset=""4"" xadvance=""10"" page=""0"" chnl=""15""/>
    <char id=""36"" x=""165"" y=""18"" width=""10"" height=""16"" xoffset=""0"" yoffset=""3"" xadvance=""10"" page=""0"" chnl=""15""/>
    <char id=""37"" x=""161"" y=""0"" width=""22"" height=""20"" xoffset=""1"" yoffset=""6"" xadvance=""24"" page=""0"" chnl=""15""/>
  </chars>
</font>";

    const string bmfontXMLDataMissingCommon = @"<?xml version=""1.0""?>
<font>
  <info face=""Arial"" size=""-18"" bold=""0"" italic=""0"" charset="""" unicode=""1"" stretchH=""100"" smooth=""1"" aa=""1"" padding=""0,0,0,0"" spacing=""1,1"" outline=""0""/>
  <pages>
    <page id=""0"" file=""Font18Arial_0.png""/>
  </pages>
  <chars count=""5"">
    <char id=""32"" x=""206"" y=""102"" width=""3"" height=""1"" xoffset=""-1"" yoffset=""20"" xadvance=""5"" page=""0"" chnl=""15""/>
    <char id=""33"" x=""247"" y=""74"" width=""4"" height=""13"" xoffset=""1"" yoffset=""4"" xadvance=""6"" page=""0"" chnl=""15""/>
    <char id=""34"" x=""113"" y=""103"" width=""6"" height=""5"" xoffset=""0"" yoffset=""4"" xadvance=""6"" page=""0"" chnl=""15""/>
    <char id=""35"" x=""200"" y=""48"" width=""11"" height=""13"" xoffset=""-1"" yoffset=""4"" xadvance=""10"" page=""0"" chnl=""15""/>
    <char id=""36"" x=""165"" y=""18"" width=""10"" height=""16"" xoffset=""0"" yoffset=""3"" xadvance=""10"" page=""0"" chnl=""15""/>
    <char id=""37"" x=""161"" y=""0"" width=""22"" height=""20"" xoffset=""1"" yoffset=""6"" xadvance=""24"" page=""0"" chnl=""15""/>
  </chars>
</font>";

    [Theory]
    [InlineData(bmfontTextDataMissingCommon)]
    [InlineData(bmfontXMLDataMissingInfo)]
    [InlineData(bmfontXMLDataMissingCommon)]
    public void Constructor_ShouldErrorWhenMissingInfoOrCommon(string bmFontData)
    {
        Assert.Throws<InvalidOperationException>(() => new BitmapFont((Texture2D)null!, bmFontData));
    }

    [Theory]
    [InlineData("FontCache/Font24Arial_ds2.fnt", "FontCache/Font24Arial_ds2-shadow.fnt")]
    [InlineData("Font18Arial.FNT", "Font18Arial-shadow.fnt")]
    public void GetShadowSiblingFntPath_AppendsShadowSuffix(string fontFile, string expected)
    {
        BitmapFont.GetShadowSiblingFntPath(fontFile).ShouldBe(expected);
    }

    [Theory]
    [InlineData("Font18Arial_0.png")]
    [InlineData("FontCache/Font24Arial")]
    public void GetShadowSiblingFntPath_ReturnsNull_ForNonFntPath(string fontFile)
    {
        BitmapFont.GetShadowSiblingFntPath(fontFile).ShouldBeNull();
    }

    // A minimal .fnt with zero pages, so the constructor's ReloadTextures step has nothing to load -
    // these tests exercise only the shadow-sibling probe, not MonoGame texture loading (which needs
    // a real GraphicsDevice this test project doesn't set up - see GumService.InitializeForTesting).
    const string noPagesBMFontFileData =
@"info face=""Test"" size=-14 bold=0 italic=0 charset="""" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0
common lineHeight=16 base=12 scaleW=1 scaleH=1 pages=0 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4
chars count=0
";

    [Fact]
    public void Constructor_ShouldNotProbeForShadowSibling_WhenCheckForShadowSiblingIsFalse()
    {
        // Issue #4665: the shadow-sibling probe used to run unconditionally in the constructor, on
        // every font load. checkForShadowSibling makes it opt-in - a caller that already knows the
        // font was never configured with a dropshadow (e.g. CustomSetPropertyOnRenderable, from
        // TextRuntime.HasDropshadow) can skip the probe entirely.
        bool shadowProbed = false;
        Func<string, System.IO.Stream>? previousHook = FileManager.CustomGetStreamFromFile;
        try
        {
            FileManager.CustomGetStreamFromFile = path =>
            {
                // EndsWith (not Contains) - the absolute path is rooted under this test run's working
                // directory, which can itself legitimately contain the substring "-shadow" (e.g. a
                // worktree folder name), so only the actual "-shadow.fnt" suffix counts as a probe.
                if (path.EndsWith("-shadow.fnt", StringComparison.OrdinalIgnoreCase))
                {
                    shadowProbed = true;
                }
                if (path.EndsWith(".fnt"))
                {
                    return new System.IO.MemoryStream(Encoding.UTF8.GetBytes(noPagesBMFontFileData));
                }
                throw new System.IO.FileNotFoundException();
            };

            BitmapFont font = new BitmapFont("NoShadowCheck.fnt", checkForShadowSibling: false);

            shadowProbed.ShouldBeFalse();
            font.ShadowFont.ShouldBeNull();
        }
        finally
        {
            FileManager.CustomGetStreamFromFile = previousHook;
        }
    }

    [Fact]
    public void Constructor_ShouldAttachShadowFont_WhenCheckForShadowSiblingIsTrueAndSiblingExists()
    {
        // Companion to the above: when a caller DOES want the check (the default, and what every
        // other existing caller of the single-argument constructor still gets), it must still run -
        // and pins the actual positive outcome (issue #4665's "can you still ask for a shadow font"
        // question): a genuinely-present "-shadow.fnt" sibling must end up attached as ShadowFont,
        // not just probed-for.
        bool shadowProbed = false;
        Func<string, System.IO.Stream>? previousHook = FileManager.CustomGetStreamFromFile;
        try
        {
            FileManager.CustomGetStreamFromFile = path =>
            {
                // The resolved shadow font's own constructor also checks for a "-shadow.fnt" sibling
                // of ITS OWN path (GetShadowSiblingFntPath doesn't special-case this - in practice no
                // such doubly-nested file is ever generated, so FileExists naturally returns false on
                // a real disk). Simulate that here so the fixture doesn't recurse forever.
                if (path.EndsWith("-shadow-shadow.fnt", StringComparison.OrdinalIgnoreCase))
                {
                    throw new System.IO.FileNotFoundException();
                }
                // EndsWith (not Contains) - the absolute path is rooted under this test run's working
                // directory, which can itself legitimately contain the substring "-shadow" (e.g. a
                // worktree folder name), so only the actual "-shadow.fnt" suffix counts as a probe.
                if (path.EndsWith("-shadow.fnt", StringComparison.OrdinalIgnoreCase))
                {
                    shadowProbed = true;
                }
                if (path.EndsWith(".fnt"))
                {
                    return new System.IO.MemoryStream(Encoding.UTF8.GetBytes(noPagesBMFontFileData));
                }
                throw new System.IO.FileNotFoundException();
            };

            BitmapFont font = new BitmapFont("ShouldCheckShadow.fnt");

            shadowProbed.ShouldBeTrue();
            font.ShadowFont.ShouldNotBeNull("a real '-shadow.fnt' sibling was present and should have been attached");
        }
        finally
        {
            FileManager.CustomGetStreamFromFile = previousHook;
        }
    }

    [Fact]
    public void MeasureString_ShouldProperlyMeasureWhitespace()
    {
        BitmapFont font = new BitmapFont((Texture2D)null!, basicBMFontFileData);

        // We have to explicitly set the font pattern because the
        // font doesn't know its own texture size:

        font.SetFontPattern(256, 256);

        var spaceCharacter = font.Characters[' '];
        spaceCharacter.XAdvance = 10;
        spaceCharacter.PixelRight = 5;
        spaceCharacter.PixelLeft = 0;
        spaceCharacter.XOffsetInPixels = 1;

        font.MeasureString("     ").ShouldBe(40 + 5 + 1);
    }

    const string smallCharSetFontData =
@"info face=""Arial"" size=-18 bold=0 italic=0 charset="""" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0
common lineHeight=21 base=17 scaleW=256 scaleH=256 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4
page id=0 file=""Font18Arial_0.png""
chars count=1
char id=5   x=0   y=0   width=3     height=1     xoffset=-1    yoffset=20    xadvance=5     page=0  chnl=15
";

    [Fact]
    public void GetCharacterInfo_ShouldNotThrow_WhenFontIsSmallerThanSpaceCharacterIndex()
    {
        BitmapFont font = new BitmapFont((Texture2D)null!, smallCharSetFontData);

        font.SetFontPattern(256, 256);

        // The font's character array only extends to index 5 (its last defined char id),
        // short of the space character's index (32). An out-of-range lookup falls back
        // to the space character, which used to re-index the same too-short array and throw.
        Should.NotThrow(() => font.GetCharacterInfo('A'));
    }

    [Fact]
    public void GetCharacterInfo_ShouldFallBackToRealSpaceGlyphMetrics_NotPlaceholderMutatedByTabOrNewline()
    {
        BitmapFont font = new BitmapFont((Texture2D)null!, basicBMFontFileData);

        font.SetFontPattern(256, 256);

        // Codepoint 200 is out of range (the font only defines up to id 37) and falls back to
        // the space character. SetFontPattern initially fills every array slot with a shared
        // placeholder object, then mutates that same object in place for the tab/newline special
        // cases, before finally overwriting index 32 with the font's real space glyph (id 32
        // above). The fallback must reflect that real, final glyph -- not the placeholder, which
        // by then has its texture coordinates zeroed out by the newline special-case.
        BitmapCharacterInfo fallback = font.GetCharacterInfo((char)200);

        fallback.TULeft.ShouldBe(206f / 256f);
    }

    [Fact]
    public void AddOrUpdateCharacter_ShouldGrowCharacterArray_AndPreserveExistingCharacters()
    {
        BitmapFont font = new BitmapFont((Texture2D)null!, smallCharSetFontData);
        font.SetFontPattern(256, 256);

        int originalLength = font.Characters.Length;

        FontFileCharLine newChar = new FontFileCharLine
        {
            Id = 65, // 'A'
            X = 32,
            Y = 64,
            Width = 8,
            Height = 12,
            XOffset = 1,
            YOffset = 2,
            XAdvance = 9,
            Page = 0,
        };

        font.AddOrUpdateCharacter(newChar, textureWidth: 256, textureHeight: 256);

        font.Characters.Length.ShouldBe(66, "because AddOrUpdateCharacter must grow the array to hold the new id");
        originalLength.ShouldBeLessThan(66);

        BitmapCharacterInfo added = font.Characters[65];
        added.TULeft.ShouldBe(32f / 256f);
        added.TVTop.ShouldBe(64f / 256f);
        added.TURight.ShouldBe((32f + 8f) / 256f);
        added.TVBottom.ShouldBe((64f + 12f) / 256f);
        added.XAdvance.ShouldBe(9);
        added.XOffsetInPixels.ShouldBe(1);
        added.PageNumber.ShouldBe(0);

        // The original character (id 5) must survive the growth untouched.
        font.Characters[5].XAdvance.ShouldBe(5);
    }

    [Fact]
    public void AddOrUpdateCharacter_ShouldUpdateExistingCharacter_WithoutGrowingArray()
    {
        BitmapFont font = new BitmapFont((Texture2D)null!, basicBMFontFileData);
        font.SetFontPattern(256, 256);

        int originalLength = font.Characters.Length;

        FontFileCharLine updatedChar = new FontFileCharLine
        {
            Id = 33, // '!'
            X = 1,
            Y = 2,
            Width = 3,
            Height = 4,
            XOffset = 0,
            YOffset = 0,
            XAdvance = 20,
            Page = 0,
        };

        font.AddOrUpdateCharacter(updatedChar, textureWidth: 256, textureHeight: 256);

        font.Characters.Length.ShouldBe(originalLength);
        font.Characters[33].XAdvance.ShouldBe(20);
    }

    [Fact]
    public void AddKerningPair_ShouldAddPairToExistingCharacter()
    {
        BitmapFont font = new BitmapFont((Texture2D)null!, basicBMFontFileData);
        font.SetFontPattern(256, 256);

        font.AddKerningPair(first: 33, second: 34, amount: 5);

        font.Characters[33].SecondLetterKearning[34].ShouldBe(5);
    }

    [Fact]
    public void AddKerningPair_ShouldNotOverwriteExistingPair()
    {
        BitmapFont font = new BitmapFont((Texture2D)null!, basicBMFontFileData);
        font.SetFontPattern(256, 256);

        font.AddKerningPair(first: 33, second: 34, amount: 5);
        font.AddKerningPair(first: 33, second: 34, amount: 99);

        font.Characters[33].SecondLetterKearning[34].ShouldBe(5);
    }

    [Fact]
    public void ReplaceTexturePages_ShouldUpdateTexturesAndNames()
    {
        BitmapFont font = new BitmapFont(new Texture2D[] { null! }, basicBMFontFileData);
        font.SetFontPattern(256, 256);

        Texture2D[] grownPages = new Texture2D[] { null!, null! };

        font.ReplaceTexturePages(grownPages);

        font.Textures.Length.ShouldBe(2);
        font.Textures.ShouldBe(grownPages);
    }

    [Fact]
    public void RescaleTextureCoordinates_ShouldRecomputeUVsFromStoredPixelCoordinates_ForAllCharacters()
    {
        BitmapFont font = new BitmapFont((Texture2D)null!, basicBMFontFileData);
        font.SetFontPattern(256, 256);

        // Simulates a page-grow: pixel positions (where each glyph already lives in the atlas)
        // never move, but the atlas got bigger, so UVs computed against the old 256x256 denominator
        // are now wrong until recomputed against the new size.
        font.RescaleTextureCoordinates(newTextureWidth: 512, newTextureHeight: 512);

        font.Characters[32].TULeft.ShouldBe(206f / 512f);
        font.Characters[32].TVTop.ShouldBe(102f / 512f);
        font.Characters[32].TURight.ShouldBe(209f / 512f);
        font.Characters[32].TVBottom.ShouldBe(103f / 512f);
        font.Characters[32].PixelLeft.ShouldBe(206, "because pixel coordinates must stay the same -- only UVs change on a grow");

        font.Characters[37].TULeft.ShouldBe(161f / 512f);
        font.Characters[37].TVTop.ShouldBe(0f / 512f);
    }

    [Fact]
    public void MeasureString_ShouldIgnoreTrailingNewlines()
    {

        BitmapFont font = new BitmapFont((Texture2D)null!, basicBMFontFileData);

        var character = font.Characters['\n'];
        character.XAdvance = 10;
        character.XOffsetInPixels = 10;
        character.PixelLeft = 0;
        character.PixelRight = 10;

        var withoutNewline = font.MeasureString("a");
        var withNewline = font.MeasureString("a\n");

        withoutNewline.ShouldBe(withNewline, "Because a trailing newline should not affect the width of a text, regardless of its XAdavance");
    }

    [Fact]
    public void MeasureString_FontWithoutSpaceGlyph_SpaceUsesSyntheticWidth()
    {
        // size=-18 with no char 32 (e.g. a Hiero "Extended" font), so SetFontPattern synthesizes a
        // space of 18 / 3 = 6 pixels.
        const string noSpaceFontData =
@"info face=""Arial"" size=-18 bold=0 italic=0 charset="""" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0
common lineHeight=21 base=17 scaleW=256 scaleH=256 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4
page id=0 file=""Font18Arial_0.png""
chars count=1
char id=65   x=0   y=0   width=10     height=13     xoffset=0    yoffset=4    xadvance=10     page=0  chnl=15
";
        BitmapFont font = new BitmapFont((Texture2D)null!, noSpaceFontData);

        int withSpace = font.MeasureString("A A", HorizontalMeasurementStyle.Full);
        int withoutSpace = font.MeasureString("AA", HorizontalMeasurementStyle.Full);

        (withSpace - withoutSpace).ShouldBe(6);
    }
}

