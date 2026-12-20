using System.ComponentModel;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using MonoGameGum.TestsCommon;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms.Data;

/// <summary>
/// A source change reads the bound view model property once: the binding's getter reads it, and the path
/// observer does not read it again (issue #9417).
/// </summary>
public class BindingSourceReadCountTests : BaseTestClass
{
    private class CountingViewModel : INotifyPropertyChanged
    {
        private int _value;
        public int ValueReads;

        public int Value
        {
            get
            {
                ValueReads++;
                return _value;
            }
            set
            {
                _value = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private class ParentViewModel
    {
        public CountingViewModel Child { get; } = new();
    }

    [Fact]
    public void LeafChange_OnVisualBinding_ReadsSourceOnce()
    {
        CountingViewModel vm = new();
        ContainerRuntime container = new();
        container.BindingContext = vm;
        container.SetBinding(nameof(container.X), nameof(vm.Value));
        vm.ValueReads = 0;

        vm.Value = 5;

        container.X.ShouldBe(5);
        vm.ValueReads.ShouldBe(1);
    }

    [Fact]
    public void LeafChange_OnNestedPathFormsBinding_ReadsSourceOnce()
    {
        ParentViewModel vm = new();
        Label label = new();
        label.BindingContext = vm;
        label.SetBinding(nameof(Label.Text), "Child.Value");
        vm.Child.ValueReads = 0;

        vm.Child.Value = 7;

        label.Text.ShouldBe("7");
        vm.Child.ValueReads.ShouldBe(1);
    }
}
