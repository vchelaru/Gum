using Gum.Forms.Controls;
using Gum.GueDeriving;
using Shouldly;
using System;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Forms;

public class ScrollViewerInsertChildTests : BaseTestClass
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void InsertChild_FrameworkElement_ShouldPlaceChildAtIndexInInnerPanel(int index)
    {
        ScrollViewer scrollViewer = new();
        Button first = new();
        Button second = new();
        scrollViewer.AddChild(first);
        scrollViewer.AddChild(second);
        Button inserted = new();

        scrollViewer.InsertChild(index, inserted);

        scrollViewer.InnerPanel.Children.IndexOf(inserted.Visual).ShouldBe(index);
        scrollViewer.InnerPanel.Children.Count.ShouldBe(3);
        inserted.Visual.Parent.ShouldBe(scrollViewer.InnerPanel);

        float[] tops = scrollViewer.InnerPanel.Children
            .Select(child => child.AbsoluteTop)
            .ToArray();
        tops.ShouldBe(tops.OrderBy(top => top).ToArray());
        tops.Distinct().Count().ShouldBe(3);
    }

    [Fact]
    public void InsertChild_GraphicalUiElement_ShouldPlaceChildAtIndexInInnerPanel()
    {
        ScrollViewer scrollViewer = new();
        ContainerRuntime first = new() { Height = 20 };
        ContainerRuntime second = new() { Height = 20 };
        scrollViewer.AddChild(first);
        scrollViewer.AddChild(second);
        ContainerRuntime inserted = new() { Height = 20 };

        scrollViewer.InsertChild(1, inserted);

        scrollViewer.InnerPanel.Children.IndexOf(inserted).ShouldBe(1);
        inserted.Parent.ShouldBe(scrollViewer.InnerPanel);
        inserted.AbsoluteTop.ShouldBeGreaterThan(first.AbsoluteTop);
        second.AbsoluteTop.ShouldBeGreaterThan(inserted.AbsoluteTop);
    }

    [Fact]
    public void InsertChild_ChildAlreadyInInnerPanel_ShouldMoveWithoutDuplicating()
    {
        ScrollViewer scrollViewer = new();
        Button first = new();
        Button second = new();
        Button third = new();
        scrollViewer.AddChild(first);
        scrollViewer.AddChild(second);
        scrollViewer.AddChild(third);

        scrollViewer.InsertChild(0, third);

        scrollViewer.InnerPanel.Children.ShouldBe(new[] { third.Visual, first.Visual, second.Visual });
        third.AbsoluteTop.ShouldBeLessThan(first.AbsoluteTop);
    }

    [Fact]
    public void InsertChild_FrameworkElementWithNullVisual_ShouldThrow()
    {
        ScrollViewer scrollViewer = new();
        Button button = new();
        button.Visual = null!;

        Should.Throw<InvalidOperationException>(() => scrollViewer.InsertChild(0, button));
        scrollViewer.InnerPanel.Children.Count.ShouldBe(0);
    }

    [Fact]
    public void InsertChild_IndexOutOfRange_ShouldThrow()
    {
        ScrollViewer scrollViewer = new();
        scrollViewer.AddChild(new Button());

        Should.Throw<ArgumentOutOfRangeException>(() => scrollViewer.InsertChild(2, new Button()));
    }
}
