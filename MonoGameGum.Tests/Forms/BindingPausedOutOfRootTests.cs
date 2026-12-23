using Gum.Forms;
using Gum.GueDeriving;
using Gum.Forms.Controls;
using Gum.Forms.Data;
using Gum.Forms.DefaultVisuals.V3;
using Gum.Mvvm;
using Shouldly;
using System.Collections.ObjectModel;
using System.ComponentModel;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Paused bindings in a subtree that left the root, across re-adds, edits, visual swaps, binding changes, and
/// elements that were never in the root themselves. The main rules are in <see cref="BindingAfterScreenRemovalTests"/>.
/// </summary>
public class BindingPausedOutOfRootTests : BaseTestClass
{
    private class Vm : ViewModel
    {
        public int Gold { get => Get<int>(); set => Set(value); }
        public string? Text { get => Get<string?>(); set => Set(value); }
        public string? Selected { get => Get<string?>(); set => Set(value); }
        public ObservableCollection<string> Names { get; } = new();
    }

    // Counts PropertyChanged subscribers, to show a paused binding is not subscribed.
    private class CountingVm : INotifyPropertyChanged
    {
        private PropertyChangedEventHandler? _changed;
        public int SubscriberCount => _changed?.GetInvocationList().Length ?? 0;
        public event PropertyChangedEventHandler? PropertyChanged { add => _changed += value; remove => _changed -= value; }
        private int _gold;
        public int Gold { get => _gold; set { _gold = value; _changed?.Invoke(this, new PropertyChangedEventArgs(nameof(Gold))); } }
    }

    private static (StackPanel screen, Label label) CreateScreen()
    {
        StackPanel screen = new();
        Label label = CreateBoundLabel();
        screen.AddChild(label);
        return (screen, label);
    }

    private static Label CreateBoundLabel()
    {
        Label label = new();
        label.SetBinding(nameof(Label.Text), nameof(Vm.Gold));
        return label;
    }

    [Fact]
    public void RemoveAndAddToRootInOneFrame_FollowsViewModelAndSubscribesOnce()
    {
        CountingVm vm = new() { Gold = 1 };
        (StackPanel screen, Label label) = CreateScreen();
        screen.AddToRoot();
        screen.BindingContext = vm;
        int count = vm.SubscriberCount;

        screen.RemoveFromRoot();
        screen.AddToRoot();

        vm.SubscriberCount.ShouldBe(count);
        vm.Gold = 5;
        label.Text.ShouldBe("5");
    }

    [Fact]
    public void ChildDetachedFromPausedScreenAndAddedBack_ResumesWithScreen()
    {
        Vm vm = new() { Gold = 1 };
        (StackPanel screen, Label label) = CreateScreen();
        screen.AddToRoot();
        screen.BindingContext = vm;
        screen.RemoveFromRoot();
        label.Visual.Parent = null;
        screen.AddChild(label);
        vm.Gold = 4;
        label.Text.ShouldBe("1");

        screen.AddToRoot();
        label.Text.ShouldBe("4");
        vm.Gold = 6;
        label.Text.ShouldBe("6");
    }

    [Fact]
    public void TwoWayLostFocusEditPending_ScreenRemoved_ResumeShowsViewModelAndDoesNotOverwriteIt()
    {
        Vm vm = new() { Text = "a" };
        StackPanel screen = new();
        TextBox textBox = new();
        textBox.SetBinding(nameof(TextBox.Text),
            new Binding(nameof(Vm.Text)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus });
        screen.AddChild(textBox);
        screen.AddToRoot();
        screen.BindingContext = vm;
        textBox.IsFocused = true;
        textBox.Text = "typed";

        screen.RemoveFromRoot();
        vm.Text = "elsewhere";
        screen.AddToRoot();

        textBox.Text.ShouldBe("elsewhere");
        vm.Text.ShouldBe("elsewhere");
        textBox.IsFocused = false;
        vm.Text.ShouldBe("elsewhere");
    }

