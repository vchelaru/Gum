using Gum.DataTypes;
using Gum.Forms.Controls;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A chat-style ScrollViewer: the inner panel fills the viewport until its children outgrow it, reverses its
/// stack, and takes each new item at index 0, so the newest item sits at the bottom.
/// </summary>
public class ScrollViewerReversedStackTests : BaseTestClass
{
    static (ScrollViewer scrollViewer, Gum.Wireframe.GraphicalUiElement innerPanel) CreateChatScrollViewer()
    {
        ScrollViewer scrollViewer = new();
        scrollViewer.Height = 200;
        var innerPanel = scrollViewer.InnerPanel;
        innerPanel.Height = 0;
        innerPanel.HeightUnits = DimensionUnitType.RelativeToMaxParentOrChildren;
        innerPanel.ReversesChildren = true;
        return (scrollViewer, innerPanel);
    }

    static Label AddMessage(Gum.Wireframe.GraphicalUiElement innerPanel, string text)
    {
        Label label = new();
        label.Text = text;
        innerPanel.Children.Insert(0, label.Visual);
        return label;
    }

    [Fact]
    public void NewestItem_ShouldSitAtTheBottom_WhenItemsDoNotFillTheViewport()
    {
        (ScrollViewer scrollViewer, var innerPanel) = CreateChatScrollViewer();

        Label first = AddMessage(innerPanel, "first");
        Label second = AddMessage(innerPanel, "second");

        var clip = innerPanel.Parent!;
        innerPanel.AbsoluteHeight.ShouldBe(clip.AbsoluteHeight);
        second.Visual.AbsoluteBottom.ShouldBe(innerPanel.AbsoluteBottom);
        first.Visual.AbsoluteBottom.ShouldBe(second.Visual.AbsoluteTop);
    }

    [Fact]
    public void NewestItem_ShouldBeVisibleAtTheBottom_AfterScrollToBottom_WhenItemsOverflow()
    {
        (ScrollViewer scrollViewer, var innerPanel) = CreateChatScrollViewer();

        Label first = AddMessage(innerPanel, "message 0");
        Label newest = first;
        for (int i = 1; i < 30; i++)
        {
            newest = AddMessage(innerPanel, $"message {i}");
        }
        scrollViewer.ScrollToBottom();

        var clip = innerPanel.Parent!;
        innerPanel.AbsoluteHeight.ShouldBeGreaterThan(clip.AbsoluteHeight);
        first.Visual.AbsoluteTop.ShouldBe(innerPanel.AbsoluteTop);
        newest.Visual.AbsoluteBottom.ShouldBe(clip.AbsoluteBottom, tolerance: 0.5);
    }
}
