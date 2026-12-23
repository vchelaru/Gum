using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

public class StateRemovalLogicTests : BaseTestClass
{
    private static StateRemovalLogic CreateLogic() =>
        new StateRemovalLogic(EditingTestProject.CreateReferenceFinder(), new ObjectFinderProjectProvider());

    [Fact]
    public void RemoveState_RemovesItAndTheValuesThatSetIt()
    {
        ComponentSave button = EditingTestProject.AddComponent(Project, "Button");
        StateSaveCategory visibility = EditingTestProject.AddCategory(button, "Visibility", "Shown", "Hidden");
        StateSave hidden = visibility.States[1];
        ScreenSave game = EditingTestProject.AddScreen(Project, "Game");
        EditingTestProject.AddInstance(game, "OkButton", "Button");
        EditingTestProject.AddInstance(game, "CancelButton", "Button");
        VariableSave setsHidden = new VariableSave { Name = "OkButton.VisibilityState", Type = "Visibility", Value = "Hidden" };
        VariableSave setsShown = new VariableSave { Name = "CancelButton.VisibilityState", Type = "Visibility", Value = "Shown" };
        game.GetDefaultStateOrThrow().Variables.Add(setsHidden);
        game.GetDefaultStateOrThrow().Variables.Add(setsShown);

        IReadOnlyList<RemovedVariable> removed = CreateLogic().RemoveState(hidden, button);

        visibility.States.Select(item => item.Name).ShouldBe(new[] { "Shown" });
        game.GetDefaultStateOrThrow().Variables.ShouldBe(new[] { setsShown });
        removed.ShouldHaveSingleItem().ShouldBe(new RemovedVariable(game, game.GetDefaultStateOrThrow(), setsHidden));
    }

    [Fact]
    public void RemoveCategory_RemovesItAndTheValuesThatSetItsStates()
    {
        ComponentSave button = EditingTestProject.AddComponent(Project, "Button");
        StateSaveCategory visibility = EditingTestProject.AddCategory(button, "Visibility", "Shown", "Hidden");
        VariableSave ownSelector = new VariableSave { Name = "VisibilityState", Type = "Visibility", Value = "Shown" };
        button.GetDefaultStateOrThrow().Variables.Add(ownSelector);
        ScreenSave game = EditingTestProject.AddScreen(Project, "Game");
        EditingTestProject.AddInstance(game, "OkButton", "Button");
        VariableSave instanceValue = new VariableSave { Name = "OkButton.VisibilityState", Type = "Visibility", Value = "Hidden" };
        game.GetDefaultStateOrThrow().Variables.Add(instanceValue);

        IReadOnlyList<RemovedVariable> removed = CreateLogic().RemoveCategory(visibility, button);

        button.Categories.ShouldBeEmpty();
        button.GetDefaultStateOrThrow().Variables.ShouldBeEmpty();
        game.GetDefaultStateOrThrow().Variables.ShouldBeEmpty();
        removed.Select(item => item.Variable).ShouldBe(new[] { instanceValue, ownSelector }, ignoreOrder: true);
    }

    /// <summary>A value on an instance inside an instance has no row in the tool, so nobody could remove one left behind.</summary>
    [Fact]
    public void RemoveCategory_ValuesOnNestedInstances_RemovesOnlyThoseOfItsOwnType()
    {
        ComponentSave badge = EditingTestProject.AddComponent(Project, "Badge");
        EditingTestProject.AddCategory(badge, "Mode", "On");
        ComponentSave card = EditingTestProject.AddComponent(Project, "Card");
        StateSaveCategory mode = EditingTestProject.AddCategory(card, "Mode", "On");
        EditingTestProject.AddInstance(card, "Corner", "Badge");
        EditingTestProject.AddComponent(Project, "Big", "Card");
        EditingTestProject.AddComponent(Project, "Huge", "Big");
        ComponentSave panel = EditingTestProject.AddComponent(Project, "Panel");
        EditingTestProject.AddInstance(panel, "Inner", "Huge");
        ScreenSave game = EditingTestProject.AddScreen(Project, "Game");
        EditingTestProject.AddInstance(game, "Side", "Panel");
        EditingTestProject.AddInstance(game, "Plain", "Card");
        StateSave wide = EditingTestProject.AddCategory(game, "Size", "Wide").States[0];
        VariableSave nested = new VariableSave { Name = "Side.Inner.ModeState", Type = "Mode", Value = "On" };
        VariableSave badgeValue = new VariableSave { Name = "Plain.Corner.ModeState", Type = "Mode", Value = "On" };
        wide.Variables.Add(nested);
        wide.Variables.Add(badgeValue);

        IReadOnlyList<RemovedVariable> removed = CreateLogic().RemoveCategory(mode, card);

        wide.Variables.ShouldBe(new[] { badgeValue });
        removed.ShouldHaveSingleItem().ShouldBe(new RemovedVariable(game, wide, nested));
    }

    [Fact]
    public void GetWhyCannotRemove_DefaultStateOrWhatABehaviorNeeds_ExplainsWhy()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "ButtonBehavior" };
        behavior.Categories.Add(new StateSaveCategory { Name = "ButtonCategory", States = { new StateSave { Name = "Pushed" } } });
        Project.Behaviors.Add(behavior);
        ComponentSave button = EditingTestProject.AddComponent(Project, "Button");
        button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ButtonBehavior" });
        StateSaveCategory buttonCategory = EditingTestProject.AddCategory(button, "ButtonCategory", "Pushed", "Extra");
        StateSaveCategory looks = EditingTestProject.AddCategory(button, "Looks", "Plain");
        StateRemovalLogic logic = CreateLogic();

        logic.GetWhyCannotRemoveState(button.GetDefaultStateOrThrow(), button)
            .ShouldBe("This state cannot be removed because it is the default state.");
        logic.GetWhyCannotRemoveState(buttonCategory.States[0], button)
            .ShouldBe("The state \"Pushed\" cannot be removed because it is needed by the behavior \"ButtonBehavior\"");
        logic.GetWhyCannotRemoveState(buttonCategory.States[1], button).ShouldBeNull();
        logic.GetWhyCannotRemoveCategory(buttonCategory, button)
            .ShouldBe("The category \"ButtonCategory\" cannot be removed because it is needed by the behavior \"ButtonBehavior\"");
        logic.GetWhyCannotRemoveCategory(looks, button).ShouldBeNull();
    }

    [Fact]
    public void GetWhyCannotRemoveState_TwoBehaviorsNeedIt_ListsBoth()
    {
        foreach (string behaviorName in new[] { "ButtonBehavior", "ToggleBehavior" })
        {
            BehaviorSave behavior = new BehaviorSave { Name = behaviorName };
            behavior.Categories.Add(new StateSaveCategory { Name = "ButtonCategory", States = { new StateSave { Name = "Pushed" } } });
            Project.Behaviors.Add(behavior);
        }
        ComponentSave button = EditingTestProject.AddComponent(Project, "Button");
        button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ButtonBehavior" });
        button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ToggleBehavior" });
        StateSaveCategory buttonCategory = EditingTestProject.AddCategory(button, "ButtonCategory", "Pushed");

        CreateLogic().GetWhyCannotRemoveState(buttonCategory.States[0], button)
            .ShouldBe("The state \"Pushed\" cannot be removed because it is needed by the following behavior(s):\nButtonBehavior\nToggleBehavior");
    }

}