    [Fact]
    public void ComboBoxDropDownOpen_ScreenRemoved_ResumeShowsViewModelSelection()
    {
        Vm vm = new();
        vm.Names.Add("first");
        vm.Names.Add("second");
        vm.Selected = "first";
        StackPanel screen = new();
        ComboBox comboBox = new();
        comboBox.SetBinding(nameof(ComboBox.Items), nameof(Vm.Names));
        comboBox.SetBinding(nameof(ComboBox.SelectedObject),
            new Binding(nameof(Vm.Selected)) { Mode = BindingMode.TwoWay });
        screen.AddChild(comboBox);
        screen.AddToRoot();
        screen.BindingContext = vm;
        comboBox.IsDropDownOpen = true;

        screen.RemoveFromRoot();
        vm.Selected = "second";
        comboBox.SelectedObject.ShouldBe("first");
        comboBox.IsDropDownOpen = false;
        vm.Selected.ShouldBe("second");

        screen.AddToRoot();
        comboBox.SelectedObject.ShouldBe("second");
        vm.Selected.ShouldBe("second");
        comboBox.IsDropDownOpen = true;
        comboBox.ListBox.ListBoxItems.Count.ShouldBe(2);
    }

    [Fact]
    public void VisualSwappedWhilePaused_NewVisualAddedToPausedScreen_ResumesWithScreen()
    {
        Vm vm = new() { Gold = 1 };
        (StackPanel screen, Label label) = CreateScreen();
        screen.AddToRoot();
        screen.BindingContext = vm;
        screen.RemoveFromRoot();

        label.Visual = new LabelVisual(tryCreateFormsObject: false);
        screen.AddChild(label);
        screen.AddToRoot();
        vm.Gold = 7;

        label.Text.ShouldBe("7");
    }

    [Fact]
    public void VisualSwappedWhileLive_ControlAddedToRoot_FollowsViewModel()
    {
        Vm labelVm = new() { Gold = 2 };
        (StackPanel screen, Label label) = CreateScreen();
        screen.AddToRoot();
        label.BindingContext = labelVm;

        label.Visual = new LabelVisual(tryCreateFormsObject: false);
        label.AddToRoot();
        labelVm.Gold = 7;

        label.Text.ShouldBe("7");
    }

    [Fact]
    public void ClearBindingWhilePaused_StaysClearedAfterResume()
    {
        CountingVm vm = new() { Gold = 1 };
        (StackPanel screen, Label label) = CreateScreen();
        Label other = CreateBoundLabel();
        screen.AddChild(other);
        screen.AddToRoot();
        screen.BindingContext = vm;
        int count = vm.SubscriberCount;
        screen.RemoveFromRoot();

        label.ClearBinding(nameof(Label.Text));
        screen.AddToRoot();
        vm.Gold = 5;

        label.Text.ShouldNotBe("5");
        other.Text.ShouldBe("5");
        vm.SubscriberCount.ShouldBe(count - 1);
    }

    [Fact]
    public void NeverRootedLabelAddedToPausedScreen_IsPausedThenResumesWithScreen()
    {
        Vm vm = new() { Gold = 1 };
        StackPanel screen = new();
        screen.AddToRoot();
        screen.BindingContext = vm;
        screen.RemoveFromRoot();

        Label label = CreateBoundLabel();
        screen.AddChild(label);
        label.Text.ShouldNotBe("1");
        vm.Gold = 7;
        label.Text.ShouldNotBe("7");

        screen.AddToRoot();
        label.Text.ShouldBe("7");
        vm.Gold = 8;
        label.Text.ShouldBe("8");
    }

    [Fact]
    public void NeverRootedLabelWithOwnContext_AddedToPausedScreen_IsPaused()
    {
        Vm screenVm = new() { Gold = 1 };
        StackPanel screen = new();
        screen.AddToRoot();
        screen.BindingContext = screenVm;
        screen.RemoveFromRoot();

        Vm labelVm = new() { Gold = 2 };
        Label label = CreateBoundLabel();
        label.BindingContext = labelVm;
        label.Text.ShouldBe("2");
        screen.AddChild(label);
        labelVm.Gold = 5;
        label.Text.ShouldBe("2");

        screen.AddToRoot();
        label.Text.ShouldBe("5");
    }

