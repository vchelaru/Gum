using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Cli.Tests;

public partial class GeneratedFormsConstructionTests
{
    // #8695
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_DerivedComponentSettingABaseCategoryState_IsApplied(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            AddLookCard(project, "Gaps/LookBase");
            ComponentSave derived = AddComponent(project, "Gaps/LookDerived", "Gaps/LookBase", ("Extra", "Container"));
            SetValue(derived, "LookState", "Look", "Big");
        }, element => element.Name == "Gaps/LookDerived");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }


    private static ComponentSave AddLookCard(GumProjectSave project, string name)
    {
        ComponentSave card = AddComponent(project, name, "Container", ("Label", "Text"));
        SetValue(card, "Width", "float", 120f);
        StateSaveCategory look = new StateSaveCategory { Name = "Look" };
        StateSave big = new StateSave { Name = "Big", ParentContainer = card };
        big.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 220f, SetsValue = true });
        big.Variables.Add(new VariableSave { Name = "Label.Text", Type = "string", Value = "Big", SetsValue = true });
        look.States.Add(big);
        card.Categories.Add(look);
        return card;
    }
}
