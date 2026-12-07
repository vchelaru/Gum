using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

public class TextRuntimeCanShowCharacterTests : BaseTestClass
{
    [Fact]
    public void CanShowCharacter_BakedFontWithNoCreator_UsesTheAtlas()
    {
        RunWithCreator(null, () =>
        {
            TextRuntime textRuntime = NewTextWithBakedFont();

            textRuntime.CanShowCharacter('A').ShouldBeTrue();
            textRuntime.CanShowCharacter('C').ShouldBeFalse();
        });
    }

    [Fact]
    public void CanShowCharacter_CharacterNotInAtlas_AsksTheCreator()
    {
        GlyphQueryCreator creator = new(fileCodepoints: new[] { (int)'C' });
        RunWithCreator(creator, () =>
        {
            TextRuntime textRuntime = new();
            textRuntime.Font = "GlyphQueryFont";

            textRuntime.CanShowCharacter('C').ShouldBeTrue("because the font file has 'C' even though the atlas does not yet");
            textRuntime.CanShowCharacter('D').ShouldBeFalse("because the font file lacks 'D'");
            textRuntime.CanShowCharacter('A').ShouldBeTrue("because the atlas has 'A'");
        });
    }

    [Fact]
    public void CanShowCharacter_FontTheCreatorDidNotCreate_AtlasAnswerIsFinal()
    {
        GlyphQueryCreator creator = new(fileCodepoints: new[] { (int)'C' });
        RunWithCreator(creator, () =>
        {
            TextRuntime textRuntime = NewTextWithBakedFont();

            textRuntime.CanShowCharacter('C').ShouldBeFalse();
        });
    }

    [Fact]
    public void CanShowCharacters_SurrogatePair_AsksForTheWholeCodepoint()
    {
        const int Emoji = 0x1F600;
        GlyphQueryCreator creator = new(fileCodepoints: new[] { Emoji });
        RunWithCreator(creator, () =>
        {
            TextRuntime textRuntime = new();
            textRuntime.Font = "GlyphQueryFont";

            textRuntime.CanShowCharacters("A\U0001F600").ShouldBeTrue();
            textRuntime.CanShowCharacters("A\U0001F601").ShouldBeFalse();
            textRuntime.CanShowCharacters("\uD83D").ShouldBeFalse("because a lone surrogate is not a character any font draws");
            textRuntime.CanShowCharacters("").ShouldBeTrue();
        });
    }

    private static TextRuntime NewTextWithBakedFont()
    {
        TextRuntime textRuntime = new();
        BitmapFont font = new BitmapFont((Texture2D)null!, FontData);
        font.SetFontPattern(256, 256);
        ((Text)textRuntime.RenderableComponent).BitmapFont = font;
        return textRuntime;
    }

    private static void RunWithCreator(IInMemoryFontCreator? creator, System.Action body)
    {
        IInMemoryFontCreator? savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
            body();
        }
        finally
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }

    private const string FontData =
@"info face=""Arial"" size=-18 bold=0 italic=0 charset="""" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0
common lineHeight=21 base=17 scaleW=256 scaleH=256 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4
page id=0 file=""StubFont_0.png""
chars count=3
char id=32   x=0   y=0   width=3     height=1     xoffset=-1    yoffset=20    xadvance=5     page=0  chnl=15
char id=65   x=0   y=0   width=10    height=10    xoffset=0     yoffset=0     xadvance=10    page=0  chnl=15
char id=66   x=10  y=0   width=10    height=10    xoffset=0     yoffset=0     xadvance=10    page=0  chnl=15
";

    // Builds fonts whose atlas has space, 'A' and 'B'; the "font file" behind them has those plus fileCodepoints.
    private sealed class GlyphQueryCreator : IInMemoryFontCreator, IGlyphQueryFontCreator<BitmapFont>
    {
        private readonly HashSet<int> _fileCodepoints;
        private readonly HashSet<BitmapFont> _created = new();

        public GlyphQueryCreator(IEnumerable<int> fileCodepoints)
        {
            _fileCodepoints = new HashSet<int>(fileCodepoints) { ' ', 'A', 'B' };
        }

        public BitmapFont? TryCreateFont(BmfcSave bmfcSave)
        {
            BitmapFont font = new BitmapFont((Texture2D)null!, FontData);
            font.SetFontPattern(256, 256);
            _created.Add(font);
            return font;
        }

        public bool? ContainsGlyph(BitmapFont font, int codepoint) =>
            _created.Contains(font) ? _fileCodepoints.Contains(codepoint) : null;
    }
}
