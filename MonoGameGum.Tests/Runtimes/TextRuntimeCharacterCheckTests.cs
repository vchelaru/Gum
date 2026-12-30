using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// When a Text looks for characters its font lacks, to grow or report them: the "..." of a cut text (#10029),
// and Font and Text changed together while layout is suspended (#10039).
// Reports are deduplicated per font across every Text, so each test uses its own font names.
public class TextRuntimeCharacterCheckTests : BaseTestClass
{
    private readonly bool _savedGrowth = TextRuntime.UseAutomaticFontGrowth;
    private readonly bool _savedOversampling = TextRuntime.UseFontOversampling;
    private readonly IInMemoryFontCreator? _savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
    private readonly FontFileStubCreator _creator = new();
    private readonly List<string> _messages = new();

    public TextRuntimeCharacterCheckTests()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _creator;
        CustomSetPropertyOnRenderable.PropertyAssignmentError += _messages.Add;
    }

    public override void Dispose()
    {
        CustomSetPropertyOnRenderable.PropertyAssignmentError -= _messages.Add;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _savedCreator;
        TextRuntime.UseAutomaticFontGrowth = _savedGrowth;
        TextRuntime.UseFontOversampling = _savedOversampling;
        base.Dispose();
    }

    [Fact]
    public void Ellipsis_WhenTheFontLacksThePeriod_IsGrownAndMeasuredWithTheGrownGlyph()
    {
        TextRuntime.UseAutomaticFontGrowth = true;
        TextRuntime textRuntime = NewOneLineText("EllipsisGrow");

        textRuntime.Text = "AB AB AB AB AB";

        Text text = (Text)textRuntime.RenderableComponent;
        text.WrappedText.ShouldHaveSingleItem().ShouldEndWith("...");
        text.BitmapFont.HasCharacter('.').ShouldBeTrue();
        text.WrappedTextWidth.ShouldBeLessThanOrEqualTo(textRuntime.Width,
            "because the line is cut again with the period's own width, which is wider than the '?' it replaced");
        _messages.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Ellipsis_WhenTheTextIsNotCut_NeitherGrowsNorReportsThePeriod(bool growth)
    {
        TextRuntime.UseAutomaticFontGrowth = growth;
        TextRuntime textRuntime = NewOneLineText("EllipsisUncut" + growth);

        textRuntime.Text = "AB";

        ((Text)textRuntime.RenderableComponent).BitmapFont.HasCharacter('.').ShouldBeFalse();
        _messages.ShouldBeEmpty();
    }

    [Fact]
    public void Ellipsis_WhenOversampled_IsGrownIntoTheMeasurementAndTheDisplayFont()
    {
        TextRuntime.UseAutomaticFontGrowth = true;
        TextRuntime.UseFontOversampling = true;
        TextRuntime textRuntime = NewOneLineText("EllipsisOversampled");
        textRuntime.Text = "AB";
        textRuntime.RegenerateOversampledFont(2).ShouldBeTrue();
        Text text = (Text)textRuntime.RenderableComponent;
        text.MeasurementFont.ShouldNotBeNull();

        textRuntime.Text = "AB AB AB AB AB";

        text.MeasurementFont!.HasCharacter('.').ShouldBeTrue();
        text.BitmapFont.HasCharacter('.').ShouldBeTrue();

        textRuntime.RegenerateOversampledFont(3).ShouldBeTrue();
        text.BitmapFont.HasCharacter('.').ShouldBeTrue("because a font made for another zoom gets the grown period too");

        textRuntime.Font = "EllipsisOversampledOther";
        text.BitmapFont.HasCharacter('.').ShouldBeTrue("because the text is still cut in its new font");
    }

    [Fact]
    public void Ellipsis_WhenTheFontLacksThePeriodAndGrowthIsOff_ReportsItOnce()
    {
        TextRuntime.UseAutomaticFontGrowth = false;
        TextRuntime textRuntime = NewOneLineText("EllipsisReport");

        textRuntime.Text = "AB AB AB AB AB";
        textRuntime.Text = "AB AB AB AB AB AB";

        _messages.ShouldHaveSingleItem().ShouldContain("'.' (U+002E)");
    }

    [Fact]
    public void Ellipsis_WhenTheFontFileHasNoPeriod_ReportsItOnce()
    {
        TextRuntime.UseAutomaticFontGrowth = true;
        _creator.FontFiles["EllipsisNoPeriod"] = "AB";
        TextRuntime textRuntime = NewOneLineText("EllipsisNoPeriod");

        textRuntime.Text = "AB AB AB AB AB";
        textRuntime.Text = "AB AB AB AB AB AB";

        _messages.ShouldHaveSingleItem().ShouldContain("cannot render");
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(false, false, false)]
    public void FontAndText_ChangedWhileLayoutIsSuspended_AreCheckedOnlyTogether(bool isFontFirst, bool growth, bool isGlobal)
    {
        TextRuntime.UseAutomaticFontGrowth = growth;
        string oldFont = $"SuspendedOld{isFontFirst}{growth}{isGlobal}";
        string newFont = $"SuspendedNew{isFontFirst}{growth}{isGlobal}";
        _creator.FontFiles[oldFont] = "C";
        _creator.FontFiles[newFont] = "D";
        // Growth adds what the font file has. Without it, the characters have to be in the font from the start.
        _creator.BakesWholeFile = !growth;
        TextRuntime textRuntime = NewText(oldFont);
        textRuntime.Text = "C";
        _messages.ShouldBeEmpty();

        ChangeSuspended(textRuntime, isGlobal, () =>
        {
            if (isFontFirst)
            {
                textRuntime.Font = newFont;
                textRuntime.Text = "D";
            }
            else
            {
                textRuntime.Text = "D";
                textRuntime.Font = newFont;
            }
        });

        _messages.ShouldBeEmpty();
        ((Text)textRuntime.RenderableComponent).BitmapFont.HasCharacter('D').ShouldBeTrue();
    }

    // "D" replaces "C" at the same measured size, so nothing but the skipped check asks for a layout.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void Text_ChangedAloneWhileLayoutIsSuspended_IsCheckedOnResume(bool growth, bool isGlobal)
    {
        TextRuntime.UseAutomaticFontGrowth = false;
        TextRuntime textRuntime = NewText($"SuspendedSame{growth}{isGlobal}");
        textRuntime.Text = "C";
        TextRuntime.UseAutomaticFontGrowth = growth;
        _messages.Clear();

        ChangeSuspended(textRuntime, isGlobal, () =>
        {
            textRuntime.Text = "D";
            _messages.ShouldBeEmpty("because the font can still change before the resume");
        });

        ((Text)textRuntime.RenderableComponent).BitmapFont.HasCharacter('D').ShouldBe(growth);
        if (growth)
        {
            _messages.ShouldBeEmpty();
        }
        else
        {
            _messages.ShouldHaveSingleItem().ShouldContain("U+0044");
        }
    }

    [Fact]
    public void Font_ChangedAfterTheOldFontCouldNotGrowACharacter_GrowsItInTheNewFont()
    {
        TextRuntime.UseAutomaticFontGrowth = true;
        _creator.FontFiles["CannotGrow"] = "AB";
        TextRuntime textRuntime = NewText("CannotGrow");
        textRuntime.Text = "D";
        _messages.ShouldHaveSingleItem();

        textRuntime.Font = "CanGrow";

        ((Text)textRuntime.RenderableComponent).BitmapFont.HasCharacter('D').ShouldBeTrue();
        _messages.ShouldHaveSingleItem();
    }

    // The box has to be sized for the grown glyphs, not for what the text measured as while they were missing.
    [Theory]
    [InlineData(30, false)]
    [InlineData(2, false)]
    [InlineData(30, true)]
    [InlineData(2, true)]
    public void Text_ChangedAloneWhileLayoutIsSuspended_IsSizedWithTheGrownGlyphs(int grownWidth, bool isState)
    {
        TextRuntime.UseAutomaticFontGrowth = true;
        TextRuntime textRuntime = NewText($"SuspendedSize{grownWidth}{isState}");
        textRuntime.Text = "C";
        _creator.GrownWidth = grownWidth;

        if (isState)
        {
            textRuntime.ApplyState(NewState(("Text", "DDD")));
        }
        else
        {
            ChangeSuspended(textRuntime, isGlobal: false, () => textRuntime.Text = "DDD");
        }

        Text text = (Text)textRuntime.RenderableComponent;
        text.WrappedText.ShouldHaveSingleItem().ShouldBe("DDD");
        text.WrappedTextWidth.ShouldBe(3 * grownWidth);
        textRuntime.GetAbsoluteWidth().ShouldBe(text.WrappedTextWidth);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void State_WithFontAndText_ChecksThemOnlyTogether(bool growth)
    {
        TextRuntime.UseAutomaticFontGrowth = growth;
        string oldFont = $"StateOld{growth}";
        string newFont = $"StateNew{growth}";
        _creator.FontFiles[oldFont] = "C";
        _creator.FontFiles[newFont] = "D";
        _creator.BakesWholeFile = !growth;
        TextRuntime textRuntime = NewText(oldFont);
        textRuntime.Text = "C";
        _creator.GrowRequests.Clear();

        textRuntime.ApplyState(NewState(("Font", newFont), ("Text", "DDD")));

        _messages.ShouldBeEmpty();
        _creator.GrowRequests.ShouldAllBe(request => request == newFont + ":D");
        Text text = (Text)textRuntime.RenderableComponent;
        text.BitmapFont.HasCharacter('D').ShouldBeTrue();
        textRuntime.GetAbsoluteWidth().ShouldBe(text.WrappedTextWidth);
    }

    // Loading the new font first puts the text back on its old normal font, which must not be checked either.
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(false, false, false)]
    public void FontAndText_ChangedWhileLayoutIsSuspendedAndOversampled_AreCheckedOnlyTogether(bool isFontFirst, bool growth, bool isGlobal)
    {
        TextRuntime.UseAutomaticFontGrowth = growth;
        TextRuntime.UseFontOversampling = true;
        string oldFont = $"OversampledOld{isFontFirst}{growth}{isGlobal}";
        string newFont = $"OversampledNew{isFontFirst}{growth}{isGlobal}";
        _creator.FontFiles[oldFont] = "C";
        _creator.FontFiles[newFont] = "\u0416";
        _creator.BakesWholeFile = !growth;
        TextRuntime textRuntime = NewText(oldFont);
        textRuntime.Text = "C";
        textRuntime.RegenerateOversampledFont(2).ShouldBeTrue();
        _messages.ShouldBeEmpty();
        _creator.GrowRequests.Clear();

        ChangeSuspended(textRuntime, isGlobal, () =>
        {
            if (isFontFirst)
            {
                textRuntime.Font = newFont;
                textRuntime.Text = "\u0416";
            }
            else
            {
                textRuntime.Text = "\u0416";
                textRuntime.Font = newFont;
            }
        });

        _messages.ShouldBeEmpty();
        _creator.GrowRequests.ShouldNotContain(oldFont + ":\u0416");
        Text text = (Text)textRuntime.RenderableComponent;
        text.BitmapFont.HasCharacter('\u0416').ShouldBeTrue();
        textRuntime.GetAbsoluteWidth().ShouldBe(text.WrappedTextWidth);
    }

    // 'D' is in FontRanges, so a font baked on demand grows it whatever UseAutomaticFontGrowth is. A growth request
    // names the font in the properties, so the old font would get the new font's glyph.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FontThenText_ChangedWhileLayoutIsSuspended_DoesNotGrowTheOldOnDemandFont(bool isOversampled)
    {
        TextRuntime.UseAutomaticFontGrowth = false;
        TextRuntime.UseFontOversampling = true;
        string oldFont = $"OnDemandOld{isOversampled}";
        TextRuntime textRuntime = NewText(oldFont);
        textRuntime.Text = "A";
        if (isOversampled)
        {
            textRuntime.RegenerateOversampledFont(2).ShouldBeTrue();
        }
        _creator.GrowRequests.Clear();

        ChangeSuspended(textRuntime, isGlobal: false, () =>
        {
            textRuntime.Font = $"OnDemandNew{isOversampled}";
            textRuntime.Text = "D";
        });

        _creator.GrowRequests.ShouldNotContain(oldFont + ":D");
        ((Text)textRuntime.RenderableComponent).BitmapFont.HasCharacter('D').ShouldBeTrue();
        _messages.ShouldBeEmpty();
    }

    // With an absolute width, nothing but the load itself asks for the check.
    [Theory]
    [InlineData(DimensionUnitType.RelativeToChildren)]
    [InlineData(DimensionUnitType.Absolute)]
    public void Font_ChangedAfterTheOldOversampledFontCouldNotGrowACharacter_GrowsItInTheNewFont(DimensionUnitType widthUnits)
    {
        TextRuntime.UseAutomaticFontGrowth = true;
        TextRuntime.UseFontOversampling = true;
        string oldFont = $"OversampledCannotGrow{widthUnits}";
        _creator.FontFiles[oldFont] = "AB";
        TextRuntime textRuntime = NewText(oldFont);
        textRuntime.WidthUnits = widthUnits;
        textRuntime.Width = widthUnits == DimensionUnitType.Absolute ? 100 : 0;
        textRuntime.Text = "A\u0416";
        textRuntime.RegenerateOversampledFont(2).ShouldBeTrue();
        _messages.Clear();

        textRuntime.Font = $"OversampledCanGrow{widthUnits}";

        ((Text)textRuntime.RenderableComponent).BitmapFont.HasCharacter('\u0416').ShouldBeTrue();
        _messages.ShouldBeEmpty();
    }

    private static StateSave NewState(params (string Name, string Value)[] variables)
    {
        StateSave state = new() { Name = "Changed" };
        foreach ((string name, string value) in variables)
        {
            state.Variables.Add(new VariableSave { Name = name, Type = "string", Value = value, SetsValue = true });
        }
        return state;
    }

    private static void ChangeSuspended(TextRuntime textRuntime, bool isGlobal, Action change)
    {
        if (isGlobal)
        {
            GraphicalUiElement.SuspendAllLayout();
            change();
            GraphicalUiElement.ResumeAllLayout();
        }
        else
        {
            textRuntime.SuspendLayout();
            change();
            textRuntime.ResumeLayout();
        }
    }

    private TextRuntime NewText(string fontName)
    {
        TextRuntime textRuntime = new() { Text = "" };
        // What the default text was missing.
        _messages.Clear();
        textRuntime.Font = fontName;
        return textRuntime;
    }

    private TextRuntime NewOneLineText(string fontName)
    {
        TextRuntime textRuntime = NewText(fontName);
        textRuntime.WidthUnits = DimensionUnitType.Absolute;
        textRuntime.Width = 75;
        textRuntime.MaxNumberOfLines = 1;
        textRuntime.IsTruncatingWithEllipsisOnLastLine = true;
        return textRuntime;
    }

    private const string BaseFontData =
@"info face=""Arial"" size=-18 bold=0 italic=0 charset="""" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0
common lineHeight=21 base=17 scaleW=256 scaleH=256 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4
page id=0 file=""StubFont_0.png""
chars count=3
char id=32   x=0   y=0   width=3     height=1     xoffset=-1    yoffset=20    xadvance=5     page=0  chnl=15
char id=65   x=0   y=0   width=10    height=10    xoffset=0     yoffset=0     xadvance=10    page=0  chnl=15
char id=66   x=10  y=0   width=10    height=10    xoffset=0     yoffset=0     xadvance=10    page=0  chnl=15
";

    // A font belongs to the file it was made from, whatever the text's properties say when it grows.
    // Fonts start with space, 'A' and 'B', and can grow what their entry in FontFiles has (anything without one).
    private sealed class FontFileStubCreator : IInMemoryFontCreator, IGrowableFontCreator
    {
        private readonly Dictionary<BitmapFont, string> _fontNames = new();

        public Dictionary<string, string> FontFiles { get; } = new();

        public bool BakesWholeFile { get; set; }

        public int GrownWidth { get; set; } = 10;

        // "font:characters", without the ones baked with the font.
        public List<string> GrowRequests { get; } = new();

        public BitmapFont? TryCreateFont(BmfcSave bmfcSave)
        {
            BitmapFont font = new BitmapFont((Texture2D)null!, BaseFontData);
            font.SetFontPattern(256, 256);
            _fontNames[font] = bmfcSave.FontName;
            if (BakesWholeFile && FontFiles.TryGetValue(bmfcSave.FontName, out string? fontFile))
            {
                AddGlyphs(font, fontFile);
            }
            return font;
        }

        public IReadOnlyList<int>? TryAddGlyphs(BitmapFont font, BmfcSave bmfcSave, string characters)
        {
            GrowRequests.Add(_fontNames[font] + ":" + new string(characters.Distinct().ToArray()));
            return AddGlyphs(font, characters);
        }

        private List<int> AddGlyphs(BitmapFont font, string characters)
        {
            List<int> failed = new();
            foreach (char c in characters)
            {
                if (FontFiles.TryGetValue(_fontNames[font], out string? fontFile) && !fontFile.Contains(c))
                {
                    failed.Add(c);
                }
                else
                {
                    font.AddOrUpdateCharacter(new FontFileCharLine { Id = c, Width = GrownWidth, Height = 10, XAdvance = GrownWidth }, 256, 256);
                }
            }
            return failed;
        }
    }
}