    [Fact]
    public void LabelMovedFromPausedScreenToNeverRootedPanel_StaysPausedUntilPanelAddedToRoot()
    {
        Vm screenVm = new() { Gold = 1 };
        StackPanel screen = new();
        screen.AddToRoot();
        screen.BindingContext = screenVm;
        screen.RemoveFromRoot();

        Vm labelVm = new() { Gold = 2 };
        Label label = CreateBoundLabel();
        label.BindingContext = labelVm;
        screen.AddChild(label);

        StackPanel freshPanel = new();
        label.Visual.Parent = null;
        freshPanel.AddChild(label);
        labelVm.Gold = 3;
        label.Text.ShouldBe("2");

        freshPanel.AddToRoot();
        label.Text.ShouldBe("3");
    }

    private class RowVm : ViewModel
    {
        public bool IsOn { get => Get<bool>(); set => Set(value); }
    }

    private class BoundRow : ListBoxItem
    {
        public BoundRow() : base()
        {
            SetBinding(nameof(IsEnabled), nameof(RowVm.IsOn));
        }
    }

    [Fact]
    public void ComboBoxInRoot_DropDownOpen_RowBindingsFollowTheirItems()
    {
        RowVm row = new() { IsOn = true };
        ComboBox comboBox = new();
        comboBox.ListBox.FrameworkElementTemplate = new FrameworkElementTemplate(typeof(BoundRow));
        comboBox.Items!.Add(row);
        comboBox.AddToRoot();
        comboBox.IsDropDownOpen = true;

        row.IsOn = false;

        comboBox.ListBox.ListBoxItems[0].IsEnabled.ShouldBeFalse("because an open drop-down is shown, so its rows stay live");
    }

    [Fact]
    public void ComboBoxDropDownOpen_ScreenRemovedFromRoot_ClosesAndRowsFollowItemsWhenOpenedAgain()
    {
        RowVm row = new() { IsOn = true };
        StackPanel screen = new();
        ComboBox comboBox = new();
        comboBox.ListBox.FrameworkElementTemplate = new FrameworkElementTemplate(typeof(BoundRow));
        comboBox.Items!.Add(row);
        screen.AddChild(comboBox);
        screen.AddToRoot();
        comboBox.IsDropDownOpen = true;

        screen.RemoveFromRoot();

        comboBox.IsDropDownOpen.ShouldBeFalse("because a drop-down closes when its ComboBox leaves the tree");
        FrameworkElement.PopupRoot.Children.ShouldNotContain(comboBox.ListBox.Visual);

        screen.AddToRoot();
        comboBox.IsDropDownOpen = true;
        row.IsOn = false;
        comboBox.ListBox.ListBoxItems[0].IsEnabled.ShouldBeFalse();
    }

    [Fact]
    public void ComboBoxInRoot_DropDownOpensIntoResolvedPopupRoot_RowBindingsFollowTheirItems()
    {
        ContainerRuntime customPopupRoot = new();
        ContainerRuntime customModalRoot = new();
        Gum.Wireframe.GraphicalUiElement.ResolvePopupRoots = _ => (customPopupRoot, customModalRoot);
        try
        {
            RowVm row = new() { IsOn = true };
            ComboBox comboBox = new();
            comboBox.ListBox.FrameworkElementTemplate = new FrameworkElementTemplate(typeof(BoundRow));
            comboBox.Items!.Add(row);
            comboBox.AddToRoot();
            comboBox.IsDropDownOpen = true;
            customPopupRoot.Children.ShouldContain(comboBox.ListBox.Visual);

            row.IsOn = false;

            comboBox.ListBox.ListBoxItems[0].IsEnabled.ShouldBeFalse("because a drop-down shown in a custom popup root stays live");
        }
        finally
        {
            Gum.Wireframe.GraphicalUiElement.ResolvePopupRoots = null;
        }
    }

    [Fact]
    public void PanelMovedFromRootToRegisteredCustomModalRoot_FollowsViewModelWhileShown()
    {
        ContainerRuntime customPopupRoot = new();
        ContainerRuntime customModalRoot = new();
        FrameworkElement.AdditionalPopupRootPairs.Add((customPopupRoot, customModalRoot));
        Vm vm = new() { Gold = 1 };
        (StackPanel dialog, Label label) = CreateScreen();
        dialog.AddToRoot();
        dialog.BindingContext = vm;

        dialog.Visual.Parent = null;
        customModalRoot.AddChild(dialog.Visual);
        vm.Gold = 2;

        label.Text.ShouldBe("2", "because a modal shown in a registered custom modal root stays live");
    }

