using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.Forms.Controls.Primitives;
using Gum.Forms.Data;
using Gum.Mvvm;
using Gum.Wireframe;
using Gum.GueDeriving;
using Shouldly;
using System;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Forms;

public class RangeBaseTests : BaseTestClass
{
    class ValueOnlyRange : RangeBase
    {
        public ValueOnlyRange(InteractiveGue visual) : base(visual) { }
    }

    private static RangeBase CreateControl(Type type)
    {
        return (RangeBase)Activator.CreateInstance(type)!;
    }

    // The defaults are 0 to 100 with a Value of 0, so either range below is invalid after its first assignment.
    [Theory]
    [InlineData(typeof(Slider))]
    [InlineData(typeof(ProgressBar))]
    [InlineData(typeof(ScrollBar))]
    public void MinimumThenMaximum_SetAboveTheOldRange_MovesValueToMinimumOnce(Type type)
    {
        RangeBase range = CreateControl(type);
        int changes = 0;
        range.ValueChanged += (_, _) => changes++;

        range.Minimum = 200;
        range.Maximum = 300;

        range.Value.ShouldBe(200);
        changes.ShouldBe(1);
    }

    [Theory]
    [InlineData(typeof(Slider))]
    [InlineData(typeof(ProgressBar))]
    [InlineData(typeof(ScrollBar))]
    public void MaximumThenMinimum_SetBelowTheOldRange_MovesValueToMaximumOnce(Type type)
    {
        RangeBase range = CreateControl(type);
        int changes = 0;
        range.ValueChanged += (_, _) => changes++;

        range.Maximum = -200;
        range.Minimum = -300;

        range.Value.ShouldBe(-200);
        changes.ShouldBe(1);
    }

    // Value is bound before the range fits it, so the control's old range cuts it off on the way.
    [Theory]
    [InlineData(200.0, 300.0, 250.0, "Value", "Minimum", "Maximum")]
    [InlineData(200.0, 300.0, 250.0, "Minimum", "Value", "Maximum")]
    [InlineData(-300.0, -200.0, -250.0, "Value", "Maximum", "Minimum")]
    [InlineData(-300.0, -200.0, -250.0, "Maximum", "Value", "Minimum")]
    public void BoundRange_ViewModelValueInRange_IsShownAndNotOverwritten(
        double minimum, double maximum, double value, params string[] bindingOrder)
    {
        RangeViewModel viewModel = new() { Minimum = minimum, Maximum = maximum, Value = value };
        List<string?> written = new();
        viewModel.PropertyChanged += (_, args) => written.Add(args.PropertyName);
        Slider slider = new();
        foreach (string property in bindingOrder)
        {
            slider.SetBinding(property, property);
        }

        slider.BindingContext = viewModel;

        slider.Value.ShouldBe(value);
        written.ShouldBeEmpty();
    }

    [Fact]
    public void BoundRange_MovedAwayFromTheValue_ClampsControlAndViewModelOnce()
    {
        RangeViewModel viewModel = new() { Minimum = 0, Maximum = 100, Value = 50 };
        Slider slider = CreateBoundSlider(viewModel, new Binding(nameof(Slider.Value)));
        int changes = 0;
        slider.ValueChanged += (_, _) => changes++;

        viewModel.Minimum = 200;
        viewModel.Maximum = 300;

        slider.Value.ShouldBe(200);
        viewModel.Value.ShouldBe(200);
        changes.ShouldBe(1);
    }

    // Minimum and Maximum attach to the new view model while Value still points at the old one.
    [Fact]
    public void BoundRange_SwappedToAViewModelOfAnotherType_ShowsItsValue()
    {
        RangeViewModel first = new() { Minimum = 0, Maximum = 100, Value = 50 };
        OtherRangeViewModel second = new() { Minimum = 200, Maximum = 300, Value = 250 };
        Slider slider = CreateBoundSlider(first, new Binding(nameof(Slider.Value)));

        slider.BindingContext = second;

        slider.Value.ShouldBe(250);
        second.Value.ShouldBe(250);
        first.Value.ShouldBe(50);
    }

