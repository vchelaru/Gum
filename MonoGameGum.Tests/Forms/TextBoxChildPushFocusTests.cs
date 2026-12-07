using Gum.Forms.Controls;
using Gum.Wireframe;
using Gum.GueDeriving;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A push on a descendant of a focused TextBox's visual keeps the TextBox focused, so a suggestion
/// list placed inside the TextBox can be clicked (#8943). A push anywhere else still removes focus.
/// </summary>
public class TextBoxChildPushFocusTests : BeginnerDriverTestBase
{
    TextBox CreateFocusedBox()
    {
        TextBox textBox = new();
        textBox.Width = 200;
        textBox.Visual.X = 20;
        textBox.Visual.Y = 30;
        AddToRoot(textBox, "Box");
        Driver.Click((int)textBox.Visual.AbsoluteLeft + 5, MidY(textBox.Visual));
        Driver.Step(2);
        textBox.IsFocused.ShouldBeTrue();
        return textBox;
    }

    static int MidX(GraphicalUiElement visual) => (int)(visual.AbsoluteLeft + visual.AbsoluteWidth / 2);
    static int MidY(GraphicalUiElement visual) => (int)(visual.AbsoluteTop + visual.AbsoluteHeight / 2);

    [Fact]
    public void Push_OnChildInsideBounds_KeepsFocus()
    {
        TextBox textBox = CreateFocusedBox();
        // A plain container claims the cursor (HasEvents is true by default), so the push lands on it.
        ContainerRuntime child = new();
        child.Width = 20;
        child.Height = 10;
        child.X = 150;
        child.Y = 2;
        textBox.Visual.AddChild(child);
        Driver.Step();

        Driver.Click(MidX(child), MidY(child));
        Driver.Step(2);

        textBox.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void Push_OnChildOutsideBounds_WithRaiseChildrenEventsOutsideOfBounds_KeepsFocus()
    {
        TextBox textBox = CreateFocusedBox();
        textBox.Visual.RaiseChildrenEventsOutsideOfBounds = true;
        Button child = new();
        child.Width = 100;
        child.Height = 30;
        child.Visual.Y = 60;
        textBox.Visual.AddChild(child.Visual);
        Driver.Step();
        (child.Visual.AbsoluteTop).ShouldBeGreaterThan(textBox.Visual.AbsoluteTop + textBox.Visual.AbsoluteHeight);

        Driver.Click(MidX(child.Visual), MidY(child.Visual));
        Driver.Step(2);

        textBox.IsFocused.ShouldBeTrue();
    }

    [Fact]
    public void Push_OutsideTextBoxAndItsChildren_RemovesFocus()
    {
        TextBox textBox = CreateFocusedBox();
        textBox.Visual.RaiseChildrenEventsOutsideOfBounds = true;
        Button child = new();
        child.Width = 100;
        child.Height = 30;
        child.Visual.Y = 60;
        textBox.Visual.AddChild(child.Visual);
        Driver.Step();

        Driver.Click(400, 400);
        Driver.Step(2);

        textBox.IsFocused.ShouldBeFalse();
    }

    [Fact]
    public void Click_OnSuggestionListItemInsideTextBox_ReachesItemClickAndKeepsFocus()
    {
        TextBox textBox = CreateFocusedBox();
        textBox.Visual.RaiseChildrenEventsOutsideOfBounds = true;
        ListBox suggestions = new();
        suggestions.Width = 200;
        suggestions.Height = 100;
        suggestions.Visual.Y = 40;
        suggestions.Items.Add("apple");
        suggestions.Items.Add("apricot");
        textBox.Visual.AddChild(suggestions.Visual);
        Driver.Step(2);
        ListBoxItem item = suggestions.ListBoxItems[1];
        int clicks = 0;
        item.Clicked += (_, _) => clicks++;

        Driver.Click(MidX(item.Visual), MidY(item.Visual));
        Driver.Step(2);

        clicks.ShouldBe(1);
        textBox.IsFocused.ShouldBeTrue();
    }
}
