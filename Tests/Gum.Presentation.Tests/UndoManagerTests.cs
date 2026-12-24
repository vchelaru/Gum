using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.PropertyGridHelpers.Converters;
using Gum.StateAnimation.SaveClasses;
using Gum.ToolStates;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Undo;
using Moq;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ToolsUtilities;

namespace Gum.Presentation.Tests;
public class UndoManagerTests : BaseTestClass
{
    private readonly Mock<ISelectedState> _selectedState;
    private readonly Mock<IUndoRenameLogic> _renameLogic;
    private readonly Mock<IGuiCommands> _guiCommands;
    private readonly Mock<IFileCommands> _fileCommands;
    private readonly Mock<IMessenger> _messenger;
    private readonly Mock<IUndoPluginNotifier> _pluginNotifier;
    private readonly FakeAnimationUndoProvider _animationUndoProvider;
    private readonly Mock<IReferenceFinderProjectProvider> _projectProvider;
    private readonly GumProjectSave _project;
    private readonly UndoManager _undoManager;

    /// <summary>
    /// Stands in for the animation plugin's <see cref="IAnimationUndoProvider"/>. Backs each element's
    /// animations with an in-memory store (the headless analogue of the .ganx). GetCurrentAnimations
    /// returns a clone (so the strategy's captured baseline doesn't alias the store, mirroring how the
    /// real provider returns a fresh ToSave()/deserialize) and normalizes an empty save to null, just
    /// like the real provider does for an element with no animations. ApplyAnimations writes a clone back.
    /// </summary>
    private sealed class FakeAnimationUndoProvider : IAnimationUndoProvider
    {
        public Dictionary<ElementSave, ElementAnimationsSave> Store { get; } = new();

        public ElementAnimationsSave? GetCurrentAnimations(ElementSave element)
        {
            if (!Store.TryGetValue(element, out var save) || save == null || save.Animations.Count == 0)
            {
                return null;
            }
            return FileManager.CloneSaveObject(save);
        }

        /// <summary>False stands in for an animation file another program holds.</summary>
        public bool CanWrite { get; set; } = true;

        public bool ApplyAnimations(ElementSave element, ElementAnimationsSave animations)
        {
            if (CanWrite)
            {
                Store[element] = FileManager.CloneSaveObject(animations);
            }
            return CanWrite;
        }

        public void ReadAnimationsChangedOnDisk(ElementSave element)
        {
        }

        public bool IsAnimationFileUnreadable(ElementSave element) => false;

        public void RemoveKeyframesPlaying(ElementSave element, string instanceName)
        {
        }

        /// <summary>Names a rename may not give, standing in for another animation already using it.</summary>
        public HashSet<string> TakenNames { get; } = new();

        public List<(string From, string To)> ReferenceRenames { get; } = new();

        public bool CanRenameAnimation(ElementSave element, string toName) => !TakenNames.Contains(toName);

        public void RenameAnimationReferences(ElementSave element, string fromName, string toName)
        {
            ReferenceRenames.Add((fromName, toName));
        }
    }

    public UndoManagerTests()
    {
        _selectedState = new Mock<ISelectedState>();
        _renameLogic = new Mock<IUndoRenameLogic>();
        _guiCommands = new Mock<IGuiCommands>();
        _fileCommands = new Mock<IFileCommands>();
        _messenger = new Mock<IMessenger>();
        _pluginNotifier = new Mock<IUndoPluginNotifier>();
        _animationUndoProvider = new FakeAnimationUndoProvider();
        _project = new GumProjectSave();
        _projectProvider = new Mock<IReferenceFinderProjectProvider>();
        _projectProvider.Setup(x => x.GumProjectSave).Returns(_project);

        ComponentSave component = new();
        component.States.Add(new Gum.DataTypes.Variables.StateSave
        {
            Name="Default"
        });


        _selectedState
            .Setup(x => x.SelectedElement)
            .Returns(component);

        _selectedState
            .Setup(x => x.SelectedComponent)
            .Returns(component);

        _selectedState
            .Setup(x => x.SelectedStateSave)
            .Returns(component.DefaultState);


        _undoManager = new UndoManager(
            _selectedState.Object,
            _renameLogic.Object,
            _guiCommands.Object,
            _fileCommands.Object,
            _messenger.Object,
            _pluginNotifier.Object,
            _animationUndoProvider,
            _projectProvider.Object,
            new Lazy<IVariableReferenceLogic>(() => new Mock<IVariableReferenceLogic>().Object)
            , new Gum.ProjectServices.Editing.CategoryVariablePropagator());
    }

    [Fact]
    public void RequestLock_WhenDisposed_RemovesLockFromUndoLocks()
    {
        // Pins the UndoLock back-edge: RequestLock registers the lock, and disposing it
        // removes the same lock from UndoManager's UndoLocks collection. This behavior must
        // survive UndoLock moving headless (its Dispose now invokes an injected callback
        // instead of reaching back into UndoManager directly). See ADR-0005 Phase 3.
        var undoLock = _undoManager.RequestLock();
        _undoManager.UndoLocks.ShouldContain(undoLock);

        undoLock.Dispose();

        _undoManager.UndoLocks.ShouldNotContain(undoLock);
    }

    [Fact]
    public void PerformRedo_ShouldRestoreBehavior_AfterUndoingBehaviorAdd()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var behaviorName = "MyBehavior";

