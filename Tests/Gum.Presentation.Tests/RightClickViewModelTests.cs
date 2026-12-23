using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Input;
using Gum.Logic;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Services;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.ViewModels;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// Characterization (pinning) tests for RightClickViewModel, relocated out of Gum.csproj into
/// the headless Gum.Presentation assembly (ADR-0005, #3754) as a clean leaf VM whose eight
/// injected dependencies are all already headless.
/// </summary>
public class RightClickViewModelTests : BaseTestClass
{
    private readonly Mock<ISelectedState> _selectedState;
    private readonly Mock<IReorderLogic> _reorderLogic;
    private readonly Mock<ObjectFinder> _objectFinder;
    private readonly Mock<IAddInstanceLogic> _addInstanceLogic;
    private readonly Mock<ISetVariableLogic> _setVariableLogic;
    private readonly Mock<ICircularReferenceManager> _circularReferenceManager;
    private readonly Mock<IFavoriteComponentManager> _favoriteComponentManager;
    private readonly Mock<IHotkeyManager> _hotkeyManager;
    private readonly RightClickViewModel _sut;

    public RightClickViewModelTests()
    {
        _reorderLogic = new Mock<IReorderLogic>();
        _selectedState = new Mock<ISelectedState>();
        _objectFinder = new Mock<ObjectFinder>();
        _addInstanceLogic = new Mock<IAddInstanceLogic>();
        _setVariableLogic = new Mock<ISetVariableLogic>();
        _circularReferenceManager = new Mock<ICircularReferenceManager>();
        _favoriteComponentManager = new Mock<IFavoriteComponentManager>();
        _hotkeyManager = new Mock<IHotkeyManager>();
        _hotkeyManager.Setup(x => x.ReorderUp).Returns(KeyCombination.Alt(GumKey.Up));
        _hotkeyManager.Setup(x => x.ReorderDown).Returns(KeyCombination.Alt(GumKey.Down));

        // Setup default return for GetFilteredFavoritedComponentsFor to return empty list
        _favoriteComponentManager
            .Setup(x => x.GetFilteredFavoritedComponentsFor(It.IsAny<ElementSave>(), It.IsAny<ICircularReferenceManager>()))
            .Returns(new List<ComponentSave>());

        _sut = new RightClickViewModel(
            _selectedState.Object,
            _reorderLogic.Object,
            _objectFinder.Object,
            _addInstanceLogic.Object,
            _setVariableLogic.Object,
            _circularReferenceManager.Object,
            _favoriteComponentManager.Object,
            _hotkeyManager.Object,
            _projectRestrictions.Object);
    }

    private readonly Mock<IProjectRestrictions> _projectRestrictions = new Mock<IProjectRestrictions>();

    [Fact]
    public void GetMenuItems_ShouldOmitAddChild_WhenHierarchyIsUnsupported()
    {
        ComponentSave element = CreateElementWithInstances("InstanceA");
        _selectedState.Setup(x => x.SelectedInstance).Returns(element.Instances[0]);
        _selectedState.Setup(x => x.SelectedElement).Returns(element);
        _objectFinder.Object.GumProjectSave = new GumProjectSave();
        foreach (string typeName in new[] { "Circle", "ColoredRectangle", "Container", "NineSlice", "Polygon", "Rectangle", "Sprite", "Text" })
        {
            _objectFinder.Object.GumProjectSave.StandardElements.Add(new StandardElementSave { Name = typeName });
        }
        _projectRestrictions.Setup(x => x.IsHierarchyBlockedFor(It.IsAny<ElementSave>())).Returns(true);

        List<ContextMenuItemViewModel> result = _sut.GetMenuItems();

        result.ShouldNotContain(item => item.Text.StartsWith("Add child object to"));
    }

    [Fact]
    public void GetMenuItems_ShouldReturnEmpty_WhenNoInstanceSelected()
    {
        _selectedState.Setup(x => x.SelectedInstance).Returns((InstanceSave?)null);

        var result = _sut.GetMenuItems();

        result.ShouldBeEmpty();
    }

    [Fact]
    public void GetMenuItems_ShouldReturnItems_WhenInstanceIsSelected()
    {
        var element = CreateElementWithInstances("InstanceA");
        var instance = element.Instances[0];

        _selectedState.Setup(x => x.SelectedInstance).Returns(instance);
        _selectedState.Setup(x => x.SelectedElement).Returns(element);

        var result = _sut.GetMenuItems();

        result[0].Text.ShouldBe("Bring to Front");
        result[1].Text.ShouldBe("Move Forward");
        result[2].Text.ShouldBe("Move In Front Of");
        result[3].Text.ShouldBe("Move Backward");
        result[4].Text.ShouldBe("Send to Back");
        result[5].IsSeparator.ShouldBeTrue();
        result[6].Text.ShouldStartWith("Add child object to");
    }

