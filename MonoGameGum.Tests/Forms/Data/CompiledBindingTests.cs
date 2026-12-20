using System.ComponentModel;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using MonoGameGum.Tests.Performance;
using MonoGameGum.TestsCommon;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms.Data;

/// <summary>
/// SetCompiledBinding with a typed getter (and setter) reads and writes the source through the delegates, with the same
/// behavior as the string binding (issue #9417).
/// </summary>
public class CompiledBindingTests : BaseTestClass
{
    private class CountingViewModel : INotifyPropertyChanged
    {
        private static readonly PropertyChangedEventArgs _valueArgs = new(nameof(Value));
        private static readonly PropertyChangedEventArgs _nameArgs = new(nameof(Name));
        private int _value;
        private string? _name;
        public int PropertyReads;

        public int Value
        {
            get
            {
                PropertyReads++;
                return _value;
            }
            set
            {
                _value = value;
                PropertyChanged?.Invoke(this, _valueArgs);
            }
        }

        // Reads the value without counting, so a property read can only come from reflection or an expression tree.
        public int PeekValue() => _value;

        public string? Name
        {
            get => _name;
            set
            {
                _name = value;
                PropertyChanged?.Invoke(this, _nameArgs);
            }
        }

        private static readonly PropertyChangedEventArgs _sizeArgs = new(nameof(Size));
        private float _size;

