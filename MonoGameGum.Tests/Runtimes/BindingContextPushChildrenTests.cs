using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A changed BindingContext is pushed to every child while the children's handlers and bindings add, remove
/// or move their siblings.
/// </summary>
public class BindingContextPushChildrenTests : BaseTestClass
{
    private readonly List<(string Child, object? Context)> _told = new List<(string Child, object? Context)>();

    private ContainerRuntime CreateChild(string name)
    {
        ContainerRuntime child = new ContainerRuntime { Name = name };
        child.BindingContextChanged += (_, args) => _told.Add((name, args.NewBindingContext));
        return child;
    }

    private ContainerRuntime CreateParent(params string[] childNames)
    {
        ContainerRuntime parent = new ContainerRuntime();
        foreach (string name in childNames)
        {
            parent.AddChild(CreateChild(name));
        }
        return parent;
    }

    // Runs once, when the child is given the context.
    private static void WhenGiven(GraphicalUiElement child, object context, Action action)
    {
        bool hasRun = false;
        child.BindingContextChanged += (_, args) =>
        {
            if (!hasRun && args.NewBindingContext == context)
            {
                hasRun = true;
                action();
            }
        };
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void BindingContext_ChildsHandlerAddsASibling_ShouldTellEveryChildOnce(int addedIndex)
    {
        object context = new object();
        ContainerRuntime parent = CreateParent("A", "B", "C");
        WhenGiven(parent.Children[1], context, () => parent.Children.Insert(addedIndex, CreateChild("Added")));

        parent.BindingContext = context;

        parent.Children.Count.ShouldBe(4);
        parent.Children.ShouldAllBe(child => child.BindingContext == context);
        _told.ShouldBe(
            new List<(string, object?)> { ("A", context), ("B", context), ("Added", context), ("C", context) },
            ignoreOrder: true);
    }

    [Fact]
    public void BindingContext_ChildsHandlerRemovesItself_ShouldStillTellTheNextSibling()
    {
        object context = new object();
        ContainerRuntime parent = CreateParent("A", "B", "C");
        GraphicalUiElement removed = parent.Children[1];
        WhenGiven(removed, context, () => parent.RemoveChild(removed));

        parent.BindingContext = context;

        removed.BindingContext.ShouldBeNull();
        _told.ShouldBe(new List<(string, object?)> { ("A", context), ("B", context), ("B", null), ("C", context) });
    }

    [Fact]
    public void BindingContext_ChildsHandlerRemovesALaterSibling_ShouldNotTellTheRemovedOne()
    {
        object context = new object();
        ContainerRuntime parent = CreateParent("A", "B", "C");
        GraphicalUiElement removed = parent.Children[2];
        WhenGiven(parent.Children[1], context, () => parent.RemoveChild(removed));

        parent.BindingContext = context;

        removed.BindingContext.ShouldBeNull();
        _told.ShouldBe(new List<(string, object?)> { ("A", context), ("B", context) });
    }

    [Fact]
    public void BindingContext_ChildsHandlerMovesALaterSiblingToAnotherParent_ShouldTellItOnlyThatParentsContext()
    {
        object context = new object();
        object otherContext = new object();
        ContainerRuntime other = new ContainerRuntime { BindingContext = otherContext };
        ContainerRuntime parent = CreateParent("A", "B", "C");
        GraphicalUiElement moved = parent.Children[1];
        WhenGiven(parent.Children[0], context, () => other.AddChild(moved));

        parent.BindingContext = context;

        moved.BindingContext.ShouldBeSameAs(otherContext);
        _told.ShouldBe(new List<(string, object?)> { ("A", context), ("B", otherContext), ("C", context) });
    }

    // The child being told keeps its index, so nothing but the unpushed child itself shows the change.
    [Fact]
    public void BindingContext_ChildsHandlerSwapsAnEarlierAndALaterSibling_ShouldTellEveryChildOnce()
    {
        object context = new object();
        ContainerRuntime parent = CreateParent("A", "B", "C");
        WhenGiven(parent.Children[1], context, () =>
        {
            parent.Children.Move(2, 0);
            parent.Children.Move(1, 2);
        });

        parent.BindingContext = context;

        parent.Children.Select(child => child.Name).ShouldBe(new[] { "C", "B", "A" });
        _told.ShouldBe(new List<(string, object?)> { ("A", context), ("B", context), ("C", context) });
    }

    [Fact]
    public void BindingContext_ChildsHandlerReplacesItAndRemovesASibling_ShouldTellTheRestOnlyTheFinalContext()
    {
        object replaced = new object();
        object final = new object();
        ContainerRuntime parent = CreateParent("A", "B", "C", "D");
        GraphicalUiElement removed = parent.Children[1];
        WhenGiven(parent.Children[0], replaced, () =>
        {
            parent.RemoveChild(removed);
            parent.BindingContext = final;
            parent.AddChild(CreateChild("Added"));
        });

        parent.BindingContext = replaced;

        parent.Children.ShouldAllBe(child => child.BindingContext == final);
        removed.BindingContext.ShouldBeNull();
        _told.ShouldBe(new List<(string, object?)>
        {
            ("A", replaced), ("Added", final), ("A", final), ("C", final), ("D", final)
        });
    }

    [Fact]
    public void BindingContext_FormsControlsBindingChangesTheSiblings_ShouldBindEveryControlLeft()
    {
        PushViewModel viewModel = new PushViewModel { Text = "bound" };
        StackPanel panel = new StackPanel();
        TextBox first = CreateBoundTextBox();
        TextBox removed = CreateBoundTextBox();
        TextBox last = CreateBoundTextBox();
        TextBox added = CreateBoundTextBox();
        panel.AddChild(first);
        panel.AddChild(removed);
        panel.AddChild(last);
        first.TextChanged += (_, _) =>
        {
            panel.RemoveChild(removed);
            panel.AddChild(added);
        };

        panel.BindingContext = viewModel;

        first.Text.ShouldBe("bound");
        last.Text.ShouldBe("bound");
        added.Text.ShouldBe("bound");
        removed.BindingContext.ShouldBeNull();
        removed.Text.ShouldNotBe("bound");
    }

    private static TextBox CreateBoundTextBox()
    {
        TextBox textBox = new TextBox();
        textBox.SetBinding(nameof(TextBox.Text), nameof(PushViewModel.Text));
        return textBox;
    }

    [Fact]
    public void BindingContext_PushedToChildren_ShouldAllocateOnlyEachElementsEventArgs()
    {
        ContainerRuntime single = new ContainerRuntime();
        ContainerRuntime parent = new ContainerRuntime();
        for (int i = 0; i < 9; i++)
        {
            parent.AddChild(new ContainerRuntime());
        }
        MeasurePush(single);
        MeasurePush(parent);

        long singleBytes = MeasurePush(single);
        long parentBytes = MeasurePush(parent);

        singleBytes.ShouldBeGreaterThan(0);
        parentBytes.ShouldBe(singleBytes * 10);
    }

    private static long MeasurePush(GraphicalUiElement element)
    {
        object first = new object();
        object second = new object();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            element.BindingContext = first;
            element.BindingContext = second;
        }
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private class PushViewModel : Gum.Mvvm.ViewModel
    {
        public string Text
        {
            get => Get<string>();
            set => Set(value);
        }
    }
}
