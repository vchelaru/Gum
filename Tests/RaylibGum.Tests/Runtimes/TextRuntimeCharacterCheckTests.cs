using System;
using System.Collections.Generic;
using System.IO;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Renderables;
using Gum.Wireframe;
using KernSmith.Gum;
using RaylibGum.Helpers;
using RaylibGum.Renderables;
using Shouldly;
using Xunit;

namespace RaylibGum.Tests.Runtimes;

// Raylib side of MonoGameGum.Tests' TextRuntimeCharacterCheckTests (#10029, #10039), with real font files.
// Reports are deduplicated per font and size, so each test uses its own font size.
public class TextRuntimeCharacterCheckTests : BaseTestClass
{
    private readonly bool _savedGrowth = TextRuntime.UseAutomaticFontGrowth;
    private readonly bool _savedOversampling = TextRuntime.UseFontOversampling;
    private readonly IRaylibFontCreator? _savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
    private readonly List<string> _messages = new();

    public TextRuntimeCharacterCheckTests()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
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

    private static string GetFontPath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Content", "Fonts", fileName);

    [Fact]
    public void Ellipsis_WhenTheFontLacksThePeriod_IsGrownIntoTheMeasurementAndTheDisplayFont()
    {
        ObjectFinder.Self.GumProjectSave = new GumProjectSave { FontRanges = "32,63,65-90" };
        TextRuntime.UseAutomaticFontGrowth = true;
        TextRuntime.UseFontOversampling = true;
        TextRuntime textRuntime = NewOneLineText(fontSize: 41);
        Text text = (Text)textRuntime.RenderableComponent;
        textRuntime.Text = "AB";
        text.Font.HasCharacter('.').ShouldBeFalse("because an uncut text has no use for the period");

        textRuntime.Text = "AB AB AB AB AB AB AB AB";

        text.WrappedText.ShouldHaveSingleItem().ShouldEndWith("...");
        text.Font.HasCharacter('.').ShouldBeTrue();
        textRuntime.RegenerateOversampledFont(2).ShouldBeTrue();
        text.MeasurementFont!.Value.HasCharacter('.').ShouldBeTrue();
        text.Font.HasCharacter('.').ShouldBeTrue();
        _messages.ShouldBeEmpty();
    }

    [Fact]
    public void Ellipsis_WhenTheFontLacksThePeriodAndGrowthIsOff_ReportsItOnceTheTextIsCut()
    {
        ObjectFinder.Self.GumProjectSave = new GumProjectSave { FontRanges = "32,63,65-90" };
        TextRuntime.UseAutomaticFontGrowth = false;
        TextRuntime textRuntime = NewOneLineText(fontSize: 42);
        textRuntime.Text = "AB";
        _messages.ShouldBeEmpty();

        textRuntime.Text = "AB AB AB AB AB AB AB AB";

        _messages.ShouldHaveSingleItem().ShouldContain("'.' (U+002E)");
    }

    // U+0416 is in OpenSans-Regular.ttf and not in Orbitron-Black.ttf.
    [Theory]
    [InlineData(true, true, 43)]
    [InlineData(true, false, 44)]
    [InlineData(false, true, 45)]
    [InlineData(false, false, 46)]
    public void FontAndText_ChangedWhileLayoutIsSuspended_AreCheckedOnlyTogether(bool isFontFirst, bool growth, int fontSize)
    {
        ObjectFinder.Self.GumProjectSave = new GumProjectSave { FontRanges = growth ? "32-126" : "32-126,1046" };
        TextRuntime.UseAutomaticFontGrowth = growth;
        TextRuntime textRuntime = new() { Text = "" };
        textRuntime.FontSize = fontSize;
        textRuntime.Font = GetFontPath("Orbitron-Black.ttf");
        textRuntime.Text = "A";
        _messages.Clear();

        textRuntime.SuspendLayout();
        if (isFontFirst)
        {
            textRuntime.Font = GetFontPath("OpenSans-Regular.ttf");
            textRuntime.Text = "\u0416";
        }
        else
        {
            textRuntime.Text = "\u0416";
            textRuntime.Font = GetFontPath("OpenSans-Regular.ttf");
        }
        textRuntime.ResumeLayout();

        _messages.ShouldBeEmpty();
        ((Text)textRuntime.RenderableComponent).Font.HasCharacter('\u0416').ShouldBeTrue();
    }