    [Fact]
    public void GetMenuItems_ShouldPopulateMoveInFrontOfChildren_WithSiblingInstances()
    {
        var element = CreateElementWithInstances("InstanceA", "InstanceB", "InstanceC");
        var selectedInstance = element.Instances[0];

        _selectedState.Setup(x => x.SelectedInstance).Returns(selectedInstance);
        _selectedState.Setup(x => x.SelectedElement).Returns(element);

        var result = _sut.GetMenuItems();

        var moveInFrontOf = result[2];
        moveInFrontOf.Text.ShouldBe("Move In Front Of");
        moveInFrontOf.Children.Count.ShouldBe(2);
        moveInFrontOf.Children[0].Text.ShouldBe("InstanceB");
        moveInFrontOf.Children[1].Text.ShouldBe("InstanceC");
    }

    [Fact]
    public void GetMenuItems_ShouldExcludeNonSiblings_FromMoveInFrontOfChildren()
    {
        var element = CreateElementWithInstances("InstanceA", "InstanceB", "ChildOfB");

        // Make ChildOfB a child of InstanceB
        element.States[0].Variables.Add(new VariableSave
        {
            Name = "ChildOfB.Parent",
            Value = "InstanceB"
        });

        var selectedInstance = element.Instances[0]; // InstanceA (root level)

        _selectedState.Setup(x => x.SelectedInstance).Returns(selectedInstance);
        _selectedState.Setup(x => x.SelectedElement).Returns(element);

        var result = _sut.GetMenuItems();

        var moveInFrontOf = result[2];
        // ChildOfB should be excluded because it has a different parent (InstanceB) than InstanceA (null)
        moveInFrontOf.Children.Count.ShouldBe(1);
        moveInFrontOf.Children[0].Text.ShouldBe("InstanceB");
    }

    [Fact]
    public void GetMenuItems_ShouldIncludeOnlySiblingsWithSameParent_InMoveInFrontOf()
    {
        var element = CreateElementWithInstances("Parent1", "ChildA", "ChildB", "OtherRoot");

        // Make ChildA and ChildB children of Parent1
        element.States[0].Variables.Add(new VariableSave
        {
            Name = "ChildA.Parent",
            Value = "Parent1"
        });
        element.States[0].Variables.Add(new VariableSave
        {
            Name = "ChildB.Parent",
            Value = "Parent1"
        });

        var selectedInstance = element.Instances[1]; // ChildA

        _selectedState.Setup(x => x.SelectedInstance).Returns(selectedInstance);
        _selectedState.Setup(x => x.SelectedElement).Returns(element);

        var result = _sut.GetMenuItems();

        var moveInFrontOf = result[2];
        // Only ChildB shares the same parent (Parent1), Parent1 and OtherRoot are root-level
        moveInFrontOf.Children.Count.ShouldBe(1);
        moveInFrontOf.Children[0].Text.ShouldBe("ChildB");
    }

    [Fact]
    public void GetMenuItems_ShouldHaveActions_ForAllTopLevelItems()
    {
        var element = CreateElementWithInstances("InstanceA");
        var instance = element.Instances[0];

        _selectedState.Setup(x => x.SelectedInstance).Returns(instance);
        _selectedState.Setup(x => x.SelectedElement).Returns(element);

        var result = _sut.GetMenuItems();

        result[0].Action.ShouldNotBeNull(); // Bring to Front
        result[1].Action.ShouldNotBeNull(); // Move Forward
        result[2].Action.ShouldBeNull();    // Move In Front Of (parent-only)
        result[3].Action.ShouldNotBeNull(); // Move Backward
        result[4].Action.ShouldNotBeNull(); // Send to Back
    }

    [Fact]
    public void GetMenuItems_ShouldShowReorderShortcuts_MatchingTheHotkeyManagerBindings()
    {
        var element = CreateElementWithInstances("InstanceA");
        var instance = element.Instances[0];

        _selectedState.Setup(x => x.SelectedInstance).Returns(instance);
        _selectedState.Setup(x => x.SelectedElement).Returns(element);

        var result = _sut.GetMenuItems();

        result[1].Shortcut.ShouldNotBeNull().ToString().ShouldBe("Alt+Down"); // Move Forward
        result[3].Shortcut.ShouldNotBeNull().ToString().ShouldBe("Alt+Up");   // Move Backward
    }

    [Fact]
    public void GetMenuItems_ShouldShowLockText_WhenInstanceIsUnlocked()
    {
        var element = CreateElementWithInstances("InstanceA");
        var instance = element.Instances[0];
        instance.Locked = false;

        _selectedState.Setup(x => x.SelectedInstance).Returns(instance);
        _selectedState.Setup(x => x.SelectedElement).Returns(element);

        var result = _sut.GetMenuItems();

        var lockItem = result.First(i => i.Text.StartsWith("Lock ") || i.Text.StartsWith("Unlock "));
        lockItem.Text.ShouldBe("Lock \"InstanceA\"");
        lockItem.Action.ShouldNotBeNull();
    }

    [Fact]
    public void GetMenuItems_ShouldShowUnlockText_WhenInstanceIsLocked()
    {
        var element = CreateElementWithInstances("InstanceA");
        var instance = element.Instances[0];
        instance.Locked = true;

        _selectedState.Setup(x => x.SelectedInstance).Returns(instance);
        _selectedState.Setup(x => x.SelectedElement).Returns(element);

        var result = _sut.GetMenuItems();

        var lockItem = result.First(i => i.Text.StartsWith("Lock ") || i.Text.StartsWith("Unlock "));
        lockItem.Text.ShouldBe("Unlock \"InstanceA\"");
    }

