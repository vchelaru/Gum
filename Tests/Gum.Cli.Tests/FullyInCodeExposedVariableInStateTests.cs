using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System.Collections.Generic;

namespace Gum.Cli.Tests;

[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class FullyInCodeExposedVariableInStateTests : GeneratedFormsConstructionHarness
{
    public FullyInCodeExposedVariableInStateTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    // A category state can set a variable the element declares itself (an exposed or custom variable) or inherits
    // from a base component, on its root or on an instance. The generated state property applies each of them.
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_CategoryStatesSettingDeclaredVariables_MatchByName(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            ComponentSave card = AddComponent(project, "Exposed/Card", "Container", ("Label", "Text"));
            card.DefaultState!.Variables.Add(new VariableSave { Name = "Label.Text", Type = "string", Value = "Default", SetsValue = true, ExposedAsName = "LabelText" });
            card.DefaultState.Variables.Add(new VariableSave { Name = "Score", Type = "int", Value = 1, SetsValue = true, IsCustomVariable = true });
            AddCategory(card, "Size",
                ("Tall", new (string, string, object)[] { ("LabelText", "string", "Tall") }),
                ("Scored", new (string, string, object)[] { ("Score", "int", 5) }));

            ComponentSave derived = AddComponent(project, "Exposed/CardDerived", "Exposed/Card", ("Extra", "Container"));
            AddCategory(derived, "Tone", ("Dark", new (string, string, object)[] { ("LabelText", "string", "Dark"), ("Score", "int", 7) }));

            ComponentSave holder = AddComponent(project, "Exposed/Holder", "Container", ("Card1", "Exposed/Card"));
            holder.Instances.Add(new InstanceSave { Name = "Card2", BaseType = "Exposed/CardDerived", ParentContainer = holder });
            AddCategory(holder, "Mode",
                ("On", new (string, string, object)[] { ("Card1.LabelText", "string", "One"), ("Card2.LabelText", "string", "Two"), ("Card1.Score", "int", 9) }));
        }, element => element.Name.StartsWith("Exposed/"));

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }
}