    // The two missing characters measure the same, so nothing but the skipped check asks for a layout.
    [Theory]
    [InlineData(true, 47)]
    [InlineData(false, 48)]
    public void Text_ChangedAloneWhileLayoutIsSuspended_IsCheckedOnResume(bool growth, int fontSize)
    {
        ObjectFinder.Self.GumProjectSave = new GumProjectSave { FontRanges = "32-126" };
        TextRuntime.UseAutomaticFontGrowth = false;
        TextRuntime textRuntime = new() { Text = "" };
        textRuntime.FontSize = fontSize;
        textRuntime.Font = GetFontPath("OpenSans-Regular.ttf");
        textRuntime.Text = "\u0417";
        TextRuntime.UseAutomaticFontGrowth = growth;
        _messages.Clear();

        textRuntime.SuspendLayout();
        textRuntime.Text = "\u0416";
        _messages.ShouldBeEmpty("because the font can still change before the resume");
        textRuntime.ResumeLayout();

        ((Text)textRuntime.RenderableComponent).Font.HasCharacter('\u0416').ShouldBe(growth);
        if (growth)
        {
            _messages.ShouldBeEmpty();
        }
        else
        {
            _messages.ShouldHaveSingleItem().ShouldContain("U+0416");
        }
    }

    // U+0429 is wider than the '?' a missing character measures as, and U+0456 is narrower.
    [Theory]
    [InlineData("\u0429\u0429\u0429", false, 49)]
    [InlineData("\u0456\u0456\u0456", false, 50)]
    [InlineData("\u0429\u0429\u0429", true, 51)]
    [InlineData("\u0456\u0456\u0456", true, 52)]
    public void Text_ChangedAloneWhileLayoutIsSuspended_IsSizedWithTheGrownGlyphs(string newText, bool isState, int fontSize)
    {
        ObjectFinder.Self.GumProjectSave = new GumProjectSave { FontRanges = "32-126" };
        TextRuntime.UseAutomaticFontGrowth = true;
        TextRuntime textRuntime = new() { Text = "" };
        textRuntime.FontSize = fontSize;
        textRuntime.Font = GetFontPath("OpenSans-Regular.ttf");
        textRuntime.Text = "C";
        _messages.Clear();

        if (isState)
        {
            StateSave state = new() { Name = "Changed" };
            state.Variables.Add(new VariableSave { Name = "Text", Type = "string", Value = newText, SetsValue = true });
            textRuntime.ApplyState(state);
        }
        else
        {
            textRuntime.SuspendLayout();
            textRuntime.Text = newText;
            textRuntime.ResumeLayout();
        }

        Text text = (Text)textRuntime.RenderableComponent;
        text.Font.HasCharacter(newText[0]).ShouldBeTrue();
        text.WrappedText.ShouldHaveSingleItem().ShouldBe(newText);
        textRuntime.GetAbsoluteWidth().ShouldBe(text.WrappedTextWidth);
        _messages.ShouldBeEmpty();
    }

