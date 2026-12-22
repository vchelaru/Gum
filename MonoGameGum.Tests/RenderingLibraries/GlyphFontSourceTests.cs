using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Graphics;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Xunit;
using Text = RenderingLibrary.Graphics.Text;

namespace MonoGameGum.Tests.RenderingLibraries;

/// <summary>
/// The Gum tool draws zoomed text with the letters of a larger font (#9456). The text must stay where its own font
/// puts it: same baseline, and every word starting where it did.
/// </summary>
public class GlyphFontSourceTests : BaseTestClass
{
    private sealed class FixedGlyphFont : IGlyphFontSource
    {
        private readonly BitmapFont? _font;
        private readonly float _sizeRatio;

        public FixedGlyphFont(BitmapFont? font, float sizeRatio)
        {
            _font = font;
            _sizeRatio = sizeRatio;
        }

        public BitmapFont? GetGlyphFont(BitmapFont font, List<string> lines, int firstLine, int endLineExclusive, float zoom, out float sizeRatio)
        {
            sizeRatio = _sizeRatio;
            return _font;
        }
    }

    // A font with a space and the letters, which all look the same and stand on the baseline.
    private static BitmapFont CreateFont(int lineHeight, int baseline, int spaceAdvance, int width, int height, int xOffset, int advance,
        string letters = "a", int spaceSize = 0)
    {
        StringBuilder fnt = new StringBuilder();
        fnt.AppendLine("info face=\"Stub\" size=-10 bold=0 italic=0 charset=\"\" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0");
        fnt.AppendLine($"common lineHeight={lineHeight} base={baseline} scaleW=64 scaleH=64 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4");
        fnt.AppendLine("page id=0 file=\"Stub.png\"");
        fnt.AppendLine($"chars count={letters.Length + 1}");
        fnt.AppendLine($"char id=32 x=40 y=40 width={spaceSize} height={spaceSize} xoffset=0 yoffset=0 xadvance={spaceAdvance} page=0 chnl=15");
        foreach (char letter in letters)
        {
            fnt.AppendLine($"char id={(int)letter} x=0 y=0 width={width} height={height} xoffset={xOffset} yoffset={baseline - height} xadvance={advance} page=0 chnl=15");
        }
        return new BitmapFont(new Texture2D?[] { CreateTexture(64, 64) }, fnt.ToString());
    }

    // A texture with a size but no graphics device, which is all recording a draw needs.
    private static Texture2D CreateTexture(int width, int height)
    {
        Type type = typeof(Texture2D);
        Texture2D texture = (Texture2D)RuntimeHelpers.GetUninitializedObject(type);
        BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        type.GetField("width", flags)!.SetValue(texture, width);
        type.GetField("height", flags)!.SetValue(texture, height);
        return texture;
    }

    private static List<SpriteDrawCommand> DrawLetters(BitmapFont font, string value, float zoom, IGlyphFontSource? source,
        HorizontalAlignment alignment = HorizontalAlignment.Left, OverlapDirection overlapDirection = OverlapDirection.RightOnTop)
    {
        TextRuntime runtime = new() { Width = 200, WidthUnits = DimensionUnitType.Absolute, HorizontalAlignment = alignment };
        Text text = (Text)runtime.RenderableComponent!;
        text.BitmapFont = font;
        text.OverlapDirection = overlapDirection;
        runtime.Text = value;
        SpriteRenderer spriteRenderer = new() { CurrentZoom = zoom, GlyphFontSource = source };
        return SpriteSubmissions.Record(spriteRenderer, () => text.DrawCharacterByCharacterForTests(spriteRenderer));
    }

    private static List<SpriteDrawCommand> WithoutSpaces(List<SpriteDrawCommand> commands) =>
        commands.Where(command => command.SourceRectangle!.Value.Width > 0).ToList();

