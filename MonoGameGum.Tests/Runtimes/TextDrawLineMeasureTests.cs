using Gum.DataTypes;
using Gum.GueDeriving;
using Microsoft.Xna.Framework.Graphics;
using MonoGameGum.Tests.RenderingLibraries;
using MonoGameGum.TestsCommon;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System.Collections.Generic;
using Xunit;
using Text = RenderingLibrary.Graphics.Text;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A character-by-character text draw measures its lines only when something reads the widths: Center and Right
/// alignment, and inline variables. Plain left-aligned text draws the same without measuring.
/// </summary>
public class TextDrawLineMeasureTests : BaseTestClass
{
    [Theory]
    [InlineData(HorizontalAlignment.Left, "abc\nde", 0)]
    [InlineData(HorizontalAlignment.Center, "abc\nde", 1)]
    [InlineData(HorizontalAlignment.Right, "abc\nde", 1)]
    [InlineData(HorizontalAlignment.Left, "[Color=Red]abc[/Color]\nde", 1)]
    public void Draw_MeasuresLines_OnlyWhenAlignmentOrInlineVariablesReadTheWidths(
        HorizontalAlignment alignment, string markup, int expectedMeasures)
    {
        TextRuntime runtime = CreateRuntime(markup, alignment, CreateFont());
        Text text = (Text)runtime.RenderableComponent!;
        SpriteRenderer spriteRenderer = new() { CurrentZoom = 1 };
        spriteRenderer.DrawObserver = static (position, scale, source) => { };

        WorkCounters work = WorkCounters.Measure(() => text.DrawCharacterByCharacterForTests(spriteRenderer));

        work.DrawLineMeasures.ShouldBe(expectedMeasures);
    }

    // Equal-width lines in a box that hugs them put every line at the same left edge for Left and Center, so the
    // unmeasured Left draw must submit exactly what the measured Center draw does.
    [Theory]
    [InlineData(0f, false)]
    [InlineData(30f, false)]
    [InlineData(0f, true)]
    [InlineData(30f, true)]
    public void Draw_LeftAligned_SubmitsWhatTheMeasuredCenterDrawDoes(float rotation, bool clipped)
    {
        BitmapFont font = CreateFont();
        font.ShadowFont = CreateFont();

        List<SpriteDrawCommand> left = DrawStyled(font, HorizontalAlignment.Left, rotation, clipped);
        List<SpriteDrawCommand> center = DrawStyled(font, HorizontalAlignment.Center, rotation, clipped);

        left.ShouldNotBeEmpty();
        left.ShouldBe(center);
    }

    [Fact]
    public void Draw_LeftAligned_AllocatesNothing()
    {
        TextRuntime runtime = CreateRuntime("abc\nde", HorizontalAlignment.Left, CreateFont());
        Text text = (Text)runtime.RenderableComponent!;
        SpriteRenderer spriteRenderer = new() { CurrentZoom = 1 };
        spriteRenderer.DrawObserver = static (position, scale, source) => { };

        AllocationResult result = AllocationMeasurer.Measure(
            () => text.DrawCharacterByCharacterForTests(spriteRenderer),
            warmupIterations: 10,
            measuredIterations: 100);

        result.TotalBytes.ShouldBe(0);
    }

    private static List<SpriteDrawCommand> DrawStyled(BitmapFont font, HorizontalAlignment alignment, float rotation, bool clipped)
    {
        TextRuntime runtime = CreateRuntime("ab\ncd\nef", alignment, font);
        runtime.WidthUnits = DimensionUnitType.RelativeToChildren;
        runtime.Width = 0;
        runtime.Rotation = rotation;
        runtime.LetterSpacing = 2;
        Text text = (Text)runtime.RenderableComponent!;
        text.HasDropshadow = true;
        text.DropshadowOffsetX = 1;
        text.DropshadowOffsetY = 1;
        SpriteRenderer spriteRenderer = new() { CurrentZoom = 1 };

        return SpriteSubmissions.Record(spriteRenderer, () =>
        {
            if (clipped)
            {
                text.DrawCharacterByCharacterForTests(spriteRenderer, visibleTop: 12, visibleBottom: 1000);
            }
            else
            {
                text.DrawCharacterByCharacterForTests(spriteRenderer);
            }
        });
    }

    private static TextRuntime CreateRuntime(string markup, HorizontalAlignment alignment, BitmapFont font)
    {
        TextRuntime runtime = new();
        runtime.WidthUnits = DimensionUnitType.Absolute;
        runtime.Width = 100;
        runtime.HorizontalAlignment = alignment;
        Text text = (Text)runtime.RenderableComponent!;
        text.BitmapFont = font;
        runtime.Text = markup;
        return runtime;
    }

    // Every printable character is the same 6x8 glyph, advancing 7.
    private static BitmapFont CreateFont()
    {
        System.Text.StringBuilder builder = new();
        builder.AppendLine("info face=\"Stub\" size=-10 bold=0 italic=0 charset=\"\" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0");
        builder.AppendLine("common lineHeight=10 base=8 scaleW=512 scaleH=512 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4");
        builder.AppendLine("page id=0 file=\"x.png\"");
        builder.AppendLine($"chars count={'~' - ' ' + 1}");
        for (char c = ' '; c <= '~'; c++)
        {
            int glyphWidth = c == ' ' ? 0 : 6;
            int glyphHeight = c == ' ' ? 0 : 8;
            builder.AppendLine($"char id={(int)c} x={(c - ' ') * 6} y=0 width={glyphWidth} height={glyphHeight} xoffset=0 yoffset=2 xadvance=7 page=0 chnl=15");
        }

        Texture2D placeholderTexture = (Texture2D)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Texture2D));
        BitmapFont font = new BitmapFont(placeholderTexture, builder.ToString());
        font.SetFontPattern(512, 512);
        return font;
    }
}
