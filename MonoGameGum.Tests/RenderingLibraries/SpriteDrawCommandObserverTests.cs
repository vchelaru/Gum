using Gum.GueDeriving;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using Xunit.Abstractions;
using Color = System.Drawing.Color;
using Rectangle = System.Drawing.Rectangle;
using Text = RenderingLibrary.Graphics.Text;
using Vector2 = System.Numerics.Vector2;

namespace MonoGameGum.Tests.RenderingLibraries;

/// <summary>
/// The draw-command seam the rendering optimizations are checked against: each texture draw reaches
/// <see cref="SpriteRenderer.DrawCommandObserver"/> with every argument the SpriteBatch would get, in order.
/// </summary>
public class SpriteDrawCommandObserverTests : BaseTestClass
{
    private readonly ITestOutputHelper _output;

    public SpriteDrawCommandObserverTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private static Texture2D MakeTexture(int width, int height)
    {
        Type type = typeof(Texture2D);
        Texture2D texture = (Texture2D)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        type.GetField("width", flags)!.SetValue(texture, width);
        type.GetField("height", flags)!.SetValue(texture, height);
        return texture;
    }

    // Every printable character is the same 6x8 glyph, advancing 7.
    private static BitmapFont CreateFont(Texture2D texture)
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

        BitmapFont font = new BitmapFont(texture, builder.ToString());
        font.SetFontPattern(512, 512);
        return font;
    }

    [Fact]
    public void Text_DrawnWithBothObservers_ReportsTheSameDrawsToEach()
    {
        Texture2D texture = MakeTexture(512, 512);
        TextRuntime runtime = new();
        runtime.Width = 200;
        runtime.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
        runtime.Red = 10;
        runtime.Green = 20;
        runtime.Blue = 30;
        Text text = (Text)runtime.RenderableComponent!;
        text.BitmapFont = CreateFont(texture);
        runtime.Text = "ab\ncd";
        SpriteRenderer spriteRenderer = new() { CurrentZoom = 1 };
        List<(Vector2 position, Vector2 scale, Rectangle? source)> observed = new();
        List<Color> colors = new();
        spriteRenderer.DrawObserver = (position, scale, source) => observed.Add((position, scale, source));
        spriteRenderer.DrawColorObserver = colors.Add;

        List<SpriteDrawCommand> commands = SpriteSubmissions.Record(spriteRenderer,
            () => text.DrawCharacterByCharacterForTests(spriteRenderer));

        _output.WriteLine(SpriteSubmissions.CoveredFields);
        commands.Select(command => (command.Position, command.Scale, command.SourceRectangle)).ShouldBe(observed);
        commands.Select(command => command.Color).ShouldBe(colors);
        // The line break is submitted too, as an empty source rectangle.
        commands.Count(command => command.SourceRectangle!.Value.Width == 0).ShouldBe(1, string.Join("\n", commands));
        commands.Where(command => command.SourceRectangle!.Value.Width > 0)
            .ShouldAllBe(command => ReferenceEquals(command.Texture, texture));
        commands.Where(command => command.SourceRectangle!.Value.Width > 0)
            .Select(command => command.SourceRectangle!.Value.X)
            .ShouldBe(new[] { ('a' - ' ') * 6, ('b' - ' ') * 6, ('c' - ' ') * 6, ('d' - ' ') * 6 });
        commands.ShouldAllBe(command => command.DestinationRectangle == null);
        commands.ShouldAllBe(command => command.Color == Color.FromArgb(255, 10, 20, 30));
    }

    [Fact]
    public void NineSlice_Render_SubmitsEverySectionOnItsTexture()
    {
        Texture2D texture = MakeTexture(12, 12);
        NineSlice nineSlice = new() { Width = 40, Height = 30 };
        nineSlice.SetSingleTexture(texture);
        SpriteRenderer spriteRenderer = SystemManagers.Default.Renderer.SpriteRenderer;

        List<SpriteDrawCommand> commands = SpriteSubmissions.Record(spriteRenderer,
            () => nineSlice.Render(SystemManagers.Default));

        commands.Count.ShouldBe(9);
        SpriteSubmissions.TextureRuns(commands).ShouldBe(1);
        commands.Select(command => command.SourceRectangle!.Value).ShouldBe(new[]
        {
            nineSlice.GetSection(NineSliceSections.TopLeft).SourceRectangle!.Value,
            nineSlice.GetSection(NineSliceSections.Top).SourceRectangle!.Value,
            nineSlice.GetSection(NineSliceSections.TopRight).SourceRectangle!.Value,
            nineSlice.GetSection(NineSliceSections.Left).SourceRectangle!.Value,
            nineSlice.GetSection(NineSliceSections.Center).SourceRectangle!.Value,
            nineSlice.GetSection(NineSliceSections.Right).SourceRectangle!.Value,
            nineSlice.GetSection(NineSliceSections.BottomLeft).SourceRectangle!.Value,
            nineSlice.GetSection(NineSliceSections.Bottom).SourceRectangle!.Value,
            nineSlice.GetSection(NineSliceSections.BottomRight).SourceRectangle!.Value,
        }, ignoreOrder: true);
        spriteRenderer.DrawCommandObserver.ShouldBeNull();
    }

    [Fact]
    public void DestinationRectangleDraw_IsReportedWithItsRectangleAndNoPosition()
    {
        Texture2D texture = MakeTexture(8, 8);
        SpriteRenderer spriteRenderer = new() { CurrentZoom = 1 };
        Rectangle destination = new(3, 4, 50, 60);
        Rectangle source = new(1, 2, 5, 6);

        List<SpriteDrawCommand> commands = SpriteSubmissions.Record(spriteRenderer,
            () => spriteRenderer.Draw(texture, destination, source, Color.Red, objectRequestingChange: null!));

        commands.ShouldBe(new[]
        {
            new SpriteDrawCommand(texture, default, destination, source, Color.Red, 0, default, default, SpriteEffects.None, 0),
        });
    }

    [Fact]
    public void TextureRuns_CountsEachChangeOfTexture()
    {
        Texture2D first = MakeTexture(8, 8);
        Texture2D second = MakeTexture(8, 8);
        SpriteRenderer spriteRenderer = new() { CurrentZoom = 1 };
        Rectangle rectangle = new(0, 0, 8, 8);

        List<SpriteDrawCommand> commands = SpriteSubmissions.Record(spriteRenderer, () =>
        {
            spriteRenderer.Draw(first, rectangle, rectangle, Color.White, objectRequestingChange: null!);
            spriteRenderer.Draw(first, rectangle, rectangle, Color.White, objectRequestingChange: null!);
            spriteRenderer.Draw(second, rectangle, rectangle, Color.White, objectRequestingChange: null!);
            spriteRenderer.Draw(first, rectangle, rectangle, Color.White, objectRequestingChange: null!);
        });

        SpriteSubmissions.TextureRuns(commands).ShouldBe(3);
        SpriteSubmissions.TextureRuns(new List<SpriteDrawCommand>()).ShouldBe(0);
    }
}