    // The larger font's rounding differs from three times the text's own: its baseline is a pixel lower and its
    // letters advance a pixel more.
    [Theory]
    [InlineData(HorizontalAlignment.Left)]
    [InlineData(HorizontalAlignment.Center)]
    [InlineData(HorizontalAlignment.Right)]
    public void Draw_WithALargerGlyphFont_KeepsTheBaselineAndWordStarts(HorizontalAlignment alignment)
    {
        const float zoom = 3;
        BitmapFont font = CreateFont(lineHeight: 12, baseline: 9, spaceAdvance: 3, width: 5, height: 6, xOffset: 1, advance: 6);
        BitmapFont larger = CreateFont(lineHeight: 37, baseline: 28, spaceAdvance: 10, width: 15, height: 18, xOffset: 2, advance: 19);

        List<SpriteDrawCommand> own = WithoutSpaces(DrawLetters(font, "aaa aa\naaa", 1, source: null, alignment));
        List<SpriteDrawCommand> letters = WithoutSpaces(DrawLetters(font, "aaa aa\naaa", zoom, new FixedGlyphFont(larger, sizeRatio: 3), alignment));

        letters.Count.ShouldBe(8);
        own.Count.ShouldBe(8);
        for (int i = 0; i < letters.Count; i++)
        {
            letters[i].Scale.X.ShouldBe(1 / zoom, 0.0001f);
            letters[i].SourceRectangle!.Value.Height.ShouldBe(18);
            // The larger letter starts 2 screen pixels after its pen, and the text's own at 100% a pixel, 3 on screen.
            float ownPen = own[i].Position.X * zoom - 3;
            (letters[i].Position.X * zoom - 2).ShouldBe(ownPen, 0.51f, $"start of letter {i}");
            float bottom = letters[i].Position.Y * zoom + 18;
            bottom.ShouldBe((own[i].Position.Y + 6) * zoom, 0.05f, $"bottom of letter {i}");
        }
        // Each word ends where it does in its own font too, so its advance of 19 is drawn as 18.
        (letters[1].Position.X * zoom - letters[0].Position.X * zoom).ShouldBe(18, 0.05f);
    }

    // While a zoom changes, the letters come from a font of another size than the screen needs.
    [Fact]
    public void Draw_WithAGlyphFontOfAnotherSize_ScalesTheLettersToTheTextsOwnSize()
    {
        const float zoom = 4;
        BitmapFont font = CreateFont(lineHeight: 12, baseline: 9, spaceAdvance: 3, width: 5, height: 6, xOffset: 1, advance: 6);
        BitmapFont larger = CreateFont(lineHeight: 24, baseline: 18, spaceAdvance: 6, width: 10, height: 12, xOffset: 2, advance: 12);

        List<SpriteDrawCommand> letters = WithoutSpaces(DrawLetters(font, "aa a", zoom, new FixedGlyphFont(larger, sizeRatio: 2)));

        letters.Select(letter => letter.Position.X).ShouldBe(new[] { 1f, 7f, 16f }, 0.13);
        letters.ShouldAllBe(letter => System.Math.Abs(letter.Scale.X - 0.5f) < 0.0001f);
        letters.ShouldAllBe(letter => System.Math.Abs(letter.Position.Y - 3) < 0.13f);
    }

    // A letter just typed is not in the larger font yet.
    [Fact]
    public void Draw_WithALetterTheGlyphFontLacks_TakesItFromTheTextsOwnFontInTheSamePlace()
    {
        const float zoom = 3;
        BitmapFont font = CreateFont(lineHeight: 12, baseline: 9, spaceAdvance: 3, width: 5, height: 6, xOffset: 1, advance: 6, letters: "ab");
        BitmapFont larger = CreateFont(lineHeight: 37, baseline: 28, spaceAdvance: 10, width: 15, height: 18, xOffset: 2, advance: 18);
        List<SpriteDrawCommand> own = WithoutSpaces(DrawLetters(font, "aba bb", 1, source: null));

        List<SpriteDrawCommand> letters = WithoutSpaces(DrawLetters(font, "aba bb", zoom, new FixedGlyphFont(larger, sizeRatio: 3)));

        letters.Select(letter => letter.SourceRectangle!.Value.Height).ShouldBe(new[] { 18, 6, 18, 6, 6 });
        letters.Select(letter => letter.Texture == font.Texture).ShouldBe(new[] { false, true, false, true, true });
        for (int i = 0; i < letters.Count; i++)
        {
            bool isOwn = letters[i].Texture == font.Texture;
            letters[i].Scale.X.ShouldBe(isOwn ? 1 : 1 / zoom, 0.0001f);
            (letters[i].Position.X * zoom - (isOwn ? 3 : 2)).ShouldBe(own[i].Position.X * zoom - 3, 0.05f, $"start of letter {i}");
            (letters[i].Position.Y * zoom + 18).ShouldBe((own[i].Position.Y + 6) * zoom, 0.05f, $"bottom of letter {i}");
        }
    }

