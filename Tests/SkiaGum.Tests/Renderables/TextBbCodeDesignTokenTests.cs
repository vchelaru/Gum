using Gum.DataTypes;
using Gum.GueDeriving;
using GumRuntime;
using Shouldly;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace SkiaGum.Tests.Renderables;

/// <summary>
/// #6672: SkiaGum resolves design token tag values and [Typography] through the same expansion as MonoGame/Raylib
/// (MonoGameGum.Tests TextRuntimeBbCodeDesignTokenTests).
/// </summary>
public class TextBbCodeDesignTokenTests : IDisposable
{
    private const string TokenJson = """
        {
          "colors": { "level": { "$type": "color", "$value": "#336699" } },
          "typography": {
            "title": {
              "$type": "typography",
              "$value": {
                "fontFamily": ["Verdana"],
                "fontSize": { "value": 40, "unit": "px" },
                "fontWeight": 700,
                "letterSpacing": { "value": 0, "unit": "px" },
                "lineHeight": 1
              }
            }
          }
        }
        """;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "Gum6672_" + Guid.NewGuid().ToString("N"));

    public TextBbCodeDesignTokenTests()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "Design.tokens.json"), TokenJson);
        DesignTokenFileSet files = new DesignTokenFileSet(new GumProjectSave(),
            new[] { new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" } }, "test", _directory);
        DesignTokenFileSet.CustomGetCurrent = () => files;
    }

    public void Dispose()
    {
        DesignTokenFileSet.CustomGetCurrent = null;
        try { Directory.Delete(_directory, true); } catch { }
    }

    private static IReadOnlyList<Text.StyledTextRun> RunsOf(string markup)
    {
        TextRuntime textRuntime = new();
        textRuntime.Text = markup;
        return ((Text)textRuntime.RenderableComponent).GetStyledRuns();
    }

    [Fact]
    public void Text_ColorAndTypographyTokens_StyleTheRunLikeTheWrittenValues()
    {
        IReadOnlyList<Text.StyledTextRun> tokens =
            RunsOf("a[Color={Design:colors.level}][Typography={Design:typography.title}]b[/Typography][/Color]c");
        IReadOnlyList<Text.StyledTextRun> literal =
            RunsOf("a[Color=0xFF336699][Font=Verdana][FontSize=40][IsBold=true]b[/IsBold][/FontSize][/Font][/Color]c");

        tokens[1].Text.ShouldBe("b");
        tokens[1].Style.TextColor.ShouldBe(new SKColor(0x33, 0x66, 0x99, 255));
        tokens[1].Style.FontFamily.ShouldBe(literal[1].Style.FontFamily);
        tokens[1].Style.FontSize.ShouldBe(literal[1].Style.FontSize);
        tokens[1].Style.FontWeight.ShouldBe(literal[1].Style.FontWeight);
        tokens[1].Style.FontWeight.ShouldBeGreaterThan(tokens[0].Style.FontWeight);
    }
}
