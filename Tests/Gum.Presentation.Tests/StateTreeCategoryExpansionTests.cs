using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.StatePlugin.ViewModels;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests;

public class StateTreeCategoryExpansionTests : BaseTestClass
{
    [Fact]
    public void RefreshTo_ACopyOfTheShownElement_KeepsItsExpandedCategories_AsAfterUndo()
    {
        Mock<ISelectedState> selectedState = new();
        StateTreeViewModel viewModel = new(Mock.Of<IStateTreeViewRightClickService>(), selectedState.Object, Mock.Of<IDialogService>());
        ComponentSave original = new() { Name = "Button" };
        original.Categories.Add(new StateSaveCategory { Name = "ButtonCategory" });
        ComponentSave undoCopy = new() { Name = "Button" };
        undoCopy.Categories.Add(new StateSaveCategory { Name = "ButtonCategory" });
        viewModel.RefreshTo(original, selectedState.Object, new ObjectFinder());
        viewModel.Categories.Single().IsExpanded = true;

        viewModel.RefreshTo(undoCopy, selectedState.Object, new ObjectFinder());

        viewModel.Categories.Single().Data.ShouldBeSameAs(undoCopy.Categories[0]);
        viewModel.Categories.Single().IsExpanded.ShouldBeTrue();
    }
}
