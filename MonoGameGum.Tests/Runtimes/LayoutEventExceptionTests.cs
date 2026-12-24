using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using Shouldly;
using System;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// A handler of an event raised by a layout can throw. The exception reaches whoever asked for the layout, and
// the rest of that layout still runs, so no element is left with an old size or position.
public class LayoutEventExceptionTests : BaseTestClass
{
    private readonly ContainerRuntime _parent;
    private readonly ContainerRuntime _first;
    private readonly ContainerRuntime _second;

    public LayoutEventExceptionTests()
    {
        _parent = new ContainerRuntime { Width = 100, Height = 100, ChildrenLayout = ChildrenLayout.Regular };
        _first = new ContainerRuntime { Width = 10, Height = 10 };
        _second = new ContainerRuntime { Width = 50, WidthUnits = DimensionUnitType.PercentageOfParent, Height = 10 };
        _parent.Children.Add(_first);
        _parent.Children.Add(_second);
    }

    private static void Throw(object? sender, EventArgs args) => throw new InvalidOperationException("handler failed");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResumeLayout_ShouldLayOutLaterSiblings_WhenASizeChangedHandlerThrows(bool recursive)
    {
        _first.WidthUnits = DimensionUnitType.PercentageOfParent;
        _first.SizeChanged += Throw;
        _parent.SuspendLayout(recursive);
        _parent.Width = 200;

        Should.Throw<InvalidOperationException>(() => _parent.ResumeLayout(recursive)).Message.ShouldBe("handler failed");
        _first.SizeChanged -= Throw;
        // A later change to the element that threw does not reach its sibling, so it cannot repair it.
        _first.Height = 40;

        _parent.IsLayoutSuspended.ShouldBeFalse();
        _second.IsLayoutSuspended.ShouldBeFalse();
        _first.AbsoluteHeight.ShouldBe(40);
        _second.AbsoluteWidth.ShouldBe(100);
    }

    [Fact]
    public void ResumeLayout_ShouldLayOutLaterSiblings_WhenAPositionChangedHandlerThrows()
    {
        _first.XUnits = GeneralUnitType.PixelsFromMiddle;
        _first.PositionChanged += Throw;
        _parent.SuspendLayout(recursive: true);
        _parent.Width = 200;
        _second.Height = 30;

        Should.Throw<InvalidOperationException>(() => _parent.ResumeLayout(recursive: true));

        _second.AbsoluteWidth.ShouldBe(100);
        _second.AbsoluteHeight.ShouldBe(30);
    }

    [Fact]
    public void ResumeLayout_ShouldLayOutLaterSiblings_WhenALayoutResumedHandlerThrows()
    {
        // Only the children changed, so each is laid out by its own step of the resume.
        _first.LayoutResumed += Throw;
        _parent.SuspendLayout(recursive: true);
        _second.Height = 30;

        Should.Throw<InvalidOperationException>(() => _parent.ResumeLayout(recursive: true));

        _second.AbsoluteHeight.ShouldBe(30);
    }

    [Fact]
    public void ResumeLayout_ShouldThrowTheFirstException_WhenTwoHandlersThrow()
    {
        _first.SizeChanged += (_, _) => throw new InvalidOperationException("first");
        _second.SizeChanged += (_, _) => throw new InvalidOperationException("second");
        _parent.SuspendLayout(recursive: true);
        _first.Height = 20;
        _second.Height = 30;

        Should.Throw<InvalidOperationException>(() => _parent.ResumeLayout(recursive: true)).Message.ShouldBe("first");

        _second.AbsoluteHeight.ShouldBe(30);
        // Nothing is kept for a later, unrelated layout to throw.
        Should.NotThrow(() => _parent.X = 5);
        Should.NotThrow(() => _parent.UpdateLayout());
    }

    [Fact]
    public void SizeSetter_ShouldLayOutTheRestOfTheStack_WhenASizeChangedHandlerThrows()
    {
        _parent.ChildrenLayout = ChildrenLayout.TopToBottomStack;
        _first.SizeChanged += Throw;

        Should.Throw<InvalidOperationException>(() => _first.Height = 40);

        _second.AbsoluteTop.ShouldBe(40);
    }

