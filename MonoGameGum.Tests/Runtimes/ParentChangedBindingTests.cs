using Gum.GueDeriving;
using Gum.Wireframe;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// A visual takes its parent's BindingContext when it is parented. That runs without going through
// ParentChanged, so the event's args are allocated only when something subscribes (#8615).
public class ParentChangedBindingTests : BaseTestClass
{
    // The constructor parents before its per-instance wiring runs; that parenting inherits the context
    // like any other.
    [Fact]
    public void Constructor_WithContainingElement_ShouldFollowItsContext()
    {
        var context = new object();
        var laterContext = new object();
        var parent = new ContainerRuntime { BindingContext = context };

        var child = new GraphicalUiElement(new global::RenderingLibrary.Graphics.InvisibleRenderable(), parent);
        child.BindingContext.ShouldBeSameAs(context);
        parent.BindingContext = laterContext;

        child.Parent.ShouldBeSameAs(parent);
        child.BindingContext.ShouldBeSameAs(laterContext);
    }

    [Fact]
    public void Parent_Reparented_ShouldFollowTheNewParentsContextBeforeParentChangedSubscribersRun()
    {
        var firstContext = new object();
        var secondContext = new object();
        var laterContext = new object();
        var first = new ContainerRuntime { BindingContext = firstContext };
        var second = new ContainerRuntime { BindingContext = secondContext };
        var child = new ContainerRuntime();
        object? contextSeenBySubscriber = null;
        GraphicalUiElement.ParentChangedEventArgs? argsSeen = null;
        child.ParentChanged += (_, args) =>
        {
            contextSeenBySubscriber = child.BindingContext;
            argsSeen = args;
        };

        first.AddChild(child);
        child.BindingContext.ShouldBeSameAs(firstContext);
        second.AddChild(child);
        first.BindingContext = laterContext;

        contextSeenBySubscriber.ShouldBeSameAs(secondContext);
        argsSeen!.OldValue.ShouldBeSameAs(first);
        argsSeen.NewValue.ShouldBeSameAs(second);
        child.BindingContext.ShouldBeSameAs(secondContext);
        second.BindingContext = laterContext;
        child.BindingContext.ShouldBeSameAs(laterContext);
    }

    [Fact]
    public void Parent_SetToNull_ShouldStopFollowingTheOldParentsContext()
    {
        var context = new object();
        var parent = new ContainerRuntime { BindingContext = context };
        var child = new ContainerRuntime();
        parent.AddChild(child);

        child.Parent = null;
        parent.BindingContext = new object();

        child.BindingContext.ShouldBeNull();
    }

    [Fact]
    public void BindingContext_ReplacedByAChildsHandlerWhilePushed_ShouldGiveSiblingsOnlyTheFinalContext()
    {
        object replacedContext = new object();
        object finalContext = new object();
        ContainerRuntime parent = new ContainerRuntime();
        ContainerRuntime first = new ContainerRuntime();
        ContainerRuntime second = new ContainerRuntime();
        parent.AddChild(first);
        parent.AddChild(second);
        first.BindingContextChanged += (_, _) =>
        {
            if (parent.BindingContext == replacedContext)
            {
                parent.BindingContext = finalContext;
            }
        };
        List<object?> contextsOfSecond = new List<object?>();
        second.BindingContextChanged += (_, _) => contextsOfSecond.Add(second.BindingContext);

        parent.BindingContext = replacedContext;

        first.BindingContext.ShouldBeSameAs(finalContext);
        second.BindingContext.ShouldBeSameAs(finalContext);
        contextsOfSecond.ShouldBe(new List<object?> { finalContext });
    }

    // An instance of a loaded component has it as both Parent and ElementGueContainingThis, and only leaves
    // the first.
    [Fact]
    public void Children_ClearedByTheParentsContextHandler_ShouldNotTakeTheNewContext()
    {
        ContainerRuntime parent = new ContainerRuntime { BindingContext = new object() };
        parent.BindingContextChanged += (_, _) => parent.Children.Clear();
        ContainerRuntime child = new ContainerRuntime();
        parent.AddChild(child);
        child.ElementGueContainingThis = parent;

        parent.BindingContext = new object();

        child.Parent.ShouldBeNull();
        child.BindingContext.ShouldBeNull();
    }

    [Fact]
    public void Clone_Parented_ShouldTakeItsNewParentsContext()
    {
        var context = new object();
        var source = new ContainerRuntime();
        new ContainerRuntime().AddChild(source);
        var clone = (ContainerRuntime)source.Clone();
        var newParent = new ContainerRuntime { BindingContext = context };

        newParent.AddChild(clone);

        clone.BindingContext.ShouldBeSameAs(context);
    }
}
