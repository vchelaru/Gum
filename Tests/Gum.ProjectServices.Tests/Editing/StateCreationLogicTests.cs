using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

public class StateCreationLogicTests : BaseTestClass
{
    private readonly StateCreationLogic _logic = new StateCreationLogic();

    [Fact]
    public void AddCategoryStateVariable_AddsSelectorOnce()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        StateSaveCategory category = _logic.AddCategory(hud, "Size");

        VariableSave? first = _logic.AddCategoryStateVariable(hud, category.Name);
        VariableSave? second = _logic.AddCategoryStateVariable(hud, category.Name);

        hud.Categories.ShouldBe(new[] { category });
        first.ShouldNotBeNull();
        first.Name.ShouldBe("SizeState");
        first.Type.ShouldBe("Size");
        second.ShouldBeNull();
        hud.DefaultState.Variables.Count(item => item.Name == "SizeState").ShouldBe(1);
    }

    [Fact]
    public void AddState_InCategory_SetsParentContainerAndInsertsAtIndex()
    {
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        StateSaveCategory category = _logic.AddCategory(hud, "Size");
        StateSave normal = new StateSave { Name = "Normal" };
        StateSave big = new StateSave { Name = "Big" };

        _logic.AddState(hud, category, normal, desiredIndex: null);
        _logic.AddState(hud, category, big, desiredIndex: 0);

        category.States.ShouldBe(new[] { big, normal });
        normal.ParentContainer.ShouldBe(hud);
    }

    [Theory]
    [InlineData("AddCategory")]
    [InlineData("AddVariable")]
    [InlineData("RenameCategory")]
    public void SortingAfterAnEdit_KeepsTheOrderOfAVariableStoredTwice(string edit)
    {
        // Which value applies depends on the order. List.Sort loses it above 16 entries.
        ComponentSave hud = EditingTestProject.AddComponent(Project, "Hud");
        StateSaveCategory category = EditingTestProject.AddCategory(hud, "Size", "Big");
        List<VariableSave> variables = hud.GetDefaultStateOrThrow().Variables;
        for (int i = 0; i < 40; i++)
        {
            variables.Add(new VariableSave { Name = "V" + (3 - i % 4), Type = "int", Value = i, SetsValue = true });
        }

        switch (edit)
        {
            case "AddCategory":
                new StateCreationLogic().AddCategoryStateVariable(hud, "Look");
                break;
            case "AddVariable":
                new StateVariableSorter().SortStateVariables(hud);
                break;
            default:
                new RenameReferenceApplier().ApplyCategoryReferences(new CategoryReferences(), hud, category, "Size", "Scale", new HashSet<ElementSave>());
                break;
        }

        foreach (IGrouping<string, VariableSave> group in variables.Where(variable => variable.Name.StartsWith('V')).GroupBy(variable => variable.Name))
        {
            group.Select(variable => (int)variable.Value!).ShouldBeInOrder();
        }
    }
}
