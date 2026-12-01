using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System.Collections.Generic;

namespace Gum.Cli.Tests;

public partial class GeneratedFormsConstructionTests
{
    // A Parent set only in a category state moves the instance when the state is applied.
    [Fact]
    public void FullyInCode_ParentSetInACategoryState_MatchesByName()
    {
        List<string> differences = CompareElementsWithByName(OutputLibrary.GumForms, project =>
        {
            ComponentSave holder = AddComponent(project, "StateParent/Holder", "Container", ("Panel", "Container"));
            holder.Instances.Add(new InstanceSave { Name = "Moved", BaseType = "Container", ParentContainer = holder });
            StateSaveCategory placement = new StateSaveCategory { Name = "Placement" };
            StateSave inPanel = new StateSave { Name = "InPanel", ParentContainer = holder };
            inPanel.Variables.Add(new VariableSave { Name = "Moved.Parent", Type = "string", Value = "Panel", SetsValue = true });
            placement.States.Add(inPanel);
            holder.Categories.Add(placement);
        }, element => element.Name == "StateParent/Holder");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }
}
