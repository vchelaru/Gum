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

    [Fact]
    public void AskRemoveVariablesFromAllStatesInCategory_Confirmed_RemovesEveryNameFromEveryStateUnderOneConfirmationAndLock()
    {
        StateSaveCategory coloring = new StateSaveCategory { Name = "Coloring" };
        StateSave red = new StateSave { Name = "RedState" };
        red.Variables.Add(new VariableSave { Name = "Inner.Red", Type = "int", Value = 255 });
        red.Variables.Add(new VariableSave { Name = "Inner.Alpha", Type = "int", Value = 100 });
        StateSave greenBlue = new StateSave { Name = "GreenBlueState" };
        greenBlue.Variables.Add(new VariableSave { Name = "Inner.Green", Type = "int", Value = 1 });
        greenBlue.Variables.Add(new VariableSave { Name = "Inner.Blue", Type = "int", Value = 2 });
        StateSave untouched = new StateSave { Name = "Untouched" };
        untouched.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 5f });
        coloring.States.AddRange(new[] { red, greenBlue, untouched });
        Mock<IDialogService> dialogService = new();
        string? shownMessage = null;
        dialogService.Setup(item => item.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()))
            .Callback<string, string, MessageDialogStyle?>((message, _, _) => shownMessage = message)
            .Returns(MessageDialogResult.Affirmative);
        Mock<IPluginManager> pluginManager = new();
        Mock<IUndoManager> undoManager = new();
        VariableInCategoryPropagationLogic logic = new(
            undoManager.Object,
            new Mock<IGuiCommands>().Object,
            new Mock<IFileCommands>().Object,
            dialogService.Object,
            pluginManager.Object,
            new Gum.ProjectServices.Editing.CategoryVariablePropagator());

        logic.AskRemoveVariablesFromAllStatesInCategory("Inner.Color", new[] { "Inner.Red", "Inner.Green", "Inner.Blue" }, coloring);

        dialogService.Verify(item => item.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()), Times.Once);
        shownMessage.ShouldNotBeNull();
        shownMessage.ShouldContain("Inner.Color");
        shownMessage.ShouldContain("RedState");
        shownMessage.ShouldContain("GreenBlueState");
        shownMessage.ShouldNotContain("Untouched");
        undoManager.Verify(item => item.RequestLock(), Times.Once);
        red.Variables.Select(variable => variable.Name).ShouldBe(new[] { "Inner.Alpha" });
        greenBlue.Variables.ShouldBeEmpty();
        untouched.Variables.Single().Name.ShouldBe("Width");
        pluginManager.Verify(item => item.VariableRemovedFromCategory("Inner.Red", coloring), Times.Once);
        pluginManager.Verify(item => item.VariableRemovedFromCategory("Inner.Green", coloring), Times.Once);
        pluginManager.Verify(item => item.VariableRemovedFromCategory("Inner.Blue", coloring), Times.Once);
    }

    [Fact]
    public void AskRemoveVariablesFromAllStatesInCategory_Declined_RemovesNothing()
    {
        StateSaveCategory coloring = new StateSaveCategory { Name = "Coloring" };
        StateSave state = new StateSave { Name = "RedState" };
        state.Variables.Add(new VariableSave { Name = "Red", Type = "int", Value = 255 });
        state.Variables.Add(new VariableSave { Name = "Green", Type = "int", Value = 255 });
        state.Variables.Add(new VariableSave { Name = "Blue", Type = "int", Value = 255 });
        coloring.States.Add(state);
        Mock<IDialogService> dialogService = new();
        dialogService.Setup(item => item.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()))
            .Returns(MessageDialogResult.Negative);
        VariableInCategoryPropagationLogic logic = new(
            new Mock<IUndoManager>().Object,
            new Mock<IGuiCommands>().Object,
            new Mock<IFileCommands>().Object,
            dialogService.Object,
            new Mock<IPluginManager>().Object,
            new Gum.ProjectServices.Editing.CategoryVariablePropagator());

        logic.AskRemoveVariablesFromAllStatesInCategory("Color", new[] { "Red", "Green", "Blue" }, coloring);

        state.Variables.Count.ShouldBe(3);
    }
}
