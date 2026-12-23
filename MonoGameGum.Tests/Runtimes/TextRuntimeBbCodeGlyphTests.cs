using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// [Glyph=...] BBCode tag (#6840): inserts the character for a code point when the text is parsed.
public class TextRuntimeBbCodeGlyphTests : BaseTestClass
{
    [Theory]
    [InlineData("A[Glyph=57344]B", "AB")]
    [InlineData("A[Glyph=0xE000]B", "AB")]
    [InlineData("A[Glyph=0x1F600]B", "A\U0001F600B")]
    public void Text_WithGlyphTag_ReplacesTagWithCharacter(string input, string expected)
    {
        TextRuntime textRuntime = new();
        textRuntime.Text = input;

        Text text = (Text)textRuntime.RenderableComponent!;
        text.RawText.ShouldBe(expected);
    }

    [Fact]
    public void GlyphFromFnt_InColorRun_MeasuresByItsXAdvance_AtHalfFontScale()
    {
        TextRuntime textRuntime = new();
        textRuntime.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        textRuntime.FontScale = 0.5f;
        Text text = (Text)textRuntime.RenderableComponent!;
        text.BitmapFont = StubFont.Create(15, ('A', 10), (0xE001, 9));

        textRuntime.Text = "[Color=0xFFFFFFFF][Glyph=0xE001][/Color]A";

        text.BitmapFont.HasCharacter(0xE001).ShouldBeTrue();
        textRuntime.AbsoluteWidth.ShouldBe(9.5f);
        InlineVariable color = text.InlineVariables.Single(v => v.VariableName == "Color");
        color.StartIndex.ShouldBe(0);
        color.CharacterCount.ShouldBe(1);
    }

    [Fact]
    public void Text_WithInvalidGlyphTag_RemovesTag()
    {
        TextRuntime textRuntime = new();
        textRuntime.Text = "A[Glyph=abc]B[Glyph=0xD800]C";

        Text text = (Text)textRuntime.RenderableComponent!;
        text.RawText.ShouldBe("ABC");
    }

    [Fact]
    public void Text_WithGlyphTagInsideColorTag_KeepsColorRunIndexes()
    {
        TextRuntime textRuntime = new();
        textRuntime.Text = "A[Color=Red]B[Glyph=0xE000]C[/Color]D";

        Text text = (Text)textRuntime.RenderableComponent!;
        text.RawText.ShouldBe("ABCD");

        InlineVariable color = text.InlineVariables.Single(v => v.VariableName == "Color");
        color.StartIndex.ShouldBe(1);
        color.CharacterCount.ShouldBe(3);
    }

    [Theory]
    [InlineData("a[Glyph=0x42][Custom=GlyphIndexProbe]cd[/Custom]", "2,3", "cd")]
    [InlineData("[Custom=GlyphIndexProbe]a[Glyph=0x42]c[/Custom]", "0,1,2", "aBc")]
    [InlineData("[Glyph=0x1F600][Custom=GlyphIndexProbe]x[/Custom]", "2", "x")]
    [InlineData("[Color=Red][Glyph=0x42][/Color][Custom=GlyphIndexProbe]x[/Custom]", "1", "x")]
    public void Text_WithGlyphTagNearCustom_CustomReceivesTheDisplayedIndex(string markup, string expectedIndexes, string expectedBlock)
    {
        const string name = "GlyphIndexProbe";
        Text.Customizations[name] = (index, block) => new LetterCustomization();
        try
        {
            TextRuntime textRuntime = new();
            textRuntime.Text = markup;

            Text text = (Text)textRuntime.RenderableComponent!;
            var calls = text.InlineVariables
                .Select(v => v.Value).OfType<ParameterizedLetterCustomizationCall>().ToList();
            calls.Count.ShouldBeGreaterThan(0);
            string.Join(",", calls.Select(c => c.CharacterIndex)).ShouldBe(expectedIndexes);
            calls.ShouldAllBe(c => c.TextBlock == expectedBlock);
        }
        finally
        {
            Text.Customizations.Remove(name);
        }
    }
}