    [Fact]
    public void MenuInRoot_SubmenuOpen_RowBindingFollowsViewModel()
    {
        Vm vm = new() { Text = "before" };
        Menu menu = new();
        MenuItem file = new() { Header = "File" };
        menu.Items!.Add(file);
        MenuItem boundRow = new();
        boundRow.SetBinding(nameof(MenuItem.Header), nameof(Vm.Text));
        boundRow.BindingContext = vm;
        file.Items!.Add(boundRow);
        menu.AddToRoot();
        file.IsSelected = true;
        Gum.Wireframe.GraphicalUiElement top = boundRow.Visual;
        while (top.Parent is Gum.Wireframe.GraphicalUiElement parent)
        {
            top = parent;
        }
        top.ShouldBe(FrameworkElement.PopupRoot);

        vm.Text = "after";

        boundRow.Header.ShouldBe("after", "because an open submenu is shown, so its rows stay live");
    }

    [Fact]
    public void Tooltip_Shown_BindingFollowsViewModel()
    {
        RowVm vm = new() { IsOn = true };
        Tooltip tooltip = new() { BindingContext = vm };
        tooltip.SetBinding(nameof(FrameworkElement.IsEnabled), nameof(RowVm.IsOn));
        tooltip.Show(0, 0);

        vm.IsOn = false;

        tooltip.IsEnabled.ShouldBeFalse();
    }

    [Fact]
    public void PanelMovedFromRootToModalRoot_FollowsViewModelWhileShown()
    {
        Vm vm = new() { Gold = 1 };
        (StackPanel dialog, Label label) = CreateScreen();
        dialog.AddToRoot();
        dialog.BindingContext = vm;

        dialog.Visual.Parent = null;
        FrameworkElement.ModalRoot.AddChild(dialog.Visual);
        vm.Gold = 2;

        label.Text.ShouldBe("2", "because a modal is shown, so its bindings stay live");
    }

    private static TextBox CreateBoundTextBox()
    {
        TextBox textBox = new();
        textBox.SetBinding(nameof(TextBox.Text), nameof(Vm.Text));
        return textBox;
    }

    // Four text boxes that showed "before" and paused with the screen; the view model now says "after".
    private static (StackPanel screen, TextBox[] boxes, Vm vm) CreatePausedScreenOfTextBoxes()
    {
        Vm vm = new() { Text = "before" };
        StackPanel screen = new();
        TextBox[] boxes = new TextBox[4];
        for (int i = 0; i < boxes.Length; i++)
        {
            boxes[i] = CreateBoundTextBox();
            screen.AddChild(boxes[i]);
        }
        screen.BindingContext = vm;
        screen.AddToRoot();
        screen.RemoveFromRoot();
        vm.Text = "after";
        return (screen, boxes, vm);
    }

    [Fact]
    public void ScreenResumed_ChildRemovesItself_EverySiblingResumes()
    {
        (StackPanel screen, TextBox[] boxes, Vm vm) = CreatePausedScreenOfTextBoxes();
        TextBox removed = boxes[1];
        removed.TextChanged += (_, _) => screen.RemoveChild(removed);

        screen.AddToRoot();

        boxes[0].Text.ShouldBe("after");
        boxes[2].Text.ShouldBe("after");
        boxes[3].Text.ShouldBe("after");
        vm.Text = "later";
        boxes[2].Text.ShouldBe("later");
        removed.Visual.AreBindingsPaused.ShouldBeTrue();
    }

    [Fact]
    public void ScreenResumed_ChildSwapsItsSiblings_EveryChildResumes()
    {
        (StackPanel screen, TextBox[] boxes, Vm vm) = CreatePausedScreenOfTextBoxes();
        bool hasSwapped = false;
        boxes[1].TextChanged += (_, _) =>
        {
            if (!hasSwapped)
            {
                hasSwapped = true;
                screen.Visual.Children.Move(3, 0);
                screen.Visual.Children.Move(1, 3);
            }
        };

        screen.AddToRoot();

        hasSwapped.ShouldBeTrue();
        boxes.ShouldAllBe(box => box.Text == "after");
    }

