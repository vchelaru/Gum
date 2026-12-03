using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Plugins;
using Gum.PropertyGridHelpers;
using Gum.Services.Dialogs;
using Gum.Undo;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// The X on a category's variable removes the variable (or variable list) from every state of the category.
/// </summary>
public class VariableInCategoryRemovalTests : BaseTestClass
{
    [Fact]
    public void AskRemoveVariableFromAllStatesInCategory_Confirmed_RemovesItFromEveryStateAndNotifiesPlugins()
    {
        StateSaveCategory size = new StateSaveCategory { Name = "Size" };
        StateSave small = new StateSave { Name = "Small" };
        small.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 100f });
        small.Variables.Add(new VariableSave { Name = "Height", Type = "float", Value = 10f });
        StateSave large = new StateSave { Name = "Large" };
        large.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 300f });
        StateSave listState = new StateSave { Name = "Listed" };
        listState.VariableLists.Add(new VariableListSave<string> { Name = "Width" });
        size.States.AddRange(new[] { small, large, listState });
        Mock<IDialogService> dialogService = new();
        dialogService.Setup(item => item.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()))
            .Returns(MessageDialogResult.Affirmative);
        Mock<IPluginManager> pluginManager = new();
        VariableInCategoryPropagationLogic logic = new(
            new Mock<IUndoManager>().Object,
            new Mock<IGuiCommands>().Object,
            new Mock<IFileCommands>().Object,
            dialogService.Object,
            pluginManager.Object,
            new Gum.ProjectServices.Editing.CategoryVariablePropagator());

        logic.AskRemoveVariableFromAllStatesInCategory("Width", size);

        size.States.ShouldAllBe(state => state.Variables.All(variable => variable.Name != "Width"));
        listState.VariableLists.ShouldBeEmpty();
        small.GetValue("Height").ShouldBe(10f);
        pluginManager.Verify(item => item.VariableRemovedFromCategory("Width", size), Times.Once);
    }
}
