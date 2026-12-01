using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Cli.Tests;

public partial class GeneratedFormsConstructionTests
{
    // #8696
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_CategoryStateSettingOneColorChannel_AppliesIt(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            ComponentSave card = AddComponent(project, "Gaps/TintCard", "Container", ("Box", "Rectangle"));
            StateSaveCategory tint = new StateSaveCategory { Name = "Tint" };
            StateSave reddish = new StateSave { Name = "Reddish", ParentContainer = card };
            reddish.Variables.Add(new VariableSave { Name = "Box.Red", Type = "int", Value = 10, SetsValue = true });
            tint.States.Add(reddish);
            card.Categories.Add(tint);
            ComponentSave holder = AddComponent(project, "Gaps/TintHolder", "Container", ("Card", "Gaps/TintCard"));
            SetValue(holder, "Card.TintState", "Tint", "Reddish");
        }, element => element.Name == "Gaps/TintHolder");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

}