    [Fact]
    public void ScreenResumed_ChildRemovesTheScreenAgain_LaterSiblingsStayPaused()
    {
        (StackPanel screen, TextBox[] boxes, Vm vm) = CreatePausedScreenOfTextBoxes();
        StackPanel outer = new();
        outer.AddChild(screen);
        boxes[0].TextChanged += (_, _) => outer.RemoveChild(screen);

        outer.AddToRoot();

        screen.Visual.AreBindingsPaused.ShouldBeTrue();
        boxes.ShouldAllBe(box => box.Visual.AreBindingsPaused);
        boxes[3].Text.ShouldBe("before");
    }

    [Fact]
    public void ChildAddedToShownScreen_ItsHandlerRemovesTheScreen_ChildIsPaused()
    {
        Vm vm = new() { Text = "before" };
        StackPanel screen = new();
        screen.BindingContext = vm;
        screen.AddToRoot();
        TextBox added = CreateBoundTextBox();
        added.BindingContextChanged += (_, _) => screen.RemoveFromRoot();

        screen.AddChild(added);
        vm.Text = "after";

        added.Visual.AreBindingsPaused.ShouldBeTrue();
        added.Text.ShouldBe("before");
    }

    [Fact]
    public void ChildAddedToRemovedScreen_ItsHandlerShowsTheScreen_ChildIsLive()
    {
        Vm vm = new() { Text = "before" };
        StackPanel screen = new();
        screen.BindingContext = vm;
        screen.AddToRoot();
        // Paused itself, so adding it to the paused screen changes nothing before its handler runs.
        TextBox added = CreateBoundTextBox();
        added.AddToRoot();
        added.RemoveFromRoot();
        screen.RemoveFromRoot();
        added.Visual.BindingContextChanged += (_, _) => screen.AddToRoot();

        screen.AddChild(added);
        vm.Text = "after";

        added.Visual.AreBindingsPaused.ShouldBeFalse();
        added.Text.ShouldBe("after");
    }

    [Fact]
    public void ChildAddedToShownScreen_ItsHandlerMovesItToADetachedPanel_ChildIsPaused()
    {
        Vm vm = new() { Text = "before" };
        StackPanel detached = new();
        StackPanel screen = new();
        screen.BindingContext = vm;
        screen.AddToRoot();
        TextBox added = CreateBoundTextBox();
        added.Visual.BindingContextChanged += (_, args) =>
        {
            if (args.NewBindingContext == vm)
            {
                detached.AddChild(added);
            }
        };

        screen.AddChild(added);

        added.Visual.Parent.ShouldBeSameAs(detached.Visual);
        added.Visual.AreBindingsPaused.ShouldBeTrue();
    }

    // The row is live and holds a paused text box, so only going into the row shows that something is left to resume.
    [Fact]
    public void PanelShown_ChildRemovesItself_PausedTextBoxInsideALiveSiblingResumes()
    {
        Vm vm = new() { Text = "before" };
        StackPanel panel = new() { BindingContext = vm };
        TextBox first = CreateBoundTextBox();
        TextBox nested = CreateBoundTextBox();
        StackPanel row = new();
        foreach (TextBox box in new[] { first, nested })
        {
            box.AddToRoot();
            box.RemoveFromRoot();
        }
        panel.AddChild(first);
        panel.AddChild(row);
        row.AddChild(nested);
        row.Visual.AreBindingsPaused.ShouldBeFalse();
        nested.Visual.AreBindingsPaused.ShouldBeTrue();
        vm.Text = "after";
        first.TextChanged += (_, _) => panel.RemoveChild(first);

        panel.AddToRoot();

        nested.Visual.AreBindingsPaused.ShouldBeFalse();
        nested.Text.ShouldBe("after");
    }

    // The row leaves the panel after the panel is in the root but before the panel's children resume.
    [Fact]
    public void PanelShown_ItsHandlerMovesARowToAnotherShownPanel_PausedTextBoxInsideTheRowResumes()
    {
        Vm vm = new() { Text = "before" };
        StackPanel shown = new() { BindingContext = vm };
        shown.AddToRoot();
        StackPanel otherShown = new() { BindingContext = vm };
        otherShown.AddToRoot();
        TextBox nested = CreateBoundTextBox();
        nested.AddToRoot();
        nested.RemoveFromRoot();
        StackPanel row = new();
        row.AddChild(nested);
        StackPanel panel = new();
        panel.AddChild(row);
        panel.Visual.BindingContextChanged += (_, _) => otherShown.AddChild(row);

        shown.AddChild(panel);

        row.Visual.Parent.ShouldBeSameAs(otherShown.Visual);
        nested.Visual.AreBindingsPaused.ShouldBeFalse();
        nested.Text.ShouldBe("before");
    }

