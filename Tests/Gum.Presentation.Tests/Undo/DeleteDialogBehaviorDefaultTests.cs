using System;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests.Undo;

/// <summary>Deleting a component names the behaviors that use it as their default (#9469).</summary>
public class DeleteDialogBehaviorDefaultTests : DeleteUndoTestBase
{
    private string DeleteAndReadMessage()
    {
        string message = "";
        ConfirmDelete = false;
        DeleteDialog.Setup(x => x.ShowDeleteDialog(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Array>()))
            .Callback<string, string, Array>((first, second, _) => message = first + "\n" + second)
            .Returns(() => Mock.Of<Gum.Services.Dialogs.IDeleteDialogResult>(result => result.Result == false));
        EditCommands.DeleteSelection();
        return message;
    }

    [Fact]
    public void DeletingAComponent_ListsTheBehaviorsItIsTheDefaultOf_InTheBehaviorOrInTheProjectsOverride()
    {
        ComponentSave toggle = AddComponent("Controls/Toggle");
        AddBehavior("ToggleBehavior").DefaultImplementation = "Controls/Toggle";
        AddBehavior("SwitchBehavior");
        Project.BehaviorReferences.Single(item => item.Name == "SwitchBehavior").DefaultImplementationOverride = "Controls/Toggle";
        AddBehavior("ButtonBehavior").DefaultImplementation = "Controls/Button";
        Select(toggle);

        string message = DeleteAndReadMessage();

        message.ShouldContain("The following behaviors will lose their default implementation:\n• ToggleBehavior\n• SwitchBehavior");
        message.ShouldNotContain("ButtonBehavior");
    }

    [Fact]
    public void DeletingAScreenThatSharesTheName_ListsNoBehavior()
    {
        ScreenSave screen = AddScreen("Toggle");
        AddBehavior("ToggleBehavior").DefaultImplementation = "Toggle";
        Select(screen);

        DeleteAndReadMessage().ShouldNotContain("ToggleBehavior");
    }

    [Fact]
    public void ABehaviorInTheSameDelete_IsNotListedAsLosingItsDefault()
    {
        ComponentSave toggle = AddComponent("Toggle");
        BehaviorSave behavior = AddBehavior("ToggleBehavior");
        behavior.DefaultImplementation = "Toggle";
        SelectTreeNodes(toggle, behavior);
        Select(toggle);

        DeleteAndReadMessage().ShouldNotContain("default implementation");
    }
}
