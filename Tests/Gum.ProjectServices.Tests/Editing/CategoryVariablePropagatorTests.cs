using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

public class CategoryVariablePropagatorTests : BaseTestClass
{
    [Fact]
    public void PropagateAllVariablesInCategory_FillsSiblingStatesAndReportsEachAddition()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        hud.DefaultState!.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 10f, SetsValue = true });
        StateSaveCategory category = new StateSaveCategory { Name = "Size" };
        StateSave normal = new StateSave { Name = "Normal", ParentContainer = hud };
        StateSave big = new StateSave { Name = "Big", ParentContainer = hud };
        big.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 50f, SetsValue = true });
        category.States.Add(normal);
        category.States.Add(big);
        hud.Categories.Add(category);

        IReadOnlyList<PropagatedVariable> added = new CategoryVariablePropagator().PropagateAllVariablesInCategory(hud, category);

        normal.GetValue("Width").ShouldBe(10f);
        big.GetValue("Width").ShouldBe(50f);
        added.Count.ShouldBe(1);
        added[0].State.ShouldBe(normal);
        added[0].Name.ShouldBe("Width");
    }

    [Fact]
    public void PropagateVariablesInCategory_ExistingEntryWithNoValue_GetsTheDefaultValue()
    {
        // #7662: an existing entry that held null with SetsValue false must not become Value null with SetsValue true.
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        hud.DefaultState!.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 10f, SetsValue = true });
        StateSaveCategory category = new StateSaveCategory { Name = "Size" };
        StateSave big = new StateSave { Name = "Big", ParentContainer = hud };
        VariableSave bigWidth = new VariableSave { Name = "Width", Type = "float", Value = null, SetsValue = false };
        big.Variables.Add(bigWidth);
        category.States.Add(big);
        hud.Categories.Add(category);

        new CategoryVariablePropagator().PropagateVariablesInCategory("Width", hud, category.States);

        bigWidth.Value.ShouldBe(10f);
        bigWidth.SetsValue.ShouldBeTrue();
    }

    [Fact]
    public void CompleteEditedCategories_FillsOnlyTheCategoryWhoseStateChanged()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        hud.DefaultState!.SetValue("Width", 10f, "float");
        hud.DefaultState!.SetValue("Height", 20f, "float");
        StateSaveCategory edited = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        edited.States[1].SetValue("Width", 50f, "float");
        StateSaveCategory untouched = EditingTestProject.AddCategory(hud, "Other", "On", "Off");
        untouched.States[0].SetValue("Width", 70f, "float");
        List<StateSaveCategory> before = hud.Categories.Select(category => category.Clone()).ToList();
        // A rename changes no value.
        untouched.Name = "Renamed";
        untouched.States[0].Name = "Renamed";

        edited.States[0].SetValue("Height", 5f, "float");
        IReadOnlyList<PropagatedVariable> added = new CategoryVariablePropagator().CompleteEditedCategories(hud, before);

        added.Select(addition => $"{addition.State.Name}.{addition.Name}").ShouldBe(new[] { "Normal.Width", "Big.Height" }, ignoreOrder: true);
        edited.States[0].GetValue("Width").ShouldBe(10f);
        edited.States[1].GetValue("Height").ShouldBe(20f);
        untouched.States[1].Variables.ShouldBeEmpty();
    }

    [Fact]
    public void CompleteEditedCategories_CompleteCategory_KeepsEveryValueButTheEditedOne()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        hud.DefaultState!.SetValue("Width", 10f, "float");
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Normal", "Big");
        category.States[0].SetValue("Width", 30f, "float");
        category.States[1].SetValue("Width", 50f, "float");
        List<StateSaveCategory> before = hud.Categories.Select(item => item.Clone()).ToList();

        category.States[0].SetValue("Width", 35f, "float");
        IReadOnlyList<PropagatedVariable> added = new CategoryVariablePropagator().CompleteEditedCategories(hud, before);

        added.ShouldBeEmpty();
        category.States[0].Variables.ShouldHaveSingleItem().Value.ShouldBe(35f);
        category.States[1].Variables.ShouldHaveSingleItem().Value.ShouldBe(50f);
    }
}