        public float Size
        {
            get => _size;
            set
            {
                _size = value;
                PropertyChanged?.Invoke(this, _sizeArgs);
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [Fact]
    public void LeafChange_OnVisual_ReadsOnlyThroughGetter()
    {
        CountingViewModel vm = new();
        ContainerRuntime container = new();
        container.BindingContext = vm;
        int getterCalls = 0;
        container.SetCompiledBinding(nameof(container.X), nameof(vm.Value), (CountingViewModel v) =>
        {
            getterCalls++;
            return (float)v.PeekValue();
        });
        getterCalls = 0;
        vm.PropertyReads = 0;

        vm.Value = 5;

        container.X.ShouldBe(5);
        getterCalls.ShouldBe(1);
        vm.PropertyReads.ShouldBe(0);
    }

    [Fact]
    public void LeafChange_GetterOfTargetType_AllocatesNothing()
    {
        CountingViewModel vm = new();
        ContainerRuntime container = new();
        container.BindingContext = vm;
        container.SetCompiledBinding(nameof(container.X), nameof(vm.Value), (CountingViewModel v) => (float)v.PeekValue());
        int value = 0;

        AllocationResult result = AllocationMeasurer.Measure(
            () => vm.Value = ++value,
            warmupIterations: 50,
            measuredIterations: 1000);

        container.X.ShouldBe(value);
        result.TotalBytes.ShouldBe(0);
    }

    [Fact]
    public void LeafChange_GetterOfOtherType_ConvertsLikeStringBinding()
    {
        CountingViewModel vm = new();
        ContainerRuntime compiled = new();
        ContainerRuntime byName = new();
        compiled.BindingContext = vm;
        byName.BindingContext = vm;
        compiled.SetCompiledBinding(nameof(compiled.X), nameof(vm.Value), (CountingViewModel v) => v.PeekValue());
        byName.SetBinding(nameof(byName.X), nameof(vm.Value));

        vm.Value = 7;

        compiled.X.ShouldBe(7);
        compiled.X.ShouldBe(byName.X);
    }

    [Fact]
    public void Text_FormattingGetter_MatchesStringBindingFormat()
    {
        CountingViewModel vm = new();
        TextRuntime compiled = new();
        TextRuntime byName = new();
        compiled.BindingContext = vm;
        byName.BindingContext = vm;
        compiled.SetCompiledBinding(nameof(compiled.Text), nameof(vm.Value), (CountingViewModel v) => v.PeekValue().ToString("N0"));
        byName.SetBinding(nameof(byName.Text), nameof(vm.Value), "N0");

        vm.Value = 1234567;

        compiled.Text.ShouldBe(byName.Text);
    }

    [Fact]
    public void FormsTextBox_WithSetter_WritesEditToViewModel()
    {
        CountingViewModel vm = new();
        TextBox textBox = new();
        textBox.BindingContext = vm;
        int setterCalls = 0;
        textBox.SetCompiledBinding(nameof(TextBox.Text), nameof(vm.Name), (CountingViewModel v) => v.Name,
            (v, text) =>
            {
                setterCalls++;
                v.Name = text;
            });

        textBox.Text = "typed";

        vm.Name.ShouldBe("typed");
        setterCalls.ShouldBe(1);
    }

    [Fact]
    public void FormsTextBox_WithoutSetter_LeavesViewModelUnchanged()
    {
        CountingViewModel vm = new() { Name = "start" };
        TextBox textBox = new();
        textBox.BindingContext = vm;
        textBox.SetCompiledBinding(nameof(TextBox.Text), nameof(vm.Name), (CountingViewModel v) => v.Name);

        textBox.Text = "typed";

        vm.Name.ShouldBe("start");
    }

    [Fact]
    public void FormsLabel_BindingContextBecomesNull_ResetsLikeStringBinding()
    {
        CountingViewModel vm = new() { Name = "bound" };
        Label compiled = new();
        Label byName = new();
        compiled.BindingContext = vm;
        byName.BindingContext = vm;
        compiled.SetCompiledBinding(nameof(Label.Text), nameof(vm.Name), (CountingViewModel v) => v.Name);
        byName.SetBinding(nameof(Label.Text), nameof(vm.Name));

        compiled.BindingContext = null;
        byName.BindingContext = null;

        compiled.Text.ShouldNotBe("bound");
        compiled.Text.ShouldBe(byName.Text);
    }

    [Fact]
    public void Visual_BindingContextBecomesNull_ResetsLikeStringBinding()
    {
        CountingViewModel vm = new() { Value = 3 };
        ContainerRuntime compiled = new();
        ContainerRuntime byName = new();
        compiled.BindingContext = vm;
        byName.BindingContext = vm;
        compiled.SetCompiledBinding(nameof(compiled.X), nameof(vm.Value), (CountingViewModel v) => (float)v.PeekValue());
        byName.SetBinding(nameof(byName.X), nameof(vm.Value));

        compiled.BindingContext = null;
        byName.BindingContext = null;

        compiled.X.ShouldBe(0);
        compiled.X.ShouldBe(byName.X);
    }

    [Fact]
    public void BindingContextChange_ShowsNewViewModel()
    {
        CountingViewModel first = new() { Name = "first" };
        CountingViewModel second = new() { Name = "second" };
        TextRuntime text = new();
        text.BindingContext = first;
        text.SetCompiledBinding(nameof(text.Text), nameof(first.Name), (CountingViewModel v) => v.Name);

        text.BindingContext = second;
        first.Name = "changed after swap";

        text.Text.ShouldBe("second");
    }

    private class ParentViewModel
    {
        public CountingViewModel Child { get; } = new();
    }

    [Fact]
    public void InferredName_PlainMemberAccess_WatchesThatMember()
    {
        CountingViewModel vm = new();
        TextRuntime text = new();
        text.BindingContext = vm;
        text.SetCompiledBinding(nameof(text.Text), (CountingViewModel v) => v.Name);

        vm.Name = "changed";

        text.Text.ShouldBe("changed");
        IsCompiled(text, nameof(text.Text)).ShouldBeTrue();
    }

    [Fact]
    public void InferredName_StaticDottedPath_WatchesLeaf()
    {
        ParentViewModel vm = new();
        Label label = new();
        label.BindingContext = vm;
        label.SetCompiledBinding(nameof(Label.Text), static (ParentViewModel p) => p.Child.Name);

        vm.Child.Name = "leaf";

        label.Text.ShouldBe("leaf");
    }

    [Fact]
    public void InferredName_LineBreaksAroundDots_WatchesLeaf()
    {
        ParentViewModel vm = new();
        Label label = new();
        label.BindingContext = vm;
        label.SetCompiledBinding(nameof(Label.Text), (ParentViewModel p) => p
            .Child
            .Name);

        vm.Child.Name = "leaf";

        label.Text.ShouldBe("leaf");
    }

    [Fact]
    public void InferredName_WithSetter_WritesEditToViewModel()
    {
        CountingViewModel vm = new();
        TextBox textBox = new();
        textBox.BindingContext = vm;
        textBox.SetCompiledBinding(nameof(TextBox.Text), (CountingViewModel v) => v.Name, (v, text) => v.Name = text);

        textBox.Text = "typed";

        vm.Name.ShouldBe("typed");
    }

    [Fact]
    public void InferredName_GetterThatIsNotMemberAccess_Throws()
    {
        ContainerRuntime container = new();

        ArgumentException exception = Should.Throw<ArgumentException>(() =>
            container.SetCompiledBinding(nameof(container.X), (CountingViewModel v) => (float)v.Value));

        exception.Message.ShouldContain("SetCompiledBinding(uiProperty, nameof(CountingViewModel.Member), getter)");
    }

    [Fact]
    public void InferredName_GetterOfTargetType_AllocatesNothing()
    {
        CountingViewModel vm = new();
        ContainerRuntime container = new();
        container.BindingContext = vm;
        container.SetCompiledBinding(nameof(container.X), (CountingViewModel v) => v.Size);
        float value = 0;

        AllocationResult result = AllocationMeasurer.Measure(
            () => vm.Size = ++value,
            warmupIterations: 50,
            measuredIterations: 1000);

        container.X.ShouldBe(value);
        result.TotalBytes.ShouldBe(0);
    }

    // A SetBinding overload taking (string, Func<TVm, TValue>) would win over these at compile time, which is why
    // the delegate overloads are named SetCompiledBinding. Their own two overloads differ by a string or Func second
    // argument: the explicit-name calls above pass getters (PeekValue, casts) that the name-inferring overload rejects.
    [Fact]
    public void ExistingLambdaOverloads_StillBindByReflectedPath()
    {
        CountingViewModel vm = new();
        TextRuntime visualTyped = new();
        TextRuntime visualUntyped = new();
        TextBox formsTyped = new();
        Label formsUntyped = new();
        Label formsClosure = new();
        Label formsBinding = new();

        visualTyped.SetBinding<CountingViewModel>(nameof(visualTyped.Text), v => v.Name);
        visualUntyped.SetBinding(nameof(visualUntyped.Text), (CountingViewModel v) => v.Name);
        formsTyped.SetBinding<CountingViewModel>(nameof(TextBox.Text), v => v.Name);
        formsUntyped.SetBinding(nameof(Label.Text), (CountingViewModel v) => v.Name);
        formsClosure.SetBinding(nameof(Label.Text), () => vm.Name);
        formsBinding.SetBinding(nameof(Label.Text), new Gum.Forms.Data.Binding<CountingViewModel>(v => v.Name));

        IsCompiled(visualTyped, nameof(visualTyped.Text)).ShouldBeFalse();
        IsCompiled(visualUntyped, nameof(visualUntyped.Text)).ShouldBeFalse();
        IsCompiled(formsTyped, nameof(TextBox.Text)).ShouldBeFalse();
        IsCompiled(formsUntyped, nameof(Label.Text)).ShouldBeFalse();
        IsCompiled(formsClosure, nameof(Label.Text)).ShouldBeFalse();
        IsCompiled(formsBinding, nameof(Label.Text)).ShouldBeFalse();
    }

    private static bool IsCompiled(object target, string uiProperty)
    {
        Gum.Forms.Data.PropertyRegistry registry = target is FrameworkElement element
            ? element.PropertyRegistry
            : (Gum.Forms.Data.PropertyRegistry)typeof(Gum.Wireframe.GraphicalUiElement)
                .GetField("_propertyRegistry", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .GetValue(target)!;
        foreach (KeyValuePair<string, Gum.Forms.Data.Binding> binding in registry.GetBindings())
        {
            if (binding.Key == uiProperty)
            {
                return binding.Value.CompiledSource is not null;
            }
        }
        throw new InvalidOperationException($"{uiProperty} is not bound.");
    }
}
