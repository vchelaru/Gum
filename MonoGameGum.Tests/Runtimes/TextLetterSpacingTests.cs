using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;
using Text = RenderingLibrary.Graphics.Text;

namespace MonoGameGum.Tests.Runtimes;

// Issue #8587: LetterSpacing adds pixels between letters (none after a line's last letter), scaled by FontScale,
// and measuring, wrapping, auto-sizing and drawing all agree on it.
public class TextLetterSpacingTests : BaseTestClass
{
    [Fact]
    public void MeasureString_LetterSpacing_AddsBetweenLettersOnly()
    {
        TextRuntime runtime = CreateRuntime(1000, "AVA");
        Text text = (Text)runtime.RenderableComponent!;
        float plain = text.MeasureString("AVA");

        runtime.LetterSpacing = 4;

        text.MeasureString("AVA").ShouldBe(plain + 2 * 4);
        text.MeasureString("A").ShouldBe(9);
    }

    [Fact]
    public void SetProperty_LetterSpacing_UpdatesTheAutoSizedWidth()
    {
        // A loaded project applies LetterSpacing through SetProperty, which must reach TextRuntime's setter
        // (it updates layout), not only the renderable.
        TextRuntime runtime = CreateRuntime(1000, "AAA");
        runtime.WidthUnits = DimensionUnitType.RelativeToChildren;
        runtime.Width = 0;
        float plainWidth = runtime.AbsoluteWidth;

        runtime.SetProperty("LetterSpacing", 4f);

        runtime.AbsoluteWidth.ShouldBe(plainWidth + 2 * 4, 0.5f);
    }

    [Fact]
    public void Draw_LetterSpacing_StepsEachLetterAfterKerning()
    {
        TextRuntime runtime = CreateRuntime(1000, "AVA");
        runtime.LetterSpacing = 4;

        // A advances 10, kerns -3 into V, then 4 spacing: V at 7 + 4, its xoffset 1. V to A is unkerned.
        DrawnLefts(runtime).ShouldBe(new[] { 1f, 12f, 26f });
    }

    [Fact]
    public void Draw_NegativeLetterSpacing_Tightens()
    {
        TextRuntime runtime = CreateRuntime(1000, "AV");
        runtime.LetterSpacing = -1;

        DrawnLefts(runtime).ShouldBe(new[] { 1f, 7f });
        ((Text)runtime.RenderableComponent!).MeasureString("AV").ShouldBe(10 - 3 - 1 + 9);
    }

    [Fact]
    public void RelativeToChildrenWidth_LetterSpacing_ScalesWithFontScale()
    {
        TextRuntime runtime = CreateRuntime(0, "AVA");
        runtime.WidthUnits = DimensionUnitType.RelativeToChildren;
        runtime.FontScale = 2;
        float plainWidth = runtime.AbsoluteWidth;

        runtime.LetterSpacing = 3;

        runtime.AbsoluteWidth.ShouldBe(plainWidth + 2 * 3 * 2);
        DrawnLefts(runtime).Last().ShouldBe(2 * (10 - 3 + 10 + 1) + 2 * 3 * 2);
    }

    [Fact]
    public void WrappedText_LetterSpacing_WrapsWhenSpacingNoLongerFits()
    {
        // "AV AV" measures 10-3+10 (A V) + space 5 + A V 10-3+9 = 38 with no spacing.
        TextRuntime runtime = CreateRuntime(40, "AV AV");
        Text text = (Text)runtime.RenderableComponent!;
        text.WrappedText.Count.ShouldBe(1);

        runtime.LetterSpacing = 1;

        // 4 gaps make it 42, wider than 40.
        text.WrappedText.ShouldBe(new[] { "AV ", "AV" });
    }

    [Fact]
    public void WrappedText_LetterSpacing_LineThatFitsIsKept()
    {
        TextRuntime runtime = CreateRuntime(42, "AV AV");
        runtime.LetterSpacing = 1;

        ((Text)runtime.RenderableComponent!).WrappedText.Count.ShouldBe(1);
    }

    [Fact]
    public void ColorRun_LetterSpacing_MeasuresAndDrawsLikePlainText()
    {
        TextRuntime plain = CreateRuntime(1000, "AVA");
        plain.LetterSpacing = 4;
        TextRuntime styled = CreateRuntime(1000, "A[Color=Orange]V[/Color]A");
        styled.LetterSpacing = 4;

        Text styledText = (Text)styled.RenderableComponent!;
        styledText.MeasureString("AVA", 0).ShouldBe(((Text)plain.RenderableComponent!).MeasureString("AVA"));
        styled.AbsoluteWidth.ShouldBe(plain.AbsoluteWidth);
        DrawnLefts(styled).ShouldBe(new[] { 1f, 12f, 26f });
        DrawnLefts(plain).ShouldBe(new[] { 1f, 12f, 26f });
    }

