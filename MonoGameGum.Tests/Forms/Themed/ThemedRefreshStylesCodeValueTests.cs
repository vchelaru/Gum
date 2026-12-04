using Gum.DataTypes;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms.Themed;

/// <summary>
/// A nullable value set in code survives RefreshStyles. A standard element's default state holds these variables as
/// null (MaxHeight, MaxLettersToShow, ...); that null is the constructed runtime's own value, so re-applying the
/// default state must not clear what code set. #7662
/// </summary>
public class ThemedRefreshStylesCodeValueTests : FileThemeInputTestBase
{
    [Theory]
    [MemberData(nameof(AllThemes))]
    public void TextBox_TextLimitsSetInCode_SurviveRefreshStyles(string theme)
    {
        GumProjectSave project = LoadTheme(theme);
        TextBox textBox = Place<TextBox>(project, "TextBox");
        TextRuntime text = (TextRuntime)textBox.Visual.GetGraphicalUiElementByName("TextInstance")!;
        text.MaxLettersToShow = 5;
        text.MaxNumberOfLines = 2;

        textBox.Visual.RefreshStyles();

        text.MaxLettersToShow.ShouldBe(5, Label(theme));
        text.MaxNumberOfLines.ShouldBe(2, Label(theme));
    }

    [Theory]
    [MemberData(nameof(AllThemes))]
    public void ListBox_MaxHeightSetInCode_SurvivesRefreshStyles(string theme)
    {
        GumProjectSave project = LoadTheme(theme);
        ListBox listBox = Place<ListBox>(project, "ListBox");
        GraphicalUiElement visual = listBox.Visual;
        visual.MaxHeight = 300;

        visual.RefreshStyles();

        visual.MaxHeight.ShouldBe(300, Label(theme));
    }
}
