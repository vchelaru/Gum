using System;
using System.Collections.Generic;
using Gum.DataTypes;
using Gum.GueDeriving;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;
using Text = RenderingLibrary.Graphics.Text;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Issue #8998: a rotated Text draws like the unrotated one turned as a whole about its origin (its
/// top-left): same line spacing, same per-line alignment, and every glyph the same size. Each test draws
/// the Text unrotated and rotated and checks every glyph of the rotated draw against the unrotated glyph
/// turned counterclockwise about the origin.
/// </summary>
public class TextRotatedLinesDrawTests : BaseTestClass
{
    const float OriginX = 200;
    const float OriginY = 300;

    record struct Glyph(float X, float Y, float ScaleX, float ScaleY, int SourceWidth, int SourceHeight);

    static TextRuntime CreateRuntime(string text, HorizontalAlignment horizontalAlignment, VerticalAlignment verticalAlignment,
        float lineHeightMultiplier, float rotation, int outline = 0)
    {
        TextRuntime runtime = new();
        runtime.X = OriginX;
        runtime.Y = OriginY;
        runtime.WidthUnits = DimensionUnitType.Absolute;
        runtime.Width = 120;
        runtime.HeightUnits = DimensionUnitType.Absolute;
        runtime.Height = 90;
        runtime.HorizontalAlignment = horizontalAlignment;
        runtime.VerticalAlignment = verticalAlignment;
        runtime.LineHeightMultiplier = lineHeightMultiplier;
        ((Text)runtime.RenderableComponent!).BitmapFont = CreateStubFont(outline);
        runtime.Text = text;
        runtime.Rotation = rotation;
        return runtime;
    }

    static List<Glyph> Draw(TextRuntime runtime, TextRenderingPositionMode positionMode, float zoom)
    {
        Text text = (Text)runtime.RenderableComponent!;
        SpriteRenderer spriteRenderer = new() { CurrentZoom = zoom };
        List<Glyph> glyphs = new();
        spriteRenderer.DrawCommandObserver = command => glyphs.Add(new Glyph(command.Position.X, command.Position.Y,
            command.Scale.X, command.Scale.Y, command.SourceRectangle?.Width ?? 0, command.SourceRectangle?.Height ?? 0));
        text.OverrideTextRenderingPositionMode = positionMode;
        text.DrawCharacterByCharacterForTests(spriteRenderer);
        return glyphs;
    }

    // Where a point of the unrotated draw lands when the Text turns counterclockwise by degrees about its origin.
    static (float X, float Y) Turn(float x, float y, float degrees)
    {
        double radians = degrees * Math.PI / 180;
        float dx = x - OriginX;
        float dy = y - OriginY;
        float cos = (float)Math.Cos(radians);
        float sin = (float)Math.Sin(radians);
        // Screen Y points down, so a counterclockwise turn maps (1, 0) to (cos, -sin).
        return (OriginX + dx * cos + dy * sin, OriginY - dx * sin + dy * cos);
    }

    // The differences between the rotated draw and the unrotated draw turned by rotation, empty when they match.
    // A snapped glyph can round a half pixel the other way once turned, so positions get one screen pixel of
    // slack; sizes must match exactly. Glyphs with nothing to draw (a space) have no size to compare.
    static List<string> Compare(List<Glyph> unrotated, List<Glyph> rotated, float rotation, float zoom)
    {
        List<string> problems = new();
        if (rotated.Count != unrotated.Count)
        {
            problems.Add($"{rotated.Count} glyphs drawn, expected {unrotated.Count}");
            return problems;
        }
        float positionTolerance = 1.01f / zoom;
        for (int i = 0; i < unrotated.Count; i++)
        {
            (float x, float y) = Turn(unrotated[i].X, unrotated[i].Y, rotation);
            if (Math.Abs(rotated[i].X - x) > positionTolerance || Math.Abs(rotated[i].Y - y) > positionTolerance)
            {
                problems.Add($"glyph {i} at ({rotated[i].X}, {rotated[i].Y}), expected ({x}, {y})");
            }
            bool drawsSomething = unrotated[i].SourceWidth > 0 && unrotated[i].SourceHeight > 0;
            if (drawsSomething && (Math.Abs(rotated[i].ScaleX - unrotated[i].ScaleX) > 0.001f ||
                Math.Abs(rotated[i].ScaleY - unrotated[i].ScaleY) > 0.001f))
            {
                problems.Add($"glyph {i} scaled ({rotated[i].ScaleX}, {rotated[i].ScaleY}), expected ({unrotated[i].ScaleX}, {unrotated[i].ScaleY})");
            }
        }
        return problems;
    }

