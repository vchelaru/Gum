using Gum.DataTypes;
using Gum.GueDeriving;
using Shouldly;
using Text = Gum.Renderables.Text;

namespace RaylibGum.Tests.Renderables;

// Issue #8587: raylib's own text spacing goes between letters only, which is how MonoGame and Skia space a line,
// and measuring, auto-sizing, wrapping and caret placement all include it.
public class TextLetterSpacingTests : BaseTestClass
{
    [Fact]
    public void MeasureString_LetterSpacing_AddsBetweenLettersOnly()
    {
        TextRuntime runtime = CreateRuntime("AAA");
        Text text = (Text)runtime.RenderableComponent!;
        float plainTriple = text.MeasureString("AAA");
        float plainSingle = text.MeasureString("A");

        runtime.LetterSpacing = 4;

        text.MeasureString("AAA").ShouldBe(plainTriple + 2 * 4, 0.01f);
        text.MeasureString("A").ShouldBe(plainSingle, 0.01f);
    }

    [Fact]
    public void SetProperty_LetterSpacing_UpdatesTheAutoSizedWidth()
    {
        // A loaded project applies LetterSpacing through SetProperty, which must reach TextRuntime's setter
        // (it updates layout), not only the renderable.
        TextRuntime runtime = CreateRuntime("AAA");
        runtime.WidthUnits = DimensionUnitType.RelativeToChildren;
        runtime.Width = 0;
        float plainWidth = runtime.AbsoluteWidth;

        runtime.SetProperty("LetterSpacing", 4f);

        runtime.AbsoluteWidth.ShouldBe(plainWidth + 2 * 4, 0.5f);
    }

    [Fact]
    public void RelativeToChildrenWidth_LetterSpacing_ScalesWithFontScaleAndStaysOnOneLine()
    {
        TextRuntime runtime = CreateRuntime("AA AA");
        runtime.WidthUnits = DimensionUnitType.RelativeToChildren;
        runtime.Width = 0;
        runtime.FontScale = 2;
        float plainWidth = runtime.AbsoluteWidth;

        runtime.LetterSpacing = 3;

        runtime.AbsoluteWidth.ShouldBe(plainWidth + 4 * 3 * 2, 1f);
        ((Text)runtime.RenderableComponent!).WrappedText.Count.ShouldBe(1);
    }

    [Fact]
    public void WrappedText_LetterSpacing_WrapsWhenTheSpacedLineNoLongerFits()
    {
        TextRuntime runtime = CreateRuntime("AA AA");
        Text text = (Text)runtime.RenderableComponent!;
        runtime.Width = text.MeasureString("AA AA") + 1;
        text.WrappedText.Count.ShouldBe(1);

        runtime.LetterSpacing = 1;

        text.WrappedText.Count.ShouldBe(2);
    }

    [Fact]
    public void GetDrawnKerning_LetterSpacing_IsTheSpacingTimesFontScale()
    {
        TextRuntime runtime = CreateRuntime("AA");
        runtime.FontScale = 2;
        runtime.LetterSpacing = 3;

        ((Text)runtime.RenderableComponent!).GetDrawnKerning('A', 'A').ShouldBe(6, 0.001f);
    }

    static TextRuntime CreateRuntime(string s)
    {
        TextRuntime runtime = new();
        runtime.WidthUnits = DimensionUnitType.Absolute;
        runtime.Width = 1000;
        runtime.Text = s;
        return runtime;
    }
}
