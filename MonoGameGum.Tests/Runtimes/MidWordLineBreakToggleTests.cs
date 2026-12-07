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
    static TextRuntime CreateText()
    {
        TextRuntime text = new();
        text.WidthUnits = DimensionUnitType.Absolute;
        text.Width = 60;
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
            TextRuntime text = CreateText();
            float heightBefore = text.AbsoluteHeight;

            Text.IsMidWordLineBreakEnabled = false;
            text.UpdateLayout();
            float heightWhileDisabled = text.AbsoluteHeight;
            Text.IsMidWordLineBreakEnabled = true;
            text.UpdateLayout();

            heightWhileDisabled.ShouldBeLessThan(heightBefore);
            text.AbsoluteHeight.ShouldBe(heightBefore);
        }
        finally
        {
            Text.IsMidWordLineBreakEnabled = true;
        }
    }

    [Fact]
    public void IsMidWordLineBreakEnabled_ShouldMatchFreshText_WhenParentlessTextLaysOutAgain()
    {
        try
        {
            TextRuntime text = CreateText();

            Text.IsMidWordLineBreakEnabled = false;
            text.UpdateLayout();
            TextRuntime fresh = CreateText();

            text.AbsoluteWidth.ShouldBe(fresh.AbsoluteWidth);
            text.AbsoluteHeight.ShouldBe(fresh.AbsoluteHeight);
            ((Text)text.Component!).WrappedText.Count.ShouldBe(((Text)fresh.Component!).WrappedText.Count);
        }
        finally
        {
            Text.IsMidWordLineBreakEnabled = true;
        }
    }
}