    [Fact]
    public void Draw_WhenTheSourceHasNoGlyphFont_IsTheSameAsWithoutASource()
    {
        BitmapFont font = CreateFont(lineHeight: 12, baseline: 9, spaceAdvance: 3, width: 5, height: 6, xOffset: 1, advance: 6);

        List<SpriteDrawCommand> without = DrawLetters(font, "aaa aa\naaa", 2.5f, source: null);
        List<SpriteDrawCommand> with = DrawLetters(font, "aaa aa\naaa", 2.5f, new FixedGlyphFont(null, sizeRatio: 1));

        without.Count.ShouldBe(10, "the space and the line break are submitted too");
        with.ShouldBe(without);
    }

    // Each change of texture is another draw call. A space has nothing to draw, so it must not cause two.
    [Theory]
    [InlineData(OverlapDirection.RightOnTop)]
    [InlineData(OverlapDirection.LeftOnTop)]
    public void Draw_WithSpaces_StaysOnTheGlyphFontsTexture(OverlapDirection overlapDirection)
    {
        BitmapFont font = CreateFont(lineHeight: 12, baseline: 9, spaceAdvance: 3, width: 5, height: 6, xOffset: 1, advance: 6);
        BitmapFont larger = CreateFont(lineHeight: 36, baseline: 27, spaceAdvance: 9, width: 15, height: 18, xOffset: 3, advance: 18);
        const string value = "a aa  a a\na a";

        List<SpriteDrawCommand> off = DrawLetters(font, value, 3, source: null, overlapDirection: overlapDirection);
        List<SpriteDrawCommand> on = DrawLetters(font, value, 3, new FixedGlyphFont(larger, sizeRatio: 3), overlapDirection: overlapDirection);

        off.Count.ShouldBe(value.Length, "without a larger font every character is submitted");
        CountTextureChanges(off).ShouldBe(0);
        CountTextureChanges(on).ShouldBe(0);
        on.Select(command => command.Texture).Distinct().ShouldBe(new[] { larger.Texture });
        // The letters are where they are without the larger font.
        on.Select(command => command.Position.X).ShouldBe(WithoutSpaces(off).Select(command => command.Position.X), 0.05);

        static int CountTextureChanges(List<SpriteDrawCommand> commands) =>
            commands.Zip(commands.Skip(1)).Count(pair => pair.First.Texture != pair.Second.Texture);
    }

    // An outlined font's space takes room in the texture, though nothing shows. A character the font lacks shows as '?'.
    [Fact]
    public void Draw_WithSpacesThatTakeRoomInTheTexture_SkipsThemButNotAMissingCharacter()
    {
        BitmapFont font = CreateFont(lineHeight: 12, baseline: 9, spaceAdvance: 3, width: 5, height: 6, xOffset: 1, advance: 6, letters: "a?", spaceSize: 3);
        BitmapFont larger = CreateFont(lineHeight: 36, baseline: 27, spaceAdvance: 9, width: 15, height: 18, xOffset: 3, advance: 18, letters: "a?", spaceSize: 5);

        List<SpriteDrawCommand> off = DrawLetters(font, "a a Z a", 3, source: null);
        List<SpriteDrawCommand> on = DrawLetters(font, "a a Z a", 3, new FixedGlyphFont(larger, sizeRatio: 3));

        off.Count.ShouldBe(7, "without a larger font every character is submitted");
        on.Count.ShouldBe(4);
        on.ShouldAllBe(command => command.Texture == larger.Texture);
        on.Select(command => command.Position.X).ShouldBe(
            off.Where(command => command.SourceRectangle!.Value.Width == 5).Select(command => command.Position.X), 0.05);
    }

    // Wingdings has visible symbols at some control codes.
    [Fact]
    public void Draw_WithASymbolAtAControlCode_DrawsIt()
    {
        BitmapFont font = CreateFont(lineHeight: 12, baseline: 9, spaceAdvance: 3, width: 5, height: 6, xOffset: 1, advance: 6, letters: "a\u0081");
        BitmapFont larger = CreateFont(lineHeight: 36, baseline: 27, spaceAdvance: 9, width: 15, height: 18, xOffset: 3, advance: 18, letters: "a\u0081");

        List<SpriteDrawCommand> on = DrawLetters(font, "a\u0081a", 3, new FixedGlyphFont(larger, sizeRatio: 3));

        on.Count.ShouldBe(3);
    }
}
