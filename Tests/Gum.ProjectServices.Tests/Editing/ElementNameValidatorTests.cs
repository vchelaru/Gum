using Gum.DataTypes.Behaviors;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

public class ElementNameValidatorTests : BaseTestClass
{
    private sealed class FixedTopLevelNames : ITopLevelNameSource
    {
        public void FillTopLevelNames(ElementSave element, List<TopLevelName> names) =>
            names.Add(new TopLevelName("Blink", "Animation", new object()));
    }

    [Fact]
    public void IsInstanceNameValid_RejectsDuplicatesReservedNamesAndOtherSourcesNames()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        hud.Instances.Add(new InstanceSave { Name = "Counter1", BaseType = "Text", ParentContainer = hud });
        ElementNameValidator validator = new ElementNameValidator(new FixedTopLevelNames());

        validator.IsInstanceNameValid("counter1", null, hud, out string? duplicate).ShouldBeFalse();
        duplicate.ShouldNotBeNull();
        validator.IsInstanceNameValid("Width", null, hud, out _).ShouldBeFalse();
        validator.IsInstanceNameValid("Blink", null, hud, out _).ShouldBeFalse();
        validator.IsInstanceNameValid("Counter2", null, hud, out string? none).ShouldBeTrue();
        none.ShouldBeNull();
    }

    [Fact]
    public void ChangingOnlyTheCasing_IsValidForTheItemBeingRenamed()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        InstanceSave counter = new InstanceSave { Name = "Counter", BaseType = "Text", ParentContainer = hud };
        hud.Instances.Add(counter);
        StateSave open = new StateSave { Name = "Open", ParentContainer = hud };
        StateSaveCategory visibility = new StateSaveCategory { Name = "Visibility" };
        visibility.States.Add(open);
        hud.Categories.Add(visibility);
        VariableSave custom = new VariableSave { Name = "Score", Type = "int", IsCustomVariable = true };
        VariableSave exposed = new VariableSave { Name = "Counter.Text", Type = "string", ExposedAsName = "Label" };
        hud.DefaultState!.Variables.Add(custom);
        hud.DefaultState.Variables.Add(exposed);
        ComponentSave bigHud = EditingTestProject.AddComponent(Project, "BigHud", baseType: "Hud");
        bigHud.Instances.Add(new InstanceSave { Name = "Counter", BaseType = "Text", DefinedByBase = true, ParentContainer = bigHud });
        BehaviorSave behavior = new BehaviorSave { Name = "HudBehavior" };
        ElementNameValidator validator = new ElementNameValidator(null);

        validator.IsInstanceNameValid("COUNTER", counter, hud, out string? whyNot).ShouldBeTrue(whyNot);
        validator.IsStateNameValid("OPEN", visibility, open, out whyNot).ShouldBeTrue(whyNot);
        validator.IsCategoryNameValid("VISIBILITY", hud, out whyNot, visibility).ShouldBeTrue(whyNot);
        validator.IsVariableNameValid("SCORE", hud, custom, out whyNot).ShouldBeTrue(whyNot);
        validator.IsVariableNameValid("LABEL", hud, exposed, out whyNot).ShouldBeTrue(whyNot);
        validator.IsElementNameValid("HUD", null, hud, out whyNot).ShouldBeTrue(whyNot);
        new NameRules().IsBehaviorNameValid("HUDBEHAVIOR", behavior, new[] { behavior }, out whyNot).ShouldBeTrue(whyNot);
    }

    [Fact]
    public void IsVariableNameValid_RejectsAFormsPropertyNameOfTheElementsBehaviors()
    {
        BehaviorSave behavior = new BehaviorSave { Name = "SliderBehavior" };
        behavior.FormsProperties.Add(new VariableSave { Name = "Minimum", Type = "double" });
        Project.Behaviors.Add(behavior);
        ComponentSave slider = EditingTestProject.AddComponent(Project, "Slider");
        slider.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "SliderBehavior" });
        ComponentSave fancy = EditingTestProject.AddComponent(Project, "Fancy", baseType: "Slider");
        ComponentSave plain = EditingTestProject.AddComponent(Project, "Plain");
        ElementNameValidator validator = new ElementNameValidator(null);

        validator.IsVariableNameValid("Minimum", fancy, null, out string? whyNotValid).ShouldBeFalse();
        whyNotValid.ShouldContain("already used");
        validator.IsVariableNameValid("Minimum", plain, null, out _).ShouldBeTrue();
    }

    [Fact]
    public void IsVariableNameValid_IgnoresAnExposedNameStoredOnlyInACategoryState()
    {
        // Instances list only the default state's exposures, so one found only in a category state must not
        // block exposing the variable in the default state (#9447).
        ComponentSave buttonIcon = EditingTestProject.AddComponent(Project, "ButtonIcon");
        buttonIcon.Instances.Add(new InstanceSave { Name = "Icon", BaseType = "Container", ParentContainer = buttonIcon });
        buttonIcon.DefaultState!.Variables.Add(new VariableSave
        {
            Name = "Icon.IconCategoryState", Type = "IconCategory", ExposedAsName = "IconCategory", SetsValue = false
        });
        StateSaveCategory buttonCategory = new StateSaveCategory { Name = "ButtonCategory" };
        StateSave enabled = new StateSave { Name = "Enabled", ParentContainer = buttonIcon };
        enabled.Variables.Add(new VariableSave
        {
            Name = "Icon.ColorCategoryState", Type = "ColorCategory", ExposedAsName = "IconColor", SetsValue = true, Value = "White"
        });
        buttonCategory.States.Add(enabled);
        buttonIcon.Categories.Add(buttonCategory);
        ElementNameValidator validator = new ElementNameValidator(topLevelNameSource: null);

        validator.IsVariableNameValid("IconColor", buttonIcon, null, out string? whyNotValid).ShouldBeTrue(whyNotValid);
        validator.IsVariableNameValid("IconCategory", buttonIcon, null, out _).ShouldBeFalse();
    }

    [Fact]
    public void IsElementNameValid_RejectsAnExistingComponentInTheSameFolder()
    {
        EditingTestProject.AddComponent(Project, "Controls/Counter");
        ElementNameValidator validator = new ElementNameValidator(topLevelNameSource: null);

        validator.IsElementNameValid("Counter", "Controls", null, out _).ShouldBeFalse();
        validator.IsElementNameValid("Counter", null, null, out _).ShouldBeTrue();
    }

    [Fact]
    public void IsCategoryAndStateNameValid_RejectDuplicates()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        StateSaveCategory size = new StateSaveCategory { Name = "Size" };
        size.States.Add(new StateSave { Name = "Big" });
        hud.Categories.Add(size);
        ElementNameValidator validator = new ElementNameValidator(topLevelNameSource: null);

        validator.IsCategoryNameValid("Size", hud, out _).ShouldBeFalse();
        validator.IsStateNameValid("Big", size, null, out _).ShouldBeFalse();
        validator.IsStateNameValid("Small", size, null, out _).ShouldBeTrue();
    }

    [Theory]
    [InlineData("Button")]
    [InlineData("IconButton")]
    [InlineData("FancyIconButton")]
    public void IsCategoryNameValid_NamesTheElementThatOwnsTheCategory(string elementName)
    {
        ComponentSave button = EditingTestProject.AddComponent(Project, "Button");
        EditingTestProject.AddCategory(button, "ButtonCategory");
        EditingTestProject.AddComponent(Project, "IconButton", baseType: "Button");
        EditingTestProject.AddComponent(Project, "FancyIconButton", baseType: "IconButton");
        ComponentSave element = Project.Components.Single(item => item.Name == elementName);
        ElementNameValidator validator = new ElementNameValidator(topLevelNameSource: null);

        validator.IsCategoryNameValid("buttoncategory", element, out string? whyNotValid).ShouldBeFalse();

        whyNotValid.ShouldBe("A category with the name \"ButtonCategory\" is already defined in \"Button\"");
    }

    [Fact]
    public void IsCategoryNameValid_RejectsDefault_WhenAddingOrRenaming()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        StateSaveCategory size = new StateSaveCategory { Name = "Size" };
        hud.Categories.Add(size);
        BehaviorSave behavior = new BehaviorSave { Name = "ButtonBehavior" };
        ElementNameValidator validator = new ElementNameValidator(topLevelNameSource: null);

        validator.IsCategoryNameValid("Default", hud, out string? whyNotValid).ShouldBeFalse();
        whyNotValid.ShouldContain("Default");
        validator.IsCategoryNameValid("default", hud, out _).ShouldBeFalse();
        validator.IsCategoryNameValid("Default", hud, out _, categoryToIgnore: size).ShouldBeFalse();
        validator.IsCategoryNameValid("Default", behavior, out _).ShouldBeFalse();
        validator.IsCategoryNameValid("Defaults", hud, out _).ShouldBeTrue();
        validator.IsCategoryNameValid("Size", hud, out _, categoryToIgnore: size).ShouldBeTrue();
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("BaseType")]
    [InlineData("Locked")]
    [InlineData("IsSlot")]
    [InlineData("name")]
    [InlineData("locked")]
    [InlineData("DefaultChildContainer")]
    public void IsVariableNameValid_RejectsABuiltInPropertyName(string name)
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        ElementNameValidator validator = new ElementNameValidator(topLevelNameSource: null);

        validator.IsVariableNameValid(name, hud, null, out string? whyNotValid).ShouldBeFalse();
        whyNotValid.ShouldContain(name);
        validator.IsVariableNameValid(name + "Text", hud, null, out _).ShouldBeTrue();
    }

    [Theory]
    [InlineData("Parent")]
    [InlineData("Width")]
    [InlineData("x")]
    [InlineData("Visible")]
    [InlineData("State")]
    public void IsVariableNameValid_RejectsAVariableTheElementsTypeDefines(string name)
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        ElementNameValidator validator = new ElementNameValidator(topLevelNameSource: null);

        validator.IsVariableNameValid(name, hud, null, out string? whyNotValid).ShouldBeFalse();
        whyNotValid.ShouldBe($"The variable name \"{name}\" is already used");
    }

    [Theory]
    [InlineData("Locked")]
    [InlineData("Speed")]
    public void IsVariableNameValid_AcceptsTheEditedVariablesOwnName(string name)
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        VariableSave edited = new VariableSave { Name = name, Type = "float", IsCustomVariable = true };
        hud.DefaultState.Variables.Add(edited);
        ElementNameValidator validator = new ElementNameValidator(topLevelNameSource: null);

        validator.IsVariableNameValid(name, hud, edited, out string? whyNotValid).ShouldBeTrue(whyNotValid);
        validator.IsVariableNameValid(name, hud, null, out _).ShouldBeFalse();
    }
}