    [Fact]
    public void RightAlignment_LetterSpacing_LastGlyphEndsAtRightEdge()
    {
        TextRuntime runtime = CreateRuntime(100, "AVA");
        runtime.HorizontalAlignment = HorizontalAlignment.Right;
        runtime.LetterSpacing = 4;
        Text text = (Text)runtime.RenderableComponent!;

        // The last A is 8 wide after its xoffset 1, so it ends at its left + 8.
        (DrawnLefts(runtime).Last() + 8).ShouldBe(100, 0.001f);
    }

    [Fact]
    public void TextBox_LetterSpacing_CaretAndClickFollowSpacedLetters()
    {
        Gum.Forms.Controls.TextBox textBox = new();
        textBox.Width = 1000;
        TextRuntime textRuntime = ((Gum.Forms.DefaultVisuals.V3.TextBoxBaseVisual)textBox.Visual).TextInstance;
        Text text = (Text)textRuntime.RenderableComponent!;
        text.BitmapFont = CreateStubFont();
        textRuntime.LetterSpacing = 4;
        textBox.Text = "AVA";
        float left = text.UpdateIpsoForRenderingForTests().X;
        GraphicalUiElement caret = textBox.Visual.GetGraphicalUiElementByName("CaretInstance")!;
        float y = text.GetAbsoluteTop() + 1;

        // Pens before each letter: A at 0, V at 10-3+4, A at 11+10+4, end at 25+10.
        float[] pens = { 0, 11, 25, 35 };
        for (int i = 0; i < pens.Length; i++)
        {
            textBox.CaretIndex = i;
            (caret.GetAbsoluteLeft() - left).ShouldBe(pens[i], 0.001f, $"caret {i}");
            textBox.GetCaretIndexAtPosition(left + pens[i] + 0.5f, y).ShouldBe(i, $"click {i}");
        }
    }

    static TextRuntime CreateRuntime(float width, string s)
    {
        TextRuntime runtime = new();
        runtime.WidthUnits = DimensionUnitType.Absolute;
        runtime.Width = width;
        Text text = (Text)runtime.RenderableComponent!;
        text.BitmapFont = CreateStubFont();
        runtime.Text = s;
        return runtime;
    }

    // Glyph lefts relative to the Text's left.
    static float[] DrawnLefts(TextRuntime runtime)
    {
        Text text = (Text)runtime.RenderableComponent!;
        SpriteRenderer spriteRenderer = new() { CurrentZoom = 1 };
        List<float> lefts = new();
        spriteRenderer.DrawObserver = (position, scale, source) => lefts.Add(position.X);
        text.OverrideTextRenderingPositionMode = TextRenderingPositionMode.FreeFloating;
        text.DrawCharacterByCharacterForTests(spriteRenderer);
        float origin = text.GetAbsoluteLeft();
        return lefts.Select(x => MathF.Round(x - origin, 3)).ToArray();
    }

    // 'A' and 'V' advance 10, are 8 wide with xoffset 1, and A-V kerns by -3. Space advances 5.
    static BitmapFont CreateStubFont()
    {
        string data =
"info face=\"Stub\" size=-12 bold=0 italic=0 charset=\"\" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0\n" +
"common lineHeight=12 base=10 scaleW=256 scaleH=256 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4\n" +
"page id=0 file=\"x.png\"\n" +
"chars count=3\n" +
"char id=32 x=0 y=0 width=0 height=0 xoffset=0 yoffset=0  xadvance=5 page=0 chnl=15\n" +
"char id=65 x=10 y=0 width=8 height=10 xoffset=1 yoffset=0  xadvance=10 page=0 chnl=15\n" +
"char id=86 x=40 y=0 width=8 height=10 xoffset=1 yoffset=0  xadvance=10 page=0 chnl=15\n" +
"kernings count=1\nkerning first=65 second=86 amount=-3\n";
        Texture2D placeholderTexture = (Texture2D)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Texture2D));
        BitmapFont font = new BitmapFont(placeholderTexture, data);
        font.SetFontPattern(256, 256);
        return font;
    }
}
