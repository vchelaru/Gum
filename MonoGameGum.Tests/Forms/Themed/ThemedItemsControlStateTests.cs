using Gum.Forms.Controls;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms.Themed;

/// <summary>
/// An ItemsControl shows its Disabled state in its own category: ItemsControlCategory on the theme components,
/// ScrollViewerCategory on the code-only ItemsControlVisual (which has only Enabled and Focused).
/// </summary>
public class ThemedItemsControlStateTests : FileThemeInputTestBase
{
    [Theory]
    [MemberData(nameof(AllThemes))]
    public void IsEnabledFalse_ThemeItemsControl_AppliesDisabledState(string theme)
    {
        ItemsControl itemsControl = Place<ItemsControl>(LoadTheme(theme), "ItemsControl");

        itemsControl.IsEnabled = false;

        AppliedState(itemsControl.Visual, "ItemsControlCategory").ShouldBe("Disabled", Label(theme));
    }

    [Fact]
    public void IsFocused_CodeOnlyItemsControl_AppliesFocusedScrollViewerState()
    {
        ItemsControl itemsControl = new ItemsControl();

        itemsControl.IsFocused = true;

        AppliedState(itemsControl.Visual, "ScrollViewerCategory").ShouldBe("Focused");
    }
}
