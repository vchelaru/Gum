using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Managers;
using Shouldly;

namespace Gum.Presentation.Tests.Undo;

/// <summary>Deleting a component names the behaviors that use it as their default (#9469).</summary>
public class DeleteDialogBehaviorDefaultTests : DeleteUndoTestBase
{
    private string MessageFor(params object[] objectsToDelete) =>
        ((DeleteLogic)Mocker.Get<IDeleteLogic>()).BuildDeleteDialogMessage(objectsToDelete, null);

    [Fact]
    public void DeletingAComponent_ListsTheBehaviorsItIsTheDefaultOf_InTheBehaviorOrInTheProjectsOverride()
    {
        ComponentSave toggle = AddComponent("Controls/Toggle");
        AddBehavior("ToggleBehavior").DefaultImplementation = "Controls/Toggle";
        AddBehavior("SwitchBehavior");
        Project.BehaviorReferences.Single(item => item.Name == "SwitchBehavior").DefaultImplementationOverride = "Controls/Toggle";
        AddBehavior("ButtonBehavior").DefaultImplementation = "Controls/Button";

        string message = MessageFor(toggle);

        message.ShouldContain("The following behaviors will lose their default implementation:\n• ToggleBehavior\n• SwitchBehavior");
        message.ShouldNotContain("ButtonBehavior");
    }

    [Fact]
    public void DeletingAScreenThatSharesTheName_ListsNoBehavior()
    {
        ScreenSave screen = AddScreen("Toggle");
        AddBehavior("ToggleBehavior").DefaultImplementation = "Toggle";

        MessageFor(screen).ShouldNotContain("ToggleBehavior");
    }

    [Fact]
    public void ABehaviorInTheSameDelete_IsNotListedAsLosingItsDefault()
    {
        ComponentSave toggle = AddComponent("Toggle");
        BehaviorSave behavior = AddBehavior("ToggleBehavior");
        behavior.DefaultImplementation = "Toggle";

        MessageFor(toggle, behavior).ShouldNotContain("default implementation");
    }
}
