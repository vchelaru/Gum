using KernSmith;
using KernSmith.Gum;
using KernSmith.Output;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.IO;
using System.Linq;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Fonts;

/// <summary>
/// Every font a <see cref="KernSmithFontCreator"/> builds packs into one shared KernSmith
/// <see cref="IncrementalAtlas"/>, and any of them can grow, system fonts and drop-shadow fonts included.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class KernSmithSharedAtlasTests : BaseTestClass
{
    [Fact]
    public void DefaultAtlas_GrowsThenAddsMaxSizePages()
    {
        using MinimalGame game = new();
        game.RunOneFrame();

        KernSmithFontCreator creator = new(game.GraphicsDevice);

        creator.Atlas.MaxWidth.ShouldBe(4096);
        creator.Atlas.MaxHeight.ShouldBe(4096);
        creator.Atlas.OverflowPolicy.ShouldBe(AdditionOverflowPolicy.GrowThenNewPage);
    }

    [Fact]
    public void TryCreateFont_DifferentFamiliesSizesAndStyles_ShareOnePageTexture()
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        KernSmithFontCreator creator = new(game.GraphicsDevice);

        BitmapFont fileFont = creator.TryCreateFont(FileFont(ranges: "65", fontSize: 24))!;
        BitmapFont systemBold = creator.TryCreateFont(new BmfcSave { FontName = "Arial", FontSize = 30, IsBold = true, Ranges = "65" })!;
        BitmapFont outlined = creator.TryCreateFont(new BmfcSave { FontName = "Arial", FontSize = 18, OutlineThickness = 2, Ranges = "65" })!;

        creator.AtlasPages.Count.ShouldBe(1);
        fileFont.Textures[0].ShouldBeSameAs(creator.AtlasPages[0]);
        systemBold.Textures[0].ShouldBeSameAs(creator.AtlasPages[0]);
        outlined.Textures[0].ShouldBeSameAs(creator.AtlasPages[0]);
        RectangleOf(fileFont, 'A').Intersects(RectangleOf(systemBold, 'A')).ShouldBeFalse("because two fonts' glyphs must not overlap in the shared page");
        RectangleOf(systemBold, 'A').Intersects(RectangleOf(outlined, 'A')).ShouldBeFalse();
    }

    [Fact]
    public void TryAddGlyphs_OnASystemFont_AddsTheCharacter()
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        KernSmithFontCreator creator = new(game.GraphicsDevice);
        BmfcSave save = new BmfcSave { FontName = "Arial", FontSize = 24, Ranges = "65" };
        BitmapFont font = creator.TryCreateFont(save)!;

        GlyphAdditionResult? result = creator.TryAddGlyphs(font, save, "é");

        result.ShouldNotBeNull("because a family-name font now grows like a font file");
        font.HasCharacter('é').ShouldBeTrue();
    }

    [Fact]
    public void TryAddGlyphs_OnADropshadowFont_AddsTheCharacterToTheShadowFontToo()
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        KernSmithFontCreator creator = new(game.GraphicsDevice);
        BmfcSave save = new BmfcSave
        {
            FontName = "Arial",
            FontSize = 24,
            HasDropshadow = true,
            DropshadowBlur = 2f,
        };
        BitmapFont font = creator.TryCreateFont(save)!;

        creator.TryAddGlyphs(font, save, "Ł").ShouldNotBeNull();

        font.HasCharacter('Ł').ShouldBeTrue();
        font.ShadowFont.ShouldNotBeNull();
        font.ShadowFont!.HasCharacter('Ł').ShouldBeTrue("because the shadow silhouette of an added glyph is drawn under it");
        font.ShadowFont.HasCharacter('é').ShouldBeTrue("because the shadow font holds every glyph of the default ranges");
        font.ShadowFont.Textures[0].ShouldBeSameAs(creator.AtlasPages[0]);
    }

    [Fact]
    public void TryAddGlyphs_WhenThePageGrows_EveryFontGetsTheNewTextureAndRescaledCoordinates()
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        KernSmithFontCreator creator = new(game.GraphicsDevice, new IncrementalAtlas(2048, 2048, AdditionOverflowPolicy.Grow));
        BitmapFont other = creator.TryCreateFont(FileFont(ranges: "65", fontSize: 24))!;
        BmfcSave bigSave = FileFont(ranges: "66", fontSize: 64);
        BitmapFont big = creator.TryCreateFont(bigSave)!;
        int widthBefore = creator.AtlasPages[0].Width;
        int otherPixelLeft = other.GetCharacterInfo('A').PixelLeft;

        creator.TryAddGlyphs(big, bigSave, "CDEFGHIJKLMNOPQRSTUVWXYZ");

        int widthAfter = creator.AtlasPages[0].Width;
        widthAfter.ShouldBeGreaterThan(widthBefore, "because the added glyphs must not fit the first page size");
        other.Textures[0].ShouldBeSameAs(creator.AtlasPages[0], "because a font that did not grow still draws from the shared page");
        other.GetCharacterInfo('A').PixelLeft.ShouldBe(otherPixelLeft);
        other.GetCharacterInfo('A').TULeft.ShouldBe(otherPixelLeft / (float)widthAfter, tolerance: 0.0001f);
    }

    [Fact]
    public void TryAddGlyphs_PastTheMaximumSize_AddsAPageThatEveryFontSees()
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        KernSmithFontCreator creator = new(game.GraphicsDevice, new IncrementalAtlas(128, 128, AdditionOverflowPolicy.GrowThenNewPage));
        BitmapFont other = creator.TryCreateFont(FileFont(ranges: "65", fontSize: 24))!;
        BmfcSave bigSave = FileFont(ranges: "66", fontSize: 48);
        BitmapFont big = creator.TryCreateFont(bigSave)!;

        creator.TryAddGlyphs(big, bigSave, "CDEFGHIJKLMNOPQRSTUVWXYZ");

        creator.AtlasPages.Count.ShouldBeGreaterThan(1);
        creator.AtlasPages.ShouldAllBe(page => page.Width == 128 && page.Height == 128);
        other.Textures.Length.ShouldBe(creator.AtlasPages.Count, "because a page index in any font's glyphs resolves against the shared page list");
        big.Textures.Length.ShouldBe(creator.AtlasPages.Count);
        big.GetCharacterInfo('Z').ShouldNotBeNull();
    }

    [Fact]
    public void TryCreateFont_WithARegionAtlas_PacksIntoTheCallersTexture()
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        using Texture2D sheet = new Texture2D(game.GraphicsDevice, 256, 256);
        IncrementalAtlas atlas = IncrementalAtlas.ForRegion(256, 256, x: 128, y: 128, width: 128, height: 128);
        KernSmithFontCreator creator = new(game.GraphicsDevice, atlas, sheet);

        BitmapFont font = creator.TryCreateFont(FileFont(ranges: "65", fontSize: 24))!;

        font.Textures[0].ShouldBeSameAs(sheet);
        BitmapCharacterInfo a = font.GetCharacterInfo('A');
        a.PixelLeft.ShouldBeGreaterThanOrEqualTo(128);
        a.PixelTop.ShouldBeGreaterThanOrEqualTo(128);
        a.TULeft.ShouldBe(a.PixelLeft / 256f, tolerance: 0.0001f);
    }

    [Fact]
    public void Constructor_WithATextureThatIsNotTheAtlasSize_Throws()
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        using Texture2D sheet = new Texture2D(game.GraphicsDevice, 128, 128);
        IncrementalAtlas atlas = IncrementalAtlas.ForRegion(256, 256, x: 0, y: 0, width: 128, height: 128);

        Should.Throw<ArgumentException>(() => new KernSmithFontCreator(game.GraphicsDevice, atlas, sheet));
    }

    [Fact]
    public void Dispose_OfOneFont_LeavesTheSharedPageAlive()
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        KernSmithFontCreator creator = new(game.GraphicsDevice);
        BitmapFont first = creator.TryCreateFont(FileFont(ranges: "65", fontSize: 24))!;
        BitmapFont second = creator.TryCreateFont(FileFont(ranges: "65", fontSize: 30))!;

        first.Dispose();

        second.Textures[0]!.IsDisposed.ShouldBeFalse();
    }

    [Fact]
    public void TryCreateFont_TheSameFontTwice_ReusesItsGlyphsAndGrowsBoth()
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        KernSmithFontCreator creator = new(game.GraphicsDevice);
        BmfcSave save = FileFont(ranges: "65", fontSize: 24);
        BitmapFont first = creator.TryCreateFont(save)!;
        BitmapFont second = creator.TryCreateFont(FileFont(ranges: "65", fontSize: 24))!;

        creator.TryAddGlyphs(first, save, "B");

        RectangleOf(second, 'A').ShouldBe(RectangleOf(first, 'A'), "because the same font is packed once, not twice");
        second.HasCharacter('B').ShouldBeTrue();
    }

    [Fact]
    public void TryCreateFont_AFamilyRegisteredWithTheCreator_UsesTheRegisteredBytes()
    {
        using MinimalGame game = new();
        game.RunOneFrame();
        KernSmithFontCreator creator = new(game.GraphicsDevice);
        KernSmithFontCreator.RegisterFont("GumSharedAtlasTestFamily", File.ReadAllBytes(FixtureFontPath));
        try
        {
            BitmapFont registered = creator.TryCreateFont(new BmfcSave { FontName = "GumSharedAtlasTestFamily", FontSize = 24, Ranges = "65" })!;
            BitmapFont fromFile = creator.TryCreateFont(FileFont(ranges: "65", fontSize: 24))!;

            BitmapCharacterInfo registeredA = registered.GetCharacterInfo('A');
            BitmapCharacterInfo fileA = fromFile.GetCharacterInfo('A');
            registeredA.XAdvance.ShouldBe(fileA.XAdvance, "because the registered family is the fixture font");
            (registeredA.PixelRight - registeredA.PixelLeft).ShouldBe(fileA.PixelRight - fileA.PixelLeft);
        }
        finally
        {
            KernSmithFontCreator.UnregisterFont("GumSharedAtlasTestFamily");
        }
    }

    private static Rectangle RectangleOf(BitmapFont font, char character)
    {
        BitmapCharacterInfo info = font.GetCharacterInfo(character);
        return new Rectangle(info.PixelLeft, info.PixelTop, info.PixelRight - info.PixelLeft, info.PixelBottom - info.PixelTop);
    }

    private static string FixtureFontPath =>
        Path.Combine(AppContext.BaseDirectory, "Content", "Fonts", "Orbitron-Black.ttf");

    private static BmfcSave FileFont(string ranges, float fontSize) => new BmfcSave
    {
        FontName = "Orbitron-Black",
        FontFile = FixtureFontPath,
        FontSize = fontSize,
        UseSmoothing = true,
        Ranges = ranges,
    };

    private sealed class MinimalGame : SharedGameLease
    {
    }
}
