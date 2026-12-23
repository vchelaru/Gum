using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using MonoGameGum.Tests.Forms;
using Shouldly;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// States of a visual built from a project that reach past the visual's own element: a state that picks a state of
/// an instance, directly or through an exposed variable, and a category owned by a base two levels up.
/// </summary>
public class NestedCategoryStateApplyTests : BeginnerDriverTestBase
{
    private readonly GumProjectSave _project;

    public NestedCategoryStateApplyTests()
    {
        _project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(_project);
        ObjectFinder.Self.GumProjectSave = _project;
        StandardRuntimeRegistrations.Register();
    }

    [Fact]
    public void ApplyState_CategoryStatePickingAnInstanceState_AppliesTheInstanceStatesValues()
    {
        ComponentSave button = AddButtonWithIcon();
        GraphicalUiElement visual = button.ToGraphicalUiElement();
        GraphicalUiElement icon = Child(visual, "Icon");
        SpriteRuntime sprite = (SpriteRuntime)Child(icon, "IconSprite");

        visual.ApplyState("ButtonCategory", "Disabled");

        sprite.Red.ShouldBe(128);
        icon.GetAppliedState("ColorCategory").ShouldBe("Gray");

        visual.ApplyState("ButtonCategory", "Enabled");

        sprite.Red.ShouldBe(200);
        icon.GetAppliedState("ColorCategory").ShouldBe("White");
    }

    [Fact]
    public void FormsButton_StatesPickingAnInstanceState_ChangeTheInstanceWithEachInteraction()
    {
        InteractiveGue visual = (InteractiveGue)AddButtonWithIcon().ToGraphicalUiElement();
        SpriteRuntime sprite = (SpriteRuntime)Child(Child(visual, "Icon"), "IconSprite");
        Button button = AddToRoot(new Button(visual), "IconButton");
        Driver.MoveTo(400, 400);
        sprite.Red.ShouldBe(200);

        Driver.MoveTo("IconButton");
        sprite.Red.ShouldBe(90);

        button.IsEnabled = false;
        sprite.Red.ShouldBe(128);
    }

    [Fact]
    public void ApplyState_ThreeLevelsOfPickedStates_ReachesTheInnermostInstance()
    {
        ComponentSave card = AddComponent("Card");
        SetState(card, "CardCategory", "HighlightedOff", "Width", 40f);
        ComponentSave look = AddComponent("Look");
        AddInstance(look, "Background", "Card");
        SetState(look, "LookCategory", "Hover", "Background.CardCategoryState", "HighlightedOff");
        ComponentSave outer = AddComponent("Outer");
        AddInstance(outer, "Look", "Look");
        SetState(outer, "ButtonCategory", "Highlighted", "Look.LookCategoryState", "Hover");
        GraphicalUiElement visual = outer.ToGraphicalUiElement();

        visual.ApplyState("ButtonCategory", "Highlighted");

        GraphicalUiElement lookVisual = Child(visual, "Look");
        GraphicalUiElement background = Child(lookVisual, "Background");
        background.Width.ShouldBe(40f);
        visual.GetAppliedState("ButtonCategory").ShouldBe("Highlighted");
        lookVisual.GetAppliedState("LookCategory").ShouldBe("Hover");
        background.GetAppliedState("CardCategory").ShouldBe("HighlightedOff");
    }

    // Bar's Default picks ArrowDown through the variable IconButton exposes, its Horizontal state picks ArrowUp.
    [Fact]
    public void ExposedCategoryVariable_SetOnAnInstance_AppliesTheInnerInstancesState()
    {
        ComponentSave icon = AddComponent("Icon");
        AddInstance(icon, "IconSprite", "Sprite");
        SetState(icon, "IconCategory", "ArrowUp", "IconSprite.TextureLeft", 3);
        SetState(icon, "IconCategory", "ArrowDown", "IconSprite.TextureLeft", 16);
        ComponentSave iconButton = AddComponent("IconButton");
        AddInstance(iconButton, "Icon", "Icon");
        iconButton.DefaultState!.Variables.Add(new VariableSave
        {
            Name = "Icon.IconCategoryState", Type = "IconCategory", Value = "ArrowUp", SetsValue = true, ExposedAsName = "IconCategory",
        });
        ComponentSave bar = AddComponent("Bar");
        AddInstance(bar, "Down", "IconButton");
        bar.DefaultState!.SetValue("Down.IconCategory", "ArrowDown", "IconCategory");
        SetState(bar, "OrientationCategory", "Horizontal", "Down.IconCategory", "ArrowUp");

        GraphicalUiElement visual = bar.ToGraphicalUiElement();

        GraphicalUiElement down = Child(visual, "Down");
        GraphicalUiElement innerIcon = Child(down, "Icon");
        SpriteRuntime sprite = (SpriteRuntime)Child(innerIcon, "IconSprite");
        sprite.TextureLeft.ShouldBe(16);
        innerIcon.GetAppliedState("IconCategory").ShouldBe("ArrowDown");

        visual.ApplyState("OrientationCategory", "Horizontal");
        sprite.TextureLeft.ShouldBe(3);
        innerIcon.GetAppliedState("IconCategory").ShouldBe("ArrowUp");

        down.SetProperty("IconCategory", "ArrowDown");
        sprite.TextureLeft.ShouldBe(16);
    }

