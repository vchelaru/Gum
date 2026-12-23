using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.ParentPlugin;
using Gum.ToolStates;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests.Plugins;

public class MainParentPluginTests : BaseTestClass
{
    [Fact]
    public void VariableSet_PutsARefusedParentBackInTheStateHoldingIt_NotInTheSelectedState()
    {
        ComponentSave card = new ComponentSave { Name = "Card" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = card };
        StateSave big = new StateSave { Name = "Big", ParentContainer = card };
        StateSaveCategory sizes = new StateSaveCategory { Name = "Sizes" };
        sizes.States.Add(big);
        card.States.Add(defaultState);
        card.Categories.Add(sizes);
        InstanceSave front = new InstanceSave { Name = "Front", BaseType = "Container", ParentContainer = card };
        card.Instances.Add(front);
        card.Instances.Add(new InstanceSave { Name = "Back", BaseType = "Container", ParentContainer = card });
        defaultState.SetValue("Back.ContainedType", "Sprite", "string");
        defaultState.SetValue("Front.Parent", "Back", "string");
        GumProjectSave project = new GumProjectSave();
        project.Components.Add(card);
        ObjectFinder.Self.GumProjectSave = project;
        Mock<ISelectedState> selectedState = new Mock<ISelectedState>();
        selectedState.Setup(state => state.SelectedElement).Returns(card);
        selectedState.Setup(state => state.SelectedStateSave).Returns(big);
        MainParentPlugin plugin = new MainParentPlugin(selectedState.Object) { GuiCommands = Mock.Of<IGuiCommands>() };
        plugin.StartUp();

        plugin.CallVariableSet(card, front, "Parent", oldValue: null);

        defaultState.GetValue("Front.Parent").ShouldBeNull();
        big.Variables.ShouldBeEmpty();
    }
}
