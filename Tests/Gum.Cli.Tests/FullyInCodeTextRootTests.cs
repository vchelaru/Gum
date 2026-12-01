using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System.Collections.Generic;

namespace Gum.Cli.Tests;

[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class FullyInCodeTextRootTests : GeneratedFormsConstructionHarness
{
    public FullyInCodeTextRootTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    // A Text-rooted Button builds a TextRuntime visual in generated code and by name (#8718).
    [Fact]
    public void FullyInCode_TextRootButton_MatchesByName()
    {
        List<string> differences = CompareElementsWithByName(OutputLibrary.GumForms, project =>
        {
            ComponentSave component = AddComponent(project, "TextRoot/TextButton", "Text", ("Extra", "Container"));
            component.Behaviors.Add(new ElementBehaviorReference { BehaviorName = StandardFormsBehaviorNames.ButtonBehaviorName });
            SetValue(component, "FontSize", "int", 30);
            SetValue(component, "IsBold", "bool", true);
        },
            element => element.Name == "TextRoot/TextButton");
        differences.ShouldBeEmpty(string.Join("\n", differences));
    }
}