    [Fact]
    public void ApplyState_GrandparentCategoryOnThirdLevel_AppliesToTheGrandparentsInstance()
    {
        GraphicalUiElement visual = AddThreeLevelToggle().ToGraphicalUiElement();
        GraphicalUiElement background = Child(visual, "Background");
        GraphicalUiElement icon = Child(visual, "Icon");
        background.Width.ShouldBe(111f);

        visual.ApplyState("ToggleCategory", "EnabledOn");

        background.Width.ShouldBe(50f);
        icon.Width.ShouldBe(9f);
        visual.GetAppliedState("ToggleCategory").ShouldBe("EnabledOn");

        visual.ApplyState("ToggleCategory", "EnabledOff");

        background.Width.ShouldBe(20f);
        icon.Width.ShouldBe(9f);
    }

    [Fact]
    public void FormsToggleButton_GrandparentCategoryOnThirdLevel_FollowsIsChecked()
    {
        InteractiveGue visual = (InteractiveGue)AddThreeLevelToggle().ToGraphicalUiElement();
        ToggleButton toggle = new ToggleButton(visual);
        Child(visual, "Background").Width.ShouldBe(20f);

        toggle.IsChecked = true;

        visual.GetAppliedState("ToggleCategory").ShouldBe("EnabledOn");
        Child(visual, "Background").Width.ShouldBe(50f);
        Child(visual, "Icon").Width.ShouldBe(9f);
    }

    // Each ButtonCategory state picks a color state of the Icon instance.
    private ComponentSave AddButtonWithIcon()
    {
        ComponentSave icon = AddComponent("Icon");
        AddInstance(icon, "IconSprite", "Sprite");
        SetState(icon, "ColorCategory", "White", "IconSprite.Red", 200);
        SetState(icon, "ColorCategory", "Gray", "IconSprite.Red", 128);
        SetState(icon, "ColorCategory", "Accent", "IconSprite.Red", 90);
        ComponentSave button = AddComponent("Button");
        AddInstance(button, "Icon", "Icon");
        SetState(button, "ButtonCategory", "Enabled", "Icon.ColorCategoryState", "White");
        SetState(button, "ButtonCategory", "Disabled", "Icon.ColorCategoryState", "Gray");
        SetState(button, "ButtonCategory", "Highlighted", "Icon.ColorCategoryState", "Accent");
        return button;
    }

    // Leaf : Middle : Grand. Grand owns ToggleCategory and Background, Middle adds Icon.
    private ComponentSave AddThreeLevelToggle()
    {
        ComponentSave grand = AddComponent("Grand");
        AddInstance(grand, "Background", "Container");
        AddInstance(grand, "Label", "Container");
        SetState(grand, "ToggleCategory", "EnabledOn", "Background.Width", 50f);
        SetState(grand, "ToggleCategory", "EnabledOff", "Background.Width", 20f);
        ComponentSave middle = AddComponent("Middle", "Grand");
        AddInstance(middle, "Background", "Container", definedByBase: true);
        AddInstance(middle, "Icon", "Container");
        middle.DefaultState!.SetValue("Background.Width", 111f, "float");
        middle.DefaultState!.SetValue("Icon.Width", 7f, "float");
        ComponentSave leaf = AddComponent("Leaf", "Middle");
        AddInstance(leaf, "Background", "Container", definedByBase: true);
        AddInstance(leaf, "Icon", "Container", definedByBase: true);
        leaf.DefaultState!.SetValue("Icon.Width", 9f, "float");
        return leaf;
    }

    private ComponentSave AddComponent(string name, string baseType = "Container")
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        _project.Components.Add(component);
        return component;
    }

    private static void AddInstance(ComponentSave owner, string name, string baseType, bool definedByBase = false) =>
        owner.Instances.Add(new InstanceSave { Name = name, BaseType = baseType, DefinedByBase = definedByBase, ParentContainer = owner });

    // Adds the state, and its category when it is the first of it, with one variable.
    private static void SetState(ComponentSave owner, string categoryName, string stateName, string variable, object value)
    {
        StateSaveCategory? category = owner.Categories.FirstOrDefault(item => item.Name == categoryName);
        if (category == null)
        {
            category = new StateSaveCategory { Name = categoryName };
            owner.Categories.Add(category);
        }
        StateSave state = new StateSave { Name = stateName, ParentContainer = owner };
        state.Variables.Add(new VariableSave
        {
            Name = variable, Type = value is float ? "float" : value is int ? "int" : "string", Value = value, SetsValue = true,
        });
        category.States.Add(state);
    }

    private static GraphicalUiElement Child(GraphicalUiElement visual, string name) =>
        visual.GetGraphicalUiElementByName(name).ShouldNotBeNull();
}
