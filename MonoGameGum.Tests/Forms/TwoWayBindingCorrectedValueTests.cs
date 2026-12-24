using System;
using System.ComponentModel;
using System.Threading;
using Gum.Forms.Controls;
using Gum.Forms.Data;
using Gum.GueDeriving;
using Gum.Mvvm;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// A view model property that changes again while a binding is passing its value along, from a control's changed
/// event or from the property's own setter: the control ends up showing the value the view model holds.
/// </summary>
public class TwoWayBindingCorrectedValueTests : BaseTestClass
{
    [Fact]
    public void ViewModelChanges_TextChangedHandlerCorrectsIt_ShouldShowTheCorrection()
    {
        CorrectingViewModel viewModel = new CorrectingViewModel { Text = "start" };
        TextBox sut = new TextBox { BindingContext = viewModel };
        sut.SetBinding(nameof(TextBox.Text), nameof(CorrectingViewModel.Text));
        sut.TextChanged += (_, _) =>
        {
            if (viewModel.Text == "bad")
            {
                viewModel.Text = "good";
            }
        };

        viewModel.Text = "bad";

        viewModel.Text.ShouldBe("good");
        sut.Text.ShouldBe("good");
    }

    [Fact]
    public void BindingContextSet_TextChangedHandlerCorrectsIt_ShouldShowTheCorrection()
    {
        CorrectingViewModel viewModel = new CorrectingViewModel { Text = "bad" };
        TextBox sut = new TextBox();
        sut.SetBinding(nameof(TextBox.Text), nameof(CorrectingViewModel.Text));
        sut.TextChanged += (_, _) => viewModel.Text = "good";

        sut.BindingContext = viewModel;

        sut.Text.ShouldBe("good");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ViewModelChanges_SliderHandlerCorrectsIt_ShouldShowTheCorrection(bool isCompiled)
    {
        CorrectingViewModel viewModel = new CorrectingViewModel { Number = 1 };
        Slider sut = new Slider { Minimum = 0, Maximum = 100, BindingContext = viewModel };
        if (isCompiled)
        {
            sut.SetCompiledBinding(nameof(Slider.Value), (CorrectingViewModel v) => v.Number, (v, value) => v.Number = value);
        }
        else
        {
            sut.SetBinding(nameof(Slider.Value), nameof(CorrectingViewModel.Number));
        }
        sut.ValueChanged += (_, _) => viewModel.Number = Math.Min(viewModel.Number, 10);

        viewModel.Number = 50;

        viewModel.Number.ShouldBe(10);
        sut.Value.ShouldBe(10);
    }

    [Fact]
    public void ViewModelChanges_CheckedHandlerSetsItBack_ShouldShowUnchecked()
    {
        CorrectingViewModel viewModel = new CorrectingViewModel();
        CheckBox sut = new CheckBox { BindingContext = viewModel };
        sut.SetBinding(nameof(CheckBox.IsChecked), nameof(CorrectingViewModel.IsOn));
        sut.Checked += (_, _) => viewModel.IsOn = false;

        viewModel.IsOn = true;

        viewModel.IsOn.ShouldBeFalse();
        sut.IsChecked.ShouldBe(false);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ViewModelChanges_SelectionChangedHandlerRejectsIt_ShouldShowTheKeptSelection(bool isComboBox)
    {
        CorrectingViewModel viewModel = new CorrectingViewModel { Index = 0 };
        FrameworkElement sut = CreateSelector(isComboBox, viewModel, () => viewModel.Index = 1);
        sut.SetBinding(nameof(ListBox.SelectedIndex), nameof(CorrectingViewModel.Index));

        viewModel.Index = 2;

        viewModel.Index.ShouldBe(1);
        GetSelectedIndex(sut).ShouldBe(1);
        GetSelectedObject(sut).ShouldBe("b");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void SelectionChanges_ViewModelRejectsIt_ShouldShowTheKeptSelection(bool isComboBox, bool raises)
    {
        RejectingViewModel viewModel = new RejectingViewModel { Raises = raises };
        FrameworkElement sut = CreateSelector(isComboBox, viewModel, null);
        sut.SetBinding(nameof(ListBox.SelectedIndex), nameof(RejectingViewModel.Index));

        SetSelectedIndex(sut, 2);

        GetSelectedIndex(sut).ShouldBe(1);
        GetSelectedObject(sut).ShouldBe("b");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CheckBoxChecked_ViewModelSetsItBack_ShouldShowUnchecked(bool raises)
    {
        RejectingViewModel viewModel = new RejectingViewModel { Raises = raises };
        CheckBox sut = new CheckBox { BindingContext = viewModel };
        sut.SetBinding(nameof(CheckBox.IsChecked), nameof(RejectingViewModel.IsOn));

        sut.IsChecked = true;

        sut.IsChecked.ShouldBe(false);
    }

    [Fact]
    public void TwoControlsOnOneProperty_SecondsHandlerCorrectsAnEditOfTheFirst_ShouldShowItInBoth()
    {
        CorrectingViewModel viewModel = new CorrectingViewModel();
        TextBox first = new TextBox { BindingContext = viewModel };
        TextBox second = new TextBox { BindingContext = viewModel };
        first.SetBinding(nameof(TextBox.Text), nameof(CorrectingViewModel.Text));
        second.SetBinding(nameof(TextBox.Text), nameof(CorrectingViewModel.Text));
        second.TextChanged += (_, _) =>
        {
            if (viewModel.Text == "bad")
            {
                viewModel.Text = "good";
            }
        };

        first.Text = "bad";

        viewModel.Text.ShouldBe("good");
        first.Text.ShouldBe("good");
        second.Text.ShouldBe("good");
    }

    [Fact]
    public void Typing_TextChangedHandlerCorrectsTheViewModel_ShouldShowTheCorrectionAndKeepTheCaret()
    {
        CorrectingViewModel viewModel = new CorrectingViewModel { Text = "AC" };
        TextBox sut = new TextBox { BindingContext = viewModel };
        sut.SetBinding(nameof(TextBox.Text), nameof(CorrectingViewModel.Text));
        sut.TextChanged += (_, _) => viewModel.Text = sut.Text?.ToUpperInvariant();
        sut.IsFocused = true;
        sut.CaretIndex = 1;

        sut.HandleCharEntered('b');

        viewModel.Text.ShouldBe("ABC");
        sut.Text.ShouldBe("ABC");
        sut.CaretIndex.ShouldBe(2);
    }

    [Fact]
    public void Typing_ViewModelTrims_ShouldKeepTheSpaceUntilTheEditEnds()
    {
        TrimmingViewModel viewModel = new TrimmingViewModel();
        TextBox sut = new TextBox { BindingContext = viewModel };
        sut.SetBinding(nameof(TextBox.Text), nameof(TrimmingViewModel.Text));
        sut.IsFocused = true;

        foreach (char character in "hello world ")
        {
            sut.HandleCharEntered(character);
        }

        sut.Text.ShouldBe("hello world ");
        viewModel.Text.ShouldBe("hello world");

        sut.IsFocused = false;

        sut.Text.ShouldBe("hello world");
        sut.CaretIndex.ShouldBe(11);
    }

    [Fact]
    public void ViewModelChangesDuringTyping_AnotherControlsHandlerRunsThen_ShouldStillKeepTheTypedText()
    {
        CorrectingViewModel viewModel = new CorrectingViewModel();
        TextBox sut = new TextBox { BindingContext = viewModel };
        sut.SetBinding(nameof(TextBox.Text), nameof(CorrectingViewModel.Number));
        Slider slider = new Slider { Minimum = 0, Maximum = 100, BindingContext = viewModel };
        slider.SetBinding(nameof(Slider.Value), nameof(CorrectingViewModel.Number));
        slider.ValueChanged += (_, _) => viewModel.Number = Math.Min(viewModel.Number, 10);
        sut.IsFocused = true;
        sut.Text = "";

        foreach (char character in "50.")
        {
            sut.HandleCharEntered(character);
        }

        sut.Text.ShouldBe("50.");
        slider.Value.ShouldBe(10);

        sut.IsFocused = false;

        sut.Text.ShouldBe("10");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ViewModelRaisesForTheSameValueDuringTheWrite_ShouldWriteTheTargetOnce(bool isCompiled)
    {
        CorrectingViewModel viewModel = new CorrectingViewModel();
        ProbeVisual sut = CreateProbe(viewModel, isCompiled);
        sut.ShownChanged = () => viewModel.RaiseText();
        sut.WriteCount = 0;

        viewModel.Text = "new";

        sut.Shown.ShouldBe("new");
        sut.WriteCount.ShouldBe(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HandlerAlwaysChangesTheValue_ShouldEnd(bool isCompiled)
    {
        CorrectingViewModel viewModel = new CorrectingViewModel();
        ProbeVisual sut = CreateProbe(viewModel, isCompiled);
        sut.WriteCount = 0;
        sut.ShownChanged = () =>
        {
            sut.WriteCount.ShouldBeLessThan(20);
            viewModel.Text += "x";
        };

        viewModel.Text = "a";
        sut.ShownChanged = null;
        viewModel.Text = "after";

        sut.Shown.ShouldBe("after");
    }

    [Fact]
    public void HandlerChangesTheValueThenClearsTheBinding_ShouldLeaveThePropertyUnbound()
    {
        CorrectingViewModel viewModel = new CorrectingViewModel();
        ProbeVisual sut = new ProbeVisual { BindingContext = viewModel };
        sut.SetBinding(nameof(ProbeVisual.Shown), nameof(CorrectingViewModel.Text));
        sut.ShownChanged = () =>
        {
            sut.ShownChanged = null;
            viewModel.Text = "corrected";
            sut.ClearBinding(nameof(ProbeVisual.Shown));
        };

        viewModel.Text = "new";

        sut.Shown.ShouldBeNull();
    }

    [Fact]
    public void HandlerChangesTheValueThenRemovesTheContext_ShouldResetTheProperty()
    {
        CorrectingViewModel viewModel = new CorrectingViewModel();
        ProbeVisual sut = new ProbeVisual { Shown = "unbound" };
        sut.BindingContext = viewModel;
        sut.SetBinding(nameof(ProbeVisual.Shown), nameof(CorrectingViewModel.Text));
        sut.ShownChanged = () =>
        {
            sut.ShownChanged = null;
            viewModel.Text = "corrected";
            sut.BindingContext = null;
        };

        viewModel.Text = "new";

        sut.Shown.ShouldBe("unbound");
    }

    [Fact]
    public void HandlerReplacesTheContextAndChangesTheNewOne_ShouldShowTheNewContextsValue()
    {
        CorrectingViewModel first = new CorrectingViewModel();
        CorrectingViewModel second = new CorrectingViewModel { Text = "bad" };
        ProbeVisual sut = new ProbeVisual { BindingContext = first };
        sut.SetBinding(nameof(ProbeVisual.Shown), nameof(CorrectingViewModel.Text));
        sut.ShownChanged = () =>
        {
            sut.BindingContext = second;
            second.Text = "good";
        };

        first.Text = "new";

        sut.Shown.ShouldBe("good");
    }

    [Fact]
    public void ResetReplacesTheContextAndItsHandlerCorrectsIt_ShouldShowTheCorrection()
    {
        CorrectingViewModel first = new CorrectingViewModel { Text = "first" };
        CorrectingViewModel second = new CorrectingViewModel { Text = "bad" };
        ProbeVisual sut = new ProbeVisual { BindingContext = first };
        sut.SetBinding(nameof(ProbeVisual.Shown), nameof(CorrectingViewModel.Text));
        sut.ShownChanged = () =>
        {
            sut.BindingContext = second;
            if (sut.Shown == "bad")
            {
                second.Text = "good";
            }
        };

        sut.BindingContext = null;

        sut.Shown.ShouldBe("good");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PathBreaksAndTheHandlerRestoresTheSameValue_ShouldShowIt(bool isCompiled)
    {
        CorrectingViewModel viewModel = new CorrectingViewModel { Child = new CorrectingViewModel { Text = "a" } };
        TextBox sut = new TextBox { BindingContext = viewModel };
        if (isCompiled)
        {
            sut.SetCompiledBinding(nameof(TextBox.Text), "Child.Text",
                (CorrectingViewModel v) => v.Child!.Text, (v, value) => v.Child!.Text = value);
        }
        else
        {
            sut.SetBinding(nameof(TextBox.Text), "Child.Text");
        }
        sut.TextChanged += (_, _) => viewModel.Child ??= new CorrectingViewModel { Text = "a" };

        viewModel.Child = null;

        sut.Text.ShouldBe("a");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HandlerBreaksThePath_ShouldShowNull(bool isCompiled)
    {
        CorrectingViewModel viewModel = new CorrectingViewModel { Child = new CorrectingViewModel { Text = "a" } };
        ProbeVisual sut = new ProbeVisual { BindingContext = viewModel };
        if (isCompiled)
        {
            sut.SetCompiledBinding(nameof(ProbeVisual.Shown), "Child.Text", (CorrectingViewModel v) => v.Child!.Text);
        }
        else
        {
            sut.SetBinding(nameof(ProbeVisual.Shown), "Child.Text");
        }
        sut.ShownChanged = () => viewModel.Child = null;

        viewModel.Child!.Text = "bad";

        sut.Shown.ShouldBeNull();
    }

    [Fact]
    public void BrokenPathsHandlerReplacesTheContextAndBreaksItsPath_ShouldShowNull()
    {
        CorrectingViewModel first = new CorrectingViewModel { Child = new CorrectingViewModel { Text = "a" } };
        CorrectingViewModel second = new CorrectingViewModel { Child = new CorrectingViewModel { Text = "b" } };
        ProbeVisual sut = new ProbeVisual { BindingContext = first };
        sut.SetCompiledBinding(nameof(ProbeVisual.Shown), "Child.Text", (CorrectingViewModel v) => v.Child!.Text);
        sut.ShownChanged = () =>
        {
            if (sut.BindingContext == first)
            {
                sut.BindingContext = second;
                second.Child = null;
            }
        };

        first.Child = null;

        sut.Shown.ShouldBeNull();
    }

    [Fact]
    public void FourControlsWhoseHandlersAlwaysChangeTheValue_ShouldEndWithinAFewTimesTheOrdinaryWrites()
    {
        CorrectingViewModel viewModel = new CorrectingViewModel();
        int writeCount = 0;
        for (int i = 0; i < 4; i++)
        {
            ProbeVisual visual = new ProbeVisual { BindingContext = viewModel };
            visual.SetBinding(nameof(ProbeVisual.Shown), nameof(CorrectingViewModel.Text));
            visual.ShownChanged = () =>
            {
                writeCount++;
                // Ends the test instead of hanging it.
                writeCount.ShouldBeLessThan(2000);
                viewModel.Text = writeCount.ToString();
            };
        }

        viewModel.Text = "start";

        // Every control's handler notifies the other three, 64 writes in all before any is repeated.
        writeCount.ShouldBeLessThanOrEqualTo(64 * 6);
    }

    [Theory]
    [InlineData("bad", 2)]
    [InlineData("bad", 8)]
    [InlineData("bad", 100)]
    [InlineData("worse", 8)]
    public void CorrectedControlsHandlerChangesOtherViewModels_TheirControlsCorrectIt_ShouldAllShowTheCorrection(
        string startText, int otherCount)
    {
        CorrectingViewModel viewModel = new CorrectingViewModel();
        ProbeVisual sut = new ProbeVisual { BindingContext = viewModel };
        sut.SetBinding(nameof(ProbeVisual.Shown), nameof(CorrectingViewModel.Text));
        CorrectingViewModel[] otherViewModels = new CorrectingViewModel[otherCount];
        ProbeVisual[] others = new ProbeVisual[otherCount];
        for (int i = 0; i < otherCount; i++)
        {
            CorrectingViewModel otherViewModel = new CorrectingViewModel();
            ProbeVisual other = new ProbeVisual { BindingContext = otherViewModel };
            other.SetBinding(nameof(ProbeVisual.Shown), nameof(CorrectingViewModel.Text));
            other.ShownChanged = () => otherViewModel.Text = "y";
            otherViewModels[i] = otherViewModel;
            others[i] = other;
        }
        sut.ShownChanged = () =>
        {
            if (sut.Shown != "good")
            {
                viewModel.Text = sut.Shown == "worse" ? "bad" : "good";
                return;
            }
            foreach (CorrectingViewModel otherViewModel in otherViewModels)
            {
                otherViewModel.Text = "x";
            }
        };

        viewModel.Text = startText;

        sut.Shown.ShouldBe("good");
        foreach (ProbeVisual other in others)
        {
            other.Shown.ShouldBe("y");
        }
    }

    [Fact]
    public void ViewModelChangesOnAnotherThreadDuringTheWrite_ShouldNotWriteTheControlFromThatThreadLater()
    {
        CorrectingViewModel viewModel = new CorrectingViewModel();
        ProbeVisual sut = new ProbeVisual { BindingContext = viewModel };
        sut.SetBinding(nameof(ProbeVisual.Shown), nameof(CorrectingViewModel.Text));
        CorrectingViewModel unrelatedViewModel = new CorrectingViewModel();
        ProbeVisual unrelated = new ProbeVisual { BindingContext = unrelatedViewModel };
        unrelated.SetBinding(nameof(ProbeVisual.Shown), nameof(CorrectingViewModel.Text));
        using ManualResetEventSlim hasChanged = new ManualResetEventSlim();
        using ManualResetEventSlim isWriteDone = new ManualResetEventSlim();
        Thread worker = new Thread(() =>
        {
            viewModel.Text = "worker";
            hasChanged.Set();
            isWriteDone.Wait();
            unrelatedViewModel.Text = "unrelated";
        });
        sut.ShownChanged = () =>
        {
            sut.ShownChanged = null;
            worker.Start();
            hasChanged.Wait();
        };
        sut.WriteCount = 0;

        viewModel.Text = "new";
        isWriteDone.Set();
        worker.Join();

        unrelated.Shown.ShouldBe("unrelated");
        sut.WriteCount.ShouldBe(1);
    }

    [Fact]
    public void HandlerDoesTwiceTheWorkEachTimeAndAlwaysChangesTheValue_ShouldEnd()
    {
        CorrectingViewModel viewModel = new CorrectingViewModel();
        ProbeVisual sut = new ProbeVisual { BindingContext = viewModel };
        sut.SetBinding(nameof(ProbeVisual.Shown), nameof(CorrectingViewModel.Text));
        Slider other = new Slider { Minimum = 0, Maximum = double.MaxValue, BindingContext = viewModel };
        other.SetBinding(nameof(Slider.Value), nameof(CorrectingViewModel.Number));
        int otherWriteCount = 0;
        other.ValueChanged += (_, _) => otherWriteCount++;
        int changeCount = 10;
        sut.ShownChanged = () =>
        {
            for (int i = 0; i < changeCount; i++)
            {
                viewModel.Number++;
            }
            // Ends the test instead of hanging it.
            otherWriteCount.ShouldBeLessThan(5000);
            changeCount *= 2;
            viewModel.Text += "x";
        };

        viewModel.Text = "a";

        other.Value.ShouldBe(viewModel.Number);
    }

    [Theory]
    [InlineData(10, 20)]
    [InlineData(20, 10)]
    public void ControlAttachedLater_BothHandlersClampTheValue_ShouldShowTheSameValueInBoth(double firstLimit, double secondLimit)
    {
        CorrectingViewModel viewModel = new CorrectingViewModel();
        Slider first = new Slider { Minimum = 0, Maximum = 100, BindingContext = viewModel };
        first.SetBinding(nameof(Slider.Value), nameof(CorrectingViewModel.Number));
        viewModel.Number = 50;
        first.ValueChanged += (_, _) => viewModel.Number = Math.Min(viewModel.Number, firstLimit);
        Slider second = new Slider { Minimum = 0, Maximum = 100 };
        second.SetBinding(nameof(Slider.Value), nameof(CorrectingViewModel.Number));
        second.ValueChanged += (_, _) => viewModel.Number = Math.Min(viewModel.Number, secondLimit);

        second.BindingContext = viewModel;

        viewModel.Number.ShouldBeLessThanOrEqualTo(20);
        first.Value.ShouldBe(viewModel.Number);
        second.Value.ShouldBe(viewModel.Number);
    }

    [Fact]
    public void SeveralControlsRoundOrClampTheValue_ShouldAllShowTheOneItSettlesOn()
    {
        Random random = new Random(9721);
        for (int caseIndex = 0; caseIndex < 300; caseIndex++)
        {
            CorrectingViewModel viewModel = new CorrectingViewModel();
            int controlCount = random.Next(1, 6);
            Slider[] sliders = new Slider[controlCount];
            for (int i = 0; i < controlCount; i++)
            {
                double amount = random.Next(2, 12);
                bool isRounding = random.Next(2) == 0;
                sliders[i] = new Slider { Minimum = 0, Maximum = 100, BindingContext = viewModel };
                sliders[i].SetBinding(nameof(Slider.Value), nameof(CorrectingViewModel.Number));
                sliders[i].ValueChanged += (_, _) => viewModel.Number = isRounding
                    ? Math.Floor(viewModel.Number / amount) * amount
                    : Math.Min(viewModel.Number, amount * 5);
            }

            viewModel.Number = random.Next(20, 100);

            foreach (Slider slider in sliders)
            {
                slider.Value.ShouldBe(viewModel.Number, $"case {caseIndex}, {controlCount} controls");
            }
        }
    }

    [Fact]
    public void SetterAlwaysChangesTheValue_ShouldEndWithBothControlsShowingIt()
    {
        IncrementingViewModel viewModel = new IncrementingViewModel();
        Slider first = new Slider { Minimum = 0, Maximum = 100, BindingContext = viewModel };
        Slider second = new Slider { Minimum = 0, Maximum = 100, BindingContext = viewModel };
        first.SetBinding(nameof(Slider.Value), nameof(IncrementingViewModel.Number));
        second.SetBinding(nameof(Slider.Value), nameof(IncrementingViewModel.Number));

        first.Value = 5;

        viewModel.Number.ShouldBe(6);
        first.Value.ShouldBe(6);
        second.Value.ShouldBe(6);
    }

    [Fact]
    public void SetterThrows_ShouldStillWriteTheNextValue()
    {
        ThrowingViewModel viewModel = new ThrowingViewModel();
        Slider sut = new Slider { Minimum = 0, Maximum = 100, BindingContext = viewModel };
        sut.SetBinding(nameof(Slider.Value), nameof(ThrowingViewModel.Number));

        Should.Throw<InvalidOperationException>(() => sut.Value = 50);
        sut.Value = 5;

        viewModel.Number.ShouldBe(5);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HandlerChangesTheValueThenThrows_ShouldFollowTheNextChangeOnce(bool isCompiled)
    {
        CorrectingViewModel viewModel = new CorrectingViewModel();
        ProbeVisual sut = CreateProbe(viewModel, isCompiled);
        sut.ShownChanged = () =>
        {
            viewModel.Text = "corrected";
            throw new InvalidOperationException("handler");
        };
        Should.Throw<Exception>(() => viewModel.Text = "new");
        sut.ShownChanged = null;
        sut.WriteCount = 0;

        viewModel.Text = "next";

        sut.Shown.ShouldBe("next");
        sut.WriteCount.ShouldBe(1);

        sut.ShownChanged = () => viewModel.Text = "corrected again";
        viewModel.Text = "last";

        sut.Shown.ShouldBe("corrected again");
    }

    private static ProbeVisual CreateProbe(CorrectingViewModel viewModel, bool isCompiled)
    {
        ProbeVisual sut = new ProbeVisual { BindingContext = viewModel };
        if (isCompiled)
        {
            sut.SetCompiledBinding(nameof(ProbeVisual.Shown), (CorrectingViewModel v) => v.Text);
        }
        else
        {
            sut.SetBinding(nameof(ProbeVisual.Shown), nameof(CorrectingViewModel.Text));
        }
        return sut;
    }

    private static FrameworkElement CreateSelector(bool isComboBox, object viewModel, Action? selectionChanged)
    {
        if (isComboBox)
        {
            ComboBox comboBox = new ComboBox { BindingContext = viewModel };
            comboBox.Items.Add("a");
            comboBox.Items.Add("b");
            comboBox.Items.Add("c");
            comboBox.SelectionChanged += (_, _) => selectionChanged?.Invoke();
            return comboBox;
        }
        ListBox listBox = new ListBox { BindingContext = viewModel };
        listBox.Items.Add("a");
        listBox.Items.Add("b");
        listBox.Items.Add("c");
        listBox.SelectionChanged += (_, _) => selectionChanged?.Invoke();
        return listBox;
    }

    private static int GetSelectedIndex(FrameworkElement selector) =>
        selector is ComboBox comboBox ? comboBox.SelectedIndex : ((ListBox)selector).SelectedIndex;

    private static object? GetSelectedObject(FrameworkElement selector) =>
        selector is ComboBox comboBox ? comboBox.SelectedObject : ((ListBox)selector).SelectedObject;

    private static void SetSelectedIndex(FrameworkElement selector, int index)
    {
        if (selector is ComboBox comboBox)
        {
            comboBox.SelectedIndex = index;
        }
        else
        {
            ((ListBox)selector).SelectedIndex = index;
        }
    }

    private class CorrectingViewModel : ViewModel
    {
        public string? Text { get => Get<string?>(); set => Set(value); }

        public CorrectingViewModel? Child { get => Get<CorrectingViewModel?>(); set => Set(value); }

        public double Number { get => Get<double>(); set => Set(value); }

        public bool IsOn { get => Get<bool>(); set => Set(value); }

        public int Index { get => Get<int>(); set => Set(value); }

        public void RaiseText() => NotifyPropertyChanged(nameof(Text));
    }

    private class TrimmingViewModel : ViewModel
    {
        public string? Text { get => Get<string?>(); set => Set(value?.Trim()); }
    }

    private class IncrementingViewModel : ViewModel
    {
        public double Number { get => Get<double>(); set => Set(value + 1); }
    }

    private class ThrowingViewModel : ViewModel
    {
        public double Number
        {
            get => Get<double>();
            set
            {
                if (value > 10)
                {
                    throw new InvalidOperationException("setter");
                }
                Set(value);
            }
        }
    }

    // Keeps index 1 and unchecked whatever is written.
    private class RejectingViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public bool Raises { get; set; }

        public int Index { get => 1; set => Raise(nameof(Index)); }

        public bool IsOn { get => false; set => Raise(nameof(IsOn)); }

        private void Raise(string propertyName)
        {
            if (Raises)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            }
        }
    }

    private class ProbeVisual : ContainerRuntime
    {
        private string? _shown;

        public Action? ShownChanged { get; set; }

        public int WriteCount { get; set; }

        public string? Shown
        {
            get => _shown;
            set
            {
                _shown = value;
                WriteCount++;
                ShownChanged?.Invoke();
            }
        }
    }
}
