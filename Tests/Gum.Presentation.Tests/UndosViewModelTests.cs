using Gum.Plugins.InternalPlugins.Undos;
using System.Collections.ObjectModel;
using Gum.Plugins.Undos;
using Gum.ToolStates;
using Gum.Undo;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// Characterization (pinning) tests for UndosViewModel, relocated out of Gum.csproj into the
/// headless Gum.Presentation assembly (ADR-0005, #3754) as a clean leaf VM whose two injected
/// interfaces (ISelectedState, IUndoManager) are both already headless.
/// </summary>
public class UndosViewModelTests : BaseTestClass
{
    private readonly Mock<ISelectedState> _selectedState;
    private readonly Mock<IUndoManager> _undoManager;
    private readonly UndosViewModel _viewModel;
    private readonly UndoContext _undoContext;

    public UndosViewModelTests()
    {
        _selectedState = new Mock<ISelectedState>();
        _undoManager = new Mock<IUndoManager>();
        _undoManager.Setup(u => u.History).Returns(new UndoHistory());
        _undoContext = new UndoContext(_undoManager.Object);
        _viewModel = new UndosViewModel(_selectedState.Object, _undoManager.Object, _undoContext);
    }

    [Fact]
    public void Constructor_ShouldSubscribeToUndosChanged_SoRaisingItNotifiesHistoryItemsAndUndoIndex()
    {
        List<string?> raisedPropertyNames = new List<string?>();
        _viewModel.PropertyChanged += (sender, args) => raisedPropertyNames.Add(args.PropertyName);

        _undoManager.Raise(
            undoManager => undoManager.UndosChanged += null,
            _undoManager.Object,
            new UndoOperationEventArgs { Operation = UndoOperation.EntireHistoryChange });

        raisedPropertyNames.ShouldContain(nameof(UndosViewModel.HistoryItems));
        raisedPropertyNames.ShouldContain(nameof(UndosViewModel.UndoIndex));
    }

    [Fact]
    public void HistoryItems_StaysTheSameCollection_WhenTheHistoryIsEmpty()
    {
        // A view bound to the collection before a refresh must keep showing it.
        ObservableCollection<UndoItemViewModel> bound = _viewModel.HistoryItems;
        _selectedState.Setup(s => s.SelectedBehavior).Returns((Gum.DataTypes.Behaviors.BehaviorSave?)null);
        _undoManager.Setup(u => u.History).Returns(new UndoHistory());

        _undoManager.Raise(
            undoManager => undoManager.UndosChanged += null,
            _undoManager.Object,
            new UndoOperationEventArgs { Operation = UndoOperation.EntireHistoryChange });

        _viewModel.HistoryItems.ShouldBeSameAs(bound);
        bound.Select(item => item.Display).ShouldBe(new[] { "No history" });
    }

    [Fact]
    public void FocusCurrentItem_RaisesFocusCurrentItemRequested()
    {
        int raised = 0;
        _viewModel.FocusCurrentItemRequested += () => raised++;

        _viewModel.FocusCurrentItem();

        raised.ShouldBe(1);
    }

    [Fact]
    public void UndoIndex_ShouldReflectInjectedUndoManagersHistory()
    {
        _selectedState.Setup(s => s.SelectedBehavior).Returns((Gum.DataTypes.Behaviors.BehaviorSave?)null);
        _undoManager.Setup(u => u.History).Returns(new UndoHistory { UndoIndex = 3 });

        _viewModel.UndoIndex.ShouldBe(3);
    }

    [Fact]
    public void ActiveViewHistory_ShouldBeListed_WithItsUndoIndex_AndTheElementHistoryWhenItLeaves()
    {
        Mock<IUndoTarget> target = new Mock<IUndoTarget>();
        target.Setup(t => t.HistoryItems).Returns(new[] { "Add colors.accent", "Set colors.accent to #33CC99" });
        target.Setup(t => t.UndoIndex).Returns(0);

        _undoContext.ActiveTarget = target.Object;

        _viewModel.HistoryItems.Select(item => item.Display).ShouldBe(new[] { "Add colors.accent", "Set colors.accent to #33CC99" });
        _viewModel.HistoryItems.Select(item => item.UndoOrRedo).ShouldBe(new[] { UndoOrRedo.Undo, UndoOrRedo.Redo });
        _viewModel.UndoIndex.ShouldBe(0);

        target.Setup(t => t.UndoIndex).Returns(1);
        target.Raise(t => t.HistoryChanged += null);
        _viewModel.HistoryItems.Select(item => item.UndoOrRedo).ShouldBe(new[] { UndoOrRedo.Undo, UndoOrRedo.Undo });

        _undoContext.ActiveTarget = null;
        _viewModel.HistoryItems.Select(item => item.Display).ShouldBe(new[] { "No history" });
    }

    [Fact]
    public void HistorySource_ShouldNameTheViewHistoryInUse_ElseNothing()
    {
        _selectedState.Setup(state => state.SelectedElement).Returns(new Gum.DataTypes.ComponentSave { Name = "Card" });
        Mock<IUndoTarget> target = new Mock<IUndoTarget>();
        target.Setup(t => t.HistoryItems).Returns(Array.Empty<string>());
        target.Setup(t => t.HistoryName).Returns("Brand · Design.tokens.json");
        List<string?> changed = new List<string?>();
        _viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _viewModel.HistorySource.ShouldBeNull();
        _undoContext.ActiveTarget = target.Object;
        _viewModel.HistorySource.ShouldBe("Brand · Design.tokens.json");
        changed.ShouldContain(nameof(UndosViewModel.HistorySource));
        _undoContext.ActiveTarget = null;
        _viewModel.HistorySource.ShouldBeNull();
    }
}
