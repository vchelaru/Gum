using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Renderables;
using Raylib_cs;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Text = Gum.Renderables.Text;

namespace RaylibGum.Tests.Rendering;

/// <summary>
/// #6827: SystemManagers.GlobalFontScale must scale drawn text and its reported size together, as on MonoGame.
/// It works as a font size (#9431), so text at 2 is the text of twice the FontSize.
/// </summary>
public class TextGlobalFontScaleTests : BaseTestClass
{
    [Theory]
    [InlineData("HHHH")]
    [InlineData("[FontScale=3]HH[/FontScale]HH")]
    public void Draw_GlobalFontScaleTwo_DrawsAndReportsTheTextOfTwiceTheFontSize(string markup)
    {
        float saved = SystemManagers.GlobalFontScale;
        try
        {
            SystemManagers.GlobalFontScale = 1;
            TextInkRender.Bounds expectedInk = Render(markup, fontSize: 36, out float expectedWidth, out float expectedHeight);

            SystemManagers.GlobalFontScale = 2;
            TextInkRender.Bounds ink = Render(markup, fontSize: 18, out float width, out float height);

            ink.ShouldBe(expectedInk);
            width.ShouldBe(expectedWidth);
            height.ShouldBe(expectedHeight);
        }
        finally
        {
            SystemManagers.GlobalFontScale = saved;
        }
    }

    [Fact]
    public void NominalFontScale_ShouldIncludeGlobalFontScale()
    {
        float saved = SystemManagers.GlobalFontScale;
        try
        {
            SystemManagers.GlobalFontScale = 2;
            Text text = new() { FontScale = 1.5f };

            text.NominalFontScale.ShouldBe(3);
        }
        finally
        {
            SystemManagers.GlobalFontScale = saved;
        }
    }

    [Fact]
    public void TextBaselineOrigin_GlobalFontScaleTwo_PlacesTheTextAsFontScaleTwo()
    {
        float saved = SystemManagers.GlobalFontScale;
        try
        {
            SystemManagers.GlobalFontScale = 1;
            float expected = GetTop(fontScale: 2);

            SystemManagers.GlobalFontScale = 2;
            GetTop(fontScale: 1).ShouldBe(expected);
        }
        finally
        {
            SystemManagers.GlobalFontScale = saved;
        }

        static float GetTop(float fontScale) => new TextRuntime
        {
            FontScale = fontScale,
            HeightUnits = DimensionUnitType.RelativeToChildren,
            Y = 60,
            YOrigin = VerticalAlignment.TextBaseline,
            Text = "Baseline",
        }.AbsoluteTop;
    }

    private static TextInkRender.Bounds Render(string markup, float fontSize, out float width, out float height)
    {
        TextRuntime? runtime = null;
        Color[] pixels = TextInkRender.Render(markup, 4, 4, text =>
        {
            text.FontScale = 1;
            text.FontSize = fontSize;
            runtime = text;
        });
        width = runtime!.AbsoluteWidth;
        height = runtime.AbsoluteHeight;
        return TextInkRender.InkBounds(pixels);
    }
}
