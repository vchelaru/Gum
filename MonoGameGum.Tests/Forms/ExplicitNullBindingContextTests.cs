using System.Collections.ObjectModel;
using Gum.Forms.Controls;
using Gum.Forms.DefaultVisuals.V3;
using Gum.Mvvm;
using Gum.Wireframe;
using MonoGameGum.GueDeriving;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// An explicit <c>BindingContext = null</c> means no context, as WPF's local <c>DataContext = null</c> does:
/// the parent's context does not show through, and children inherit the null. <c>ClearBindingContext()</c>
/// drops the element's own context so it inherits its parent's again, like WPF's <c>ClearValue</c>.
/// </summary>
public class ExplicitNullBindingContextTests : BaseTestClass
{
    private class NameViewModel : ViewModel
    {
        public string? Name { get => Get<string?>(); set => Set(value); }
        public NameViewModel? Child { get => Get<NameViewModel?>(); set => Set(value); }
        public ObservableCollection<NameViewModel> Items { get => Get<ObservableCollection<NameViewModel>>(); set => Set(value); }
    }

    [Fact]
    public void Visual_SetToNull_HasNoContextAndChildrenInheritNull()
    {
        NameViewModel vm = new() { Name = "parent" };
        ContainerRuntime parent = new() { BindingContext = vm };
        ContainerRuntime sut = new();
        parent.Children.Add(sut);
        TextRuntime text = new() { Text = "authored" };
        text.SetBinding(nameof(TextRuntime.Text), nameof(NameViewModel.Name));
        sut.Children.Add(text);
        text.Text.ShouldBe("parent");

        sut.BindingContext = null;

        sut.BindingContext.ShouldBeNull();
        text.BindingContext.ShouldBeNull();
        text.Text.ShouldBe("authored");
    }

    [Fact]
    public void Forms_SetToNull_HasNoContextAndChildrenInheritNull()
    {
        NameViewModel vm = new() { Name = "parent" };
        StackPanel parent = new() { BindingContext = vm };
        StackPanel sut = new();
        parent.AddChild(sut);
        Label label = new();
        string authored = label.Text;
        label.SetBinding(nameof(Label.Text), nameof(NameViewModel.Name));
        sut.AddChild(label);
        label.Text.ShouldBe("parent");

        sut.BindingContext = null;

        sut.BindingContext.ShouldBeNull();
        label.BindingContext.ShouldBeNull();
        label.Text.ShouldBe(authored);
    }

    [Fact]
    public void SetToNull_ParentContextChangedAfterwards_StaysNull()
    {
        StackPanel parent = new() { BindingContext = new NameViewModel { Name = "first" } };
        Label sut = new();
        parent.AddChild(sut);
        sut.SetBinding(nameof(Label.Text), nameof(NameViewModel.Name));
        sut.BindingContext = null;

        parent.BindingContext = new NameViewModel { Name = "second" };

        sut.BindingContext.ShouldBeNull();
        sut.Text.ShouldNotBe("second");
    }

    [Fact]
    public void SetToNull_MovedToAnotherParent_StaysNull()
    {
        StackPanel first = new() { BindingContext = new NameViewModel { Name = "first" } };
        StackPanel second = new() { BindingContext = new NameViewModel { Name = "second" } };
        Label sut = new();
        first.AddChild(sut);
        sut.BindingContext = null;

        second.AddChild(sut);

        sut.BindingContext.ShouldBeNull();
    }

    [Fact]
    public void Visual_ClearBindingContext_InheritsParentContextAgain()
    {
        NameViewModel vm = new() { Name = "parent" };
        ContainerRuntime parent = new() { BindingContext = vm };
        TextRuntime sut = new() { BindingContext = new NameViewModel { Name = "own" } };
        sut.SetBinding(nameof(TextRuntime.Text), nameof(NameViewModel.Name));
        parent.Children.Add(sut);
        sut.Text.ShouldBe("own");

        sut.ClearBindingContext();

        sut.BindingContext.ShouldBe(vm);
        sut.Text.ShouldBe("parent");
        NameViewModel second = new() { Name = "second" };
        parent.BindingContext = second;
        sut.BindingContext.ShouldBe(second);
        sut.Text.ShouldBe("second");
    }

    [Fact]
    public void Forms_ClearBindingContextAfterNull_InheritsParentContextAgain()
    {
        NameViewModel vm = new() { Name = "parent" };
        StackPanel parent = new() { BindingContext = vm };
        Label sut = new();
        parent.AddChild(sut);
        sut.SetBinding(nameof(Label.Text), nameof(NameViewModel.Name));
        sut.BindingContext = null;

        sut.ClearBindingContext();

        sut.BindingContext.ShouldBe(vm);
        sut.Text.ShouldBe("parent");
    }

    [Fact]
    public void ClearBindingContext_NoOwnContext_KeepsInheriting()
    {
        NameViewModel vm = new() { Name = "parent" };
        StackPanel parent = new() { BindingContext = vm };
        Label sut = new();
        parent.AddChild(sut);

        sut.ClearBindingContext();

        sut.BindingContext.ShouldBe(vm);
    }

    [Fact]
    public void OwnContextSameAsParents_ParentContextChanged_KeepsOwn()
    {
        NameViewModel vm = new() { Name = "parent" };
        StackPanel parent = new() { BindingContext = vm };
        Label sut = new();
        parent.AddChild(sut);
        sut.BindingContext = vm;

        parent.BindingContext = new NameViewModel { Name = "second" };

        sut.BindingContext.ShouldBe(vm);
    }