    [Fact]
    public void DeepScreenResumed_EachElementIsVisitedOnce()
    {
        const int elementCount = 50;
        ContainerRuntime screen = new();
        ContainerRuntime current = screen;
        for (int i = 1; i < elementCount; i++)
        {
            ContainerRuntime next = new();
            current.AddChild(next);
            current = next;
        }
        screen.AddToRoot();
        screen.RemoveFromRoot();
        current.AreBindingsPaused.ShouldBeTrue();
        int before = Gum.Wireframe.GraphicalUiElement.SetBindingsPausedCallCount;

        screen.AddToRoot();

        current.AreBindingsPaused.ShouldBeFalse();
        (Gum.Wireframe.GraphicalUiElement.SetBindingsPausedCallCount - before).ShouldBe(elementCount);
    }

    // Handlers add, remove, move and re-root elements while contexts are pushed and bindings resume.
    [Fact]
    public void RandomTreeChangesFromHandlers_ContextsAndPausedStatesMatchTheTree()
    {
        // Under the root for the whole test: the root's own children cannot change while it announces a change.
        ContainerRuntime shown = new();
        shown.AddToRoot();
        int cases = SweepScale.Cases(3000);
        for (int seed = 0; seed < cases; seed++)
        {
            System.Random random = new(seed);
            ContainerRuntime[] elements = new ContainerRuntime[8];
            int handlerRuns = 0;
            for (int i = 0; i < elements.Length; i++)
            {
                elements[i] = new ContainerRuntime();
                elements[i].BindingContextChanged += (_, _) => ChangeFromHandler();
                elements[i].SetBinding(nameof(ContainerRuntime.X), nameof(Vm.Gold));
                elements[i].PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == nameof(ContainerRuntime.X)) { ChangeFromHandler(); }
                };
            }

            void ChangeFromHandler()
            {
                if (handlerRuns < 6 && random.Next(2) == 0)
                {
                    handlerRuns++;
                    ChangeTree(shown, elements, random);
                }
            }

            for (int step = 0; step < 12; step++)
            {
                handlerRuns = 0;
                ChangeTree(shown, elements, random);
            }

            foreach (ContainerRuntime element in elements)
            {
                Gum.Wireframe.GraphicalUiElement? parent = element.Parent;
                element.InheritedBindingContext.ShouldBeSameAs(parent?.BindingContext, $"seed {seed}");
                if (IsInRoot(element))
                {
                    element.AreBindingsPaused.ShouldBeFalse($"seed {seed}");
                }
                else if (parent?.AreBindingsPaused == true)
                {
                    element.AreBindingsPaused.ShouldBeTrue($"seed {seed}");
                }
            }
            foreach (ContainerRuntime element in elements)
            {
                element.Parent = null;
            }
        }
    }

    private static bool IsInRoot(Gum.Wireframe.GraphicalUiElement element)
    {
        Gum.Wireframe.GraphicalUiElement? current = element;
        while (current != null && current != GumService.Default.Root)
        {
            current = current.Parent;
        }
        return current != null;
    }

    private static void ChangeTree(ContainerRuntime shown, ContainerRuntime[] elements, System.Random random)
    {
        ContainerRuntime element = elements[random.Next(elements.Length)];
        switch (random.Next(6))
        {
            case 0:
                element.BindingContext = new Vm { Gold = random.Next(1, 1000) };
                break;
            case 1:
                element.Parent = null;
                break;
            case 2:
                shown.AddChild(element);
                break;
            case 3:
                if (element.Children.Count > 1)
                {
                    element.Children.Move(random.Next(element.Children.Count), random.Next(element.Children.Count));
                }
                break;
            default:
                ContainerRuntime parent = elements[random.Next(elements.Length)];
                for (Gum.Wireframe.GraphicalUiElement? current = parent; current != null; current = current.Parent)
                {
                    if (current == element) { return; }
                }
                if (element.Parent != parent)
                {
                    parent.Children.Insert(random.Next(parent.Children.Count + 1), element);
                }
                break;
        }
    }
}
