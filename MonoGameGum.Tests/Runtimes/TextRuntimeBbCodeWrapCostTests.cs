using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using MonoGameGum.TestsCommon;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.IO;
using Xunit;
using Text = RenderingLibrary.Graphics.Text;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// #9640: wrapping and measuring a tagged text costs what the same plain text does, and gives the lines and sizes
/// it gave when every run was cut into its own string. The test font advances 8 for every letter, is 21 tall, and
/// trims a line's last letter only when it is a space.
/// </summary>
public class TextRuntimeBbCodeWrapCostTests : BaseTestClass
{
    private const string Words = " workers are building the new town hall today, ";

    private static TextRuntime CreateWrapped(string text, float width)
    {
        TextRuntime textRuntime = new();
        textRuntime.WidthUnits = DimensionUnitType.Absolute;
        textRuntime.Width = width;
        textRuntime.HeightUnits = DimensionUnitType.RelativeToChildren;
        textRuntime.Height = 0;
        textRuntime.Text = text;
        return textRuntime;
    }

    [Theory]
    [InlineData("[Color=Red]", "[/Color]")]
    [InlineData("[Red=10][Alpha=90]", "[/Alpha][/Red]")]
    [InlineData("[Wave]", "[/Wave]")]
    [InlineData("[FontScale=2]", "[/FontScale]")]
    [InlineData("[IsBold=true]", "[/IsBold]")]
    public void WrappingAndMeasuringTaggedText_AllocatesNothing_WhenTheLinesAreUnchanged(string open, string close)
    {
        TextRuntime textRuntime = CreateWrapped($"{open}10{close}{Words}{open}11{close}{Words}", width: 250);
        Text renderable = (Text)textRuntime.RenderableComponent!;
        renderable.InlineVariables.Count.ShouldBeGreaterThan(1);
        renderable.WrappedText.Count.ShouldBeGreaterThan(2);

        AllocationResult result = AllocationMeasurer.Measure(
            () =>
            {
                renderable.UpdateWrappedText();
                renderable.UpdatePreRenderDimensions();
            },
            warmupIterations: 50,
            measuredIterations: 200);

        result.TotalBytes.ShouldBe(0, $"allocated {result.BytesPerIteration} bytes/iteration");
    }

    [Fact]
    public void Text_WrapsOnce_WhenSetToChangedTaggedText()
    {
        TextRuntime textRuntime = CreateWrapped($"[Color=Red]10[/Color]{Words}", width: 250);

        WorkCounters work = WorkCounters.Measure(() => textRuntime.Text = $"[Color=Red]11[/Color]{Words}");

        work.WrapPasses.ShouldBe(1);
    }

    [Fact]
    public void Text_ShowsTheNewLetters_WhenATagsFontThrows()
    {
        TextRuntime textRuntime = CreateWrapped("old", width: 250);

        SetTextWhoseTagFontThrows(textRuntime, "[Color=Red]new[/Color] [FontSize=33]text[/FontSize]");

        ((Text)textRuntime.RenderableComponent!).WrappedText.ShouldBe(new[] { "new text" });
    }

