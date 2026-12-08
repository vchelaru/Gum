using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// #6672: a BBCode tag value can be a design token ([Color={Design:colors.level}]), and [Typography={Design:x}]
// applies a typography token's Font, FontSize and IsBold to its run. Each token markup must produce the same runs
// as the markup with the token's value written out.
public class TextRuntimeBbCodeDesignTokenTests : BaseTestClass
{
    private const string FontData =
@"info face=""Arial"" size=-18 bold=0 italic=0 charset="""" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0
common lineHeight=20 base=20 scaleW=256 scaleH=256 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4
page id=0 file=""x.png""
chars count=2
char id=32 x=0 y=0 width=10 height=13 xoffset=0 yoffset=4 xadvance=10 page=0 chnl=15
char id=97 x=0 y=0 width=10 height=13 xoffset=0 yoffset=4 xadvance=10 page=0 chnl=15
";

    private const string TokenJson = """
        {
          "colors": { "level": { "$type": "color", "$value": "#336699" } },
          "size": { "big": { "$type": "dimension", "$value": { "value": 30, "unit": "px" } } },
          "count": { "$type": "number", "$value": 128 },
          "family": { "$type": "fontFamily", "$value": ["Verdana", "Arial"] },
          "weight": { "$type": "fontWeight", "$value": 700 },
          "flag": { "$type": "boolean", "$value": true },
          "typography": {
            "title": {
              "$type": "typography",
              "$value": {
                "fontFamily": ["Verdana"],
                "fontSize": { "value": 40, "unit": "px" },
                "fontWeight": 700,
                "letterSpacing": { "value": 2, "unit": "px" },
                "lineHeight": 1.5
              }
            }
          }
        }
        """;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "Gum6672_" + Guid.NewGuid().ToString("N"));
    private readonly IInMemoryFontCreator? _previousCreator;
    private readonly RecordingFontCreator _creator = new RecordingFontCreator();

    private class RecordingFontCreator : IInMemoryFontCreator
    {
        public List<string> RequestedFiles { get; } = new List<string>();

        public BitmapFont? TryCreateFont(BmfcSave bmfcSave)
        {
            RequestedFiles.Add(bmfcSave.FontCacheFileName);
            BitmapFont font = new BitmapFont((Texture2D)null!, FontData);
            font.SetFontPattern(256, 256);
            return font;
        }
    }

    public TextRuntimeBbCodeDesignTokenTests()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "Design.tokens.json"), TokenJson);
        GumProjectSave project = new GumProjectSave();
        DesignTokenFileSet files = new DesignTokenFileSet(project,
            new[] { new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" } }, "test", _directory);
        DesignTokenFileSet.CustomGetCurrent = () => files;

        _previousCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _creator;
    }

    public override void Dispose()
    {
        DesignTokenFileSet.CustomGetCurrent = null;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _previousCreator;
        try { Directory.Delete(_directory, true); } catch { }
        base.Dispose();
    }

    private static string Describe(TextRuntime textRuntime)
    {
        Text text = (Text)textRuntime.RenderableComponent!;
        IEnumerable<string> runs = text.InlineVariables
            .Select(v => $"{v.VariableName}|{v.StartIndex}|{v.CharacterCount}|{(v.Value is BitmapFont ? "BitmapFont" : v.Value?.ToString())}")
            .OrderBy(item => item, StringComparer.Ordinal);
        return text.RawText + "\n" + string.Join("\n", runs);
    }

    private static string Describe(string markup)
    {
        TextRuntime textRuntime = new();
        textRuntime.Text = markup;
        return Describe(textRuntime);
    }

    [Theory]
    [InlineData("[Color={Design:colors.level}]a[/Color]", "[Color=0xFF336699]a[/Color]")]
    [InlineData("[Color= {Design:colors.level} ]a[/Color]", "[Color=0xFF336699]a[/Color]")]
    [InlineData("[Red={Design:count}]a[/Red]", "[Red=128]a[/Red]")]
    [InlineData("[FontScale={Design:size.big}]a[/FontScale]", "[FontScale=30]a[/FontScale]")]
    [InlineData("[FontSize={Design:size.big}]a[/FontSize]", "[FontSize=30]a[/FontSize]")]
    [InlineData("[Font={Design:family}]a[/Font]", "[Font=Verdana]a[/Font]")]
    [InlineData("[IsBold={Design:weight}]a[/IsBold]", "[IsBold=true]a[/IsBold]")]
    [InlineData("[IsItalic={Design:flag}]a[/IsItalic]", "[IsItalic=true]a[/IsItalic]")]
    [InlineData("[color={Design:colors.level}]a[/color]", "[Color=0xFF336699]a[/Color]")]
    public void Text_TagValueToken_AppliesLikeTheWrittenValue(string tokenMarkup, string literalMarkup)
    {
        Describe(tokenMarkup).ShouldBe(Describe(literalMarkup));
    }

    [Fact]
    public void Text_TypographyToken_AppliesFontSizeAndBold()
    {
        Describe("x[Typography={Design:typography.title}]a[/Typography]x").ShouldBe(
            Describe("x[Font=Verdana][FontSize=40][IsBold=true]a[/IsBold][/FontSize][/Font]x"));
    }

    [Fact]
    public void Text_TypographyToken_RequestsItsFont()
    {
        TextRuntime textRuntime = new();
        textRuntime.Font = "Arial";
        textRuntime.FontSize = 18;
        _creator.RequestedFiles.Clear();

        textRuntime.Text = "[Typography={Design:typography.title}]a[/Typography]";

        _creator.RequestedFiles.ShouldContain(BmfcSave.GetFontCacheFileNameFor(
            fontSize: 40, fontName: "Verdana", outline: 0, useFontSmoothing: true,
            isItalic: false, isBold: true, fontFilePath: null));
    }

    [Theory]
    [InlineData("[Color={Design:colors.missing}]a[/Color]")]
    [InlineData("[Color={Nope:colors.level}]a[/Color]")]
    [InlineData("[Color={Design:size.big}]a[/Color]")]
    [InlineData("[Font={Design:colors.missing}]a[/Font]")]
    [InlineData("[FontSize={Design:family}]a[/FontSize]")]
    [InlineData("[Typography={Design:colors.level}]a[/Typography]")]
    [InlineData("[Typography=title]a[/Typography]")]
    public void Text_UnresolvableToken_StylesNothing(string markup)
    {
        Describe(markup).ShouldBe(Describe("a"));
    }

    [Fact]
    public void Text_TokenWithNoTokenFiles_StylesNothing()
    {
        DesignTokenFileSet.CustomGetCurrent = null;

        Describe("[Color={Design:colors.level}]a[/Color]").ShouldBe(Describe("a"));
    }

    [Fact]
    public void Text_SameTokenStringSetAfterTheTokenSourceChanged_ParsesAgain()
    {
        TextRuntime textRuntime = new();
        textRuntime.WidthUnits = DimensionUnitType.Absolute;
        textRuntime.Width = 300;
        const string markup = "[Color={Design:colors.level}]a[/Color]";
        textRuntime.Text = markup;
        textRuntime.UpdateLayout();
        Describe(textRuntime).ShouldBe(Describe("[Color=0xFF336699]a[/Color]"));
        Func<DesignTokenFileSet?>? installed = DesignTokenFileSet.CustomGetCurrent;

        DesignTokenFileSet.CustomGetCurrent = null;
        textRuntime.Text = markup;

        Describe(textRuntime).ShouldBe(Describe("a"));
        DesignTokenFileSet.CustomGetCurrent = installed;
    }
}
