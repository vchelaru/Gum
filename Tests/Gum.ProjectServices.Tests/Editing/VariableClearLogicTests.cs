using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

public class VariableClearLogicTests : BaseTestClass
{
    [Fact]
    public void ClearVariable_KeepsOnlyWhatAnEntryIsNeededFor()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "Label", "Text");
        StateSaveCategory size = EditingTestProject.AddCategory(hud, "Size", "Big");
        VariableSave width = new VariableSave { Name = "Width", Type = "float", Value = 100f };
        VariableSave exposed = new VariableSave { Name = "Label.Text", Type = "string", Value = "Hi", ExposedAsName = "LabelText" };
        VariableSave custom = new VariableSave { Name = "Score", Type = "int", Value = 7, IsCustomVariable = true };
        VariableSave height = new VariableSave { Name = "Height", Type = "float", Value = 50f };
        hud.GetDefaultStateOrThrow().Variables.AddRange(new[] { width, exposed, custom, height });
        VariableSave bigHeight = new VariableSave { Name = "Height", Type = "float", Value = 80f };
        size.States[0].Variables.Add(bigHeight);
        VariableClearLogic logic = new VariableClearLogic();

        logic.ClearVariable(hud, hud.GetDefaultStateOrThrow(), width, isPartOfCategory: false).Message.ShouldBeNull();
        logic.ClearVariable(hud, hud.GetDefaultStateOrThrow(), exposed, isPartOfCategory: false);
        logic.ClearVariable(hud, hud.GetDefaultStateOrThrow(), custom, isPartOfCategory: false);
        VariableClearResult categoryResult = logic.ClearVariable(hud, size.States[0], bigHeight, isPartOfCategory: true);

        hud.GetDefaultStateOrThrow().Variables.ShouldNotContain(width);
        exposed.SetsValue.ShouldBeFalse();
        exposed.Value.ShouldBeNull();
        hud.GetDefaultStateOrThrow().Variables.ShouldContain(exposed);
        custom.Value.ShouldBe(0);
        bigHeight.Value.ShouldBe(50f);
        size.States[0].Variables.ShouldContain(bigHeight);
        categoryResult.Message.ShouldBe("The variable \"Height\" is part of the category \"Size\" so it cannot be removed. Instead, the value has been set to the value in the default state");
    }

    [Fact]
    public void ClearVariable_InTheStateDefaultSelects_DoesNotTakeItsOwnValueBack()
    {
        // #9557: the default state shows the value of the state it selects.
        ComponentSave icon = EditingTestProject.AddComponent(Project, "Icon");
        icon.GetDefaultStateOrThrow().Variables.Add(new VariableSave { Name = "Height", Type = "float", Value = 10f, SetsValue = true });
        ComponentSave card = EditingTestProject.AddComponent(Project, "Card");
        EditingTestProject.AddInstance(card, "One", "Icon");
        StateSaveCategory look = EditingTestProject.AddCategory(card, "Look", "On", "Off");
        VariableSave onHeight = new VariableSave { Name = "One.Height", Type = "float", Value = 91f, SetsValue = true };
        VariableSave offHeight = new VariableSave { Name = "One.Height", Type = "float", Value = 5f, SetsValue = true };
        look.States[0].Variables.Add(onHeight);
        look.States[1].Variables.Add(offHeight);
        card.GetDefaultStateOrThrow().Variables.Add(new VariableSave { Name = "LookState", Type = "Look", Value = "On", SetsValue = true });
        VariableClearLogic logic = new VariableClearLogic();

        logic.ClearVariable(card, look.States[1], offHeight, isPartOfCategory: true);
        logic.ClearVariable(card, look.States[0], onHeight, isPartOfCategory: true);

        offHeight.Value.ShouldBe(91f);
        onHeight.Value.ShouldBe(10f);
    }

    [Fact]
    public void ClearVariable_InCategoryWhenTheDefaultEntryHasNoValue_InheritsANonNullableValue()
    {
        // #7662: an exposed variable's default entry holds null with SetsValue false; copying that null must not
        // leave the category state with Value null and SetsValue true.
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "Label", "Text");
        StateSaveCategory size = EditingTestProject.AddCategory(hud, "Size", "Big");
        hud.GetDefaultStateOrThrow().Variables.Add(
            new VariableSave { Name = "Label.Width", Type = "float", Value = null, SetsValue = false, ExposedAsName = "LabelWidth" });
        VariableSave bigWidth = new VariableSave { Name = "Label.Width", Type = "float", Value = 80f, SetsValue = true, ExposedAsName = "LabelWidth" };
        size.States[0].Variables.Add(bigWidth);

        new VariableClearLogic().ClearVariable(hud, size.States[0], bigWidth, isPartOfCategory: true);

        size.States[0].Variables.ShouldContain(bigWidth);
        bigWidth.Value.ShouldBeNull();
        bigWidth.SetsValue.ShouldBeFalse();
    }

    [Fact]
    public void ClearVariable_InCategoryOnAnEnumWithNoValue_RecognizesTheEnumFromTheRootStandard()
    {
        // #7662: the entry holds no enum value to recognize the type by, so the root standard's default does.
        Project.StandardElements.Single(item => item.Name == "Text").DefaultState!.Variables.Add(new VariableSave
        {
            Name = "HorizontalAlignment", Type = "HorizontalAlignment", Value = global::RenderingLibrary.Graphics.HorizontalAlignment.Left
        });
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        EditingTestProject.AddInstance(hud, "Label", "Text");
        StateSaveCategory size = EditingTestProject.AddCategory(hud, "Size", "Big");
        hud.GetDefaultStateOrThrow().Variables.Add(new VariableSave
        {
            Name = "Label.HorizontalAlignment", Type = "HorizontalAlignment", Value = null, SetsValue = false, ExposedAsName = "LabelAlignment"
        });
        VariableSave bigAlignment = new VariableSave
        {
            Name = "Label.HorizontalAlignment", Type = "HorizontalAlignment", Value = null, SetsValue = true, ExposedAsName = "LabelAlignment"
        };
        size.States[0].Variables.Add(bigAlignment);

        new VariableClearLogic().ClearVariable(hud, size.States[0], bigAlignment, isPartOfCategory: true);

        bigAlignment.Value.ShouldBeNull();
        bigAlignment.SetsValue.ShouldBeFalse();
    }
}