    [Fact]
    public void GetMenuItems_LockAction_ShouldLockInstance_WhenUnlocked()
    {
        var element = CreateElementWithInstances("InstanceA");
        var instance = element.Instances[0];
        instance.Locked = false;

        _selectedState.Setup(x => x.SelectedInstance).Returns(instance);
        _selectedState.Setup(x => x.SelectedElement).Returns(element);

        var result = _sut.GetMenuItems();
        var lockItem = result.First(i => i.Text.StartsWith("Lock "));
        lockItem.Action!.Invoke();

        instance.Locked.ShouldBeTrue();
        _setVariableLogic.Verify(x => x.PropertyValueChanged(
            "Locked", false, instance, element.DefaultState, true, true, true, It.IsAny<bool>()), Times.Once);
    }

    [Fact]
    public void GetMenuItems_LockAction_ShouldUnlockInstance_WhenLocked()
    {
        var element = CreateElementWithInstances("InstanceA");
        var instance = element.Instances[0];
        instance.Locked = true;

        _selectedState.Setup(x => x.SelectedInstance).Returns(instance);
        _selectedState.Setup(x => x.SelectedElement).Returns(element);

        var result = _sut.GetMenuItems();
        var lockItem = result.First(i => i.Text.StartsWith("Unlock "));
        lockItem.Action!.Invoke();

        instance.Locked.ShouldBeFalse();
        _setVariableLogic.Verify(x => x.PropertyValueChanged(
            "Locked", true, instance, element.DefaultState, true, true, true, It.IsAny<bool>()), Times.Once);
    }

    [Fact]
    public void GetMenuItems_AddChildAction_ShouldAddAtTheAddDestination()
    {
        ComponentSave element = CreateElementWithInstances("InstanceA");
        InstanceSave instance = element.Instances[0];
        StandardElementSave text = new StandardElementSave { Name = "Text" };
        _selectedState.Setup(x => x.SelectedInstance).Returns(instance);
        _selectedState.Setup(x => x.SelectedElement).Returns(element);
        // ObjectFinder.GetElementSave is not virtual: it reads the finder's own project.
        _objectFinder.Object.GumProjectSave = new GumProjectSave();
        _objectFinder.Object.GumProjectSave.StandardElements.Add(text);

        List<ContextMenuItemViewModel> result = _sut.GetMenuItems();
        ContextMenuItemViewModel addChild = result.First(item => item.Text.StartsWith("Add child object to"));
        addChild.Children.Single(item => item.Text == "Text").Action!.Invoke();

        _addInstanceLogic.Verify(x => x.AddInstanceAtDestination(text, null), Times.Once);
    }

    // Label is in Box only by the base's Parent, and Slotted is in a part of Box.
    [Theory]
    [InlineData("Label", "Slotted Own")]
    [InlineData("Tail", "Box")]
    public void GetMenuItems_InADerivedComponent_ListsTheSiblingsTheTreeShows_InItsOrder(string selected, string expected)
    {
        ComponentSave holder = CreateElementWithInstances("Part");
        holder.Name = "Holder";
        ComponentSave baseComponent = CreateElementWithInstances("Box", "Label", "Slotted", "Tail");
        baseComponent.Name = "Page";
        baseComponent.GetInstance("Box")!.BaseType = "Holder";
        baseComponent.States[0].SetValue("Label.Parent", "Box", "string");
        baseComponent.States[0].SetValue("Slotted.Parent", "Box.Part", "string");
        ComponentSave derived = CreateElementWithInstances("Own", "Box", "Label", "Slotted", "Tail");
        derived.Name = "PageDerived";
        derived.BaseType = "Page";
        derived.GetInstance("Box")!.BaseType = "Holder";
        derived.States[0].SetValue("Own.Parent", "Box", "string");
        ObjectFinder.Self.GumProjectSave = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave.Components.Add(holder);
        ObjectFinder.Self.GumProjectSave.Components.Add(baseComponent);
        ObjectFinder.Self.GumProjectSave.Components.Add(derived);
        _selectedState.Setup(x => x.SelectedInstance).Returns(derived.GetInstance(selected));
        _selectedState.Setup(x => x.SelectedElement).Returns(derived);

        List<ContextMenuItemViewModel> siblings = _sut.GetMenuItems().Single(item => item.Text == "Move In Front Of").Children;

        string.Join(" ", siblings.Select(item => item.Text)).ShouldBe(expected);
    }

    private static ComponentSave CreateElementWithInstances(params string[] instanceNames)
    {
        var element = new ComponentSave();
        element.States.Add(new StateSave { ParentContainer = element });

        foreach (var name in instanceNames)
        {
            var instance = new InstanceSave { Name = name };
            instance.ParentContainer = element;
            element.Instances.Add(instance);
        }

        return element;
    }
}