    [Fact]
    public void Forms_SetToNull_VisualReplaced_StaysNull()
    {
        StackPanel parent = new() { BindingContext = new NameViewModel { Name = "parent" } };
        Label sut = new();
        parent.AddChild(sut);
        sut.BindingContext = null;

        sut.Visual = new LabelVisual(tryCreateFormsObject: false);
        parent.Visual.Children.Add(sut.Visual);

        sut.BindingContext.ShouldBeNull();
    }

    [Fact]
    public void Forms_OwnContextSameAsParents_VisualReplaced_KeepsOwnAfterParentChanges()
    {
        NameViewModel vm = new() { Name = "parent" };
        StackPanel parent = new() { BindingContext = vm };
        Label sut = new();
        parent.AddChild(sut);
        sut.BindingContext = vm;

        sut.Visual = new LabelVisual(tryCreateFormsObject: false);
        parent.Visual.Children.Add(sut.Visual);
        parent.BindingContext = new NameViewModel { Name = "second" };

        sut.BindingContext.ShouldBe(vm);
    }

    [Fact]
    public void ClearBinding_ExplicitNullBeforeBinding_RestoresNull()
    {
        NameViewModel vm = new() { Name = "parent", Child = new NameViewModel { Name = "child" } };
        StackPanel parent = new() { BindingContext = vm };
        StackPanel sut = new();
        parent.AddChild(sut);
        sut.BindingContext = null;
        sut.SetBinding(nameof(FrameworkElement.BindingContext), nameof(NameViewModel.Child));
        sut.BindingContext.ShouldBe(vm.Child);

        sut.ClearBinding(nameof(FrameworkElement.BindingContext));

        sut.BindingContext.ShouldBeNull();
    }

    [Fact]
    public void ClearBinding_OwnContextSameAsParentsBeforeBinding_RestoresOwn()
    {
        NameViewModel vm = new() { Name = "parent", Child = new NameViewModel { Name = "child" } };
        StackPanel parent = new() { BindingContext = vm };
        StackPanel sut = new();
        parent.AddChild(sut);
        sut.BindingContext = vm;
        sut.SetBinding(nameof(FrameworkElement.BindingContext), nameof(NameViewModel.Child));

        sut.ClearBinding(nameof(FrameworkElement.BindingContext));
        parent.BindingContext = new NameViewModel { Name = "second" };

        sut.BindingContext.ShouldBe(vm);
    }

    [Fact]
    public void BoundContext_SourceBecomesNull_ThenClearBinding_InheritsAgain()
    {
        NameViewModel vm = new() { Name = "parent", Child = new NameViewModel { Name = "child" } };
        StackPanel parent = new() { BindingContext = vm };
        StackPanel sut = new();
        parent.AddChild(sut);
        sut.SetBinding(nameof(FrameworkElement.BindingContext), nameof(NameViewModel.Child));

        parent.BindingContext = null;
        sut.BindingContext.ShouldBeNull();
        parent.BindingContext = vm;
        sut.ClearBinding(nameof(FrameworkElement.BindingContext));

        sut.BindingContext.ShouldBe(vm);
    }

    [Fact]
    public void PausedOutOfRoot_SetToNull_StaysNullAfterReAdd()
    {
        NameViewModel vm = new() { Name = "parent" };
        StackPanel screen = new();
        StackPanel sut = new();
        screen.AddChild(sut);
        Label label = new();
        string authored = label.Text;
        label.SetBinding(nameof(Label.Text), nameof(NameViewModel.Name));
        sut.AddChild(label);
        screen.AddToRoot();
        screen.BindingContext = vm;
        label.Text.ShouldBe("parent");
        screen.RemoveFromRoot();

        sut.BindingContext = null;
        screen.AddToRoot();

        sut.BindingContext.ShouldBeNull();
        label.BindingContext.ShouldBeNull();
        label.Text.ShouldBe(authored);
        screen.RemoveFromRoot();
    }

    [Fact]
    public void PausedOutOfRoot_ClearBindingContext_FollowsScreenAfterReAdd()
    {
        NameViewModel vm = new() { Name = "parent" };
        StackPanel screen = new();
        Label sut = new() { BindingContext = new NameViewModel { Name = "own" } };
        sut.SetBinding(nameof(Label.Text), nameof(NameViewModel.Name));
        screen.AddChild(sut);
        screen.AddToRoot();
        screen.BindingContext = vm;
        screen.RemoveFromRoot();

        sut.ClearBindingContext();
        screen.AddToRoot();

        sut.BindingContext.ShouldBe(vm);
        sut.Text.ShouldBe("parent");
        screen.RemoveFromRoot();
    }

    [Fact]
    public void BoundItems_InheritedContextSetToNull_LetsGoOfCollection()
    {
        NameViewModel vm = new() { Items = new() { new NameViewModel { Name = "one" } } };
        StackPanel parent = new() { BindingContext = vm };
        ListBox sut = new();
        sut.SetBinding(nameof(ListBox.Items), nameof(NameViewModel.Items));
        parent.AddChild(sut);
        sut.Items.ShouldBeSameAs(vm.Items);

        sut.BindingContext = null;
        vm.Items.Add(new NameViewModel { Name = "two" });

        sut.Items.ShouldNotBeSameAs(vm.Items);
        sut.Items.Count.ShouldBe(0);
    }

    [Fact]
    public void NullItem_RowHasNoContext()
    {
        NameViewModel listVm = new() { Name = "list" };
        ListBox sut = new() { BindingContext = listVm };

        sut.Items.Add(new NameViewModel { Name = "one" });
        sut.Items.Add(null);

        sut.ListBoxItems[1].BindingContext.ShouldBeNull();
    }
}