    [Fact]
    public void State_WithFontAndText_ChecksThemOnlyTogether()
    {
        ObjectFinder.Self.GumProjectSave = new GumProjectSave { FontRanges = "32-126" };
        TextRuntime.UseAutomaticFontGrowth = true;
        TextRuntime textRuntime = new() { Text = "" };
        textRuntime.FontSize = 53;
        textRuntime.Font = GetFontPath("Orbitron-Black.ttf");
        textRuntime.Text = "A";
        _messages.Clear();

        StateSave state = new() { Name = "Changed" };
        state.Variables.Add(new VariableSave { Name = "Font", Type = "string", Value = GetFontPath("OpenSans-Regular.ttf"), SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Text", Type = "string", Value = "\u0416\u0416", SetsValue = true });
        textRuntime.ApplyState(state);

        _messages.ShouldBeEmpty("because growing U+0416 in the old font would report that it cannot");
        Text text = (Text)textRuntime.RenderableComponent;
        text.Font.HasCharacter('\u0416').ShouldBeTrue();
        textRuntime.GetAbsoluteWidth().ShouldBe(text.WrappedTextWidth);
    }

    // Loading the new font first puts the text back on its old normal font, which must not be checked either.
    [Theory]
    [InlineData(true, true, 54)]
    [InlineData(true, false, 55)]
    [InlineData(false, true, 56)]
    [InlineData(false, false, 57)]
    public void FontAndText_ChangedWhileLayoutIsSuspendedAndOversampled_AreCheckedOnlyTogether(bool isFontFirst, bool growth, int fontSize)
    {
        ObjectFinder.Self.GumProjectSave = new GumProjectSave { FontRanges = growth ? "32-126" : "32-126,1046" };
        TextRuntime.UseAutomaticFontGrowth = growth;
        TextRuntime.UseFontOversampling = true;
        TextRuntime textRuntime = new() { Text = "" };
        textRuntime.FontSize = fontSize;
        textRuntime.Font = GetFontPath("Orbitron-Black.ttf");
        textRuntime.Text = "A";
        textRuntime.RegenerateOversampledFont(2).ShouldBeTrue();
        _messages.Clear();

        textRuntime.SuspendLayout();
        if (isFontFirst)
        {
            textRuntime.Font = GetFontPath("OpenSans-Regular.ttf");
            textRuntime.Text = "\u0416";
        }
        else
        {
            textRuntime.Text = "\u0416";
            textRuntime.Font = GetFontPath("OpenSans-Regular.ttf");
        }
        textRuntime.ResumeLayout();

        _messages.ShouldBeEmpty();
        Text text = (Text)textRuntime.RenderableComponent;
        text.Font.HasCharacter('\u0416').ShouldBeTrue();
        textRuntime.GetAbsoluteWidth().ShouldBe(text.WrappedTextWidth);
    }

    [Theory]
    [InlineData(DimensionUnitType.RelativeToChildren, 58)]
    [InlineData(DimensionUnitType.Absolute, 59)]
    public void Font_ChangedAfterTheOldOversampledFontCouldNotGrowACharacter_GrowsItInTheNewFont(DimensionUnitType widthUnits, int fontSize)
    {
        ObjectFinder.Self.GumProjectSave = new GumProjectSave { FontRanges = "32-126" };
        TextRuntime.UseAutomaticFontGrowth = true;
        TextRuntime.UseFontOversampling = true;
        TextRuntime textRuntime = new() { Text = "" };
        textRuntime.FontSize = fontSize;
        textRuntime.Font = GetFontPath("Orbitron-Black.ttf");
        textRuntime.WidthUnits = widthUnits;
        textRuntime.Width = widthUnits == DimensionUnitType.Absolute ? 300 : 0;
        textRuntime.Text = "A\u0416";
        textRuntime.RegenerateOversampledFont(2).ShouldBeTrue();
        _messages.Clear();

        textRuntime.Font = GetFontPath("OpenSans-Regular.ttf");

        ((Text)textRuntime.RenderableComponent).Font.HasCharacter('\u0416').ShouldBeTrue();
        _messages.ShouldBeEmpty();
    }

    private TextRuntime NewOneLineText(int fontSize)
    {
        TextRuntime textRuntime = new() { Text = "" };
        // What the default text was missing.
        _messages.Clear();
        textRuntime.FontSize = fontSize;
        textRuntime.Font = GetFontPath("Orbitron-Black.ttf");
        textRuntime.WidthUnits = DimensionUnitType.Absolute;
        textRuntime.Width = 300;
        textRuntime.MaxNumberOfLines = 1;
        textRuntime.IsTruncatingWithEllipsisOnLastLine = true;
        return textRuntime;
    }
}
