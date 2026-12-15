using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Logic;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Plugins.Undos;
using Gum.ToolStates;
using Gum.Undo;
using Moq;
using Shouldly;
using System;
using System.Linq;

namespace Gum.Presentation.Tests;

/// <summary>
/// The undo history's bounds: History-tab descriptions cached per action, the per-history action cap,
/// and histories freed when their element or behavior is deleted. Uses the real UndoManager and
/// UndosViewModel.
/// </summary>
public class UndoHistoryBoundsTests : BaseTestClass
{
    private readonly Mock<ISelectedState> _selectedState;
    private readonly ComponentSave _component;
    private readonly UndoManager _undoManager;
    private readonly UndosViewModel _viewModel;
    private BehaviorSave? _selectedBehavior;

    public UndoHistoryBoundsTests()
    {
        _selectedState = new Mock<ISelectedState>();
        _component = new ComponentSave { Name = "Card" };
        _component.States.Add(new Gum.DataTypes.Variables.StateSave { Name = "Default", ParentContainer = _component });
        _selectedState.Setup(x => x.SelectedElement).Returns(_component);
        _selectedState.Setup(x => x.SelectedComponent).Returns(_component);
        _selectedState.Setup(x => x.SelectedStateSave).Returns(_component.DefaultState);
        _selectedState.Setup(x => x.SelectedBehavior).Returns(() => _selectedBehavior);

        Mock<IReferenceFinderProjectProvider> projectProvider = new Mock<IReferenceFinderProjectProvider>();
        projectProvider.Setup(x => x.GumProjectSave).Returns(new GumProjectSave());

        Mock<IAnimationUndoProvider> animations = new Mock<IAnimationUndoProvider>();
        animations.Setup(x => x.CanRenameAnimation(It.IsAny<ElementSave>(), It.IsAny<string>())).Returns(true);

        _undoManager = new UndoManager(
            _selectedState.Object,
            new Mock<IUndoRenameLogic>().Object,
            new Mock<IGuiCommands>().Object,
            new Mock<IFileCommands>().Object,
            new Mock<IMessenger>().Object,
            new Mock<IUndoPluginNotifier>().Object,
            animations.Object,
            projectProvider.Object,
            new Lazy<IVariableReferenceLogic>(() => new Mock<IVariableReferenceLogic>().Object));

        _viewModel = new UndosViewModel(_selectedState.Object, _undoManager, new UndoContext(_undoManager));
        _undoManager.RecordState();
    }

    private void Edit(Action change)
    {
        using UndoLock undoLock = _undoManager.RequestLock();
        change();
    }

    private string[] Rows()
    {
        _undoManager.BroadcastUndosChanged();
        return _viewModel.HistoryItems.Select(item => item.Display ?? string.Empty).ToArray();
    }

