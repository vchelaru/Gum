using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Renderables;
using RenderingLibrary;
using Shouldly;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// #6827 gaps: wrapping and AbsoluteMultipliedByFontScale under SystemManagers.GlobalFontScale, matching MonoGame,
/// where the global scale enlarges glyphs against an unscaled Width and scales font-scale units.
/// </summary>
public class TextGlobalFontScaleGapTests : BaseTestClass
{
    const string Words = "aaaa bbbb cccc dddd eeee ffff gggg hhhh";

    static TextRuntime CreateWrapped(float width, float fontSize)
    {
        TextRuntime text = new();
        text.FontSize = fontSize;
        text.WidthUnits = DimensionUnitType.Absolute;
        text.Width = width;
        text.HeightUnits = DimensionUnitType.RelativeToChildren;
        text.Height = 0;
        text.Text = Words;
        return text;
    }

    static int LineCount(TextRuntime runtime) => ((Text)runtime.RenderableComponent).WrappedText.Count;

    [Fact]
    public void Wrap_GlobalFontScaleTwo_WrapsLikeTwiceTheFontSize()
    {
        float saved = SystemManagers.GlobalFontScale;
        try
        {
            SystemManagers.GlobalFontScale = 1;
            TextRuntime expected = CreateWrapped(120, fontSize: 36);
            int linesAtOne = LineCount(CreateWrapped(120, fontSize: 18));

            SystemManagers.GlobalFontScale = 2;
            TextRuntime atTwo = CreateWrapped(120, fontSize: 18);

            LineCount(atTwo).ShouldBe(LineCount(expected));
            LineCount(atTwo).ShouldBeGreaterThan(linesAtOne, "because larger glyphs fit fewer words per line");
            atTwo.AbsoluteHeight.ShouldBe(expected.AbsoluteHeight);
        }
        finally
        {
            SystemManagers.GlobalFontScale = saved;
        }
    }

    [Fact]
    public void AbsoluteMultipliedByFontScale_SystemManagersGlobalFontScaleTwo_DoublesSize()
    {
        float saved = SystemManagers.GlobalFontScale;
        try
        {
            SystemManagers.GlobalFontScale = 2;
            ContainerRuntime container = new();
            container.WidthUnits = DimensionUnitType.AbsoluteMultipliedByFontScale;
            container.HeightUnits = DimensionUnitType.AbsoluteMultipliedByFontScale;
            container.Width = 10;
            container.Height = 15;

            container.AbsoluteWidth.ShouldBe(20);
            container.AbsoluteHeight.ShouldBe(30);
        }
        finally
        {
            SystemManagers.GlobalFontScale = saved;
        }
    }
}