    [Fact]
    public void Draw_Rotated90CenteredLines_KeepsEveryGlyphItsSize()
    {
        // The reported case: centered lines of glyphs taller than they are wide, turned a quarter.
        // 'A' is 8 wide and 7 tall, so a swapped size draws it 7 by 8.
        string lines = "AVAVA AV\nA\nAV AVAV\nVA";

        List<Glyph> unrotated = Draw(CreateRuntime(lines, HorizontalAlignment.Center, VerticalAlignment.Top, 1, 0),
            TextRenderingPositionMode.SnapToPixel, zoom: 1);
        List<Glyph> rotated = Draw(CreateRuntime(lines, HorizontalAlignment.Center, VerticalAlignment.Top, 1, 90),
            TextRenderingPositionMode.SnapToPixel, zoom: 1);

        Compare(unrotated, rotated, 90, zoom: 1).ShouldBeEmpty();
    }

    [Fact]
    public void Draw_UnrotatedTextInRotatedParent_MatchesTextRotatedItself()
    {
        string lines = "AVAVA AV\nA\nAV AVAV\nVA";
        List<Glyph> self = Draw(CreateRuntime(lines, HorizontalAlignment.Center, VerticalAlignment.Top, 1, 90),
            TextRenderingPositionMode.SnapToPixel, zoom: 1);

        ContainerRuntime parent = new() { X = OriginX, Y = OriginY, Rotation = 90 };
        TextRuntime child = CreateRuntime(lines, HorizontalAlignment.Center, VerticalAlignment.Top, 1, 0);
        child.X = 0;
        child.Y = 0;
        parent.AddChild(child);
        List<Glyph> inParent = Draw(child, TextRenderingPositionMode.SnapToPixel, zoom: 1);

        // Rotation 0 compares the two draws as they are.
        Compare(self, inParent, 0, zoom: 1).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(90f)]
    [InlineData(270f)]
    [InlineData(45f)]
    public void Draw_RotatedOutlineFont_MatchesTheUnrotatedDrawTurned(float rotation)
    {
        // An outline font starts each line its thickness in, which must turn with the line.
        string lines = "AVAVA AV\nA\nAV AVAV\nVA";
        List<Glyph> unrotated = Draw(CreateRuntime(lines, HorizontalAlignment.Center, VerticalAlignment.Center, 1.9f, 0, outline: 3),
            TextRenderingPositionMode.SnapToPixel, zoom: 1);
        List<Glyph> rotated = Draw(CreateRuntime(lines, HorizontalAlignment.Center, VerticalAlignment.Center, 1.9f, rotation, outline: 3),
            TextRenderingPositionMode.SnapToPixel, zoom: 1);

        Compare(unrotated, rotated, rotation, zoom: 1).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(90f)]
    [InlineData(45f)]
    public void Draw_RotatedDropshadow_MatchesTheUnrotatedDrawTurned(float rotation)
    {
        // The shadow's offset is part of the drawing, so it turns with the text.
        string lines = "AVAVA AV\nA\nAV AVAV\nVA";
        List<Glyph> unrotated = Draw(WithDropshadow(CreateRuntime(lines, HorizontalAlignment.Center, VerticalAlignment.Top, 1, 0)),
            TextRenderingPositionMode.SnapToPixel, zoom: 1);
        List<Glyph> rotated = Draw(WithDropshadow(CreateRuntime(lines, HorizontalAlignment.Center, VerticalAlignment.Top, 1, rotation)),
            TextRenderingPositionMode.SnapToPixel, zoom: 1);

        Compare(unrotated, rotated, rotation, zoom: 1).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(180f, 0)]
    [InlineData(270f, 0)]
    [InlineData(-90f, 0)]
    [InlineData(-45f, 0)]
    [InlineData(90f, 3)]
    public void Draw_RotatedDropshadow_OtherAnglesAndOutline_MatchTheUnrotatedDrawTurned(float rotation, int outline)
    {
        string lines = "AVAVA AV\nA\nAV AVAV\nVA";
        List<Glyph> unrotated = Draw(WithDropshadow(CreateRuntime(lines, HorizontalAlignment.Center, VerticalAlignment.Center, 1.9f, 0, outline)),
            TextRenderingPositionMode.SnapToPixel, zoom: 1);
        List<Glyph> rotated = Draw(WithDropshadow(CreateRuntime(lines, HorizontalAlignment.Center, VerticalAlignment.Center, 1.9f, rotation, outline)),
            TextRenderingPositionMode.SnapToPixel, zoom: 1);

        Compare(unrotated, rotated, rotation, zoom: 1).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(90f)]
    [InlineData(-45f)]
    public void Draw_RotatedDropshadowWithStyledRun_MatchesTheUnrotatedDrawTurned(float rotation)
    {
        // A styled run draws through the inline-variable path, both for its own line and the plain lines around it.
        string lines = "AVAVA AV\nA\nAV AVAV\nVA";
        List<Glyph> unrotated = Draw(WithColorRun(WithDropshadow(CreateRuntime(lines, HorizontalAlignment.Left, VerticalAlignment.Top, 1, 0))),
            TextRenderingPositionMode.SnapToPixel, zoom: 1);
        List<Glyph> rotated = Draw(WithColorRun(WithDropshadow(CreateRuntime(lines, HorizontalAlignment.Left, VerticalAlignment.Top, 1, rotation))),
            TextRenderingPositionMode.SnapToPixel, zoom: 1);

        Compare(unrotated, rotated, rotation, zoom: 1).ShouldBeEmpty();
    }