    // The clamp counts as a pending edit, which is written to the old view model while the new one is attaching.
    [Fact]
    public void BoundRange_LostFocusValueSwappedToAViewModelOfAnotherType_ShowsItsValue()
    {
        RangeViewModel first = new() { Minimum = 0, Maximum = 100, Value = 50 };
        OtherRangeViewModel second = new() { Minimum = 200, Maximum = 300, Value = 250 };
        Slider slider = CreateBoundSlider(
            first, new Binding(nameof(Slider.Value)) { UpdateSourceTrigger = UpdateSourceTrigger.LostFocus });

        slider.BindingContext = second;

        slider.Value.ShouldBe(250);
        second.Value.ShouldBe(250);
    }

    [Theory]
    [InlineData(BindingMode.OneWay, UpdateSourceTrigger.Default)]
    [InlineData(BindingMode.TwoWay, UpdateSourceTrigger.LostFocus)]
    public void BoundRange_InvalidThenRestored_KeepsAnEditTheViewModelDoesNotHave(
        BindingMode mode, UpdateSourceTrigger trigger)
    {
        RangeViewModel viewModel = new() { Minimum = 0, Maximum = 100, Value = 50 };
        Slider slider = CreateBoundSlider(
            viewModel, new Binding(nameof(Slider.Value)) { Mode = mode, UpdateSourceTrigger = trigger });
        slider.Value = 70;

        viewModel.Maximum = -1;
        viewModel.Maximum = 100;

        slider.Value.ShouldBe(70);
        viewModel.Value.ShouldBe(50);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Value_BoundIsNaNThenRestored_IsKept(bool isMaximum)
    {
        ProgressBar progressBar = new() { Value = 50 };

        if (isMaximum)
        {
            progressBar.Maximum = double.NaN;
        }
        else
        {
            progressBar.Minimum = double.NaN;
        }
        progressBar.Value.ShouldBe(50);

        progressBar.Minimum = 0;
        progressBar.Maximum = 100;
        progressBar.Value.ShouldBe(50);
    }

    [Fact]
    public void ApplyState_MovingTheRange_MovesValueIntoIt()
    {
        ComponentSave component = new ComponentSave { Name = "Controls/ProgressBar", BaseType = "Container" };
        StateSave state = new StateSave { Name = "High", ParentContainer = component };
        state.Variables.Add(new VariableSave { Name = "Minimum", Type = "double", Value = 200.0, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Maximum", Type = "double", Value = 300.0, SetsValue = true });
        ProgressBar progressBar = new();
        progressBar.Visual.ElementSave = component;

        progressBar.Visual.ApplyState(state);

        progressBar.Maximum.ShouldBe(300);
        progressBar.Value.ShouldBe(200);
    }

    private static Slider CreateBoundSlider(ViewModel viewModel, Binding valueBinding)
    {
        Slider slider = new() { BindingContext = viewModel };
        slider.SetBinding(nameof(Slider.Minimum), nameof(RangeViewModel.Minimum));
        slider.SetBinding(nameof(Slider.Maximum), nameof(RangeViewModel.Maximum));
        slider.SetBinding(nameof(Slider.Value), valueBinding);
        return slider;
    }

    // Not derived from RangeViewModel, so a getter built for one cannot read the other.
    private class OtherRangeViewModel : ViewModel
    {
        public double Minimum { get => Get<double>(); set => Set(value); }
        public double Maximum { get => Get<double>(); set => Set(value); }
        public double Value { get => Get<double>(); set => Set(value); }
    }

    private class RangeViewModel : ViewModel
    {
        public double Minimum { get => Get<double>(); set => Set(value); }
        public double Maximum { get => Get<double>(); set => Set(value); }
        public double Value { get => Get<double>(); set => Set(value); }
    }

    [Fact]
    public void Value_ShouldClamp_WhenVisualHasNoThumbOrTrack()
    {
        ValueOnlyRange range = new(new ContainerRuntime());

        range.Value = 150;
        range.Value.ShouldBe(100);

        range.Value = -5;
        range.Value.ShouldBe(0);
    }
}