        _undoManager.RecordState();

        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = behaviorName });

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        component.Behaviors.Count.ShouldBe(0);

        _undoManager.PerformRedo();

        component.Behaviors.Count.ShouldBe(1);
        component.Behaviors[0].BehaviorName.ShouldBe(behaviorName);
    }

    [Fact]
    public void PerformUndo_OnBehaviorAdd_ShouldRemoveBehaviorAndAssociatedCategory()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var behaviorName = "MyBehavior";
        var categoryName = "MyBehaviorCategory";

        _undoManager.RecordState();

        component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = behaviorName });
        var category = new StateSaveCategory { Name = categoryName };
        category.States.Add(new StateSave { Name = "State1", ParentContainer = component });
        component.Categories.Add(category);

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        component.Behaviors.Count.ShouldBe(0);
        component.Categories.Count.ShouldBe(0);
    }

    [Fact]
    public void PerformUndo_WithACategorySelected_RestoresTheDefaultStatesVariables()
    {
        // Adding a category also adds its <Category>State variable to the default state, and the
        // Add Category dialog leaves the new category (no state) selected.
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        StateSaveCategory category = new StateSaveCategory { Name = "Looks" };
        _undoManager.RecordState();
        _selectedState.Setup(x => x.SelectedStateSave).Returns((StateSave?)null);
        _selectedState.Setup(x => x.SelectedStateCategorySave).Returns(category);

        component.Categories.Add(category);
        component.GetDefaultStateOrThrow().Variables.Add(new VariableSave { Name = "LooksState", Type = "Looks", SetsValue = true });
        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        component.Categories.ShouldBeEmpty();
        component.GetDefaultStateOrThrow().Variables.ShouldBeEmpty();
    }

    [Fact]
    public void PerformUndoAndRedo_WithACategorySelected_ReselectsTheRestoredCategory()
    {
        // Undo replaces the category with a clone, so the selected category goes stale and the
        // Variables tab stops showing the category's variables until the user clicks it again.
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        StateSaveCategory category = new StateSaveCategory { Name = "Looks" };
        category.States.Add(new StateSave { Name = "Big", ParentContainer = component });
        category.States[0].SetValue("Width", 100f, "float");
        component.Categories.Add(category);
        _selectedState.Setup(x => x.SelectedStateSave).Returns((StateSave?)null);
        _selectedState.Setup(x => x.SelectedStateCategorySave).Returns(category);
        _undoManager.RecordState();

        category.States[0].Variables.Clear();
        _undoManager.RecordUndo();

        StateSaveCategory? reselected = null;
        _selectedState.SetupSet(x => x.SelectedStateCategorySave = It.IsAny<StateSaveCategory?>())
            .Callback<StateSaveCategory?>(value => reselected = value);

        _undoManager.PerformUndo();

        reselected.ShouldBeSameAs(component.Categories[0]);
        component.Categories[0].ShouldNotBeSameAs(category);

        reselected = null;
        _undoManager.PerformRedo();

        reselected.ShouldBeSameAs(component.Categories[0]);
    }

    [Fact]
    public void PerformUndo_OfADefaultStateEdit_KeepsTheCategoryVariablesStateConverter()
    {
        // Undo copies the default state's variables from a serialized snapshot, which has no
        // converters; the <Category>State variable's converter lists the category's states.
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        component.Categories.Add(new StateSaveCategory { Name = "Looks" });
        StateSave defaultState = component.GetDefaultStateOrThrow();
        defaultState.Variables.Add(new VariableSave
        {
            Name = "LooksState",
            Type = "Looks",
            SetsValue = true,
            CustomTypeConverter = new AvailableStatesConverter("Looks", _selectedState.Object),
        });
        _undoManager.RecordState();

        defaultState.SetValue("X", 11f);
        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        component.GetDefaultStateOrThrow().GetVariableSave("LooksState").ShouldNotBeNull()
            .CustomTypeConverter.ShouldBeOfType<AvailableStatesConverter>();
    }

    [Fact]
    public void PerformUndo_ShouldRestoreValue()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;

        component.DefaultState.SetValue("X", 10f);

        _undoManager.RecordState();

        component.DefaultState.SetValue("X", 11f);

        _undoManager.RecordUndo();

        component.DefaultState.GetValueOrDefault<float>("X").ShouldBe(11.0f);

        _undoManager.PerformUndo();

        component.DefaultState.GetValueOrDefault<float>("X").ShouldBe(10.0f);
    }

    [Fact]
    public void PerformUndo_ShouldAddRemovedInstance()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;

        var instance = new InstanceSave
        {
            Name = "Instance1",
            BaseType = "Sprite",
            ParentContainer = component
        };

        component.Instances.Add(instance);

        _undoManager.RecordState();

        component.Instances.Clear();

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        component.Instances.Count.ShouldBe(1);
        component.Instances[0].Name.ShouldBe("Instance1");
        component.Instances[0].BaseType.ShouldBe("Sprite");
        component.Instances[0].ParentContainer.ShouldBe(component);
    }

    [Fact]
    public void PerformUndo_OnDeletedInstance_ShouldNotifyPluginOfInstanceAdd()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;

        var instance = new InstanceSave
        {
            Name = "Instance1",
            BaseType = "Sprite",
            ParentContainer = component
        };

        component.Instances.Add(instance);

        _undoManager.RecordState();

        component.Instances.Clear();

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        _pluginNotifier.Verify(x => x.InstanceAdd(It.IsAny<ElementSave>(), It.IsAny<InstanceSave>()),
            Times.Once);
    }

    [Fact]
    public void PerformUndo_OnAddedInstance_ShouldNotifyPluginOfInstanceAdd()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;

        _undoManager.RecordState();

        var instance = new InstanceSave
        {
            Name = "Instance1",
            BaseType = "Sprite",
            ParentContainer = component
        };

        component.Instances.Add(instance);

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        _pluginNotifier.Verify(
            x => x.InstancesDelete(It.IsAny<ElementSave>(), It.IsAny<InstanceSave[]>()),
            Times.Once);
    }

    [Fact]
    public void PerformUndo_OnBehaviorChange_ShouldNotifyPluginOfBehaviorSelected()
    {
        // Pins the third undo->plugin notification (alongside InstanceAdd / InstancesDelete above):
        // a behavior undo must still fire BehaviorSelected. This is the call that now travels through the
        // narrow IUndoPluginNotifier port rather than the concrete PluginManager (ADR-0005 Phase 3).
        var behavior = new BehaviorSave { Name = "MyBehavior" };
        var category = new StateSaveCategory { Name = "MyCategory" };
        behavior.Categories.Add(category);

        _selectedState
            .Setup(x => x.SelectedBehavior)
            .Returns(behavior);

        _undoManager.RecordState();

        category.States.Add(new StateSave { Name = "State1" });

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        _pluginNotifier.Verify(x => x.BehaviorSelected(behavior), Times.Once);
    }


    [Fact]
    public void History_ShouldReportVariableChanges()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;

        component.DefaultState.SetValue("X", 10f);

        _undoManager.RecordState();

        component.DefaultState.SetValue("X", 11f);

        _undoManager.RecordUndo();

        var elementHistory = _undoManager.History;
        elementHistory.Actions.Count.ShouldBe(1);

        var comparisonInformation = UndoSnapshot.CompareAgainst(
            component,
            elementHistory.Actions[0].UndoState!.Element);

        comparisonInformation.ToString().ShouldBe("Variables in Default: X=10");
    }

    [Fact]
    public void History_ShouldReportExposedVariables()
    {
        {
            ComponentSave component = _selectedState.Object.SelectedComponent!;

            component.DefaultState.SetValue("X", 10f);

            _undoManager.RecordState();

            var xVariable = component.DefaultState.GetVariableSave("X")!;
            xVariable.ExposedAsName = "ExposedX";

            _undoManager.RecordUndo();

            var elementHistory = _undoManager.History;
            elementHistory.Actions.Count.ShouldBe(1);

            var comparisonInformation = UndoSnapshot.CompareAgainst(
                component,
                elementHistory.Actions[0].UndoState!.Element);

            comparisonInformation.ToString().ShouldBe("Un-exposed variables: X");
        }
    }

    [Fact]
    public void PerformUndo_ExposedVariableRename_ShouldDelegatePropagationToRenameLogic()
    {
        ComponentSave componentA = _selectedState.Object.SelectedComponent!;

        var exposedVar = new VariableSave
        {
            Name = "instanceX.Color",
            ExposedAsName = "ButtonColor"
        };
        componentA.DefaultState.Variables.Add(exposedVar);

        _undoManager.RecordState();

        exposedVar.ExposedAsName = "ButtonBgColor";

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        _renameLogic.Verify(x => x.ApplyVariableRenameChanges(
            It.IsAny<VariableChangeResponse>(),
            "ButtonBgColor",
            "ButtonColor",
            It.IsAny<HashSet<ElementSave>>()),
            Times.Once);
    }

    [Fact]
    public void PerformUndo_CustomVariableRename_ShouldDelegatePropagationToRenameLogic()
    {
        ComponentSave componentA = _selectedState.Object.SelectedComponent!;

        var customVar = new VariableSave
        {
            Name = "OldName",
            Type = "float",
            IsCustomVariable = true,
            Value = 5f
        };
        componentA.DefaultState.Variables.Add(customVar);

        _undoManager.RecordState();

        customVar.Name = "NewName";

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        _renameLogic.Verify(x => x.ApplyVariableRenameChanges(
            It.IsAny<VariableChangeResponse>(),
            "NewName",
            "OldName",
            It.IsAny<HashSet<ElementSave>>()),
            Times.Once);
    }

    [Fact]
    public void PerformUndo_OnElementRename_ShouldDelegateToRenameLogicHandleRename()
    {
        // Pins the third RenameLogic call routed through the narrow IUndoRenameLogic port
        // (alongside GetChangesForRenamedVariable / ApplyVariableRenameChanges, covered by the two
        // rename-delegation tests above): undoing an element whose Name changed must re-apply the
        // rename via HandleRename so references stay consistent. This is the call that now travels
        // through IUndoRenameLogic rather than the full IRenameLogic (ADR-0005 Phase 3, mirroring #3355).
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        component.Name = "OriginalName";

        _undoManager.RecordState();

        component.Name = "RenamedName";

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        _renameLogic.Verify(x => x.HandleRename(
            It.IsAny<IInstanceContainer>(),
            It.IsAny<InstanceSave>(),
            "RenamedName",
            NameChangeAction.Rename,
            false),
            Times.Once);
    }

    [Fact]
    public void RequestLock_ForAnElementOtherThanTheSelectedOne_RecordsAStepThatSelectsItOnUndo()
    {
        // A tree drag/drop that reorders inside B while A stays selected (#4692): the change is a
        // step of B, which undo selects before restoring it.
        ComponentSave other = CreateComponentWithTwoInstances("Other", out InstanceSave first, out InstanceSave second);
        _undoManager.RecordState();

        using (_undoManager.RequestLock(other))
        {
            other.Instances.RemoveAt(1);
            other.Instances.Insert(0, second);
        }

        _undoManager.CanUndo().ShouldBeTrue();
        _undoManager.PerformUndo();
        _selectedState.VerifySet(x => x.SelectedElement = other, Times.Once);
        // Undo restores cloned instances, so compare by name rather than reference.
        other.Instances.Select(instance => instance.Name).ShouldBe(new[] { first.Name, second.Name });
    }

    [Fact]
    public void RequestLock_ForAnotherElement_ThatBecomesSelectedUnderTheLock_RecordsOnlyItsOwnChange()
    {
        // A drop selects the element it lands in while the lock is still held: the previously
        // selected element's baseline must not be diffed against the new selection.
        ComponentSave previous = _selectedState.Object.SelectedComponent!;
        previous.Name = "Previous";
        ComponentSave other = CreateComponentWithTwoInstances("Other", out InstanceSave first, out InstanceSave second);
        _undoManager.RecordState();

        using (_undoManager.RequestLock(other))
        {
            other.Instances.RemoveAt(1);
            other.Instances.Insert(0, second);
            Select(other);
        }

        _undoManager.History.Actions.Count.ShouldBe(1);
        _undoManager.PerformUndo();
        other.Name.ShouldBe("Other");
        other.Instances.Select(instance => instance.Name).ShouldBe(new[] { first.Name, second.Name });
        _undoManager.CanUndo().ShouldBeFalse();
    }

    [Fact]
    public void RequestLock_ForTheSelectedElement_RecordsOnceLikeAPlainLock()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        _undoManager.RecordState();

        using (_undoManager.RequestLock(component))
        {
            component.DefaultState.SetValue("X", 5f);
        }

        _undoManager.History.Actions.Count.ShouldBe(1);
    }

    private static ComponentSave CreateComponentWithTwoInstances(string name, out InstanceSave first, out InstanceSave second)
    {
        ComponentSave component = new ComponentSave { Name = name };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        first = new InstanceSave { Name = "First", BaseType = "Sprite", ParentContainer = component };
        second = new InstanceSave { Name = "Second", BaseType = "Sprite", ParentContainer = component };
        component.Instances.Add(first);
        component.Instances.Add(second);
        return component;
    }

    private void Select(ComponentSave component)
    {
        _selectedState.Setup(x => x.SelectedElement).Returns(component);
        _selectedState.Setup(x => x.SelectedComponent).Returns(component);
        _selectedState.Setup(x => x.SelectedStateSave).Returns(component.DefaultState);
    }

    [Fact]
    public void RecordUndo_ShouldNotCrash_WithDifferentSelectedElement()
    {
        var component1 = new ComponentSave();
        component1.Name = "component1";
        component1.States.Add(new Gum.DataTypes.Variables.StateSave
        {
            Name = "Default",
            ParentContainer = component1
        });

        var component2 = new ComponentSave();
        component2.Name = "component2";
        component2.States.Add(new Gum.DataTypes.Variables.StateSave
        {
            Name = "Default",
            ParentContainer = component2
        });

        _selectedState
            .Setup(x => x.SelectedElement)
            .Returns(component1);

        _selectedState
            .Setup(x => x.SelectedStateSave)
            .Returns(component1.DefaultState);

        _undoManager.RecordState();

        _selectedState
            .Setup(x => x.SelectedElement)
            .Returns(component2);

        _selectedState
            .Setup(x => x.SelectedStateSave)
            .Returns(component2.DefaultState);

        _undoManager.RecordUndo();
    }

    [Fact]
    public void PerformRedo_ShouldRestoreState_AfterUndoingStateAddToBehavior()
    {
        var behavior = new BehaviorSave { Name = "MyBehavior" };
        var category = new StateSaveCategory { Name = "MyCategory" };
        behavior.Categories.Add(category);

        _selectedState
            .Setup(x => x.SelectedBehavior)
            .Returns(behavior);

        _undoManager.RecordState();

        category.States.Add(new StateSave { Name = "State1" });

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        behavior.Categories[0].States.Count.ShouldBe(0);

        _undoManager.PerformRedo();

        behavior.Categories[0].States.Count.ShouldBe(1);
        behavior.Categories[0].States[0].Name.ShouldBe("State1");
    }

    [Fact]
    public void PerformUndo_ShouldRemoveInstance_WhenInstanceAddedToBehavior()
    {
        var behavior = new BehaviorSave { Name = "MyBehavior" };

        _selectedState
            .Setup(x => x.SelectedBehavior)
            .Returns(behavior);

        _undoManager.RecordState();

        behavior.RequiredInstances.Add(new BehaviorInstanceSave { Name = "MyInstance", BaseType = "Sprite" });

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        behavior.RequiredInstances.Count.ShouldBe(0);
    }

    [Fact]
    public void PerformRedo_OnHideVariable_ShouldRestoreHiddenVariable()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var variableName = "ButtonCategoryState";

        _undoManager.RecordState();

        component.VariablesHiddenFromInstances.Add(variableName);

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        component.VariablesHiddenFromInstances.Count.ShouldBe(0);

        _undoManager.PerformRedo();

        component.VariablesHiddenFromInstances.Count.ShouldBe(1);
        component.VariablesHiddenFromInstances[0].ShouldBe(variableName);
    }

    [Fact]
    public void PerformUndo_OnHideVariable_ShouldRemoveVariableFromHiddenList()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var variableName = "ButtonCategoryState";

        _undoManager.RecordState();

        component.VariablesHiddenFromInstances.Add(variableName);

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        component.VariablesHiddenFromInstances.Count.ShouldBe(0);
    }

    [Fact]
    public void PerformUndo_OnShowVariable_ShouldRestoreVariableToHiddenList()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var variableName = "ButtonCategoryState";
        component.VariablesHiddenFromInstances.Add(variableName);

        _undoManager.RecordState();

        component.VariablesHiddenFromInstances.Remove(variableName);

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        component.VariablesHiddenFromInstances.Count.ShouldBe(1);
        component.VariablesHiddenFromInstances[0].ShouldBe(variableName);
    }

    [Fact]
    public void PerformUndo_ShouldRemoveState_WhenStateAddedToBehavior()
    {
        var behavior = new BehaviorSave { Name = "MyBehavior" };
        var category = new StateSaveCategory { Name = "MyCategory" };
        behavior.Categories.Add(category);

        _selectedState
            .Setup(x => x.SelectedBehavior)
            .Returns(behavior);

        _undoManager.RecordState();

        category.States.Add(new StateSave { Name = "State1" });

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        behavior.Categories[0].States.Count.ShouldBe(0);
    }

    // ---------------------------------------------------------------------------------------------
    // New headless coverage (added when the suite was migrated out of GumToolUnitTests into
    // Gum.Presentation.Tests). These exercise core undo/redo control-flow branches that the ported
    // tests above did not reach — the empty-history early-outs, the RequestLock defer-until-disposed
    // contract, the redo-stack truncation on a divergent edit, ClearAll, and the post-undo autosave
    // port interaction — all against mocked ports with no UI present.
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void CanRedo_ShouldReturnFalse_WhenNoChangesRecorded()
    {
        _undoManager.CanRedo().ShouldBeFalse();
    }

    [Fact]
    public void CanUndo_ShouldReturnFalse_WhenNoChangesRecorded()
    {
        _undoManager.CanUndo().ShouldBeFalse();
    }

    [Fact]
    public void ClearAll_ShouldDiscardUndoHistory()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        component.DefaultState.SetValue("X", 10f);

        _undoManager.RecordState();
        component.DefaultState.SetValue("X", 11f);
        _undoManager.RecordUndo();
        _undoManager.CanUndo().ShouldBeTrue();

        _undoManager.ClearAll();

        _undoManager.CanUndo().ShouldBeFalse();
    }

    [Fact]
    public void HandleProjectLoaded_ReloadingTheSameFile_KeepsHistoryOfUnchangedElements_AndDropsChangedOnes()
    {
        ComponentSave card = _selectedState.Object.SelectedComponent!;
        card.Name = "Card";
        ComponentSave other = new ComponentSave { Name = "Other" };
        other.States.Add(new StateSave { Name = "Default", ParentContainer = other });
        GumProjectSave loaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        loaded.Components.Add(card);
        loaded.Components.Add(other);
        _undoManager.HandleProjectLoaded(loaded);
        card.DefaultState.SetValue("X", 10f);
        _undoManager.RecordState();
        card.DefaultState.SetValue("X", 11f);
        CrossElementVariableChange crossChange;
        using (_undoManager.RequestLock())
        {
            crossChange = CrossElementVariableChange.CaptureBefore(other, other.DefaultState, new VariableSave { Name = "Y", Value = 1f });
            _undoManager.RecordCrossElementVariableChanges(new[] { crossChange });
        }
        ComponentSave changedCard = FileManager.CloneSaveObject(card);
        changedCard.DefaultState.SetValue("X", 99f);

        GumProjectSave reloaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        ComponentSave reloadedCard = FileManager.CloneSaveObject(card);
        ComponentSave reloadedOther = FileManager.CloneSaveObject(other);
        reloaded.Components.Add(reloadedCard);
        reloaded.Components.Add(reloadedOther);
        _undoManager.HandleProjectLoaded(reloaded);
        SelectComponent(reloadedCard);

        crossChange.Container.ShouldBeSameAs(reloadedOther, "a replayed change must reach the reloaded element");
        _undoManager.PerformUndo();
        reloadedCard.DefaultState.GetValueOrDefault<float>("X").ShouldBe(10f);

        GumProjectSave reloadedWithAChange = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        reloadedWithAChange.Components.Add(changedCard);
        _undoManager.HandleProjectLoaded(reloadedWithAChange);
        SelectComponent(changedCard);
        _undoManager.CanRedo().ShouldBeFalse("the file changed under the history, so the history no longer describes it");
    }

    [Fact]
    public void HandleProjectLoaded_WhenAnElementAnEditChangedAlongsideIsReloadedChanged_DropsTheEditorsHistory()
    {
        ComponentSave card = _selectedState.Object.SelectedComponent!;
        card.Name = "Card";
        ComponentSave other = new ComponentSave { Name = "Other" };
        other.States.Add(new StateSave { Name = "Default", ParentContainer = other });
        GumProjectSave loaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        loaded.Components.Add(card);
        loaded.Components.Add(other);
        _undoManager.HandleProjectLoaded(loaded);
        _undoManager.RecordState();
        card.DefaultState.SetValue("X", 11f);
        using (_undoManager.RequestLock())
        {
            _undoManager.RecordCrossElementVariableChanges(new[]
            {
                CrossElementVariableChange.CaptureBefore(other, other.DefaultState, new VariableSave { Name = "Y", Value = 1f }),
            });
        }

        GumProjectSave reloaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        ComponentSave reloadedCard = FileManager.CloneSaveObject(card);
        ComponentSave changedOther = FileManager.CloneSaveObject(other);
        changedOther.DefaultState.SetValue("Z", 5f);
        reloaded.Components.Add(reloadedCard);
        reloaded.Components.Add(changedOther);
        _undoManager.HandleProjectLoaded(reloaded);
        SelectComponent(reloadedCard);

        _undoManager.CanUndo().ShouldBeFalse("undoing the edit could no longer reverse its change to Other");
    }

    [Fact]
    public void HandleProjectLoaded_ReloadingTheSameFile_KeepsHistoryOfUnchangedBehaviors_AndDropsChangedOnes()
    {
        BehaviorSave kept = new BehaviorSave { Name = "Kept" };
        BehaviorSave changed = new BehaviorSave { Name = "Changed" };
        GumProjectSave loaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        loaded.Behaviors.Add(kept);
        loaded.Behaviors.Add(changed);
        _undoManager.HandleProjectLoaded(loaded);
        foreach (BehaviorSave behavior in new[] { kept, changed })
        {
            _selectedState.Setup(x => x.SelectedBehavior).Returns(behavior);
            _undoManager.RecordState();
            behavior.Categories.Add(new StateSaveCategory { Name = "Added" });
            _undoManager.RecordUndo();
        }

        GumProjectSave reloaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        BehaviorSave reloadedKept = FileManager.CloneSaveObject(kept);
        BehaviorSave reloadedChanged = FileManager.CloneSaveObject(changed);
        reloadedChanged.Categories.Add(new StateSaveCategory { Name = "FromTheImport" });
        reloaded.Behaviors.Add(reloadedKept);
        reloaded.Behaviors.Add(reloadedChanged);
        _undoManager.HandleProjectLoaded(reloaded);

        _selectedState.Setup(x => x.SelectedBehavior).Returns(reloadedKept);
        _undoManager.PerformUndo();
        reloadedKept.Categories.ShouldBeEmpty();
        _selectedState.Setup(x => x.SelectedBehavior).Returns(reloadedChanged);
        _undoManager.CanUndo().ShouldBeFalse();
    }

    [Fact]
    public void HandleProjectLoaded_AfterABehaviorWasReloadedFromDisk_CarriesOnlyTheLiveBehaviorsHistory()
    {
        // Reloading one behavior replaces its object in the project and leaves the replaced
        // object's history behind; both then match the reloaded project's behavior by name.
        BehaviorSave replaced = new BehaviorSave { Name = "Clickable" };
        GumProjectSave loaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        loaded.Behaviors.Add(replaced);
        _undoManager.HandleProjectLoaded(loaded);
        // The reload reads the file as it was before the edit below.
        BehaviorSave live = FileManager.CloneSaveObject(replaced);
        _selectedState.Setup(x => x.SelectedBehavior).Returns(replaced);
        _undoManager.RecordState();
        replaced.Categories.Add(new StateSaveCategory { Name = "Live" });
        _undoManager.RecordUndo();
        loaded.Behaviors.Remove(replaced);
        loaded.Behaviors.Add(live);
        _selectedState.Setup(x => x.SelectedBehavior).Returns(live);
        _undoManager.RecordState();
        live.Categories.Add(new StateSaveCategory { Name = "Live" });
        _undoManager.RecordUndo();

        GumProjectSave reloaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        BehaviorSave reloadedBehavior = FileManager.CloneSaveObject(live);
        reloaded.Behaviors.Add(reloadedBehavior);
        _undoManager.HandleProjectLoaded(reloaded);

        _selectedState.Setup(x => x.SelectedBehavior).Returns(reloadedBehavior);
        _undoManager.PerformUndo();
        reloadedBehavior.Categories.ShouldBeEmpty();
    }

    [Fact]
    public void HandleProjectLoaded_AfterAnElementWasReloadedFromDisk_CarriesOnlyTheLiveElementsHistory()
    {
        ComponentSave replaced = _selectedState.Object.SelectedComponent!;
        replaced.Name = "Card";
        GumProjectSave loaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        loaded.Components.Add(replaced);
        _undoManager.HandleProjectLoaded(loaded);
        // The reload reads the file as it was before the edit below.
        ComponentSave live = FileManager.CloneSaveObject(replaced);
        live.States.ForEach(state => state.ParentContainer = live);
        _undoManager.RecordState();
        replaced.DefaultState!.SetValue("X", 5f);
        _undoManager.RecordUndo();
        loaded.Components.Remove(replaced);
        loaded.Components.Add(live);
        SelectComponent(live);
        _undoManager.RecordState();
        live.DefaultState!.SetValue("X", 5f);
        _undoManager.RecordUndo();

        GumProjectSave reloaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        ComponentSave reloadedCard = FileManager.CloneSaveObject(live);
        reloadedCard.States.ForEach(state => state.ParentContainer = reloadedCard);
        reloaded.Components.Add(reloadedCard);
        _undoManager.HandleProjectLoaded(reloaded);

        SelectComponent(reloadedCard);
        _undoManager.PerformUndo();
        reloadedCard.DefaultState!.GetValue("X").ShouldBeNull();
    }

    [Fact]
    public void HandleProjectLoaded_AnElementWhoseFileIsUnchanged_KeepsItsHistoryOnlyWhileItsAnimationsAreToo()
    {
        ComponentSave card = _selectedState.Object.SelectedComponent!;
        card.Name = "Card";
        GumProjectSave loaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        loaded.Components.Add(card);
        _undoManager.HandleProjectLoaded(loaded);
        _animationUndoProvider.Store[card] = AnimationsWithKeyframes("Old");
        _undoManager.RecordState();
        _animationUndoProvider.Store[card] = AnimationsWithKeyframes("Edited");
        _undoManager.RecordUndo();

        // Same animations, with the edit undone: the history still describes the element.
        _undoManager.PerformUndo();
        GumProjectSave reloaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        ComponentSave reloadedCard = FileManager.CloneSaveObject(card);
        reloaded.Components.Add(reloadedCard);
        _animationUndoProvider.Store[reloadedCard] = AnimationsWithKeyframes("Old");
        _undoManager.HandleProjectLoaded(reloaded);
        SelectComponent(reloadedCard);
        _undoManager.PerformRedo();
        _animationUndoProvider.Store[reloadedCard].Animations.Single().Name.ShouldBe("Edited");

        // Animations the reload replaced: undoing would write the pre-reload ones over them.
        GumProjectSave reimported = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        ComponentSave reimportedCard = FileManager.CloneSaveObject(reloadedCard);
        reimported.Components.Add(reimportedCard);
        _animationUndoProvider.Store[reimportedCard] = AnimationsWithKeyframes("Pulse");
        _undoManager.HandleProjectLoaded(reimported);
        SelectComponent(reimportedCard);
        _undoManager.CanUndo().ShouldBeFalse();
    }

    [Fact]
    public void HandleProjectLoaded_AnElementWhoseAnimationEditIsUndone_DropsItsHistoryWhenTheReloadChangedItsAnimations()
    {
        ComponentSave card = _selectedState.Object.SelectedComponent!;
        card.Name = "Card";
        GumProjectSave loaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        loaded.Components.Add(card);
        _undoManager.HandleProjectLoaded(loaded);
        _animationUndoProvider.Store[card] = AnimationsWithKeyframes("Old");
        _undoManager.RecordState();
        _animationUndoProvider.Store[card] = AnimationsWithKeyframes("Edited");
        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        GumProjectSave reloaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        ComponentSave reloadedCard = FileManager.CloneSaveObject(card);
        reloaded.Components.Add(reloadedCard);
        _animationUndoProvider.Store[reloadedCard] = AnimationsWithKeyframes("Pulse");
        _undoManager.HandleProjectLoaded(reloaded);
        SelectComponent(reloadedCard);

        _undoManager.CanRedo().ShouldBeFalse("redoing would write the pre-reload animations over the reloaded ones");
    }

    [Fact]
    public void HandleProjectLoaded_ADifferentFile_DiscardsAllHistory()
    {
        ComponentSave card = _selectedState.Object.SelectedComponent!;
        card.Name = "Card";
        GumProjectSave loaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        loaded.Components.Add(card);
        _undoManager.HandleProjectLoaded(loaded);
        card.DefaultState.SetValue("X", 10f);
        _undoManager.RecordState();
        card.DefaultState.SetValue("X", 11f);
        _undoManager.RecordUndo();

        GumProjectSave other = new GumProjectSave { FullFileName = "/game/OtherProject.gumx" };
        ComponentSave sameCard = FileManager.CloneSaveObject(card);
        other.Components.Add(sameCard);
        _undoManager.HandleProjectLoaded(other);
        SelectComponent(sameCard);

        _undoManager.CanUndo().ShouldBeFalse();
    }

    private void SelectComponent(ComponentSave component)
    {
        _selectedState.Setup(x => x.SelectedElement).Returns(component);
        _selectedState.Setup(x => x.SelectedComponent).Returns(component);
        _selectedState.Setup(x => x.SelectedStateSave).Returns(component.DefaultState);
    }

    [Fact]
    public void PerformRedo_AfterDivergentChange_ShouldNotBeAvailable()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        component.DefaultState.SetValue("X", 10f);

        _undoManager.RecordState();
        component.DefaultState.SetValue("X", 11f);
        _undoManager.RecordUndo();

        // Undo back to 10; a redo to 11 is now available.
        _undoManager.PerformUndo();
        _undoManager.CanRedo().ShouldBeTrue();

        // A new, divergent edit discards the redo branch (the truncation path in RecordUndo).
        component.DefaultState.SetValue("X", 20f);
        _undoManager.RecordUndo();

        _undoManager.CanRedo().ShouldBeFalse();
    }

    [Fact]
    public void PerformUndo_ShouldTriggerProjectAutoSave()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        component.DefaultState.SetValue("X", 10f);

        _undoManager.RecordState();
        component.DefaultState.SetValue("X", 11f);
        _undoManager.RecordUndo();

        _undoManager.PerformUndo();

        // TryAutoSaveProject has an optional parameter; supply it explicitly so the Moq
        // expression tree compiles (CS0854). UndoManager calls it with the default.
        _fileCommands.Verify(x => x.TryAutoSaveProject(It.IsAny<bool>()), Times.Once);
    }

    [Fact]
    public void PerformUndo_WhenNothingRecorded_ShouldLeaveValueUnchanged()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        component.DefaultState.SetValue("X", 7f);

        _undoManager.PerformUndo();

        component.DefaultState.GetValueOrDefault<float>("X").ShouldBe(7f);
    }

    [Fact]
    public void RequestLock_ShouldDeferRecording_UntilDisposed()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        component.DefaultState.SetValue("X", 10f);
        _undoManager.RecordState();

        UndoLock undoLock = _undoManager.RequestLock();
        component.DefaultState.SetValue("X", 11f);

        // While the lock is held, RecordUndo is suppressed, so nothing is recorded yet.
        _undoManager.CanUndo().ShouldBeFalse();

        undoLock.Dispose();

        // Disposing the last lock fires RecordUndo once, capturing the change as a single undo.
        _undoManager.CanUndo().ShouldBeTrue();
        _undoManager.History.Actions.Count.ShouldBe(1);
    }

    // ---------------------------------------------------------------------------------------------
    // Backfill for the strategy-extraction refactor (#3403). These pin the element/behavior tricky
    // paths the existing suite left uncovered before UndoManager is split into per-domain strategies:
    // the element REDO paths (variable value, instance add, category add), selection restore after
    // undo, and the behavior required-variables track. They are green against the current
    // (pre-refactor) UndoManager and must stay green after the split.
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void GetBehaviorActionDescription_ShouldDescribeAddedState()
    {
        // Pins the History-tab wording that moved from UndosViewModel into BehaviorUndoStrategy (#3403):
        // diffing a before (UndoState) without the state against an after (RedoState) with it yields
        // the "Add states" line. Keeps the description output byte-identical across the move.
        var before = new BehaviorSave { Name = "MyBehavior" };
        before.Categories.Add(new StateSaveCategory { Name = "MyCategory" });

        var after = new BehaviorSave { Name = "MyBehavior" };
        var afterCategory = new StateSaveCategory { Name = "MyCategory" };
        afterCategory.States.Add(new StateSave { Name = "State1" });
        after.Categories.Add(afterCategory);

        var action = new HistoryAction
        {
            BehaviorUndoState = before,
            BehaviorRedoState = after
        };

        BehaviorUndoStrategy.GetBehaviorActionDescription(action).ShouldBe("Add states: State1");
    }

    [Fact]
    public void PerformRedo_ShouldReAddCategory_AfterUndoingCategoryAdd()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var categoryName = "MyCategory";

        _undoManager.RecordState();

        component.Categories.Add(new StateSaveCategory { Name = categoryName });

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        component.Categories.Count.ShouldBe(0);

        _undoManager.PerformRedo();

        component.Categories.Count.ShouldBe(1);
        component.Categories[0].Name.ShouldBe(categoryName);
    }

    [Fact]
    public void PerformRedo_ShouldReAddInstance_AfterUndoingInstanceAdd()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;

        _undoManager.RecordState();

        component.Instances.Add(new InstanceSave
        {
            Name = "Instance1",
            BaseType = "Sprite",
            ParentContainer = component
        });

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        component.Instances.Count.ShouldBe(0);

        _undoManager.PerformRedo();

        component.Instances.Count.ShouldBe(1);
        component.Instances[0].Name.ShouldBe("Instance1");
    }

    [Fact]
    public void PerformRedo_ShouldRestoreNewValue_AfterUndoingVariableChange()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;

        component.DefaultState.SetValue("X", 10f);
        _undoManager.RecordState();
        component.DefaultState.SetValue("X", 11f);
        _undoManager.RecordUndo();

        _undoManager.PerformUndo();
        component.DefaultState.GetValueOrDefault<float>("X").ShouldBe(10f);

        _undoManager.PerformRedo();
        component.DefaultState.GetValueOrDefault<float>("X").ShouldBe(11f);
    }

    [Fact]
    public void PerformRedo_ShouldRestoreRequiredVariable_AfterUndoingBehaviorRequiredVariableAdd()
    {
        var behavior = new BehaviorSave { Name = "MyBehavior" };
        var requiredVariableName = "MyRequiredVariable";

        _selectedState
            .Setup(x => x.SelectedBehavior)
            .Returns(behavior);

        _undoManager.RecordState();

        behavior.RequiredVariables.Variables.Add(new VariableSave { Name = requiredVariableName, Type = "float" });

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        behavior.RequiredVariables.Variables.Count.ShouldBe(0);

        _undoManager.PerformRedo();

        behavior.RequiredVariables.Variables.Count.ShouldBe(1);
        behavior.RequiredVariables.Variables[0].Name.ShouldBe(requiredVariableName);
    }

    [Fact]
    public void PerformUndo_ShouldRestoreSelectedState()
    {
        // Pins selection restore: after an undo, UndoManager re-selects the state matching the
        // snapshot's StateName (here the "Default" state set up in the test fixture).
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        component.DefaultState.SetValue("X", 10f);

        _undoManager.RecordState();
        component.DefaultState.SetValue("X", 11f);
        _undoManager.RecordUndo();

        _undoManager.PerformUndo();

        _selectedState.VerifySet(
            x => x.SelectedStateSave = It.Is<StateSave>(state => state.Name == "Default"),
            Times.AtLeastOnce);
    }

    // ---------------------------------------------------------------------------------------------
    // Animation undo (#3406). Animations are folded into the element's UndoSnapshot via the injected
    // IAnimationUndoProvider (here the in-memory FakeAnimationUndoProvider), so an animation edit and
    // the element edit it was made next to undo/redo as one atomic action. The headline guard is the
    // combined state-rename + keyframe-reference change: both must revert from a single undo, or the
    // keyframe desyncs from the state it names.
    // ---------------------------------------------------------------------------------------------

    private static ElementAnimationsSave AnimationsWithKeyframes(string animationName, params string[] keyframeStateNames)
    {
        var save = new ElementAnimationsSave();
        var animation = new AnimationSave { Name = animationName };
        float time = 0;
        foreach (var stateName in keyframeStateNames)
        {
            animation.States.Add(new AnimatedStateSave { StateName = stateName, Time = time++ });
        }
        save.Animations.Add(animation);
        return save;
    }

    [Fact]
    public void PerformRedo_OnAnimationKeyframeDelete_ShouldReapplyTheDeletion()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Anim", "Default", "Highlighted");

        _undoManager.RecordState();

        // Simulate deleting the second keyframe in the live Animations tab.
        _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Anim", "Default");

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();
        _animationUndoProvider.Store[component].Animations[0].States.Count.ShouldBe(2);

        _undoManager.PerformRedo();

        _animationUndoProvider.Store[component].Animations[0].States.Count.ShouldBe(1);
        _animationUndoProvider.Store[component].Animations[0].States[0].StateName.ShouldBe("Default");
    }

    [Fact]
    public void PerformUndo_OnAnimationKeyframeDelete_ShouldRestoreTheKeyframe()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Anim", "Default", "Highlighted");

        _undoManager.RecordState();

        // Simulate deleting the second keyframe in the live Animations tab.
        _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Anim", "Default");

        _undoManager.RecordUndo();
        _undoManager.PerformUndo();

        _animationUndoProvider.Store[component].Animations[0].States.Count.ShouldBe(2);
        _animationUndoProvider.Store[component].Animations[0].States[1].StateName.ShouldBe("Highlighted");
    }

    [Fact]
    public void PerformUndo_OnCombinedStateRenameAndKeyframeEdit_ShouldUndoBothAtomically()
    {
        // The desync guard. A keyframe references an element state by name ("Category/State"), so a
        // state rename is one logical edit that changes BOTH the element data and the keyframe. It
        // must record as a single snapshot and undo both halves together; otherwise Ctrl+Z reverts
        // the rename while the keyframe still points at the new name (a dangling reference).
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var category = new StateSaveCategory { Name = "Category" };
        category.States.Add(new StateSave { Name = "Old", ParentContainer = component });
        component.Categories.Add(category);

        _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Anim", "Category/Old");

        _undoManager.RecordState();

        // One logical edit: rename the state on the element and rewrite the keyframe that names it.
        component.Categories[0].States[0].Name = "New";
        _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Anim", "Category/New");

        _undoManager.RecordUndo();

        // A single atomic action captures the coupled change.
        _undoManager.History.Actions.Count.ShouldBe(1);

        _undoManager.PerformUndo();

        // Both halves revert from the one undo, keeping the keyframe and the state name in sync.
        component.Categories[0].States[0].Name.ShouldBe("Old");
        _animationUndoProvider.Store[component].Animations[0].States[0].StateName.ShouldBe("Category/Old");
    }

    [Fact]
    public void PerformUndoAndRedo_OnAnAnimationRename_RenamesTheReferencesBackAndForward()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Blink", "Default");
        _undoManager.RecordState();
        using (_undoManager.RequestLock())
        {
            _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Wink", "Default");
            _undoManager.RecordAnimationRename("Blink", "Wink");
        }

        _undoManager.PerformUndo();
        _animationUndoProvider.ReferenceRenames.ShouldBe(new[] { ("Wink", "Blink") });

        _undoManager.PerformRedo();
        _animationUndoProvider.ReferenceRenames.ShouldBe(new[] { ("Wink", "Blink"), ("Blink", "Wink") });
    }

    [Fact]
    public void PerformUndo_OnSeveralAnimationRenamesInOneAction_RenamesBackInReverseOrder()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Blink", "Default");
        _undoManager.RecordState();
        using (_undoManager.RequestLock())
        {
            _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Flash", "Default");
            _undoManager.RecordAnimationRename("Blink", "Wink");
            _undoManager.RecordAnimationRename("Wink", "Flash");
        }

        _undoManager.PerformUndo();

        _animationUndoProvider.ReferenceRenames.ShouldBe(new[] { ("Flash", "Wink"), ("Wink", "Blink") });
    }

    [Fact]
    public void PerformUndo_WhenTheAnimationsCannotBeWritten_RestoresTheElement_AndLeavesTheElementsPlayingThemAlone()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        component.DefaultState.SetValue("X", 1f);
        _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Blink", "Default");
        _undoManager.RecordState();
        using (_undoManager.RequestLock())
        {
            component.DefaultState.SetValue("X", 11f);
            _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Wink", "Default");
            _undoManager.RecordAnimationRename("Blink", "Wink");
        }

        _animationUndoProvider.CanWrite = false;
        _undoManager.PerformUndo();
        component.DefaultState.GetValue("X").ShouldBe(1f);
        _animationUndoProvider.Store[component].Animations[0].Name.ShouldBe("Wink");
        _animationUndoProvider.ReferenceRenames.ShouldBeEmpty();

        _animationUndoProvider.CanWrite = true;
        _undoManager.PerformRedo();
        component.DefaultState.GetValue("X").ShouldBe(11f);
        _undoManager.PerformUndo();
        component.DefaultState.GetValue("X").ShouldBe(1f);
        _animationUndoProvider.Store[component].Animations[0].Name.ShouldBe("Blink");
        _animationUndoProvider.ReferenceRenames.Last().ShouldBe(("Wink", "Blink"));
    }

    [Fact]
    public void PerformUndo_WhenAnotherAnimationUsesTheOldName_ChangesNothingAndKeepsTheActionForLater()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Blink", "Default");
        _undoManager.RecordState();
        using (_undoManager.RequestLock())
        {
            _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Wink", "Default");
            _undoManager.RecordAnimationRename("Blink", "Wink");
        }
        _animationUndoProvider.TakenNames.Add("Blink");

        _undoManager.PerformUndo();

        _animationUndoProvider.Store[component].Animations[0].Name.ShouldBe("Wink");
        _animationUndoProvider.ReferenceRenames.ShouldBeEmpty();
        _undoManager.CanUndo().ShouldBeTrue();

        _animationUndoProvider.TakenNames.Clear();
        _undoManager.PerformUndo();
        _animationUndoProvider.Store[component].Animations[0].Name.ShouldBe("Blink");
    }

    [Fact]
    public void PerformRedo_WhenAnotherAnimationUsesTheNewName_ChangesNothing()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Blink", "Default");
        _undoManager.RecordState();
        using (_undoManager.RequestLock())
        {
            _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Wink", "Default");
            _undoManager.RecordAnimationRename("Blink", "Wink");
        }
        _undoManager.PerformUndo();
        _animationUndoProvider.ReferenceRenames.Clear();
        _animationUndoProvider.TakenNames.Add("Wink");

        _undoManager.PerformRedo();

        _animationUndoProvider.Store[component].Animations[0].Name.ShouldBe("Blink");
        _animationUndoProvider.ReferenceRenames.ShouldBeEmpty();
        _undoManager.CanRedo().ShouldBeTrue();
    }

    [Fact]
    public void RecordAnimationRename_WithoutALock_IsIgnored()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Blink", "Default");
        _undoManager.RecordState();
        _undoManager.RecordAnimationRename("Blink", "Wink");
        using (_undoManager.RequestLock())
        {
            component.DefaultState.SetValue("X", 11f);
        }

        _undoManager.PerformUndo();

        _animationUndoProvider.ReferenceRenames.ShouldBeEmpty();
    }

    [Fact]
    public void RecordAnimationRename_WhenNoActionIsRecorded_DoesNotLeakIntoTheNextAction()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Blink", "Default");
        _undoManager.RecordState();
        using (_undoManager.RequestLock())
        {
            _undoManager.RecordAnimationRename("Blink", "Wink");
        }
        using (_undoManager.RequestLock())
        {
            component.DefaultState.SetValue("X", 11f);
        }

        _undoManager.PerformUndo();

        _animationUndoProvider.ReferenceRenames.ShouldBeEmpty();
    }

    [Fact]
    public void RecordUndo_OnElementOnlyChange_ShouldLeaveSnapshotAnimationsNull()
    {
        // An element edit with no animation change must leave the snapshot's Animations null (the
        // null-when-unchanged convention), so applying the undo touches no .ganx.
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        _animationUndoProvider.Store[component] = AnimationsWithKeyframes("Anim", "Default");

        component.DefaultState.SetValue("X", 10f);
        _undoManager.RecordState();
        component.DefaultState.SetValue("X", 11f);
        _undoManager.RecordUndo();

        var action = _undoManager.History.Actions.Single();
        action.UndoState.Animations.ShouldBeNull();
        action.RedoState!.Animations.ShouldBeNull();
    }

    [Fact]
    public void RecordUndo_WithNoAnimationsAndNoEdit_ShouldRecordNothing()
    {
        // An element with no animations (provider returns null) and no edit must produce no undo: a
        // null-vs-null animation diff has to compare equal, or every selection would record spuriously.
        _undoManager.RecordState();
        _undoManager.RecordUndo();

        _undoManager.CanUndo().ShouldBeFalse();
    }

    // ---------------------------------------------------------------------------------------------
    // Cross-element undo transactions (ADR 0016 / #4658). Deleting a variable that's assigned on
    // instances elsewhere removes those assignments too; the removals are attached to the deleting
    // element's own undo action via RecordCrossElementVariableChanges (called under the edit's lock)
    // so undo/redo replay them on the other elements without those elements needing their own undo
    // entries.
    // ---------------------------------------------------------------------------------------------

    private (ScreenSave Screen, InstanceSave Instance, VariableSave Variable) SetUpOtherElementWithAssignedVariable()
    {
        var otherScreen = new ScreenSave { Name = "Screen1" };
        otherScreen.States.Add(new StateSave { Name = "Default", ParentContainer = otherScreen });

        var instance = new InstanceSave
        {
            Name = "Variable1Instance",
            BaseType = "Component1",
            ParentContainer = otherScreen
        };
        otherScreen.Instances.Add(instance);

        var instanceVariable = new VariableSave { Name = "Variable1Instance.Variable1", Type = "float", Value = 7f };
        otherScreen.DefaultState.Variables.Add(instanceVariable);

        _project.Screens.Add(otherScreen);

        return (otherScreen, instance, instanceVariable);
    }

    // Stands in for an edit command: the owner's mutation was made after RecordState, and the
    // cross-element changes are recorded under the lock whose release records the owner's action.
    private void RecordUndoWithCrossElementChanges(params CrossElementVariableChange[] changes)
    {
        using (_undoManager.RequestLock())
        {
            _undoManager.RecordCrossElementVariableChanges(changes);
        }
    }

    [Fact]
    public void RecordCrossElementVariableChanges_WithEmptyList_ShouldLeaveActionWithoutChanges()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        component.DefaultState.SetValue("X", 10f);
        _undoManager.RecordState();
        component.DefaultState.SetValue("X", 11f);

        RecordUndoWithCrossElementChanges();

        _undoManager.History.Actions.Single().CrossElementVariableChanges.ShouldBeNull();
    }

    [Fact]
    public void RecordCrossElementVariableChanges_OutsideALock_ShouldBeIgnored()
    {
        // No lock means no action will be recorded for these changes, so they must not linger and
        // land on whatever action the next lock records.
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var (otherScreen, instance, instanceVariable) = SetUpOtherElementWithAssignedVariable();
        _undoManager.RecordState();

        _undoManager.RecordCrossElementVariableChanges(new[]
        {
            new CrossElementVariableChange { Container = otherScreen, Instance = instance, State = otherScreen.DefaultState, Before = instanceVariable }
        });
        using (_undoManager.RequestLock())
        {
            component.DefaultState.SetValue("X", 11f);
        }

        _undoManager.History.Actions.Single().CrossElementVariableChanges.ShouldBeNull();
    }

    [Fact]
    public void RecordCrossElementVariableChanges_WhenNoElementChangedAndNoneOfThemDidAnything_ShouldBeDiscarded()
    {
        // A cancelled or no-op action leaves no empty step, and its queued changes must not carry over
        // to the next action.
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var (otherScreen, instance, instanceVariable) = SetUpOtherElementWithAssignedVariable();
        _undoManager.RecordState();

        RecordUndoWithCrossElementChanges(new CrossElementVariableChange
        {
            Container = otherScreen, Instance = instance, State = otherScreen.DefaultState,
            Before = instanceVariable.Clone(), After = instanceVariable.Clone(),
        });
        _undoManager.CanUndo().ShouldBeFalse();
        using (_undoManager.RequestLock())
        {
            component.DefaultState.SetValue("X", 11f);
        }

        _undoManager.History.Actions.Single().CrossElementVariableChanges.ShouldBeNull();
    }

    [Fact]
    public void RecordCrossElementVariableChanges_WhenNoElementChanged_ShouldMakeAProjectOnlyStep()
    {
        var (otherScreen, instance, instanceVariable) = SetUpOtherElementWithAssignedVariable();
        _undoManager.RecordState();

        using (_undoManager.RequestLock())
        {
            otherScreen.DefaultState.Variables.Remove(instanceVariable);
            _undoManager.RecordCrossElementVariableChanges(new[]
            {
                new CrossElementVariableChange { Container = otherScreen, Instance = instance, State = otherScreen.DefaultState, Before = instanceVariable }
            });
        }

        HistoryAction step = _undoManager.History.Actions.Single();
        step.Element.ShouldBeNull();
        step.Description.ShouldBe("Modify variables in: Screen1");
        _undoManager.PerformUndo();
        otherScreen.DefaultState.GetValue(instanceVariable.Name).ShouldBe(7f);
        _selectedState.VerifySet(x => x.SelectedElement = It.IsAny<ElementSave?>(), Times.Never);
    }

    [Fact]
    public void RecordCrossElementVariableChanges_UnderNestedLocks_ShouldAttachWhenTheOutermostIsReleased()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var (otherScreen, instance, instanceVariable) = SetUpOtherElementWithAssignedVariable();
        _undoManager.RecordState();

        using (_undoManager.RequestLock())
        {
            using (_undoManager.RequestLock())
            {
                component.DefaultState.SetValue("X", 11f);
                otherScreen.DefaultState.Variables.Remove(instanceVariable);
                _undoManager.RecordCrossElementVariableChanges(new[]
                {
                    new CrossElementVariableChange { Container = otherScreen, Instance = instance, State = otherScreen.DefaultState, Before = instanceVariable }
                });
            }
            _undoManager.History.Actions.ShouldBeEmpty();
        }

        _undoManager.History.Actions.Single().CrossElementVariableChanges!.Count.ShouldBe(1);
        _undoManager.PerformUndo();
        otherScreen.DefaultState.GetValue(instanceVariable.Name).ShouldBe(7f);
    }

    [Fact]
    public void PerformUndo_WithAttachedCrossElementVariableRemoval_ShouldRestoreVariableOnOtherElement()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var ownerVariable = new VariableSave { Name = "Variable1", Type = "float", IsCustomVariable = true, Value = 5f };
        component.DefaultState.Variables.Add(ownerVariable);

        var (otherScreen, instance, instanceVariable) = SetUpOtherElementWithAssignedVariable();

        _undoManager.RecordState();

        component.DefaultState.Variables.Remove(ownerVariable);
        otherScreen.DefaultState.Variables.Remove(instanceVariable);

        RecordUndoWithCrossElementChanges(new[]
        {
            new CrossElementVariableChange { Container = otherScreen, Instance = instance, State = otherScreen.DefaultState, Before = instanceVariable }
        });

        _undoManager.PerformUndo();

        otherScreen.DefaultState.Variables.ShouldContain(v => v.Name == instanceVariable.Name);
    }

    [Fact]
    public void PerformRedo_WithAttachedCrossElementVariableRemoval_ShouldRemoveVariableAgain()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var ownerVariable = new VariableSave { Name = "Variable1", Type = "float", IsCustomVariable = true, Value = 5f };
        component.DefaultState.Variables.Add(ownerVariable);

        var (otherScreen, instance, instanceVariable) = SetUpOtherElementWithAssignedVariable();

        _undoManager.RecordState();

        component.DefaultState.Variables.Remove(ownerVariable);
        otherScreen.DefaultState.Variables.Remove(instanceVariable);

        RecordUndoWithCrossElementChanges(new[]
        {
            new CrossElementVariableChange { Container = otherScreen, Instance = instance, State = otherScreen.DefaultState, Before = instanceVariable }
        });

        _undoManager.PerformUndo();
        _undoManager.PerformRedo();

        otherScreen.DefaultState.Variables.ShouldNotContain(v => v.Name == instanceVariable.Name);
    }

    [Fact]
    public void PerformUndo_WithAttachedCrossElementVariableRemoval_ShouldSkipInstanceRemovedSinceRecording()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var ownerVariable = new VariableSave { Name = "Variable1", Type = "float", IsCustomVariable = true, Value = 5f };
        component.DefaultState.Variables.Add(ownerVariable);

        var (otherScreen, instance, instanceVariable) = SetUpOtherElementWithAssignedVariable();

        _undoManager.RecordState();

        component.DefaultState.Variables.Remove(ownerVariable);
        otherScreen.DefaultState.Variables.Remove(instanceVariable);

        RecordUndoWithCrossElementChanges(new[]
        {
            new CrossElementVariableChange { Container = otherScreen, Instance = instance, State = otherScreen.DefaultState, Before = instanceVariable }
        });

        // Simulate the instance itself being deleted after the cascading delete was recorded.
        otherScreen.Instances.Remove(instance);

        Should.NotThrow(() => _undoManager.PerformUndo());
        otherScreen.DefaultState.Variables.ShouldNotContain(v => v.Name == instanceVariable.Name);
    }

    [Fact]
    public void PerformUndo_WithAttachedCrossElementVariableRemoval_ShouldSaveOtherElementAndNotifyPlugin()
    {
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var ownerVariable = new VariableSave { Name = "Variable1", Type = "float", IsCustomVariable = true, Value = 5f };
        component.DefaultState.Variables.Add(ownerVariable);

        var (otherScreen, instance, instanceVariable) = SetUpOtherElementWithAssignedVariable();

        _undoManager.RecordState();

        component.DefaultState.Variables.Remove(ownerVariable);
        otherScreen.DefaultState.Variables.Remove(instanceVariable);

        RecordUndoWithCrossElementChanges(new[]
        {
            new CrossElementVariableChange { Container = otherScreen, Instance = instance, State = otherScreen.DefaultState, Before = instanceVariable }
        });

        _undoManager.PerformUndo();

        _fileCommands.Verify(x => x.TryAutoSaveElement(otherScreen), Times.Once);
        _pluginNotifier.Verify(x => x.VariableSet(otherScreen, instance, "Variable1", null, true), Times.Once);
    }

    [Fact]
    public void PerformUndo_WithMultipleAttachedCrossElementVariableRemovals_ShouldRestoreAllOfThem()
    {
        // The realistic case: instances of Component1 exist in more than one other element (and/or
        // more than once in the same element). One delete must restore every one of them on undo.
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var ownerVariable = new VariableSave { Name = "Variable1", Type = "float", IsCustomVariable = true, Value = 5f };
        component.DefaultState.Variables.Add(ownerVariable);

        var (screenA, instanceA, variableA) = SetUpOtherElementWithAssignedVariable();

        var screenB = new ScreenSave { Name = "Screen2" };
        screenB.States.Add(new StateSave { Name = "Default", ParentContainer = screenB });
        var instanceB1 = new InstanceSave { Name = "Instance1", BaseType = "Component1", ParentContainer = screenB };
        var instanceB2 = new InstanceSave { Name = "Instance2", BaseType = "Component1", ParentContainer = screenB };
        screenB.Instances.Add(instanceB1);
        screenB.Instances.Add(instanceB2);
        var variableB1 = new VariableSave { Name = "Instance1.Variable1", Type = "float", Value = 1f };
        var variableB2 = new VariableSave { Name = "Instance2.Variable1", Type = "float", Value = 2f };
        screenB.DefaultState.Variables.Add(variableB1);
        screenB.DefaultState.Variables.Add(variableB2);
        _project.Screens.Add(screenB);

        _undoManager.RecordState();

        component.DefaultState.Variables.Remove(ownerVariable);
        screenA.DefaultState.Variables.Remove(variableA);
        screenB.DefaultState.Variables.Remove(variableB1);
        screenB.DefaultState.Variables.Remove(variableB2);

        RecordUndoWithCrossElementChanges(new[]
        {
            new CrossElementVariableChange { Container = screenA, Instance = instanceA, State = screenA.DefaultState, Before = variableA },
            new CrossElementVariableChange { Container = screenB, Instance = instanceB1, State = screenB.DefaultState, Before = variableB1 },
            new CrossElementVariableChange { Container = screenB, Instance = instanceB2, State = screenB.DefaultState, Before = variableB2 }
        });

        _undoManager.PerformUndo();

        screenA.DefaultState.Variables.ShouldContain(v => v.Name == variableA.Name);
        screenB.DefaultState.Variables.ShouldContain(v => v.Name == variableB1.Name);
        screenB.DefaultState.Variables.ShouldContain(v => v.Name == variableB2.Name);

        _undoManager.PerformRedo();

        screenA.DefaultState.Variables.ShouldNotContain(v => v.Name == variableA.Name);
        screenB.DefaultState.Variables.ShouldNotContain(v => v.Name == variableB1.Name);
        screenB.DefaultState.Variables.ShouldNotContain(v => v.Name == variableB2.Name);
    }

    [Fact]
    public void PerformUndo_WithAttachedCrossElementVariableRemoval_ShouldRestoreIntoCategoryStateReplacedSinceRecording()
    {
        // The other element's own undo restores its categories and instances as clones, so the
        // captured StateSave and InstanceSave are no longer in it. The change must still land on the
        // state and instance of the same names.
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var ownerVariable = new VariableSave { Name = "Variable1", Type = "float", IsCustomVariable = true, Value = 5f };
        component.DefaultState.Variables.Add(ownerVariable);

        var (otherScreen, instance, _) = SetUpOtherElementWithAssignedVariable();
        var category = new StateSaveCategory { Name = "Mode" };
        var editState = new StateSave { Name = "Edit", ParentContainer = otherScreen };
        category.States.Add(editState);
        otherScreen.Categories.Add(category);
        var editVariable = new VariableSave { Name = "Variable1Instance.Variable1", Type = "float", Value = 9f };
        editState.Variables.Add(editVariable);

        _undoManager.RecordState();

        component.DefaultState.Variables.Remove(ownerVariable);
        var change = CrossElementVariableChange.CaptureBefore(otherScreen, editState, editVariable);
        editState.Variables.Remove(editVariable);
        RecordUndoWithCrossElementChanges(change);

        otherScreen.Categories[0] = category.Clone();
        otherScreen.Instances[0] = instance.Clone();

        _undoManager.PerformUndo();

        otherScreen.Categories[0].States[0].GetValue("Variable1Instance.Variable1").ShouldBe(9f);
        _pluginNotifier.Verify(x => x.VariableSet(otherScreen, otherScreen.Instances[0], "Variable1", null, true), Times.Once);
    }

    [Fact]
    public void PerformUndo_WithAttachedCrossElementVariableRemoval_ShouldSkipStateRemovedSinceRecording()
    {
        // Mirrors the instance-removed-since-recording tolerance test, for the other half of the
        // skip condition: the state itself (e.g. a category state) no longer belongs to the element.
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var ownerVariable = new VariableSave { Name = "Variable1", Type = "float", IsCustomVariable = true, Value = 5f };
        component.DefaultState.Variables.Add(ownerVariable);

        var (otherScreen, instance, instanceVariable) = SetUpOtherElementWithAssignedVariable();

        _undoManager.RecordState();

        component.DefaultState.Variables.Remove(ownerVariable);
        otherScreen.DefaultState.Variables.Remove(instanceVariable);

        RecordUndoWithCrossElementChanges(new[]
        {
            new CrossElementVariableChange { Container = otherScreen, Instance = instance, State = otherScreen.DefaultState, Before = instanceVariable }
        });

        // Simulate the state itself being deleted after the cascading delete was recorded.
        otherScreen.States.Remove(otherScreen.DefaultState);

        Should.NotThrow(() => _undoManager.PerformUndo());
        otherScreen.DefaultState.ShouldBeNull();
    }

    [Fact]
    public void PerformUndo_WithAttachedCrossElementVariableRemoval_ShouldSkipElementDeletedFromProjectSinceRecording()
    {
        // Whole-element deletion is a separate, non-undoable action (its own undo history is
        // discarded with it) - the ScreenSave object can still be referenced here even after being
        // removed from the project, so this must be checked explicitly or undoing an earlier
        // cascading delete would resurrect a file for a screen the user already deleted.
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var ownerVariable = new VariableSave { Name = "Variable1", Type = "float", IsCustomVariable = true, Value = 5f };
        component.DefaultState.Variables.Add(ownerVariable);

        var (otherScreen, instance, instanceVariable) = SetUpOtherElementWithAssignedVariable();

        _undoManager.RecordState();

        component.DefaultState.Variables.Remove(ownerVariable);
        otherScreen.DefaultState.Variables.Remove(instanceVariable);

        RecordUndoWithCrossElementChanges(new[]
        {
            new CrossElementVariableChange { Container = otherScreen, Instance = instance, State = otherScreen.DefaultState, Before = instanceVariable }
        });

        // Simulate whole-element-deleting the screen after the cascading delete was recorded.
        _project.Screens.Remove(otherScreen);

        Should.NotThrow(() => _undoManager.PerformUndo());

        otherScreen.DefaultState.Variables.ShouldNotContain(v => v.Name == instanceVariable.Name);
        _fileCommands.Verify(x => x.TryAutoSaveElement(otherScreen), Times.Never);
    }

    [Fact]
    public void PerformRedo_WithAttachedCrossElementVariableRemoval_ShouldRemoveByNameEvenIfTheVariableObjectWasReplaced()
    {
        // StateSave.SetValue creates a NEW VariableSave when none exists under that name. If the user
        // re-assigns the instance override (after undo restored it) through the normal edit path
        // rather than mutating the captured object directly, redo must still find and remove it by
        // name - a reference-based Remove would silently miss the replacement object and leave a
        // dangling override.
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var ownerVariable = new VariableSave { Name = "Variable1", Type = "float", IsCustomVariable = true, Value = 5f };
        component.DefaultState.Variables.Add(ownerVariable);

        var (otherScreen, instance, instanceVariable) = SetUpOtherElementWithAssignedVariable();

        _undoManager.RecordState();

        component.DefaultState.Variables.Remove(ownerVariable);
        otherScreen.DefaultState.Variables.Remove(instanceVariable);

        RecordUndoWithCrossElementChanges(new[]
        {
            new CrossElementVariableChange { Container = otherScreen, Instance = instance, State = otherScreen.DefaultState, Before = instanceVariable }
        });

        _undoManager.PerformUndo();
        otherScreen.DefaultState.Variables.ShouldContain(v => v.Name == instanceVariable.Name);

        // The user re-assigns the value through the normal edit path (StateSave.SetValue), which
        // replaces the restored VariableSave with a brand-new object of the same Name.
        otherScreen.DefaultState.Variables.RemoveAll(v => v.Name == instanceVariable.Name);
        var replacement = otherScreen.DefaultState.SetValue(instanceVariable.Name, 42f, instanceVariable.Type);

        _undoManager.PerformRedo();

        otherScreen.DefaultState.Variables.ShouldNotContain(replacement);
        otherScreen.DefaultState.Variables.Any(v => v.Name == instanceVariable.Name).ShouldBeFalse();
    }

    [Fact]
    public void PerformUndo_WithAttachedCrossElementVariableRemoval_ShouldNotDuplicateIfSameNamedVariableAlreadyExists()
    {
        // Mirror of the redo-side replacement case: if a same-named override already exists on undo
        // (e.g. the user re-created it independently), restoring must not add a second VariableSave
        // with the same Name.
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var ownerVariable = new VariableSave { Name = "Variable1", Type = "float", IsCustomVariable = true, Value = 5f };
        component.DefaultState.Variables.Add(ownerVariable);

        var (otherScreen, instance, instanceVariable) = SetUpOtherElementWithAssignedVariable();

        _undoManager.RecordState();

        component.DefaultState.Variables.Remove(ownerVariable);
        otherScreen.DefaultState.Variables.Remove(instanceVariable);

        RecordUndoWithCrossElementChanges(new[]
        {
            new CrossElementVariableChange { Container = otherScreen, Instance = instance, State = otherScreen.DefaultState, Before = instanceVariable }
        });

        // The user independently re-creates a same-named override before undoing.
        var recreated = otherScreen.DefaultState.SetValue(instanceVariable.Name, 42f, instanceVariable.Type);

        _undoManager.PerformUndo();

        otherScreen.DefaultState.Variables.Count(v => v.Name == instanceVariable.Name).ShouldBe(1);
    }

    [Fact]
    public void PerformUndoAndRedo_WithTwoModificationsOfTheSameVariable_ShouldReplayInOrder()
    {
        // One action changed the same variable twice (A to B, then B to C). Undo must walk the
        // changes backwards to get to A; redo forwards to get to C.
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var (otherScreen, instance, instanceVariable) = SetUpOtherElementWithAssignedVariable();
        instanceVariable.Value = "A";
        _undoManager.RecordState();

        CrossElementVariableChange first = CrossElementVariableChange.CaptureBefore(otherScreen, otherScreen.DefaultState, instanceVariable);
        instanceVariable.Value = "B";
        first.CaptureAfter(instanceVariable);
        CrossElementVariableChange second = CrossElementVariableChange.CaptureBefore(otherScreen, otherScreen.DefaultState, instanceVariable);
        instanceVariable.Value = "C";
        second.CaptureAfter(instanceVariable);
        component.DefaultState.SetValue("X", 11f);
        RecordUndoWithCrossElementChanges(first, second);

        _undoManager.PerformUndo();
        instanceVariable.Value.ShouldBe("A");

        _undoManager.PerformRedo();
        instanceVariable.Value.ShouldBe("C");
    }

    [Fact]
    public void CaptureBefore_ShouldResolveTheInstanceFromTheVariableName()
    {
        var (otherScreen, instance, instanceVariable) = SetUpOtherElementWithAssignedVariable();

        CrossElementVariableChange change = CrossElementVariableChange.CaptureBefore(otherScreen, otherScreen.DefaultState, instanceVariable);

        change.Instance.ShouldBe(instance);
        change.Before.ShouldNotBeSameAs(instanceVariable);
        change.Before!.Name.ShouldBe(instanceVariable.Name);
        change.After.ShouldBeNull();
    }

    [Fact]
    public void PerformRedo_WithAttachedCrossElementVariableRemoval_ShouldClobberManualEditMadeAfterUndo()
    {
        // ADR 0016's explicit conflict-handling call: if the user hand-edits the restored value between
        // undo and redo, redo still removes it - last write wins, no merge.
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var ownerVariable = new VariableSave { Name = "Variable1", Type = "float", IsCustomVariable = true, Value = 5f };
        component.DefaultState.Variables.Add(ownerVariable);

        var (otherScreen, instance, instanceVariable) = SetUpOtherElementWithAssignedVariable();

        _undoManager.RecordState();

        component.DefaultState.Variables.Remove(ownerVariable);
        otherScreen.DefaultState.Variables.Remove(instanceVariable);

        RecordUndoWithCrossElementChanges(new[]
        {
            new CrossElementVariableChange { Container = otherScreen, Instance = instance, State = otherScreen.DefaultState, Before = instanceVariable }
        });

        _undoManager.PerformUndo();
        otherScreen.DefaultState.Variables.ShouldContain(v => v.Name == instanceVariable.Name);

        // The user edits the restored value by hand before redoing.
        otherScreen.DefaultState.Variables.Single(v => v.Name == instanceVariable.Name).Value = 99f;

        _undoManager.PerformRedo();

        otherScreen.DefaultState.Variables.ShouldNotContain(v => v.Name == instanceVariable.Name);
    }

    [Fact]
    public void PerformUndoAndRedo_InterleavedWithUnrelatedOwnerEdits_ShouldKeepCrossElementReplayInSync()
    {
        // The cross-element entry sits in the middle of an otherwise-ordinary undo stack. Walking back
        // past it and forward again must not desync the owner's plain edits from the other element's
        // restored/removed variable.
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        component.DefaultState.SetValue("X", 1f);

        var ownerVariable = new VariableSave { Name = "Variable1", Type = "float", IsCustomVariable = true, Value = 5f };
        component.DefaultState.Variables.Add(ownerVariable);

        var (otherScreen, instance, instanceVariable) = SetUpOtherElementWithAssignedVariable();

        // Action 1: plain edit on the owner.
        _undoManager.RecordState();
        component.DefaultState.SetValue("X", 2f);
        _undoManager.RecordUndo();

        // Action 2: the cascading delete.
        component.DefaultState.Variables.Remove(ownerVariable);
        otherScreen.DefaultState.Variables.Remove(instanceVariable);
        RecordUndoWithCrossElementChanges(new[]
        {
            new CrossElementVariableChange { Container = otherScreen, Instance = instance, State = otherScreen.DefaultState, Before = instanceVariable }
        });

        // Action 3: another plain edit on the owner.
        component.DefaultState.SetValue("X", 3f);
        _undoManager.RecordUndo();

        // Undo action 3 (plain edit): X reverts, cross-element removal untouched.
        _undoManager.PerformUndo();
        component.DefaultState.GetValueOrDefault<float>("X").ShouldBe(2f);
        otherScreen.DefaultState.Variables.ShouldNotContain(v => v.Name == instanceVariable.Name);

        // Undo action 2 (the cascading delete): X untouched, the other element's variable comes back.
        _undoManager.PerformUndo();
        component.DefaultState.GetValueOrDefault<float>("X").ShouldBe(2f);
        otherScreen.DefaultState.Variables.ShouldContain(v => v.Name == instanceVariable.Name);

        // Undo action 1 (plain edit): X reverts to its original value, cross-element restore untouched.
        _undoManager.PerformUndo();
        component.DefaultState.GetValueOrDefault<float>("X").ShouldBe(1f);
        otherScreen.DefaultState.Variables.ShouldContain(v => v.Name == instanceVariable.Name);

        // Redo action 1: X moves forward, cross-element restore still untouched.
        _undoManager.PerformRedo();
        component.DefaultState.GetValueOrDefault<float>("X").ShouldBe(2f);
        otherScreen.DefaultState.Variables.ShouldContain(v => v.Name == instanceVariable.Name);

        // Redo action 2: the cascading delete replays - the other element's variable is removed again.
        _undoManager.PerformRedo();
        component.DefaultState.GetValueOrDefault<float>("X").ShouldBe(2f);
        otherScreen.DefaultState.Variables.ShouldNotContain(v => v.Name == instanceVariable.Name);

        // Redo action 3: X moves to its final value.
        _undoManager.PerformRedo();
        component.DefaultState.GetValueOrDefault<float>("X").ShouldBe(3f);
    }

    [Fact]
    public void PerformUndoAndRedo_WithTwoConsecutiveCascadingDeletes_ShouldKeepEachActionsCrossElementDataIsolated()
    {
        // A second cascading delete must attach to its OWN action, not overwrite or bleed into the
        // first one's - each undo/redo step must only touch the element it was actually recorded for.
        ComponentSave component = _selectedState.Object.SelectedComponent!;
        var variable1 = new VariableSave { Name = "Variable1", Type = "float", IsCustomVariable = true, Value = 1f };
        var variable2 = new VariableSave { Name = "Variable2", Type = "float", IsCustomVariable = true, Value = 2f };
        component.DefaultState.Variables.Add(variable1);
        component.DefaultState.Variables.Add(variable2);

        var screenA = new ScreenSave { Name = "ScreenA" };
        screenA.States.Add(new StateSave { Name = "Default", ParentContainer = screenA });
        var instanceA = new InstanceSave { Name = "InstanceA", BaseType = "Component1", ParentContainer = screenA };
        screenA.Instances.Add(instanceA);
        var variableA = new VariableSave { Name = "InstanceA.Variable1", Type = "float", Value = 10f };
        screenA.DefaultState.Variables.Add(variableA);

        var screenB = new ScreenSave { Name = "ScreenB" };
        screenB.States.Add(new StateSave { Name = "Default", ParentContainer = screenB });
        var instanceB = new InstanceSave { Name = "InstanceB", BaseType = "Component1", ParentContainer = screenB };
        screenB.Instances.Add(instanceB);
        var variableB = new VariableSave { Name = "InstanceB.Variable2", Type = "float", Value = 20f };
        screenB.DefaultState.Variables.Add(variableB);

        _project.Screens.Add(screenA);
        _project.Screens.Add(screenB);

        // Action 1: delete Variable1, cascading to ScreenA only.
        _undoManager.RecordState();
        component.DefaultState.Variables.Remove(variable1);
        screenA.DefaultState.Variables.Remove(variableA);
        RecordUndoWithCrossElementChanges(new[]
        {
            new CrossElementVariableChange { Container = screenA, Instance = instanceA, State = screenA.DefaultState, Before = variableA }
        });

        // Action 2: delete Variable2, cascading to ScreenB only.
        component.DefaultState.Variables.Remove(variable2);
        screenB.DefaultState.Variables.Remove(variableB);
        RecordUndoWithCrossElementChanges(new[]
        {
            new CrossElementVariableChange { Container = screenB, Instance = instanceB, State = screenB.DefaultState, Before = variableB }
        });

        // Undo action 2: only ScreenB's variable comes back, ScreenA's stays removed.
        _undoManager.PerformUndo();
        screenB.DefaultState.Variables.ShouldContain(v => v.Name == variableB.Name);
        screenA.DefaultState.Variables.ShouldNotContain(v => v.Name == variableA.Name);

        // Undo action 1: ScreenA's variable now comes back too; ScreenB's remains restored (untouched).
        _undoManager.PerformUndo();
        screenA.DefaultState.Variables.ShouldContain(v => v.Name == variableA.Name);
        screenB.DefaultState.Variables.ShouldContain(v => v.Name == variableB.Name);

        // Redo action 1: only ScreenA's variable is removed again.
        _undoManager.PerformRedo();
        screenA.DefaultState.Variables.ShouldNotContain(v => v.Name == variableA.Name);
        screenB.DefaultState.Variables.ShouldContain(v => v.Name == variableB.Name);

        // Redo action 2: ScreenB's variable is removed again too.
        _undoManager.PerformRedo();
        screenA.DefaultState.Variables.ShouldNotContain(v => v.Name == variableA.Name);
        screenB.DefaultState.Variables.ShouldNotContain(v => v.Name == variableB.Name);
    }
}
