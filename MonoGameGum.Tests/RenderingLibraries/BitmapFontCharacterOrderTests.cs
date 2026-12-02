using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.RenderingLibraries;

// A .fnt may list its chars in any order; KernSmith lists a growing atlas's chars in the order they were added.
public class BitmapFontCharacterOrderTests : BaseTestClass
{
    [Fact]
    public void Constructor_WithCharsNotInIdOrder_LoadsEveryCharacter()
    {
        string data =
@"info face=""Arial"" size=-18 outline=0
common lineHeight=21 base=17 scaleW=256 scaleH=256 pages=1
page id=0 file=""Stub_0.png""
chars count=2
char id=250  x=40  y=0   width=10  height=10  xoffset=0   yoffset=0   xadvance=12  page=0  chnl=15
char id=65   x=0   y=0   width=10  height=10  xoffset=0   yoffset=0   xadvance=10  page=0  chnl=15
";

        BitmapFont font = new BitmapFont((Texture2D)null!, data);

        font.HasCharacter(250).ShouldBeTrue();
        font.HasCharacter('A').ShouldBeTrue();
        font.GetCharacterInfo(250)!.XAdvance.ShouldBe(12);
    }
}
