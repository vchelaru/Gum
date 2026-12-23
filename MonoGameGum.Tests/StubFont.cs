using System.Text;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;

namespace MonoGameGum.Tests;

/// <summary>A font whose glyphs are as wide as their advance, so an expected text size is a sum of advances.</summary>
internal static class StubFont
{
    public static BitmapFont Create(int lineHeight, params (int codePoint, int advance)[] characters)
    {
        StringBuilder builder = new();
        builder.AppendLine("info face=\"Stub\" size=-12 bold=0 italic=0 charset=\"\" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0");
        builder.AppendLine($"common lineHeight={lineHeight} base={lineHeight * 4 / 5} scaleW=256 scaleH=256 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4");
        builder.AppendLine("page id=0 file=\"x.png\"");
        builder.AppendLine($"chars count={characters.Length}");
        foreach ((int codePoint, int advance) in characters)
        {
            builder.AppendLine($"char id={codePoint} x=0 y=0 width={advance} height=8 xoffset=0 yoffset=2 xadvance={advance} page=0 chnl=15");
        }
        BitmapFont font = new((Texture2D)null!, builder.ToString());
        font.SetFontPattern(256, 256);
        return font;
    }
}
