using Gum.DataTypes;
using Gum.GueDeriving;
using Shouldly;
using Xunit;
using Text = RenderingLibrary.Graphics.Text;

namespace MonoGameGum.Tests.Runtimes;

public class TextRuntimeFontScaleTests : BaseTestClass
{
    [Fact]
    public void FontScaleHalf_HalvesRelativeToChildrenSize_Exactly()
    {
        TextRuntime text = new();
        text.WidthUnits = DimensionUnitType.RelativeToChildren;
        text.HeightUnits = DimensionUnitType.RelativeToChildren;
        ((Text)text.RenderableComponent!).BitmapFont = StubFont.Create(15, ('A', 7), (' ', 3));
        text.Text = "A A\nA";
        text.AbsoluteWidth.ShouldBe(17);
        text.AbsoluteHeight.ShouldBe(30);

        text.FontScale = 0.5f;

        text.AbsoluteWidth.ShouldBe(8.5f);
        text.AbsoluteHeight.ShouldBe(15);
    }
}