    [Fact]
    public void HistoryRows_ShouldDescribeEachAction_AtTheEndAndAfterAnUndo()
    {
        Edit(() => _component.DefaultState.SetValue("X", 10f, "float"));
        Edit(() => _component.Instances.Add(new InstanceSave { Name = "Sprite1", BaseType = "Sprite", ParentContainer = _component }));
        Edit(() => _component.DefaultState.SetValue("Y", 5f, "float"));
        Edit(() => _component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "MyBehavior" }));

        string[] expected =
        {
            "Variables in Default: X=10",
            "Add instances: Sprite1",
            "Variables in Default: Y=5",
            "Add behaviors: MyBehavior",
        };

        Rows().ShouldBe(expected);

        _undoManager.PerformUndo();
        Rows().ShouldBe(expected);
    }

    [Fact]
    public void Recording_PastTheCap_DropsTheOldestAction_AndUndoRedoStillApplyTheRightSnapshots()
    {
        for (int i = 1; i <= 301; i++)
        {
            float value = i;
            Edit(() => _component.DefaultState.SetValue("X", value, "float"));
        }

        ElementHistory history = _undoManager.CurrentElementHistory!;
        history.Actions.Count.ShouldBe(ElementHistory.MaxActions);
        history.UndoIndex.ShouldBe(ElementHistory.MaxActions - 1);
        // The appended row is listed without a full refresh, and matches one.
        string[] appendedRows = _viewModel.HistoryItems.Select(item => item.Display ?? string.Empty).ToArray();
        appendedRows.Length.ShouldBe(ElementHistory.MaxActions);
        appendedRows.ShouldBe(Rows());

        while (_undoManager.CanUndo())
        {
            _undoManager.PerformUndo();
        }
        // The first edit (unset to 1) was dropped, so undo stops at the second edit's starting value.
        _component.DefaultState.GetValue("X").ShouldBe(1f);

        _undoManager.PerformRedo();
        _component.DefaultState.GetValue("X").ShouldBe(2f);
        while (_undoManager.CanRedo())
        {
            _undoManager.PerformRedo();
        }
        _component.DefaultState.GetValue("X").ShouldBe(301f);
    }

    [Fact]
    public void Recording_PastTheCap_DropsTheOldestBehaviorAction()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "MyBehavior" };
        behavior.Categories.Add(new Gum.DataTypes.Variables.StateSaveCategory { Name = "Category0" });
        _selectedBehavior = behavior;
        _undoManager.RecordBehaviorState(behavior);

        for (int i = 1; i <= 301; i++)
        {
            int index = i;
            Edit(() => behavior.Categories[0].Name = "Category" + index);
        }

        _undoManager.CurrentBehaviorHistory!.Actions.Count.ShouldBe(ElementHistory.MaxActions);
        while (_undoManager.CanUndo())
        {
            _undoManager.PerformUndo();
        }
        behavior.Categories.Select(item => item.Name).ShouldBe(new[] { "Category1" });
    }

    [Fact]
    public void HistoryRows_ShouldShowEachActionsCachedDescription()
    {
        Mock<IUndoManager> undoManager = new Mock<IUndoManager>();
        ElementHistory history = new ElementHistory { UndoIndex = 0 };
        history.Actions.Add(new HistoryAction
        {
            UndoState = new UndoSnapshot { Element = new ComponentSave() },
            Description = "Cached text",
        });
        undoManager.Setup(x => x.CurrentElementHistory).Returns(history);
        UndosViewModel viewModel = new UndosViewModel(_selectedState.Object, undoManager.Object, new UndoContext(undoManager.Object));

        undoManager.Raise(x => x.UndosChanged += null, undoManager.Object,
            new UndoOperationEventArgs { Operation = UndoOperation.EntireHistoryChange });

        viewModel.HistoryItems.Select(item => item.Display).ShouldBe(new[] { "Cached text" });
        undoManager.Verify(x => x.ApplyUndoSnapshotToElement(It.IsAny<UndoSnapshot>(), It.IsAny<ElementSave>(), It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public void DeletingAnElementOrBehavior_FreesItsHistory()
    {
        UndoPlugin plugin = new UndoPlugin(_selectedState.Object, _undoManager);
        plugin.StartUp();
        Edit(() => _component.DefaultState.SetValue("X", 10f, "float"));
        BehaviorSave behavior = new BehaviorSave { Name = "MyBehavior" };
        _selectedBehavior = behavior;
        _undoManager.RecordBehaviorState(behavior);
        Edit(() => behavior.Categories.Add(new Gum.DataTypes.Variables.StateSaveCategory { Name = "Category" }));

        plugin.CallBehaviorDeleted(behavior);
        _undoManager.CurrentBehaviorHistory.ShouldBeNull();
        _selectedBehavior = null;

        plugin.CallElementDelete(_component);
        _undoManager.CurrentElementHistory.ShouldBeNull();
    }

    [Fact]
    public void HistoryRows_ShouldNameTheRenamedBehavior_AfterABehaviorRename()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "MyBehavior" };
        Edit(() => _component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "MyBehavior" }));

        _selectedBehavior = behavior;
        _undoManager.RecordBehaviorState(behavior);
        behavior.Name = "Renamed";
        // What BehaviorRenamer does to the live element before the rename is recorded.
        _component.Behaviors[0].BehaviorName = "Renamed";
        _undoManager.RecordBehaviorUndo();
        _selectedBehavior = null;

        Rows().ShouldBe(new[] { "Add behaviors: Renamed" });
    }
}
