using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Cli.Tests;

public partial class GeneratedFormsConstructionTests
{
    // #8692
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_InstanceExposeChildrenEvents_MatchesByName(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            ComponentSave card = AddComponent(project, "Gaps/EventCard", "Container", ("Panel", "Container"));
            SetValue(card, "Panel.ExposeChildrenEvents", "bool", false);
        }, element => element.Name == "Gaps/EventCard");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

}
