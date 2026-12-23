using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.PropertyGridHelpers;
using Gum.Reflection;
using Gum.Services;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using Moq;
using Moq.AutoMock;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using ToolsUtilities;
using WpfDataUi.DataTypes;

namespace Gum.Presentation.Tests.VariableGrid;

/// <summary>
/// A multi-select edit writes one value to every selected instance. The per-instance reaction
/// (circular-reference check, inheritance propagation, plugin notification) still runs per
/// instance, but the grid/tree rebuild and the undo record happen once for the batch - a rebuild
/// per instance is what froze the tool on a many-instance BaseType change (#4842).
/// </summary>
public class MultiSelectCommitLogicTests : BaseTestClass
{
    private readonly AutoMocker _mocker;
    private int _undoLockDisposals;

    public MultiSelectCommitLogicTests()
    {
        _mocker = new AutoMocker();
        _undoLockDisposals = 0;
        _mocker.GetMock<IUndoManager>().Setup(x => x.RequestLock()).Returns(new UndoLock(() => _undoLockDisposals++));
        _mocker.GetMock<ISetVariableLogic>()
            .Setup(x => x.PropertyValueChanged(
                It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<InstanceSave>(), It.IsAny<StateSave>(),
                It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .Returns(GeneralResponse.SuccessfulResponse);
    }

    /// <summary>Builds the selected screen; rows write into the selected state, so both are set on the mock.</summary>
    private ScreenSave CreateScreenWithTextInstances(int instanceCount)
    {
        ScreenSave screen = new ScreenSave { Name = "MultiSelectScreen" };
        screen.States.Add(new StateSave { Name = "Default" });
        screen.DefaultState.ParentContainer = screen;
        for (int i = 0; i < instanceCount; i++)
        {
            screen.Instances.Add(new InstanceSave { Name = $"Text{i}", BaseType = "Text", ParentContainer = screen });
        }

        StandardElementSave text = new StandardElementSave { Name = "Text" };
        text.States.Add(new StateSave { Name = "Default", ParentContainer = text });

        ObjectFinder.Self.GumProjectSave = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave.Screens.Add(screen);
        ObjectFinder.Self.GumProjectSave.StandardElements.Add(text);
        _mocker.GetMock<ISelectedState>().Setup(x => x.SelectedElement).Returns(screen);
        _mocker.GetMock<ISelectedState>().Setup(x => x.SelectedStateSave).Returns(screen.DefaultState);
        return screen;
    }

    private StateReferencingInstanceMember CreateRow(ScreenSave? screen, InstanceSave instance, string rootVariableName)
    {
        return new StateReferencingInstanceMember(
            Array.Empty<Attribute>(),
            converter: null,
            componentType: typeof(string),
            isReadOnly: false,
            isAssignedByReference: false,
            isVariable: true,
            screen?.DefaultState!,
            stateSaveCategory: null,
            $"{instance.Name}.{rootVariableName}",
            instance,
            screen,
            _mocker.Get<ISelectedState>(),
            _mocker.Get<IUndoManager>(),
            _mocker.Get<IGuiCommands>(),
            _mocker.Get<IFileCommands>(),
            _mocker.Get<ISetVariableLogic>(),
            _mocker.Get<IWireframeObjectManager>(),
            _mocker.Get<IPluginManager>(),
            _mocker.Get<IHotkeyManager>(),
            _mocker.Get<IDeleteVariableService>(),
            _mocker.Get<IExposeVariableService>(),
            _mocker.Get<IEditVariableService>(),
            _mocker.Get<ITypeManager>(),
            _mocker.Get<IClipboardService>());
    }

    private MultiSelectInstanceMember CreateAttachedMultiSelect(ScreenSave screen, string rootVariableName)
    {
        List<InstanceMember> rows = screen.Instances
            .Select(instance => (InstanceMember)CreateRow(screen, instance, rootVariableName))
            .ToList();
        MultiSelectInstanceMember multiSelect = new MultiSelectInstanceMember
        {
            Name = rootVariableName,
            DisplayName = rootVariableName,
            InstanceMembers = rows,
        };

        MultiSelectCommitLogic sut = _mocker.CreateInstance<MultiSelectCommitLogic>();
        sut.Attach(multiSelect);

        return multiSelect;
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void BeginBatch_ShouldReleaseEveryPartAndRethrow_WhenOneThrows(bool referencesThrow, bool pluginsThrow, bool savesThrow)
    {
        List<string> released = new List<string>();
        SetUpBatchParts(released, referencesThrow, pluginsThrow, savesThrow);

        IDisposable batch = MultiSelectCommitLogic.BeginBatch(_mocker.Get<IUndoManager>(), _mocker.Get<IPluginManager>(),
            _mocker.Get<IFileCommands>(), _mocker.Get<IVariableReferenceLogic>());

        Should.Throw<InvalidOperationException>(() => batch.Dispose()).Message.ShouldBe("boom");
        released.ShouldBe(new[] { "references", "plugins", "saves" });
        _undoLockDisposals.ShouldBe(1);
        _mocker.GetMock<IUndoManager>().Verify(x => x.RecordUndo(), Times.Once);
    }

    [Fact]
    public void BeginBatch_ShouldReportEveryException_WhenSeveralPartsThrow()
    {
        SetUpBatchParts(new List<string>(), referencesThrow: true, pluginsThrow: true, savesThrow: false);

        IDisposable batch = MultiSelectCommitLogic.BeginBatch(_mocker.Get<IUndoManager>(), _mocker.Get<IPluginManager>(),
            _mocker.Get<IFileCommands>(), _mocker.Get<IVariableReferenceLogic>());

        Should.Throw<AggregateException>(() => batch.Dispose()).InnerExceptions.Count.ShouldBe(2);
        _undoLockDisposals.ShouldBe(1);
    }

    [Fact]
    public void Attach_ShouldReleaseTheBatch_WhenTheFileCopyBatchThrows()
    {
        ScreenSave screen = CreateScreenWithTextInstances(instanceCount: 2);
        List<string> released = new List<string>();
        SetUpBatchParts(released, referencesThrow: false, pluginsThrow: false, savesThrow: false);
        _mocker.GetMock<ISetVariableLogic>().Setup(x => x.BeginFileCopyBatch())
            .Returns(new UndoLock(() => throw new InvalidOperationException("boom")));
        MultiSelectInstanceMember multiSelect = CreateAttachedMultiSelect(screen, "X");

        Should.Throw<InvalidOperationException>(() => multiSelect.SetValue(12f, SetPropertyCommitType.Full));

        released.ShouldBe(new[] { "references", "plugins", "saves" });
        _undoLockDisposals.ShouldBe(1);
    }

    private void SetUpBatchParts(List<string> released, bool referencesThrow, bool pluginsThrow, bool savesThrow)
    {
        IDisposable Part(string name, bool throws) => new UndoLock(() =>
        {
            released.Add(name);
            if (throws)
            {
                throw new InvalidOperationException("boom");
            }
        });
        _mocker.GetMock<IVariableReferenceLogic>().Setup(x => x.BeginReferenceBatch()).Returns(Part("references", referencesThrow));
        _mocker.GetMock<IPluginManager>().Setup(x => x.BeginVariableSetBatch()).Returns(Part("plugins", pluginsThrow));
        _mocker.GetMock<IFileCommands>().Setup(x => x.BeginAutoSaveBatch()).Returns(Part("saves", savesThrow));
    }

    [Fact]
    public void Attach_ShouldNotLockRefreshOrRecordUndo_WhenCommitIsIntermediate()
    {
        ScreenSave screen = CreateScreenWithTextInstances(instanceCount: 3);
        MultiSelectInstanceMember multiSelect = CreateAttachedMultiSelect(screen, "X");

        multiSelect.SetValue(12f, SetPropertyCommitType.Intermediate);

        screen.DefaultState.GetValue("Text0.X").ShouldBe(12f);
        screen.DefaultState.GetValue("Text2.X").ShouldBe(12f);
        _mocker.GetMock<IUndoManager>().Verify(x => x.RequestLock(), Times.Never);
        _mocker.GetMock<IUndoManager>().Verify(x => x.RecordUndo(), Times.Never);
        _mocker.GetMock<ISetVariableLogic>().Verify(
            x => x.RefreshInResponseToVariableChange(It.IsAny<string>(), It.IsAny<IInstanceContainer>(), It.IsAny<InstanceSave?>()),
            Times.Never);
    }

    [Fact]
    public void Attach_ShouldReactPerInstanceWithoutRefresh_ThenRefreshOnce_WhenCommitIsFull()
    {
        ScreenSave screen = CreateScreenWithTextInstances(instanceCount: 3);
        MultiSelectInstanceMember multiSelect = CreateAttachedMultiSelect(screen, "BaseType");

        multiSelect.SetValue("Label", SetPropertyCommitType.Full);

        screen.Instances.ShouldAllBe(instance => instance.BaseType == "Label");
        foreach (InstanceSave instance in screen.Instances)
        {
            _mocker.GetMock<ISetVariableLogic>().Verify(x => x.PropertyValueChanged(
                "BaseType", "Text", instance, screen.DefaultState, false, false, true, true), Times.Once);
        }
        _mocker.GetMock<ISetVariableLogic>().Verify(
            x => x.RefreshInResponseToVariableChange("BaseType", screen, screen.Instances[0]), Times.Once);
        _mocker.GetMock<ISetVariableLogic>().Verify(
            x => x.RefreshInResponseToVariableChange(It.IsAny<string>(), It.IsAny<IInstanceContainer>(), It.IsAny<InstanceSave?>()),
            Times.Once);
    }

    [Fact]
    public void Attach_ShouldRefreshEachContainerOnce_WhenTheInstancesLiveInAnElementAndABehavior()
    {
        ScreenSave screen = CreateScreenWithTextInstances(instanceCount: 2);
        BehaviorSave behavior = new BehaviorSave { Name = "Clickable" };
        BehaviorInstanceSave required = new BehaviorInstanceSave { Name = "Required", BaseType = "Text" };
        behavior.RequiredInstances.Add(required);
        ObjectFinder.Self.GumProjectSave!.Behaviors.Add(behavior);
        MultiSelectInstanceMember multiSelect = CreateAttachedMultiSelect(screen, "BaseType");
        multiSelect.InstanceMembers = multiSelect.InstanceMembers.Append(CreateRow(null, required, "BaseType")).ToList();

        multiSelect.SetValue("Label", SetPropertyCommitType.Full);

        Mock<ISetVariableLogic> setVariableLogic = _mocker.GetMock<ISetVariableLogic>();
        setVariableLogic.Verify(x => x.RefreshInResponseToVariableChange("BaseType", screen, screen.Instances[0]), Times.Once);
        setVariableLogic.Verify(x => x.RefreshInResponseToVariableChange("BaseType", behavior, required), Times.Once);
        setVariableLogic.Verify(
            x => x.RefreshInResponseToVariableChange(It.IsAny<string>(), It.IsAny<IInstanceContainer>(), It.IsAny<InstanceSave?>()),
            Times.Exactly(2));
    }

    [Fact]
    public void Attach_ShouldRecordOneUndoForTheBatch_WhenCommitIsFull()
    {
        ScreenSave screen = CreateScreenWithTextInstances(instanceCount: 2);
        MultiSelectInstanceMember multiSelect = CreateAttachedMultiSelect(screen, "BaseType");
        int lockDisposalsBeforeRecord = -1;
        _mocker.GetMock<IUndoManager>()
            .Setup(x => x.RecordUndo())
            .Callback(() => lockDisposalsBeforeRecord = _undoLockDisposals);

        multiSelect.SetValue("Label", SetPropertyCommitType.Full);

        _mocker.GetMock<IUndoManager>().Verify(x => x.RequestLock(), Times.Once);
        _undoLockDisposals.ShouldBe(1);
        lockDisposalsBeforeRecord.ShouldBe(1);
    }

    [Fact]
    public void Attach_ShouldOpenOnePluginBatchAndOneSaveBatch_WhenCommitIsFull()
    {
        ScreenSave screen = CreateScreenWithTextInstances(instanceCount: 5);
        MultiSelectInstanceMember multiSelect = CreateAttachedMultiSelect(screen, "Width");
        int pluginBatchDisposals = 0;
        int saveBatchDisposals = 0;
        _mocker.GetMock<IPluginManager>().Setup(x => x.BeginVariableSetBatch()).Returns(new UndoLock(() => pluginBatchDisposals++));
        _mocker.GetMock<IFileCommands>().Setup(x => x.BeginAutoSaveBatch()).Returns(new UndoLock(() => saveBatchDisposals++));

        multiSelect.SetValue(30f, SetPropertyCommitType.Full);

        // Element-wide work (error check, codegen, file save) ran once for five instances.
        _mocker.GetMock<IPluginManager>().Verify(x => x.BeginVariableSetBatch(), Times.Once);
        _mocker.GetMock<IFileCommands>().Verify(x => x.BeginAutoSaveBatch(), Times.Once);
        pluginBatchDisposals.ShouldBe(1);
        saveBatchDisposals.ShouldBe(1);
    }

    [Fact]
    public void Attach_ShouldOpenOneReferenceBatchAroundTheInstanceSets_WhenCommitIsFull()
    {
        ScreenSave screen = CreateScreenWithTextInstances(instanceCount: 5);
        MultiSelectInstanceMember multiSelect = CreateAttachedMultiSelect(screen, "Width");
        int referenceBatchDisposals = 0;
        int disposalsWhenFirstInstanceWasSet = -1;
        _mocker.GetMock<IVariableReferenceLogic>().Setup(x => x.BeginReferenceBatch()).Returns(new UndoLock(() => referenceBatchDisposals++));
        _mocker.GetMock<ISetVariableLogic>()
            .Setup(x => x.PropertyValueChanged(
                It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<InstanceSave>(), It.IsAny<StateSave>(),
                It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .Callback(() => disposalsWhenFirstInstanceWasSet = referenceBatchDisposals)
            .Returns(GeneralResponse.SuccessfulResponse);

        multiSelect.SetValue(30f, SetPropertyCommitType.Full);

        _mocker.GetMock<IVariableReferenceLogic>().Verify(x => x.BeginReferenceBatch(), Times.Once);
        disposalsWhenFirstInstanceWasSet.ShouldBe(0);
        referenceBatchDisposals.ShouldBe(1);
    }

    [Fact]
    public void Attach_ShouldCloseEveryBatch_WhenAnInstanceSetThrows()
    {
        ScreenSave screen = CreateScreenWithTextInstances(instanceCount: 3);
        MultiSelectInstanceMember multiSelect = CreateAttachedMultiSelect(screen, "Width");
        int referenceBatchDisposals = 0;
        int pluginBatchDisposals = 0;
        int saveBatchDisposals = 0;
        _mocker.GetMock<IVariableReferenceLogic>().Setup(x => x.BeginReferenceBatch()).Returns(new UndoLock(() => referenceBatchDisposals++));
        _mocker.GetMock<IPluginManager>().Setup(x => x.BeginVariableSetBatch()).Returns(new UndoLock(() => pluginBatchDisposals++));
        _mocker.GetMock<IFileCommands>().Setup(x => x.BeginAutoSaveBatch()).Returns(new UndoLock(() => saveBatchDisposals++));
        int calls = 0;
        _mocker.GetMock<ISetVariableLogic>()
            .Setup(x => x.PropertyValueChanged(
                It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<InstanceSave>(), It.IsAny<StateSave>(),
                It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .Returns(() => ++calls == 2 ? throw new InvalidOperationException("boom") : GeneralResponse.SuccessfulResponse);

        Should.Throw<InvalidOperationException>(() => multiSelect.SetValue(30f, SetPropertyCommitType.Full));

        referenceBatchDisposals.ShouldBe(1);
        pluginBatchDisposals.ShouldBe(1);
        saveBatchDisposals.ShouldBe(1);
        _undoLockDisposals.ShouldBe(1);
    }

    [Fact]
    public void Attach_ShouldNotOpenBatches_WhenCommitIsIntermediate()
    {
        ScreenSave screen = CreateScreenWithTextInstances(instanceCount: 2);
        MultiSelectInstanceMember multiSelect = CreateAttachedMultiSelect(screen, "Width");

        multiSelect.SetValue(30f, SetPropertyCommitType.Intermediate);

        _mocker.GetMock<IPluginManager>().Verify(x => x.BeginVariableSetBatch(), Times.Never);
        _mocker.GetMock<IFileCommands>().Verify(x => x.BeginAutoSaveBatch(), Times.Never);
    }
}