    [Fact]
    public void ResumeAllLayout_ShouldLayOutOtherElements_WhenASizeChangedHandlerThrows()
    {
        ContainerRuntime other = new();
        _parent.SizeChanged += Throw;
        GraphicalUiElement.SuspendAllLayout();
        _parent.Width = 200;
        other.Width = 80;

        Should.Throw<InvalidOperationException>(GraphicalUiElement.ResumeAllLayout);

        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
        _second.AbsoluteWidth.ShouldBe(100);
        other.AbsoluteWidth.ShouldBe(80);
    }

    [Fact]
    public void RunWithAllLayoutSuspended_ShouldLayOutLaterBatches_WhenAFlushRootHandlerThrows()
    {
        ContainerRuntime other = new();
        _parent.SizeChanged += Throw;

        Should.Throw<InvalidOperationException>(() => GraphicalUiElement.RunWithAllLayoutSuspended(() =>
        {
            _parent.Width = 200;
            other.Width = 80;
        }, flushRoot: _parent));

        GraphicalUiElement.RunWithAllLayoutSuspended(() => other.Width = 90, flushRoot: null);
        other.AbsoluteWidth.ShouldBe(90);
    }

    [Fact]
    public void Visible_ShouldResizeRatioSiblings_WhenAHandlerThrowsWhileShowing()
    {
        _parent.ChildrenLayout = ChildrenLayout.LeftToRightStack;
        _first.WidthUnits = DimensionUnitType.Ratio;
        _first.Width = 1;
        _second.WidthUnits = DimensionUnitType.Ratio;
        _second.Width = 1;
        ContainerRuntime grandchild = new() { Width = 10, Height = 10 };
        _first.Children.Add(grandchild);
        _first.Visible = false;
        _second.AbsoluteWidth.ShouldBe(100);
        grandchild.Height = 20;
        grandchild.SizeChanged += Throw;

        Should.Throw<InvalidOperationException>(() => _first.Visible = true);

        _first.AbsoluteWidth.ShouldBe(50);
        _second.AbsoluteWidth.ShouldBe(50);
        _second.AbsoluteLeft.ShouldBe(50);
    }

    [Fact]
    public void LayoutInsideAHandler_ShouldThrowToThatHandler()
    {
        ContainerRuntime inner = new();
        inner.SizeChanged += Throw;
        Exception? caught = null;
        _second.SizeChanged += (_, _) => caught = Record.Exception(() => inner.Width = 77);
        _first.WidthUnits = DimensionUnitType.PercentageOfParent;
        _first.SizeChanged += (_, _) => throw new InvalidOperationException("outer");

        Should.Throw<InvalidOperationException>(() => _parent.Width = 200).Message.ShouldBe("outer");

        caught.ShouldNotBeNull().Message.ShouldBe("handler failed");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LayoutInsideAHandler_ShouldThrowOnce_WhenTheHandlerDoesNotCatch(bool deferred)
    {
        ContainerRuntime inner = new();
        InvalidOperationException thrown = new("inner");
        int throwCount = 0;
        inner.SizeChanged += (_, _) =>
        {
            throwCount++;
            throw thrown;
        };
        _first.WidthUnits = DimensionUnitType.PercentageOfParent;
        _first.SizeChanged += (_, _) =>
        {
            if (deferred)
            {
                GraphicalUiElement.RunWithAllLayoutSuspended(() => inner.Width = 77, flushRoot: inner);
            }
            else
            {
                inner.Width = 77;
            }
        };

        Should.Throw<InvalidOperationException>(() => _parent.Width = 200).ShouldBeSameAs(thrown);

        throwCount.ShouldBe(1);
        _second.AbsoluteWidth.ShouldBe(100);
        // Nothing is left to throw again.
        Should.NotThrow(() => _parent.UpdateLayout());
        Should.NotThrow(() => _parent.ResumeLayout(recursive: true));
    }
}
