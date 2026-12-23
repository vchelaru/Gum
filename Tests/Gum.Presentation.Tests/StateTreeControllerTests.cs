using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// Pins <see cref="StateTreeController"/>'s reactions to selection/rename/delete/variable-set
/// events after extraction from <c>MainStatePlugin</c> (issue #3926). Every method here used to be
/// an instance method on the plugin itself, reading the plugin's own private fields rather than
/// taking its dependencies as constructor parameters - none of the logic touched a WPF type, so the
/// extraction is a pure relocation (same shape as <c>AnimationTabController</c>, issue #3866).
/// </summary>
public class StateTreeControllerTests : BaseTestClass
{
    private static (StateTreeController Controller, Mock<IStateTreeViewRightClickService> RightClickService,
        Mock<ISelectedState> SelectedState)
        CreateSut()
    {
        var rightClickService = new Mock<IStateTreeViewRightClickService>();
        var selectedState = new Mock<ISelectedState>();
        var dialogService = new Mock<IDialogService>();

        var controller = new StateTreeController(
            rightClickService.Object,
            selectedState.Object,
            ObjectFinder.Self,
            dialogService.Object);

        return (controller, rightClickService, selectedState);
    }

    [Fact]
    public void HandleElementSelected_PopulatesContextMenuAndRaisesTabTitleWithElementName()
    {
        var (controller, rightClickService, selectedState) = CreateSut();
        ComponentSave element = new() { Name = "MyComponent" };
        selectedState.SetupGet(s => s.SelectedElement).Returns(element);
        selectedState.SetupGet(s => s.SelectedStateContainer).Returns(element);
        string? raisedTitle = null;
        controller.TabTitleChanged += title => raisedTitle = title;

        controller.HandleElementSelected(element);

        rightClickService.Verify(x => x.PopulateContextMenu(), Times.Once);
        raisedTitle.ShouldBe("MyComponent States");
    }

    [Fact]
    public void HandleElementSelected_NoElement_RaisesTabTitleAsPlainStates()
    {
        var (controller, _, selectedState) = CreateSut();
        selectedState.SetupGet(s => s.SelectedElement).Returns((ElementSave?)null);
        selectedState.SetupGet(s => s.SelectedStateContainer).Returns((IStateContainer?)null);
        string? raisedTitle = null;
        controller.TabTitleChanged += title => raisedTitle = title;

        controller.HandleElementSelected(null);

        raisedTitle.ShouldBe("States");
    }

    [Fact]
    public void HandleVariableSet_IntermediateTick_WaitsForTheFullCommitToRefreshTheTree()
    {
        var (controller, _, _) = CreateSut();
        ComponentSave element = new() { Name = "MyComponent" };
        element.Categories.Add(new StateSaveCategory { Name = "ButtonCategory" });

        controller.HandleVariableSet(element, instance: null, variableName: "X", oldValue: 0f, isFullCommit: false);

        controller.ViewModel.Categories.ShouldBeEmpty();

        controller.HandleVariableSet(element, instance: null, variableName: "X", oldValue: 0f, isFullCommit: true);

        controller.ViewModel.Categories.Count.ShouldBe(1);
    }

    [Fact]
    public void HandleVariableSet_OnABehaviorInstance_KeepsTheBehaviorsCategories()
    {
        // Renaming a behavior's instance (F2) raises VariableSet with no element.
        var (controller, _, selectedState) = CreateSut();
        BehaviorSave behavior = new() { Name = "ButtonBehavior" };
        behavior.Categories.Add(new StateSaveCategory { Name = "ButtonCategory" });
        BehaviorInstanceSave instance = new() { Name = "TextInstance" };
        behavior.RequiredInstances.Add(instance);
        selectedState.SetupGet(s => s.SelectedStateContainer).Returns(behavior);
        controller.HandleInstanceSelected(null, instance);
        controller.ViewModel.Categories.Count.ShouldBe(1);

        controller.HandleVariableSet(null, instance, variableName: "Name", oldValue: "OldName", isFullCommit: true);

        controller.ViewModel.Categories.Count.ShouldBe(1);
    }

    [Fact]
    public void HandleStateSelected_IncompleteCategory_ChangesNoState()
    {
        // Selecting used to give the category's other states the variables of the selected one, a change nobody made:
        // it had no undo step and was written by the next save. Only an edit sets missing variables (UndoManager).
        var (controller, rightClickService, selectedState) = CreateSut();
        ComponentSave element = new() { Name = "MyComponent" };
        StateSave defaultState = new() { Name = "Default", ParentContainer = element };
        defaultState.SetValue("X", 1f, "float");
        defaultState.SetValue("Y", 2f, "float");
        element.States.Add(defaultState);
        StateSaveCategory category = new() { Name = "Category" };
        StateSave state = new() { Name = "State" };
        state.Variables.Add(new VariableSave { Name = "X" });
        StateSave sibling = new() { Name = "Sibling" };
        sibling.Variables.Add(new VariableSave { Name = "Y" });
        category.States.Add(state);
        category.States.Add(sibling);
        element.Categories.Add(category);
        selectedState.SetupGet(s => s.SelectedElement).Returns(element);
        selectedState.SetupGet(s => s.SelectedStateCategorySave).Returns(category);
        selectedState.SetupGet(s => s.SelectedStateSave).Returns(state);

        controller.HandleStateSelected(state);

        rightClickService.Verify(x => x.PopulateContextMenu(), Times.Once);
        state.Variables.Select(variable => variable.Name).ShouldBe(new[] { "X" });
        sibling.Variables.Select(variable => variable.Name).ShouldBe(new[] { "Y" });
    }

    [Fact]
    public void HandleTreeNodeSelected_NoBehaviorOrElementSelected_PopulatesContextMenuAndRaisesPlainStatesTitle()
    {
        var (controller, rightClickService, selectedState) = CreateSut();
        selectedState.SetupGet(s => s.SelectedBehavior).Returns((BehaviorSave?)null);
        selectedState.SetupGet(s => s.SelectedElement).Returns((ElementSave?)null);
        selectedState.SetupGet(s => s.SelectedStateContainer).Returns((IStateContainer?)null);
        string? raisedTitle = null;
        controller.TabTitleChanged += title => raisedTitle = title;

        controller.HandleTreeNodeSelected();

        rightClickService.Verify(x => x.PopulateContextMenu(), Times.Once);
        raisedTitle.ShouldBe("States");
    }

    [Fact]
    public void HandleTreeNodeSelected_ElementSelected_DoesNotPopulateContextMenuAgain()
    {
        var (controller, rightClickService, selectedState) = CreateSut();
        ComponentSave element = new() { Name = "MyComponent" };
        selectedState.SetupGet(s => s.SelectedElement).Returns(element);

        controller.HandleTreeNodeSelected();

        // RefreshTabHeaders doesn't populate the context menu on its own; that only happens when
        // neither a behavior nor an element is selected (the "root of the tree" case).
        rightClickService.Verify(x => x.PopulateContextMenu(), Times.Never);
    }

    [Fact]
    public void HandleCategoryRename_DelegatesToViewModelHandleRenameAndPopulatesContextMenu()
    {
        var (controller, rightClickService, _) = CreateSut();
        StateSaveCategory category = new() { Name = "Category" };
        controller.ViewModel.Categories.Add(new Gum.Plugins.InternalPlugins.StatePlugin.ViewModels.CategoryViewModel { Data = category });

        controller.HandleCategoryRename(category, "OldName");

        rightClickService.Verify(x => x.PopulateContextMenu(), Times.Once);
    }
}