    [Fact]
    public void Draw_DropshadowInRotatedParent_MatchesTheUnrotatedDrawTurned()
    {
        string lines = "AVAVA AV\nA\nAV AVAV\nVA";
        List<Glyph> unrotated = Draw(WithDropshadow(CreateRuntime(lines, HorizontalAlignment.Center, VerticalAlignment.Top, 1, 0)),
            TextRenderingPositionMode.SnapToPixel, zoom: 1);

        ContainerRuntime parent = new() { X = OriginX, Y = OriginY, Rotation = 90 };
        TextRuntime child = WithDropshadow(CreateRuntime(lines, HorizontalAlignment.Center, VerticalAlignment.Top, 1, 0));
        child.X = 0;
        child.Y = 0;
        parent.AddChild(child);
        List<Glyph> inParent = Draw(child, TextRenderingPositionMode.SnapToPixel, zoom: 1);

        Compare(unrotated, inParent, 90, zoom: 1).ShouldBeEmpty();
    }

    // Colors "VAV" on the first line, like [Color=Red]VAV[/Color].
    static TextRuntime WithColorRun(TextRuntime runtime)
    {
        Text text = (Text)runtime.RenderableComponent!;
        text.InlineVariables.Add(new InlineVariable
        {
            VariableName = "Color",
            Value = System.Drawing.Color.Red,
            StartIndex = 1,
            CharacterCount = 3
        });
        return runtime;
    }

    static TextRuntime WithDropshadow(TextRuntime runtime)
    {
        Text text = (Text)runtime.RenderableComponent!;
        text.BitmapFont!.ShadowFont = CreateStubFont();
        text.HasDropshadow = true;
        text.DropshadowOffsetX = 3;
        text.DropshadowOffsetY = 5;
        return runtime;
    }

    [Fact]
    public void Draw_Rotated_MatchesTheUnrotatedDrawTurnedAboutTheOrigin()
    {
        // Every rotation x alignment x line count x line height x position mode x zoom.
        float[] rotations = { 90, 180, 270, -90, 45 };
        HorizontalAlignment[] horizontals = { HorizontalAlignment.Left, HorizontalAlignment.Center, HorizontalAlignment.Right };
        VerticalAlignment[] verticals = { VerticalAlignment.Top, VerticalAlignment.Center, VerticalAlignment.Bottom };
        string[] texts = { "AVAVA", "AVAVA AV\nA\nAV AVAV\nVA" };
        float[] lineHeights = { 1, 1.9f };
        TextRenderingPositionMode[] positionModes = { TextRenderingPositionMode.SnapToPixel, TextRenderingPositionMode.FreeFloating };
        float[] zooms = { 1, 2 };

        List<string> failures = new();
        int index = 0;
        foreach (float rotation in rotations)
        foreach (HorizontalAlignment horizontal in horizontals)
        foreach (VerticalAlignment vertical in verticals)
        foreach (string text in texts)
        foreach (float lineHeight in lineHeights)
        foreach (TextRenderingPositionMode positionMode in positionModes)
        foreach (float zoom in zooms)
        {
            if (!SweepScale.Includes(index++))
            {
                continue;
            }
            List<Glyph> unrotated = Draw(CreateRuntime(text, horizontal, vertical, lineHeight, 0), positionMode, zoom);
            List<Glyph> rotated = Draw(CreateRuntime(text, horizontal, vertical, lineHeight, rotation), positionMode, zoom);
            foreach (string problem in Compare(unrotated, rotated, rotation, zoom))
            {
                failures.Add($"rotation {rotation}, {horizontal}/{vertical}, {text.Split('\n').Length} line(s), " +
                    $"line height {lineHeight}, {positionMode}, zoom {zoom}: {problem}");
            }
        }

        failures.ShouldBeEmpty();
    }

    // 'A' is 8 wide and 7 tall, 3 below the line top; 'V' is 8 wide and 10 tall. Both advance 10 with xoffset 1.
    // Space advances 5 and draws nothing. Line height 12. outline is the font's outline thickness.
    static BitmapFont CreateStubFont(int outline = 0)
    {
        string data =
$"info face=\"Stub\" size=-12 bold=0 italic=0 charset=\"\" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline={outline}\n" +
"common lineHeight=12 base=10 scaleW=256 scaleH=256 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4\n" +
"page id=0 file=\"x.png\"\n" +
"chars count=3\n" +
"char id=32 x=0 y=0 width=0 height=0 xoffset=0 yoffset=0  xadvance=5 page=0 chnl=15\n" +
"char id=65 x=10 y=0 width=8 height=7 xoffset=1 yoffset=3  xadvance=10 page=0 chnl=15\n" +
"char id=86 x=40 y=0 width=8 height=10 xoffset=1 yoffset=0  xadvance=10 page=0 chnl=15\n";
        Texture2D placeholderTexture = (Texture2D)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Texture2D));
        BitmapFont font = new BitmapFont(placeholderTexture, data);
        font.SetFontPattern(256, 256);
        return font;
    }
}
