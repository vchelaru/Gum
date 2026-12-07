// Sample code is copied from the docs as written, and the docs samples do not use nullable annotations.
#nullable disable warnings
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms.DocsSamples;

/// <summary>
/// Runs the bulleted list sample on docs/code/standard-visuals/textruntime/text-wrapping.md.
/// </summary>
public class HangingIndentDocsSampleTests : BaseTestClass
{
    [Fact]
    public void BulletedList_ShouldWrapLongItemUnderFirstWord_AndStackNextRowBelowIt()
    {
        // Sample start: copied word for word from the docs
        string[] items =
        {
            "Short item",
            "A longer item that wraps onto more lines, which line up under the first word",
            "Another short item",
        };

        var list = new ContainerRuntime();
        list.ChildrenLayout = Gum.Managers.ChildrenLayout.TopToBottomStack;
        list.StackSpacing = 4;
        list.Width = 300;
        list.HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;
        list.Height = 0;
        list.AddToRoot();

        foreach (var item in items)
        {
            var row = new ContainerRuntime();
            row.ChildrenLayout = Gum.Managers.ChildrenLayout.LeftToRightStack;
            row.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToParent;
            row.Width = 0;
            row.HeightUnits = Gum.DataTypes.DimensionUnitType.RelativeToChildren;
            row.Height = 0;
            list.AddChild(row);

            var bullet = new TextRuntime();
            bullet.Text = "-";
            bullet.WidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;
            bullet.Width = 20;
            row.AddChild(bullet);

            var text = new TextRuntime();
            text.Text = item;
            // Fills the rest of the row, so wrapped lines start under the first word
            text.WidthUnits = Gum.DataTypes.DimensionUnitType.RelativeToParent;
            text.Width = -20;
            row.AddChild(text);
        }
        // Sample end

        var shortRow = (GraphicalUiElement)list.Children[0];
        var longRow = (GraphicalUiElement)list.Children[1];
        var nextRow = (GraphicalUiElement)list.Children[2];
        var shortText = (TextRuntime)shortRow.Children[1];
        var longText = (TextRuntime)longRow.Children[1];

        longText.AbsoluteLeft.ShouldBe(list.AbsoluteLeft + 20);
        longText.AbsoluteWidth.ShouldBe(280);
        longText.AbsoluteHeight.ShouldBeGreaterThan(shortText.AbsoluteHeight * 1.5f);
        longRow.AbsoluteHeight.ShouldBe(longText.AbsoluteHeight);
        nextRow.AbsoluteTop.ShouldBe(longRow.AbsoluteTop + longRow.AbsoluteHeight + 4);
    }
}
