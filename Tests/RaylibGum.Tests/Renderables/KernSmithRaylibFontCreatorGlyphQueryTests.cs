using System;
using System.IO;
using Gum.GueDeriving;
using KernSmith.Gum;
using RaylibGum.Renderables;
using RenderingLibrary;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using Xunit;

namespace RaylibGum.Tests.Renderables;

public class KernSmithRaylibFontCreatorGlyphQueryTests : BaseTestClass
{
    private static string FixtureFontPath =>
        Path.Combine(AppContext.BaseDirectory, "Content", "Fonts", "Orbitron-Black.ttf");

    // U+20AC is in Orbitron-Black.ttf but outside the default ranges; U+2192 is not in the file.
    [Fact]
    public void ContainsGlyph_AnswersFromTheFontFile()
    {
        KernSmithRaylibFontCreator creator = new();
        Raylib_cs.Font font = creator.TryCreateFont(new BmfcSave { FontFile = FixtureFontPath, FontSize = 24, Ranges = "65" })!.Value;

        creator.ContainsGlyph(font, '€').ShouldBe(true);
        creator.ContainsGlyph(font, '→').ShouldBe(false);
        creator.ContainsGlyph(new Raylib_cs.Font(), 'A').ShouldBeNull("because that font was not created by this creator");
    }

    [Fact]
    public void ContainsGlyph_AfterGrowthReplacesTheTexture_StillAnswers()
    {
        KernSmithRaylibFontCreator creator = new();
        BmfcSave bmfcSave = new() { FontFile = FixtureFontPath, FontSize = 48, Ranges = "65" };
        Raylib_cs.Font font = creator.TryCreateFont(bmfcSave)!.Value;
        uint originalTextureId = font.Texture.Id;

        creator.TryAddGlyphs(ref font, bmfcSave, "WWWWWWWWWWWWWWWWBCDEFGHIJKLMNOPQRSTUVXYZ0123456789");
        font.Texture.Id.ShouldNotBe(originalTextureId, "because the test needs a growth that replaced the texture");

        creator.ContainsGlyph(font, '€').ShouldBe(true);
    }

    [Fact]
    public void TextRuntimeCanShowCharacter_KernSmithFontFile_AnswersFromTheFontFile()
    {
        IRaylibFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        bool savedGrowth = TextRuntime.UseAutomaticFontGrowth;
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
            TextRuntime.UseAutomaticFontGrowth = false;
            TextRuntime textRuntime = new();
            textRuntime.Font = FixtureFontPath;

            textRuntime.CanShowCharacter('A').ShouldBeTrue();
            textRuntime.CanShowCharacter('€').ShouldBeTrue();
            textRuntime.CanShowCharacter('→').ShouldBeFalse();
        }
        finally
        {
            TextRuntime.UseAutomaticFontGrowth = savedGrowth;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }
}
