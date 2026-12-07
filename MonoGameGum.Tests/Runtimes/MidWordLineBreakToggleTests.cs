using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Changing <see cref="Text.IsMidWordLineBreakEnabled"/> rewraps existing text on its next layout (#8933).
/// </summary>
public class MidWordLineBreakToggleTests : BaseTestClass
{
    static TextRuntime CreateText(DimensionUnitType widthUnits, float width, float? maxWidth)
    {
        TextRuntime text = new();
        text.WidthUnits = widthUnits;
        text.Width = width;
        text.MaxWidth = maxWidth;
        text.HeightUnits = DimensionUnitType.RelativeToChildren;
        text.Height = 0;
        text.Text = "Supercalifragilistic";
        text.UpdateLayout();
        return text;
    }

    [Fact]
    public void IsMidWordLineBreakEnabled_ShouldRestoreOriginalWrap_WhenToggledOffAndBackOn()
    {
        try
        {
            TextRuntime text = CreateText(DimensionUnitType.Absolute, 60, null);
            float heightBefore = text.GetAbsoluteHeight();

            Text.IsMidWordLineBreakEnabled = false;
            text.UpdateLayout();
            float heightWhileDisabled = text.GetAbsoluteHeight();
            Text.IsMidWordLineBreakEnabled = true;
            text.UpdateLayout();

            heightWhileDisabled.ShouldBeLessThan(heightBefore);
            text.GetAbsoluteHeight().ShouldBe(heightBefore);
        }
        finally
        {
            Text.IsMidWordLineBreakEnabled = true;
        }
    }

    [Theory]
    [InlineData(DimensionUnitType.Absolute, 60f, null)]
    [InlineData(DimensionUnitType.RelativeToChildren, 0f, 60f)]
    public void IsMidWordLineBreakEnabled_ShouldMatchFreshText_WhenParentlessTextLaysOutAgain(
        DimensionUnitType widthUnits, float width, float? maxWidth)
    {
        try
        {
            TextRuntime text = CreateText(widthUnits, width, maxWidth);

            Text.IsMidWordLineBreakEnabled = false;
            text.UpdateLayout();
            TextRuntime fresh = CreateText(widthUnits, width, maxWidth);

            text.GetAbsoluteWidth().ShouldBe(fresh.GetAbsoluteWidth());
            text.GetAbsoluteHeight().ShouldBe(fresh.GetAbsoluteHeight());
            ((Text)text.Component).WrappedText.Count.ShouldBe(((Text)fresh.Component).WrappedText.Count);
        }
        finally
        {
            Text.IsMidWordLineBreakEnabled = true;
        }
    }
}
