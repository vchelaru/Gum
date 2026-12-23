using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Mvvm;
using Gum.Wireframe;
using MonoGameGum.TestsCommon;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A BindingContext changed while an earlier change is still being announced: from a BindingContextChanged handler,
/// or from a bound property's setter or changed event.
/// </summary>
public class NestedBindingContextTests : BaseTestClass
{
    [Fact]
    public void BindingContext_ControlsHandlerReplacesIt_ShouldBindToTheReplacement()
    {
        NestedViewModel page = new NestedViewModel { Text = "page" };
        NestedViewModel shell = new NestedViewModel { Text = "shell", Page = page };
        TextBox sut = new TextBox();
        // Subscribed before SetBinding, as in a screen's constructor.
        sut.BindingContextChanged += (_, _) =>
        {
            if (sut.BindingContext == shell)
            {
                sut.BindingContext = shell.Page;
            }
        };
        sut.SetBinding(nameof(TextBox.Text), nameof(NestedViewModel.Text));

        sut.BindingContext = shell;

        sut.Text.ShouldBe("page");
        shell.Text = "shell changed";
        sut.Text.ShouldBe("page");
        page.Text = "page changed";
        sut.Text.ShouldBe("page changed");
    }

    [Fact]
    public void BindingContext_VisualsBoundSetterReplacesIt_ShouldBindEveryPropertyToTheReplacement()
    {
        NestedViewModel page = new NestedViewModel { Text = "page" };
        NestedViewModel shell = new NestedViewModel { Text = "shell", Page = page };
        ProbeVisual sut = new ProbeVisual();
        sut.SetBinding(nameof(ProbeVisual.Shown), nameof(NestedViewModel.Text));
        sut.SetBinding(nameof(ProbeVisual.Name), nameof(NestedViewModel.Text));
        sut.ShownChanged = () =>
        {
            if (sut.BindingContext == shell)
            {
                sut.BindingContext = page;
            }
        };

        sut.BindingContext = shell;

        sut.Shown.ShouldBe("page");
        sut.Name.ShouldBe("page");
    }

    [Fact]
    public void BindingContext_ReplacedWhenABoundTextChanges_ShouldBindThatTextToTheReplacement()
    {
        NestedViewModel first = new NestedViewModel { Text = "first" };
        NestedViewModel second = new NestedViewModel { Text = "second" };
        TextBox sut = new TextBox();
        sut.SetBinding(nameof(TextBox.Text), nameof(NestedViewModel.Text));
        sut.BindingContext = first;
        sut.TextChanged += (_, _) =>
        {
            if (sut.Text == "done")
            {
                sut.BindingContext = second;
            }
        };

        first.Text = "done";

        sut.Text.ShouldBe("second");
        second.Text = "second changed";
        sut.Text.ShouldBe("second changed");
    }

