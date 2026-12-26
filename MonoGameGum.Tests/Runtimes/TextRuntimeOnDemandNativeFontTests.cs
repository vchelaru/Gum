using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// While oversampling is on, a Text draws from a font rasterized at its zoomed size and only measures
// with the font at FontSize. That native font is therefore baked with only the glyphs its texts show
// (within the font's ranges) and grown as text needs more, instead of rasterizing every glyph in the
// ranges a second time. Each glyph's metrics do not depend on which other glyphs are baked, so layout
// is unchanged.
public class TextRuntimeOnDemandNativeFontTests : BaseTestClass
{
    [Fact]
    public void NativeFont_WhenOversampling_BakesOnlyTheTextsGlyphs_AndGrowsWithinRanges()
    {
        bool savedOversampling = TextRuntime.UseFontOversampling;
        bool savedGrowth = TextRuntime.UseAutomaticFontGrowth;
        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            TextRuntime.UseAutomaticFontGrowth = false;
            RangeRespectingFontCreator creator = new();
            CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;

            TextRuntime textRuntime = new();
            textRuntime.Text = "Hi";
            textRuntime.Font = "OnDemandStubA";

            BmfcSave created = creator.Created.Single(b => b.FontName == "OnDemandStubA");
            BmfcSave.ParseCharRanges(created.Ranges).ShouldBe(new[] { (int)' ', '.', '?', 'H', 'i' }, ignoreOrder: true);

            textRuntime.Text = "Hiz€";

            Text text = (Text)textRuntime.RenderableComponent;
            text.BitmapFont.HasCharacter('z').ShouldBeTrue("because a glyph inside the font's ranges is grown when the text needs it");
            text.BitmapFont.HasCharacter('€').ShouldBeFalse(
                "because U+20AC is outside the default ranges, so it stays missing exactly as with a fully baked font");
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedOversampling;
            TextRuntime.UseAutomaticFontGrowth = savedGrowth;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    [Fact]
    public void OversampledFont_FromAnOnDemandNativeFont_BakesOnlyTheTextsGlyphs_AndGrowsWithinRanges()
    {
        bool savedOversampling = TextRuntime.UseFontOversampling;
        bool savedGrowth = TextRuntime.UseAutomaticFontGrowth;
        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            TextRuntime.UseAutomaticFontGrowth = false;
            RangeRespectingFontCreator creator = new();
            CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;

            TextRuntime textRuntime = new();
            textRuntime.Text = "Hi";
            textRuntime.Font = "OnDemandStubC";
            textRuntime.FontSize = 20;

            textRuntime.RegenerateOversampledFont(2).ShouldBeTrue();

            BmfcSave oversampled = creator.Created.Single(b => b.FontName == "OnDemandStubC" && b.FontSize == 40);
            BmfcSave.ParseCharRanges(oversampled.Ranges).ShouldBe(new[] { (int)' ', '.', '?', 'H', 'i' }, ignoreOrder: true);

            textRuntime.Text = "Hiz€";

            Text text = (Text)textRuntime.RenderableComponent;
            text.BitmapFont.HasCharacter('z').ShouldBeTrue("because the drawn font grows the glyphs its text needs from the native font's ranges");
            text.BitmapFont.HasCharacter('€').ShouldBeFalse("because U+20AC is outside the native font's ranges");
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedOversampling;
            TextRuntime.UseAutomaticFontGrowth = savedGrowth;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // A subset font without space or '?' (for example only a few CJK characters) bakes nothing from an empty
    // text, and a font created empty has no line metrics, so every glyph grown later would measure wrong.
    [Fact]
    public void NativeFont_WhenOversampling_AndNothingFromTheTextIsInTheFont_BakesTheFullRanges()
    {
        bool savedOversampling = TextRuntime.UseFontOversampling;
        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            RangeRespectingFontCreator creator = new() { Available = new HashSet<int> { 'H', 'i' } };
            CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;

            TextRuntime textRuntime = new();
            textRuntime.Text = "";
            textRuntime.Font = "OnDemandStubD";

            Text text = (Text)textRuntime.RenderableComponent;
            text.BitmapFont.LineHeightInPixels.ShouldBe(21);
            text.BitmapFont.HasCharacter('i').ShouldBeTrue("because without a character map to read, the full ranges bake");
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // With a creator that can read the font file's character map, one glyph the file has is enough for line
    // metrics, so the rest of the ranges still bakes on demand.
    [Fact]
    public void NativeFont_WhenOversampling_AndNothingFromTheTextIsInTheFont_BakesOneGlyphTheFontHas()
    {
        bool savedOversampling = TextRuntime.UseFontOversampling;
        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            GlyphQueryFontCreator creator = new() { Available = new HashSet<int> { 'H', 'i' } };
            CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;

            TextRuntime textRuntime = new();
            textRuntime.Text = "";
            textRuntime.Font = "OnDemandStubE";

            Text text = (Text)textRuntime.RenderableComponent;
            text.BitmapFont.LineHeightInPixels.ShouldBe(21);
            text.BitmapFont.HasCharacter('H').ShouldBeTrue("because 'H' is the first character in the ranges that the font file has");
            text.BitmapFont.HasCharacter('i').ShouldBeFalse("because only one glyph is needed for line metrics");
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    [Fact]
    public void NativeFont_WhenNotOversampling_BakesTheFullRanges()
    {
        bool savedOversampling = TextRuntime.UseFontOversampling;
        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = false;
            RangeRespectingFontCreator creator = new();
            CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;

            TextRuntime textRuntime = new();
            textRuntime.Text = "Hi";
            textRuntime.Font = "OnDemandStubB";

            BmfcSave created = creator.Created.Single(b => b.FontName == "OnDemandStubB");
            created.Ranges.ShouldBe(BmfcSave.GetEffectiveDefaultRanges());
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // A font made at GlobalFontScale is baked on demand too, and it and the fonts of its runs are shared.
    [Theory]
    [InlineData(1f, "", "[IsBold=true]CD[/IsBold]", false)]
    [InlineData(1.5f, "", "[IsBold=true]CD[/IsBold]", false)]
    [InlineData(1.5f, "", "[FontSize=30]CD[/FontSize]", false)]
    [InlineData(1f, "bold base", "[IsBold=true]CD[/IsBold]", false)]
    [InlineData(1.5f, "bold base", "[IsBold=true]CD[/IsBold]", false)]
    [InlineData(1f, "", "[IsBold=true]CD[/IsBold]", true)]
    [InlineData(1.5f, "", "[IsBold=true]CD[/IsBold]", true)]
    [InlineData(1.5f, "", "[FontSize=30]CD[/FontSize]", true)]
    public void SharedRunFont_WhenOversampling_HoldsTheCharactersOfEveryText(
        float globalFontScale, string firstText, string markup, bool changesSameText)
    {
        RunOversampled(globalFontScale, () =>
        {
            TextRuntime first = new();
            first.IsBold = firstText == "bold base";
            first.Text = first.IsBold ? "AB" : markup.Replace("CD", "AB");
            first.Font = "OnDemandStubF";

            TextRuntime shown = first;
            if (!changesSameText)
            {
                shown = new();
                shown.Font = "OnDemandStubF";
            }
            shown.Text = markup;

            BitmapFont runFont = (BitmapFont)((Text)shown.RenderableComponent!).InlineVariables
                .First(variable => variable.VariableName == "BitmapFont").Value;
            runFont.HasCharacter('C').ShouldBeTrue();
            runFont.HasCharacter('D').ShouldBeTrue();
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SharedBaseFont_AtAnotherGlobalFontScale_HoldsTheCharactersOfEveryText(bool textFirst)
    {
        RunOversampled(1.5f, () =>
        {
            TextRuntime first = new();
            first.Text = "AB";
            first.Font = "OnDemandStubG";

            TextRuntime second = new();
            if (textFirst)
            {
                second.Text = "CD";
            }
            second.Font = "OnDemandStubG";
            second.Text = "CD";

            BitmapFont font = ((Text)second.RenderableComponent!).BitmapFont!;
            font.ShouldBeSameAs(((Text)first.RenderableComponent!).BitmapFont);
            font.HasCharacter('C').ShouldBeTrue();
            font.HasCharacter('D').ShouldBeTrue();
        });
    }

    private static void RunOversampled(float globalFontScale, Action test)
    {
        bool savedOversampling = TextRuntime.UseFontOversampling;
        bool savedGrowth = TextRuntime.UseAutomaticFontGrowth;
        float savedGlobalFontScale = SystemManagers.GlobalFontScale;
        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            TextRuntime.UseFontOversampling = true;
            TextRuntime.UseAutomaticFontGrowth = false;
            SystemManagers.GlobalFontScale = globalFontScale;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new RangeRespectingFontCreator();
            test();
        }
        finally
        {
            TextRuntime.UseFontOversampling = savedOversampling;
            TextRuntime.UseAutomaticFontGrowth = savedGrowth;
            SystemManagers.GlobalFontScale = savedGlobalFontScale;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    // Bakes exactly the BmfcSave's ranges, so a test can see which glyphs a font was created with.
    private class RangeRespectingFontCreator : IInMemoryFontCreator, IGrowableFontCreator
    {
        public List<BmfcSave> Created { get; } = new();
        // Code points the stub "font file" has; null means every one. Like KernSmith, a font created with
        // none of them has no line metrics yet (lineHeight 0).
        public HashSet<int>? Available { get; set; }

        public BitmapFont? TryCreateFont(BmfcSave bmfcSave)
        {
            Created.Add(bmfcSave);
            List<int> ids = BmfcSave.ParseCharRanges(bmfcSave.Ranges).Where(id => Available == null || Available.Contains(id)).ToList();
            StringBuilder fnt = new();
            fnt.AppendLine("info face=\"Stub\" size=-18 bold=0 italic=0 charset=\"\" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0");
            fnt.AppendLine($"common lineHeight={(ids.Count == 0 ? 0 : 21)} base=17 scaleW=256 scaleH=256 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4");
            fnt.AppendLine("page id=0 file=\"Stub_0.png\"");
            fnt.AppendLine($"chars count={ids.Count}");
            foreach (int id in ids)
            {
                fnt.AppendLine($"char id={id} x=0 y=0 width=10 height=10 xoffset=0 yoffset=0 xadvance=10 page=0 chnl=15");
            }
            BitmapFont font = new BitmapFont((Texture2D)null!, fnt.ToString());
            font.SetFontPattern(256, 256);
            return font;
        }

        public IReadOnlyList<int>? TryAddGlyphs(BitmapFont font, BmfcSave bmfcSave, string characters)
        {
            foreach (int c in TextCodepoints.Enumerate(characters))
            {
                font.AddOrUpdateCharacter(new FontFileCharLine { Id = c, Width = 10, Height = 10, XAdvance = 10 }, 256, 256);
            }
            return new List<int>();
        }
    }

    // Also reads the stub font file's character map, as KernSmithFontCreator does.
    private sealed class GlyphQueryFontCreator : RangeRespectingFontCreator, IGlyphQueryFontCreator<BitmapFont>
    {
        public bool? ContainsGlyph(BitmapFont font, int codepoint) => Available == null || Available.Contains(codepoint);
    }
}
