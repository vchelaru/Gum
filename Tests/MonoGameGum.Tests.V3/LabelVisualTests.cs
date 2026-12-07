using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.V3;

public class LabelVisualTests
{
    [Fact]
    public void Label_Visual_HasEvents_IsFalse()
    {
        // Arrange & Act
        Label sut = new();

        // Assert
        sut.Visual.HasEvents.ShouldBeFalse();
    }

    [Fact]
    public void RefreshInternalVisualReferences_ShouldFindTextInstance()
    {
        // Text set/get depends on textComponent being found by RefreshInternalVisualReferences
        Label label = new();

        label.Text = "hello";

        label.Text.ShouldBe("hello");
    }

    // The tool's Label templates offer one TextCategory state per text style (#8683); the code-only
    // visual offers the same category so code written against either works with the other.
    [Fact]
    public void TextCategory_ShouldHaveAStatePerTextStyle()
    {
        string[] ladder = { "Tiny", "Small", "Normal", "Emphasis", "Strong", "H3", "H2", "H1", "Title" };

        LabelVisual sut = new();

        sut.Categories.ShouldContainKey("TextCategory");
        sut.Categories["TextCategory"].States.Select(s => s.Name).ShouldBe(ladder);
    }

    [Fact]
    public void TextCategoryState_ShouldApplyTheTextStyle()
    {
        LabelVisual sut = new();
        StateSave h1 = Styling.ActiveStyle.Text.H1;
        int expectedSize = (int)h1.GetValue("FontSize")!;
        bool expectedBold = (bool)h1.GetValue("IsBold")!;
        sut.FontSize.ShouldNotBe(expectedSize);

        sut.SetProperty("TextCategoryState", "H1");

        sut.FontSize.ShouldBe(expectedSize);
        sut.IsBold.ShouldBe(expectedBold);
    }

    [Fact]
    public void TextCategoryStates_ShouldHoldCopiesOfTheTextStyleVariables()
    {
        StateSave h1Style = Styling.ActiveStyle.Text.H1;
        int styleFontSize = (int)h1Style.GetValue("FontSize")!;

        LabelVisual sut = new();
        StateSave h1 = sut.States.H1;

        h1.Variables.Select(v => (v.Name, v.Value)).ShouldBe(h1Style.Variables.Select(v => (v.Name, v.Value)));
        h1.SetValue("FontSize", styleFontSize + 10);
        h1Style.GetValue("FontSize").ShouldBe(styleFontSize);
    }
}
