using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Cli.Tests;

public partial class GeneratedFormsConstructionTests
{
    // #8693
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_RootHasEventsSetByTheComponent_MatchesByName(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            ComponentSave card = AddComponent(project, "Gaps/QuietCard", "Container", ("Panel", "Container"));
            SetValue(card, "HasEvents", "bool", false);
        }, element => element.Name == "Gaps/QuietCard");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

}