    // #9718: the new letters are shown, so the element and its parent have to take their size.
    [Theory]
    [InlineData(DimensionUnitType.Absolute)]
    [InlineData(DimensionUnitType.RelativeToChildren)]
    public void Text_LaysOutTheNewLetters_WhenATagsFontThrows(DimensionUnitType widthUnits)
    {
        ContainerRuntime parent = new();
        parent.HeightUnits = DimensionUnitType.RelativeToChildren;
        parent.Height = 0;
        TextRuntime textRuntime = CreateWrapped("old", width: 250);
        textRuntime.WidthUnits = widthUnits;
        textRuntime.Width = widthUnits == DimensionUnitType.Absolute ? 250 : 0;
        parent.AddChild(textRuntime);
        TextRuntime expected = CreateWrapped("new text\nb", width: 250);
        expected.WidthUnits = widthUnits;
        expected.Width = textRuntime.Width;

        SetTextWhoseTagFontThrows(textRuntime, "[Color=Red]new[/Color] text\n[FontSize=33]b[/FontSize]");

        textRuntime.AbsoluteHeight.ShouldBe(42);
        parent.AbsoluteHeight.ShouldBe(42);
        textRuntime.AbsoluteWidth.ShouldBe(expected.AbsoluteWidth);

        textRuntime.Text = "new text\nb";

        textRuntime.AbsoluteHeight.ShouldBe(42);
        parent.AbsoluteHeight.ShouldBe(42);
        textRuntime.AbsoluteWidth.ShouldBe(expected.AbsoluteWidth);
        ((Text)textRuntime.RenderableComponent!).Width.ShouldBe(((Text)expected.RenderableComponent!).Width);
    }

    // Binary .fnt files are unsupported, so loading this one throws out of the assignment.
    private static void SetTextWhoseTagFontThrows(TextRuntime textRuntime, string text)
    {
        string fontFolder = Path.Combine(Path.GetTempPath(), "GumBbCodeWrap" + Guid.NewGuid().ToString("N")) + "/";
        Directory.CreateDirectory(fontFolder);
        File.WriteAllText(fontFolder + "Font33Arial.fnt", "BMF");
        Moq.Mock<IRuntimeFontService> fontService = new();
        fontService.Setup(x => x.AbsoluteFontCacheFolder).Returns(fontFolder);
        IRuntimeFontService? previousFontService = CustomSetPropertyOnRenderable.FontService;
        CustomSetPropertyOnRenderable.FontService = fontService.Object;
        try
        {
            Should.Throw<Exception>(() => textRuntime.Text = text);
        }
        finally
        {
            CustomSetPropertyOnRenderable.FontService = previousFontService;
            Directory.Delete(fontFolder, recursive: true);
        }
    }

    [Fact]
    public void Lines_BreakWhereThePlainTextBreaks_WhenATagOpensInsideAWordAndClosesOnTheNextLine()
    {
        TextRuntime tagged = CreateWrapped("aaa b[Color=Red]bb cc[/Color]c dd", width: 60);

        ((Text)tagged.RenderableComponent!).WrappedText.ShouldBe(new[] { "aaa bbb ", "ccc dd" });
    }

    // A run that ends right before a newline keeps its last letter's whole advance, here the space's.
    [Fact]
    public void WrappedTextWidth_KeepsTheTrailingSpace_WhenARunEndsBeforeANewline()
    {
        TextRuntime tagged = CreateWrapped("[Color=Red]ab [/Color]\nc", width: 200);
        TextRuntime runPastNewline = CreateWrapped("[Color=Red]ab \n[/Color]c", width: 200);

        ((Text)tagged.RenderableComponent!).WrappedTextWidth.ShouldBe(24);
        ((Text)runPastNewline.RenderableComponent!).WrappedTextWidth.ShouldBe(16);
    }

    // The "..." is drawn like the last kept letter, so it is measured at that letter's scale: 7 letters of 16.
    [Fact]
    public void WrappedTextWidth_MeasuresTheEllipsisAtTheScaleItIsDrawnAt()
    {
        TextRuntime tagged = CreateWrapped("[FontScale=2]abcd[/FontScale] ", width: 100);
        tagged.TextOverflowHorizontalMode = TextOverflowHorizontalMode.EllipsisLetter;
        tagged.MaxNumberOfLines = 1;

        tagged.Text = "[FontScale=2]abcd[/FontScale] efgh ijkl";

        Text renderable = (Text)tagged.RenderableComponent!;
        renderable.WrappedText.ShouldBe(new[] { "abcd..." });
        renderable.WrappedTextWidth.ShouldBe(112);
        renderable.WrappedTextHeight.ShouldBe(42);
    }
}