    [Fact]
    public void BindingContextChanged_GuardedHandlerMakesANewContext_ShouldRunOnce()
    {
        TextBox sut = new TextBox();
        bool isBusy = false;
        int runCount = 0;
        sut.BindingContextChanged += (_, _) =>
        {
            if (isBusy)
            {
                return;
            }
            // Ends the test instead of hanging it.
            (++runCount).ShouldBeLessThan(20);
            isBusy = true;
            sut.BindingContext = new NestedViewModel { Text = "page" };
            isBusy = false;
        };
        sut.SetBinding(nameof(TextBox.Text), nameof(NestedViewModel.Text));

        sut.BindingContext = new NestedViewModel { Text = "shell" };

        runCount.ShouldBe(1);
        sut.Text.ShouldBe("page");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BindingContext_BoundSetterAlwaysMakesANewContext_ShouldEnd(bool isGuarded)
    {
        ProbeVisual sut = new ProbeVisual();
        sut.SetBinding(nameof(ProbeVisual.Shown), nameof(NestedViewModel.Text));
        bool isBusy = false;
        int runCount = 0;
        sut.ShownChanged = () =>
        {
            if (isGuarded && isBusy)
            {
                return;
            }
            (++runCount).ShouldBeLessThan(20);
            isBusy = true;
            sut.BindingContext = new NestedViewModel { Text = "page" };
            isBusy = false;
        };

        sut.BindingContext = new NestedViewModel { Text = "shell" };

        sut.Shown.ShouldBe("page");
        if (isGuarded)
        {
            runCount.ShouldBe(1);
        }
    }

    [Fact]
    public void BindingContextChanged_HandlerReadsAndWritesABoundTextAfterReplacingTheContext_ShouldUseTheReplacement()
    {
        NestedViewModel page = new NestedViewModel { Text = "page" };
        NestedViewModel shell = new NestedViewModel { Text = "shell" };
        TextBox sut = new TextBox();
        sut.SetBinding(nameof(TextBox.Text), nameof(NestedViewModel.Text));
        string? textInHandler = null;
        sut.BindingContextChanged += (_, _) =>
        {
            if (sut.BindingContext == shell)
            {
                sut.BindingContext = page;
                textInHandler = sut.Text;
                sut.Text = "typed";
            }
        };

        sut.BindingContext = shell;

        textInHandler.ShouldBe("page");
        sut.Text.ShouldBe("typed");
        page.Text.ShouldBe("typed");
        shell.Text.ShouldBe("shell");
    }

    [Fact]
    public void BindingContextChanged_HandlerReplacesTheContextThenThrows_ShouldBindToTheReplacement()
    {
        NestedViewModel first = new NestedViewModel { Text = "first" };
        NestedViewModel second = new NestedViewModel { Text = "second" };
        TextBox sut = new TextBox();
        sut.SetBinding(nameof(TextBox.Text), nameof(NestedViewModel.Text));
        sut.BindingContextChanged += (_, _) =>
        {
            if (sut.BindingContext == first)
            {
                sut.BindingContext = second;
                throw new InvalidOperationException("handler");
            }
        };

        Should.Throw<InvalidOperationException>(() => sut.BindingContext = first);

        sut.Text.ShouldBe("second");
        second.Text = "second changed";
        sut.Text.ShouldBe("second changed");
    }

    [Fact]
    public void BindingContext_ReplacedWhileALostFocusBindingWritesItsTarget_ShouldNotWriteToEitherViewModel()
    {
        NestedViewModel first = new NestedViewModel { Text = "first" };
        NestedViewModel second = new NestedViewModel { Text = "second" };
        TextBox sut = new TextBox();
        sut.SetBinding(nameof(TextBox.Text), new Gum.Forms.Data.Binding(nameof(NestedViewModel.Text))
        {
            UpdateSourceTrigger = Gum.Forms.Data.UpdateSourceTrigger.LostFocus,
            StringFormat = "[{0}]"
        });
        sut.TextChanged += (_, _) =>
        {
            if (sut.BindingContext == first)
            {
                sut.BindingContext = second;
            }
        };

        sut.BindingContext = first;
        sut.BindingContext = null;

        first.Text.ShouldBe("first");
        second.Text.ShouldBe("second");
    }

    [Fact]
    public void BindingContext_ControlsHandlerReplacesIt_ShouldSubscribeABoundMethodToTheReplacement()
    {
        EventViewModel first = new EventViewModel();
        EventViewModel second = new EventViewModel();
        ProbeControl sut = new ProbeControl();
        sut.BindingContextChanged += (_, _) =>
        {
            if (sut.BindingContext == first)
            {
                sut.BindingContext = second;
            }
        };
        sut.SetBinding(nameof(ProbeControl.React), nameof(EventViewModel.Raised));

        sut.BindingContext = first;
        first.Raise();
        sut.ReactCount.ShouldBe(0);
        second.Raise();

        sut.ReactCount.ShouldBe(1);
    }

    [Fact]
    public void BindingContext_BoundAndAnInheritedContextHandlerReplacesTheParents_ShouldFollowTheReplacement()
    {
        NestedViewModel page = new NestedViewModel();
        NestedViewModel first = new NestedViewModel { Page = new NestedViewModel() };
        NestedViewModel second = new NestedViewModel { Page = page };
        ContainerRuntime parent = new ContainerRuntime();
        ContainerRuntime sut = new ContainerRuntime();
        parent.AddChild(sut);
        sut.InheritedBindingContextChanged += (_, _) =>
        {
            if (parent.BindingContext == first)
            {
                parent.BindingContext = second;
            }
        };
        sut.SetBinding(nameof(GraphicalUiElement.BindingContext), nameof(NestedViewModel.Page));

        parent.BindingContext = first;

        sut.BindingContext.ShouldBeSameAs(page);
    }

    [Fact]
    public void BindingContext_BoundAndItsHandlerChangesTheBoundMember_ShouldFollowTheMember()
    {
        NestedViewModel login = new NestedViewModel { Text = "login" };
        NestedViewModel home = new NestedViewModel { Text = "home" };
        NestedViewModel shell = new NestedViewModel { Page = login };
        ContainerRuntime screen = new ContainerRuntime();
        ProbeVisual sut = new ProbeVisual();
        screen.AddChild(sut);
        sut.SetBinding(nameof(GraphicalUiElement.BindingContext), nameof(NestedViewModel.Page));
        sut.SetBinding(nameof(ProbeVisual.Shown), nameof(NestedViewModel.Text));
        sut.BindingContextChanged += (_, _) =>
        {
            if (sut.BindingContext == login)
            {
                shell.Page = home;
            }
        };

        screen.BindingContext = shell;

        sut.BindingContext.ShouldBeSameAs(home);
        sut.Shown.ShouldBe("home");
    }

    [Fact]
    public void BindingContext_ReplacedByABindingAndPutBackByAChild_ShouldGiveEveryChildTheOneItEndsWith()
    {
        NestedViewModel first = new NestedViewModel { Text = "first" };
        NestedViewModel second = new NestedViewModel { Text = "second" };
        ProbeVisual sut = new ProbeVisual();
        ContainerRuntime child = new ContainerRuntime();
        ContainerRuntime lastChild = new ContainerRuntime();
        sut.AddChild(child);
        sut.AddChild(lastChild);
        sut.SetBinding(nameof(ProbeVisual.Shown), nameof(NestedViewModel.Text));
        bool isReplaced = false;
        sut.ShownChanged = () =>
        {
            if (!isReplaced)
            {
                isReplaced = true;
                sut.BindingContext = second;
            }
        };
        child.BindingContextChanged += (_, _) => sut.BindingContext = first;

        sut.BindingContext = first;

        sut.Shown.ShouldBe(((NestedViewModel)sut.BindingContext!).Text);
        child.BindingContext.ShouldBeSameAs(sut.BindingContext);
        lastChild.BindingContext.ShouldBeSameAs(sut.BindingContext);
    }

    [Fact]
    public void BindingContext_ReplacedByACompiledBindingsSetter_ShouldBindThatPropertyToTheReplacement()
    {
        NestedViewModel first = new NestedViewModel { Text = "first" };
        NestedViewModel second = new NestedViewModel { Text = "second" };
        ProbeVisual sut = new ProbeVisual();
        sut.SetCompiledBinding(nameof(ProbeVisual.Shown), (NestedViewModel viewModel) => viewModel.Text);
        sut.BindingContext = first;
        sut.ShownChanged = () =>
        {
            if (sut.Shown == "done")
            {
                sut.BindingContext = second;
            }
        };

        first.Text = "done";

        sut.Shown.ShouldBe("second");
    }

    [Fact]
    public void BindingContext_ReplacedAndTheBindingClearedInTheSameHandler_ShouldLeaveThePropertyUnbound()
    {
        NestedViewModel first = new NestedViewModel { Text = "first" };
        NestedViewModel second = new NestedViewModel { Text = "second" };
        ProbeVisual sut = new ProbeVisual();
        sut.SetBinding(nameof(ProbeVisual.Shown), nameof(NestedViewModel.Text));
        sut.BindingContext = first;
        sut.ShownChanged = () =>
        {
            if (sut.Shown == "done")
            {
                sut.BindingContext = second;
                sut.ClearBinding(nameof(ProbeVisual.Shown));
            }
        };

        first.Text = "done";

        sut.Shown.ShouldBeNull();
    }

    [Fact]
    public void BindingContext_ReplacedAndRemovedFromRootInTheSameHandler_ShouldStayPaused()
    {
        NestedViewModel first = new NestedViewModel { Text = "first" };
        NestedViewModel second = new NestedViewModel { Text = "second" };
        TextBox sut = new TextBox();
        sut.AddToRoot();
        sut.SetBinding(nameof(TextBox.Text), nameof(NestedViewModel.Text));
        sut.BindingContext = first;
        sut.TextChanged += (_, _) =>
        {
            if (sut.Text == "done")
            {
                sut.BindingContext = second;
                sut.RemoveFromRoot();
            }
        };

        first.Text = "done";

        second.Text = "second changed";
        sut.Text.ShouldBe("second");
        sut.AddToRoot();
        sut.Text.ShouldBe("second changed");
    }

    [Fact]
    public void BindingContext_ReplacedByAHandlerThatThrows_ShouldFollowTheNextContext()
    {
        NestedViewModel first = new NestedViewModel { Text = "first" };
        NestedViewModel second = new NestedViewModel { Text = "second" };
        NestedViewModel third = new NestedViewModel { Text = "third" };
        ProbeVisual sut = new ProbeVisual();
        sut.SetBinding(nameof(ProbeVisual.Shown), nameof(NestedViewModel.Text));
        sut.BindingContext = first;
        sut.ShownChanged = () =>
        {
            if (sut.Shown == "done")
            {
                sut.BindingContext = second;
                throw new InvalidOperationException("handler");
            }
        };
        Should.Throw<Exception>(() => first.Text = "done");

        sut.BindingContext = third;

        sut.Shown.ShouldBe("third");
    }

    [Fact]
    public void BindingContextChanged_HandlerReplacesItsOwnContext_ShouldUpdateChildrenBeforeTheAssignmentReturns()
    {
        NestedViewModel page = new NestedViewModel { Text = "page" };
        NestedViewModel shell = new NestedViewModel { Text = "shell", Page = page };
        StackPanel screen = new StackPanel();
        TextBox child = new TextBox();
        child.SetBinding(nameof(TextBox.Text), nameof(NestedViewModel.Text));
        screen.AddChild(child);
        string? textAfterAssignment = null;
        screen.BindingContextChanged += (_, _) =>
        {
            if (screen.BindingContext == shell)
            {
                screen.BindingContext = page;
                textAfterAssignment = child.Text;
            }
        };

        screen.BindingContext = shell;

        textAfterAssignment.ShouldBe("page");
    }

    [Fact]
    public void BindingContextChanged_HandlerPutsTheOldContextBack_ShouldBindToItAgain()
    {
        NestedViewModel kept = new NestedViewModel { Text = "kept" };
        NestedViewModel refused = new NestedViewModel { Text = "refused" };
        ProbeVisual sut = new ProbeVisual { BindingContext = kept };
        sut.BindingContextChanged += (_, _) => sut.BindingContext = kept;
        sut.SetBinding(nameof(ProbeVisual.Shown), nameof(NestedViewModel.Text));

        sut.BindingContext = refused;

        sut.Shown.ShouldBe("kept");
    }

    [Fact]
    public void BindingContext_ChangedWithoutNesting_ShouldAllocateOneEventArgsAndReadTheSourceOnce()
    {
        CountingViewModel first = new CountingViewModel();
        CountingViewModel second = new CountingViewModel();
        ContainerRuntime handled = new ContainerRuntime();
        handled.BindingContextChanged += (_, _) => { };
        ProbeVisual bound = new ProbeVisual();
        bound.SetBinding(nameof(ProbeVisual.Shown), nameof(CountingViewModel.Text));

        AllocationResult argsOnly = AllocationMeasurer.Measure(() => GC.KeepAlive(new BindingContextChangedEventArgs()));
        AllocationResult result = AllocationMeasurer.Measure(() =>
        {
            handled.BindingContext = first;
            handled.BindingContext = second;
        });
        bound.BindingContext = first;
        bound.BindingContext = second;

        result.TotalBytes.ShouldBe(argsOnly.TotalBytes * 2);
        first.ReadCount.ShouldBe(1);
        second.ReadCount.ShouldBe(1);
    }

    [Fact]
    public void BindingContext_RandomNestedChanges_ShouldMatchAFreshlyBoundCopy()
    {
        int nestedCount = 0;
        int cases = SweepScale.Cases(600);
        for (int seed = 0; seed < cases; seed++)
        {
            nestedCount += new RandomScenario(seed).Run();
        }
        nestedCount.ShouldBeGreaterThan(cases);
    }

    /// <summary>
    /// A small tree of visuals and text boxes whose handlers, bound setters and changed events change contexts,
    /// parents and view model values. After every outermost change each element is compared with a new one bound the
    /// same way to the context it should have.
    /// </summary>
    private class RandomScenario
    {
        private readonly int _seed;
        private readonly Random _random;
        private readonly NestedViewModel[] _viewModels;
        private readonly List<Node> _nodes = new List<Node>();
        private int _depth;
        private int _boundWriteDepth;
        private int _budget;
        private int _nestedCount;

        public RandomScenario(int seed)
        {
            _seed = seed;
            _random = new Random(seed);
            _viewModels = Enumerable.Range(0, 4).Select(i => new NestedViewModel { Text = "vm" + i }).ToArray();
            foreach (NestedViewModel viewModel in _viewModels)
            {
                viewModel.Page = _random.Next(3) == 0 ? null : _viewModels[_random.Next(_viewModels.Length)];
            }
            for (int i = 0; i < 5; i++)
            {
                Node node = new Node(isControl: i >= 3, isContextBound: i == 2, MaybeAct, MaybeActInBoundWrite);
                _nodes.Add(node);
                if (i > 0)
                {
                    _nodes[_random.Next(Math.Min(i, 3))].Visual.AddChild(node.Visual);
                }
            }
        }

        public int Run()
        {
            for (int step = 0; step < 6; step++)
            {
                _budget = 3;
                Act();
                foreach (Node node in _nodes)
                {
                    node.Check($"seed {_seed}, step {step}, node {_nodes.IndexOf(node)}");
                }
            }
            return _nestedCount;
        }

        private void MaybeAct()
        {
            if (_depth > 0 && _budget > 0 && _random.Next(3) == 0)
            {
                _budget--;
                _nestedCount++;
                Act();
            }
        }

        private void MaybeActInBoundWrite()
        {
            _boundWriteDepth++;
            MaybeAct();
            _boundWriteDepth--;
        }

        private void Act()
        {
            _depth++;
            Node node = _nodes[_random.Next(_nodes.Count)];
            switch (_random.Next(8))
            {
                case 0 when !node.IsContextBound:
                    node.Visual.ClearBindingContext();
                    break;
                case 1 when !node.IsContextBound:
                    node.Visual.BindingContext = null;
                    break;
                // A binding ignores a new value of its member that arrives while it writes the previous one.
                case 2 when _boundWriteDepth == 0:
                    _viewModels[_random.Next(_viewModels.Length)].Text = "text" + _random.Next(100);
                    break;
                case 3:
                    _viewModels[_random.Next(_viewModels.Length)].Page = _viewModels[_random.Next(_viewModels.Length)];
                    break;
                case 4 when node != _nodes[0]:
                    // Only the first three hold children, and only under an earlier one, so no element holds itself.
                    int index = _nodes.IndexOf(node);
                    _nodes[_random.Next(Math.Min(index, 3))].Visual.AddChild(node.Visual);
                    break;
                default:
                    if (!node.IsContextBound)
                    {
                        node.Visual.BindingContext = _viewModels[_random.Next(_viewModels.Length)];
                    }
                    break;
            }
            _depth--;
        }
    }

    private class Node
    {
        private readonly TextBox? _textBox;
        private readonly ProbeVisual? _probe;

        public InteractiveGue Visual { get; }
        public bool IsContextBound { get; }

        public Node(bool isControl, bool isContextBound, Action act, Action actInBoundWrite)
        {
            IsContextBound = isContextBound;
            if (isControl)
            {
                _textBox = new TextBox();
                Visual = _textBox.Visual;
            }
            else
            {
                _probe = new ProbeVisual();
                Visual = _probe;
            }

            Visual.BindingContextChanged += (_, _) => act();
            if (_textBox != null)
            {
                _textBox.BindingContextChanged += (_, _) => act();
                _textBox.TextChanged += (_, _) => actInBoundWrite();
            }
            else
            {
                _probe!.ShownChanged = actInBoundWrite;
            }
            Bind(_textBox, _probe);
            if (isContextBound)
            {
                Visual.SetBinding(nameof(GraphicalUiElement.BindingContext), nameof(NestedViewModel.Page));
            }
        }

        private static void Bind(TextBox? textBox, ProbeVisual? probe)
        {
            textBox?.SetBinding(nameof(TextBox.Text), nameof(NestedViewModel.Text));
            textBox?.SetBinding(nameof(TextBox.Placeholder), nameof(NestedViewModel.Text));
            probe?.SetBinding(nameof(ProbeVisual.Shown), nameof(NestedViewModel.Text));
            probe?.SetBinding(nameof(ProbeVisual.Name), nameof(NestedViewModel.Text));
        }

        public void Check(string where)
        {
            object? inherited = (Visual.Parent as GraphicalUiElement)?.BindingContext;
            object? context = Visual.BindingContext;
            if (IsContextBound)
            {
                context.ShouldBeSameAs((inherited as NestedViewModel)?.Page, where);
            }
            else if (!Visual.HasLocalBindingContext)
            {
                context.ShouldBeSameAs(inherited, where);
            }

            if (_textBox != null)
            {
                TextBox fresh = new TextBox();
                Bind(fresh, null);
                fresh.BindingContext = context;
                // A text box reads "" where a cleared one may read null.
                (_textBox.Text ?? "").ShouldBe(fresh.Text ?? "", where);
                (_textBox.Placeholder ?? "").ShouldBe(context == null ? _textBox.Placeholder ?? "" : fresh.Placeholder, where);
            }
            else
            {
                ProbeVisual fresh = new ProbeVisual();
                Bind(null, fresh);
                fresh.BindingContext = context;
                _probe!.Shown.ShouldBe(fresh.Shown, where);
                _probe.Name.ShouldBe(fresh.Name, where);
            }
        }
    }

    private class ProbeVisual : ContainerRuntime
    {
        private string? _shown;

        public Action? ShownChanged { get; set; }

        public string? Shown
        {
            get => _shown;
            set
            {
                _shown = value;
                ShownChanged?.Invoke();
            }
        }
    }

    private class ProbeControl : Panel
    {
        public int ReactCount { get; private set; }

        public void React(object? sender, EventArgs args) => ReactCount++;
    }

    private class EventViewModel
    {
        public event EventHandler? Raised;

        public void Raise() => Raised?.Invoke(this, EventArgs.Empty);
    }

    private class CountingViewModel
    {
        public int ReadCount { get; private set; }

        public string Text
        {
            get
            {
                ReadCount++;
                return "text";
            }
        }
    }

    private class NestedViewModel : ViewModel
    {
        public string Text
        {
            get => Get<string>();
            set => Set(value);
        }

        public NestedViewModel? Page
        {
            get => Get<NestedViewModel?>();
            set => Set(value);
        }
    }
}
